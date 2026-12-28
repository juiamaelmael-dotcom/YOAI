using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Documents;

namespace OfflineAIAssistant.Services.Rag;

public sealed class DocumentIndexer : IDocumentIndexer
{
    private const int BatchSize = 8;

    private readonly IChunkRepository _chunks;
    private readonly IDocumentManager _documents;
    private readonly IEmbeddingService _embedder;
    private readonly ChunkingOptions _options;

    public DocumentIndexer(
        IChunkRepository chunks,
        IDocumentManager documents,
        IEmbeddingService embedder,
        ChunkingOptions? options = null)
    {
        _chunks = chunks;
        _documents = documents;
        _embedder = embedder;
        _options = options ?? new ChunkingOptions();
    }

    public async Task<IReadOnlyDictionary<string, DocumentIndexStatus>> GetStatusAsync(
        CancellationToken cancellationToken = default)
    {
        var modelId = await _embedder.FindModelIdAsync(cancellationToken);
        return modelId is null
            ? new Dictionary<string, DocumentIndexStatus>()
            : await _chunks.GetIndexStatusAsync(modelId, cancellationToken);
    }

    public async Task<IndexResult> IndexAsync(
        ImportedDocument document,
        IProgress<IndexProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var modelId = await _embedder.PrepareAsync(cancellationToken);

        var statuses = await _chunks.GetIndexStatusAsync(modelId, cancellationToken);
        statuses.TryGetValue(document.Id, out var status);

        int total;
        int alreadyEmbedded;

        if (status is null || status.TotalChunks == 0)
        {
            // First time: cut the text into chunks and save them (without vectors yet).
            var text = await _documents.ReadTextAsync(document, cancellationToken)
                       ?? throw new InvalidOperationException("The extracted text of this document is missing.");

            var chunks = TextChunker
                .Split(text, paged: document.FileType == DBValues.DocumentType.Pdf, _options)
                .Select(chunk => new NewChunk(chunk.Index, chunk.Content, chunk.CharStart, chunk.CharEnd, chunk.PageNumber))
                .ToList();

            if (chunks.Count == 0)
            {
                throw new InvalidOperationException("This document has no text to index.");
            }

            await _chunks.ReplaceChunksAsync(document.Id, chunks, cancellationToken);
            total = chunks.Count;
            alreadyEmbedded = 0;
        }
        else if (status.IsIndexed)
        {
            return new IndexResult(status.TotalChunks, 0, WasAlreadyIndexed: true);
        }
        else
        {
            // Resuming, or some vectors came from another model: embed only what is missing.
            total = status.TotalChunks;
            alreadyEmbedded = status.EmbeddedChunks;
        }

        var done = alreadyEmbedded;
        progress?.Report(new IndexProgress(done, total, "Preparing..."));

        var safetyBatches = total / BatchSize + 5;   // protects against a loop that never makes progress
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var batch = await _chunks.ListNeedingEmbeddingAsync(document.Id, modelId, BatchSize, cancellationToken);
            if (batch.Count == 0)
            {
                break;
            }

            if (safetyBatches-- <= 0)
            {
                throw new InvalidOperationException("Indexing is not making progress.");
            }

            var vectors = await _embedder.EmbedDocumentsAsync(batch.Select(chunk => chunk.Content).ToList(), cancellationToken);
            if (vectors.Count != batch.Count)
            {
                throw new InvalidOperationException("The embedding model returned the wrong number of vectors.");
            }

            await _chunks.SetEmbeddingsAsync(
                modelId,
                batch.Select((chunk, i) => new ChunkEmbedding(chunk.Id, vectors[i])).ToList(),
                cancellationToken);

            done += batch.Count;
            progress?.Report(new IndexProgress(Math.Min(done, total), total, "Indexing..."));
        }

        return new IndexResult(total, done - alreadyEmbedded, WasAlreadyIndexed: false);
    }
}
