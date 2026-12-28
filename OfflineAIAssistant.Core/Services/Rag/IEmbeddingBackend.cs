namespace OfflineAIAssistant.Services.Rag;

/// <summary>The text has more tokens than the embedding model can read at once.</summary>
public sealed class EmbeddingInputTooLongException : Exception
{
    public EmbeddingInputTooLongException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

/// <summary>The thin layer that talks to the native AI library for embeddings. Everything else is engine-independent.</summary>
public interface IEmbeddingBackend
{
    /// <exception cref="OfflineAIAssistant.Services.Inference.InferenceException">The model could not be loaded.</exception>
    Task<ILoadedEmbeddingModel> LoadAsync(string modelPath, int contextSize, CancellationToken cancellationToken);
}

/// <summary>An embedding model held in memory. Dispose it to free the memory.</summary>
public interface ILoadedEmbeddingModel : IDisposable
{
    /// <summary>Returns one vector for the whole text.</summary>
    /// <exception cref="EmbeddingInputTooLongException">The text does not fit into the model's context.</exception>
    Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken);
}
