using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.ModelManagement;

public interface IModelManager
{
    /// <summary>All models with their license and file state. Ensures a usable chat model is the default.</summary>
    Task<IReadOnlyList<ManagedModel>> ListAsync(CancellationToken cancellationToken = default);

    Task<ManagedModel?> GetAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>The default model, or null if none. The caller should still run <see cref="CheckBeforeLoadAsync"/>.</summary>
    Task<ManagedModel?> GetDefaultAsync(CancellationToken cancellationToken = default);

    Task<bool> SetDefaultAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Quick checks before loading: installed, file present, right size, checksum on record, device supported.</summary>
    Task<LoadDecision> CheckBeforeLoadAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Hashes the whole file and compares it with the checksum recorded at install.</summary>
    Task<IntegrityResult> VerifyIntegrityAsync(string id, IProgress<double>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Deletes the model's files and its record. Conversation history is kept.</summary>
    Task RemoveAsync(string id, CancellationToken cancellationToken = default);

    Task<StorageSummary> GetStorageSummaryAsync(CancellationToken cancellationToken = default);

    /// <summary>Files in the models folder that no record refers to; resumable partial downloads are not counted.</summary>
    Task<IReadOnlyList<OrphanFile>> FindOrphansAsync(CancellationToken cancellationToken = default);

    /// <summary>Deletes orphan files and returns the number of bytes freed.</summary>
    Task<long> DeleteOrphansAsync(CancellationToken cancellationToken = default);
}
