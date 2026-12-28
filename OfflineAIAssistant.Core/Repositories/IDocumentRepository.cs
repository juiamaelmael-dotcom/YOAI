using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public interface IDocumentRepository
{
    /// <exception cref="DuplicateDocumentException">A document with the same content hash already exists.</exception>
    Task AddAsync(ImportedDocument document, CancellationToken cancellationToken = default);

    Task<ImportedDocument?> GetByIdAsync(string id, CancellationToken cancellationToken = default);
    Task<ImportedDocument?> GetByHashAsync(string contentHash, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ImportedDocument>> ListAsync(CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default);
}
