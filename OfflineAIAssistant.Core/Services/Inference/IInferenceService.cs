using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Inference;

public interface IInferenceService
{
    InferenceState State { get; }
    string? LoadedModelId { get; }
    string Diagnostics { get; }

    /// <summary>True if the last request added to the model's conversation memory instead of re-reading everything.</summary>
    bool LastRequestContinuedSession { get; }

    /// <summary>How many tokens of conversation the model currently holds in memory.</summary>
    int TokensInSession { get; }

    /// <summary>Raised whenever <see cref="State"/> changes. It can be raised on any thread.</summary>
    event EventHandler? StateChanged;

    /// <summary>Loads a model, unloading any other first. Does nothing if it is already loaded with the same options.</summary>
    /// <exception cref="ModelNotLoadableException">The model failed the pre-load checks.</exception>
    /// <exception cref="InferenceException">The engine could not load the model.</exception>
    Task LoadAsync(string modelId, ModelLoadOptions? options = null, CancellationToken cancellationToken = default);

    Task UnloadAsync(CancellationToken cancellationToken = default);

    /// <summary>Streams a reply to the conversation. Only one request can run at a time.</summary>
    /// <exception cref="InvalidOperationException">No model is loaded, or another request is running.</exception>
    /// <exception cref="InferenceException">The engine failed, or the message is too long.</exception>
    /// <exception cref="OperationCanceledException">Cancelled by the caller, by the app leaving the screen, or by low memory.</exception>
    IAsyncEnumerable<string> GenerateAsync(
        IReadOnlyList<ChatTurn> conversation,
        GenerationOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>Responds to the app being backgrounded or Android running low on memory. Never throws.</summary>
    Task OnMemoryPressureAsync(MemoryPressure pressure);
}
