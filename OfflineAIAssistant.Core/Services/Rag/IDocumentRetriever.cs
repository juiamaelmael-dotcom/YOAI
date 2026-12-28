namespace OfflineAIAssistant.Services.Rag;

/// <param name="TopK">How many passages to return at most.</param>
/// <param name="MinScore">Passages scoring below this cosine similarity are dropped. Null keeps everything.</param>
/// <param name="DocumentIds">Search only these documents. Null searches all indexed documents.</param>
public sealed record RetrievalOptions(int TopK = 4, double? MinScore = null, IReadOnlyCollection<string>? DocumentIds = null);

public sealed record RetrievedPassage(
    string ChunkId,
    string DocumentId,
    string DocumentName,
    int? PageNumber,
    string Content,
    double Score);

public interface IDocumentRetriever
{
    /// <summary>
    /// Finds the passages of imported documents that best match the question, best first.
    /// Returns an empty list (without loading the embedding model) when nothing is indexed or no embedding model is installed.
    /// </summary>
    Task<IReadOnlyList<RetrievedPassage>> RetrieveAsync(
        string question,
        RetrievalOptions? options = null,
        CancellationToken cancellationToken = default);
}
