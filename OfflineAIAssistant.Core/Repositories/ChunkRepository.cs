using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Rag;

namespace OfflineAIAssistant.Repositories;

public sealed class ChunkRepository : RepositoryBase, IChunkRepository
{
    private const string Columns = "id, document_id, chunk_index, content, char_start, char_end, page_number, token_count";
    private const int CancellationCheckInterval = 256;

    public ChunkRepository(IDbConnectionFactory factory) : base(factory)
    {
    }

    public Task ReplaceChunksAsync(
        string documentId, IReadOnlyList<NewChunk> chunks, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            // If anything goes wrong (or the work is cancelled) the transaction is rolled back and the old chunks stay.
            using var transaction = connection.BeginTransaction();

            using (var delete = transaction.Command("DELETE FROM document_chunks WHERE document_id = $document", ("$document", documentId)))
            {
                delete.ExecuteNonQuery();
            }

            foreach (var chunk in chunks)
            {
                cancellationToken.ThrowIfCancellationRequested();

                using var insert = transaction.Command(
                    @"INSERT INTO document_chunks (id, document_id, chunk_index, content, char_start, char_end, page_number)
                      VALUES ($id, $document, $index, $content, $start, $end, $page)",
                    ("$id", Guid.NewGuid().ToString("N")),
                    ("$document", documentId),
                    ("$index", chunk.ChunkIndex),
                    ("$content", chunk.Content),
                    ("$start", chunk.CharStart),
                    ("$end", chunk.CharEnd),
                    ("$page", chunk.PageNumber));
                insert.ExecuteNonQuery();
            }

            transaction.Commit();
        }, cancellationToken);

    public Task<IReadOnlyList<DocumentChunk>> ListAsync(string documentId, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<DocumentChunk>>(connection =>
        {
            using var command = connection.Command(
                $"SELECT {Columns} FROM document_chunks WHERE document_id = $document ORDER BY chunk_index",
                ("$document", documentId));
            return ReadChunks(command);
        }, cancellationToken);

    public Task<IReadOnlyList<DocumentChunk>> ListNeedingEmbeddingAsync(
        string documentId, string embeddingModelId, int limit, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<DocumentChunk>>(connection =>
        {
            // "IS NOT" treats a missing (NULL) model like any other different value.
            using var command = connection.Command(
                $@"SELECT {Columns} FROM document_chunks
                   WHERE document_id = $document
                     AND (embedding IS NULL OR embedding_model_id IS NOT $model)
                   ORDER BY chunk_index
                   LIMIT $limit",
                ("$document", documentId),
                ("$model", embeddingModelId),
                ("$limit", limit));
            return ReadChunks(command);
        }, cancellationToken);

    public Task SetEmbeddingsAsync(
        string embeddingModelId, IReadOnlyList<ChunkEmbedding> embeddings, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            using var transaction = connection.BeginTransaction();

            foreach (var embedding in embeddings)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var normalized = VectorMath.Normalize(embedding.Vector);
                using var update = transaction.Command(
                    @"UPDATE document_chunks
                      SET embedding = $blob, embedding_dim = $dim, embedding_model_id = $model
                      WHERE id = $id",
                    ("$blob", VectorMath.ToBytes(normalized)),
                    ("$dim", normalized.Length),
                    ("$model", embeddingModelId),
                    ("$id", embedding.ChunkId));
                update.ExecuteNonQuery();
            }

            transaction.Commit();
        }, cancellationToken);

    public Task<IReadOnlyDictionary<string, DocumentIndexStatus>> GetIndexStatusAsync(
        string embeddingModelId, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyDictionary<string, DocumentIndexStatus>>(connection =>
        {
            using var command = connection.Command(
                @"SELECT document_id,
                         COUNT(*) AS total,
                         SUM(CASE WHEN embedding IS NOT NULL AND embedding_model_id = $model THEN 1 ELSE 0 END) AS embedded
                  FROM document_chunks
                  GROUP BY document_id",
                ("$model", embeddingModelId));
            using var reader = command.ExecuteReader();

            var result = new Dictionary<string, DocumentIndexStatus>();
            while (reader.Read())
            {
                var documentId = reader.Str("document_id");
                result[documentId] = new DocumentIndexStatus(documentId, reader.Int("total"), reader.Int("embedded"));
            }

            return result;
        }, cancellationToken);

    public Task<IReadOnlyList<ScoredChunk>> SearchAsync(
        float[] queryVector,
        string embeddingModelId,
        int topK,
        IReadOnlyCollection<string>? documentIds = null,
        CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<ScoredChunk>>(connection =>
        {
            if (documentIds is { Count: 0 })
            {
                return [];
            }

            var query = VectorMath.Normalize(queryVector);

            // Step 1: scan the vectors one row at a time and keep only the best ids. Memory use stays small however many chunks exist.
            var filter = BuildDocumentFilter(documentIds, out var filterParameters);
            var parameters = new List<(string Name, object? Value)>
            {
                ("$model", embeddingModelId),
                ("$dim", query.Length),
            };
            parameters.AddRange(filterParameters);

            var collector = new TopKCollector<string>(topK);
            using (var scan = connection.Command(
                       $"SELECT id, embedding FROM document_chunks WHERE embedding_model_id = $model AND embedding_dim = $dim{filter}",
                       parameters.ToArray()))
            using (var reader = scan.ExecuteReader())
            {
                var rows = 0;
                while (reader.Read())
                {
                    if (++rows % CancellationCheckInterval == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    var blob = reader.GetFieldValue<byte[]>(1);
                    var score = VectorMath.Dot(query, MemoryMarshal.Cast<byte, float>(blob));
                    collector.Add(reader.GetString(0), score);
                }
            }

            var best = collector.ToSortedList();
            if (best.Count == 0)
            {
                return [];
            }

            // Step 2: load the text of only those chunks.
            var scores = best.ToDictionary(entry => entry.Item, entry => entry.Score);
            var idParameters = best.Select((entry, i) => ($"$id{i}", (object?)entry.Item)).ToArray();
            var placeholders = string.Join(", ", idParameters.Select(p => p.Item1));

            var found = new List<ScoredChunk>();
            using (var load = connection.Command(
                       $@"SELECT c.id, c.document_id, c.chunk_index, c.content, c.char_start, c.char_end, c.page_number, c.token_count,
                                 d.display_name
                          FROM document_chunks c
                          JOIN documents d ON d.id = c.document_id
                          WHERE c.id IN ({placeholders})",
                       idParameters))
            using (var reader = load.ExecuteReader())
            {
                while (reader.Read())
                {
                    var chunk = MapChunk(reader);
                    found.Add(new ScoredChunk(chunk, reader.Str("display_name"), scores[chunk.Id]));
                }
            }

            return found.OrderByDescending(hit => hit.Score).ToList();
        }, cancellationToken);

    private static string BuildDocumentFilter(
        IReadOnlyCollection<string>? documentIds, out List<(string Name, object? Value)> parameters)
    {
        parameters = new List<(string Name, object? Value)>();
        if (documentIds is null)
        {
            return string.Empty;
        }

        var names = new List<string>();
        foreach (var id in documentIds)
        {
            var name = $"$doc{names.Count}";
            names.Add(name);
            parameters.Add((name, id));
        }

        return $" AND document_id IN ({string.Join(", ", names)})";
    }

    private static IReadOnlyList<DocumentChunk> ReadChunks(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var items = new List<DocumentChunk>();
        while (reader.Read())
        {
            items.Add(MapChunk(reader));
        }

        return items;
    }

    private static DocumentChunk MapChunk(SqliteDataReader r) => new(
        r.Str("id"),
        r.Str("document_id"),
        r.Int("chunk_index"),
        r.Str("content"),
        r.Int("char_start"),
        r.Int("char_end"),
        r.IntOrNull("page_number"),
        r.IntOrNull("token_count"));
}
