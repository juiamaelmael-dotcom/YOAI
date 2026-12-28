using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Inference;

/// <summary>The thin layer that talks to the native AI library. Everything else is engine-independent.</summary>
public interface IInferenceBackend
{
    /// <summary>Recent messages from the native library, for troubleshooting.</summary>
    string Diagnostics { get; }

    Task<ILoadedModel> LoadAsync(string modelPath, ModelLoadOptions options, CancellationToken cancellationToken);
}
