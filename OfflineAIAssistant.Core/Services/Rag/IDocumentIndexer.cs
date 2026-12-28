using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Rag;

public sealed record IndexProgress(int Done, int Total, string Text);

/// <param name="TotalChunks">Chunks the document has.</param>
/// <param name="EmbeddedNow">Chunks embedded during this call (zero if the document was already fully indexed).</param>
public sealed record IndexResult(int TotalChunks, int EmbeddedNow, bool WasAlreadyIndexed);

public interface IDocumentIndexer
{
    /// <summary>
    /// Cuts the document into chunks (if that has not happened yet) and embeds every chunk that has no vector from the current model.
    /// Progress is saved after every batch, so a stopped or interrupted run continues where it left off.
    /// </summary>
    /// <exception cref="EmbeddingUnavailableException">No embedding model is ready.</exception>
    /// <exception cref="InvalidOperationException">The document has no extracted text.</exception>
    Task<IndexResult> IndexAsync(
        ImportedDocument document,
        IProgress<IndexProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>How far each document is indexed for the current embedding model. Empty if no model is installed.</summary>
    Task<IReadOnlyDictionary<string, DocumentIndexStatus>> GetStatusAsync(CancellationToken cancellationToken = default);
}
