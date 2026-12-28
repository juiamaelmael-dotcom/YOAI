using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Inference;

/// <summary>A model held in memory by the engine. Disposing it frees the memory.</summary>
public interface ILoadedModel : IDisposable
{
    /// <summary>How many tokens of conversation the model currently holds in memory.</summary>
    int TokensInSession { get; }

    /// <summary>
    /// Streams the model's reply. When <paramref name="startNewSession"/> is true the model first forgets its
    /// conversation and <paramref name="text"/> is the whole prompt; otherwise it is only the new part.
    /// </summary>
    IAsyncEnumerable<string> GenerateAsync(
        string text,
        bool startNewSession,
        GenerationOptions options,
        CancellationToken cancellationToken);

    /// <summary>Forgets the conversation and frees the memory it used. The model itself stays loaded.</summary>
    void ResetSession();
}
