using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public interface ILicenseRepository
{
    Task AddAsync(License license, CancellationToken cancellationToken = default);
    Task<License?> GetByIdAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<License>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Fails with a foreign-key error while any installed model still uses the license.</summary>
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default);
}
