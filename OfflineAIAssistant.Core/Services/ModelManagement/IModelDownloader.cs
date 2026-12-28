using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.ModelManagement;

public interface IModelDownloader
{
    /// <summary>
    /// Downloads to destinationPath, resuming a "&lt;destinationPath&gt;.partial" file if one exists.
    /// Returns when the file is complete and has the expected size (it is NOT hash-verified here).
    /// </summary>
    /// <exception cref="DownloadException">Network, server or disk problem. A partial file is kept so the next call can resume.</exception>
    /// <exception cref="OperationCanceledException">Cancelled. A partial file is kept.</exception>
    Task DownloadAsync(
        Uri url,
        string destinationPath,
        long expectedBytes,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
