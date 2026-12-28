namespace OfflineAIAssistant.Models;

/// <summary>One piece of a document. The embedding vector is not loaded with it (it is only needed for searching).</summary>
/// <param name="CharStart">Start position in the document's extracted text (text.txt).</param>
/// <param name="CharEnd">End position (exclusive) in the extracted text.</param>
/// <param name="PageNumber">1-based page for PDFs, null for TXT and Markdown.</param>
public sealed record DocumentChunk(
    string Id,
    string DocumentId,
    int ChunkIndex,
    string Content,
    int CharStart,
    int CharEnd,
    int? PageNumber,
    int? TokenCount);

/// <summary>What the indexer supplies when it saves the chunks of a document.</summary>
public sealed record NewChunk(int ChunkIndex, string Content, int CharStart, int CharEnd, int? PageNumber);

/// <summary>The vector for one chunk.</summary>
public sealed record ChunkEmbedding(string ChunkId, float[] Vector);

/// <summary>A search hit. Score is the cosine similarity: 1 means the same direction, 0 unrelated.</summary>
public sealed record ScoredChunk(DocumentChunk Chunk, string DocumentName, double Score);

/// <summary>How far a document is indexed for one embedding model.</summary>
public sealed record DocumentIndexStatus(string DocumentId, int TotalChunks, int EmbeddedChunks)
{
    public bool IsIndexed => TotalChunks > 0 && EmbeddedChunks == TotalChunks;
}
