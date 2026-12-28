using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public interface IInstalledModelRepository
{
    Task AddAsync(InstalledModel model, CancellationToken cancellationToken = default);
    Task<InstalledModel?> GetByIdAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InstalledModel>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Updates status and progress. Sets installed_at the first time the status becomes "installed".</summary>
    Task<bool> UpdateStatusAsync(string id, string status, long downloadedBytes, CancellationToken cancellationToken = default);

    /// <summary>Records the verified SHA-256 (64 hex characters). Call only after the file has been verified.</summary>
    Task<bool> SetChecksumAsync(string id, string sha256, CancellationToken cancellationToken = default);

    /// <summary>Makes this model the default for its type; any other default of the same type is cleared.</summary>
    Task<bool> SetDefaultAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Existing messages and conversations keep their history; their model_id becomes NULL.</summary>
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default);
}
