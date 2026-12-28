using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public interface IChunkRepository
{
    /// <summary>Replaces all chunks of a document (old chunks and their embeddings are deleted) in one transaction.</summary>
    Task ReplaceChunksAsync(string documentId, IReadOnlyList<NewChunk> chunks, CancellationToken cancellationToken = default);

    /// <summary>All chunks of a document in order, without their vectors.</summary>
    Task<IReadOnlyList<DocumentChunk>> ListAsync(string documentId, CancellationToken cancellationToken = default);

    /// <summary>The next chunks (in order) that have no embedding made by this model yet. This is what makes indexing resumable.</summary>
    Task<IReadOnlyList<DocumentChunk>> ListNeedingEmbeddingAsync(
        string documentId, string embeddingModelId, int limit, CancellationToken cancellationToken = default);

    /// <summary>Saves vectors (each is scaled to length 1 first) in one transaction. Chunks that no longer exist are skipped.</summary>
    Task SetEmbeddingsAsync(
        string embeddingModelId, IReadOnlyList<ChunkEmbedding> embeddings, CancellationToken cancellationToken = default);

    /// <summary>Chunk counts per document for one embedding model. Documents without chunks are not listed.</summary>
    Task<IReadOnlyDictionary<string, DocumentIndexStatus>> GetIndexStatusAsync(
        string embeddingModelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the chunks most similar to the question vector. Only vectors made by the same model and with the same length are compared.
    /// </summary>
    /// <param name="documentIds">Limits the search to these documents. Null means all documents.</param>
    Task<IReadOnlyList<ScoredChunk>> SearchAsync(
        float[] queryVector,
        string embeddingModelId,
        int topK,
        IReadOnlyCollection<string>? documentIds = null,
        CancellationToken cancellationToken = default);
}
