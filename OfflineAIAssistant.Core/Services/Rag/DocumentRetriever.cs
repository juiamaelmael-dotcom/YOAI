using OfflineAIAssistant.Repositories;

namespace OfflineAIAssistant.Services.Rag;

public sealed class DocumentRetriever : IDocumentRetriever
{
    private readonly IChunkRepository _chunks;
    private readonly IEmbeddingService _embedder;

    public DocumentRetriever(IChunkRepository chunks, IEmbeddingService embedder)
    {
        _chunks = chunks;
        _embedder = embedder;
    }

    public async Task<IReadOnlyList<RetrievedPassage>> RetrieveAsync(
        string question,
        RetrievalOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new RetrievalOptions();
        if (string.IsNullOrWhiteSpace(question) || options.TopK < 1)
        {
            return [];
        }

        var modelId = await _embedder.FindModelIdAsync(cancellationToken);
        if (modelId is null)
        {
            return [];
        }

        // Nothing indexed yet: skip loading the embedding model and embedding the question.
        var statuses = await _chunks.GetIndexStatusAsync(modelId, cancellationToken);
        var hasVectors = statuses.Values.Any(status =>
            status.EmbeddedChunks > 0 && (options.DocumentIds is null || options.DocumentIds.Contains(status.DocumentId)));
        if (!hasVectors)
        {
            return [];
        }

        var queryVector = await _embedder.EmbedQueryAsync(question, cancellationToken);
        var hits = await _chunks.SearchAsync(queryVector, modelId, options.TopK, options.DocumentIds, cancellationToken);

        return hits
            .Where(hit => options.MinScore is null || hit.Score >= options.MinScore)
            .Select(hit => new RetrievedPassage(
                hit.Chunk.Id,
                hit.Chunk.DocumentId,
                hit.DocumentName,
                hit.Chunk.PageNumber,
                hit.Chunk.Content,
                hit.Score))
            .ToList();
    }
}
