using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.ModelManagement;

public interface IModelInstaller
{
    /// <summary>Checks storage, downloads (resuming if possible), verifies, and records the model in the database.</summary>
    /// <exception cref="InsufficientStorageException">Not enough free storage. Nothing was written.</exception>
    /// <exception cref="DownloadException">Network or disk problem. Retrying resumes the download.</exception>
    /// <exception cref="ModelIntegrityException">The file failed its checksum and was deleted.</exception>
    /// <exception cref="OperationCanceledException">Cancelled. Retrying resumes the download.</exception>
    Task<InstalledModel> InstallAsync(
        ModelCatalogEntry entry,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>Installs a model from a chosen file using the catalog checksum verification.</summary>
    /// <exception cref="ModelImportException">The file has the wrong size or could not be copied.</exception>
    /// <exception cref="ModelIntegrityException">The content does not match the catalog checksum.</exception>
    Task<InstalledModel> ImportAsync(
        ModelCatalogEntry entry,
        Stream source,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>Imports a user-provided ChatML-compatible chat GGUF and records its computed checksum.</summary>
    /// <exception cref="ModelImportException">The file is not a readable GGUF model or could not be copied.</exception>
    Task<InstalledModel> ImportCustomChatAsync(
        string fileName,
        Stream source,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
