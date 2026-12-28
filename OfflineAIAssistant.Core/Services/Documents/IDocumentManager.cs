using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Documents;

public interface IDocumentManager
{
    /// <summary>All imported documents, newest first.</summary>
    Task<IReadOnlyList<ImportedDocument>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>The first characters of the extracted text, or null if the text file is missing.</summary>
    Task<string?> ReadPreviewAsync(ImportedDocument document, int maxChars, CancellationToken cancellationToken = default);

    /// <summary>The complete extracted text, or null if the text file is missing. Used for indexing.</summary>
    Task<string?> ReadTextAsync(ImportedDocument document, CancellationToken cancellationToken = default);

    /// <summary>Deletes the database row (and with it the document's chunks and embeddings) and the document's files. Returns false if the document did not exist.</summary>
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Total size of all stored documents (originals and extracted text).</summary>
    Task<long> GetStorageBytesAsync(CancellationToken cancellationToken = default);
}
