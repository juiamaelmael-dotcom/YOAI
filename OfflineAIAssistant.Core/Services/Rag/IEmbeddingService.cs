namespace OfflineAIAssistant.Services.Rag;

/// <summary>Raised when something needs the embedding model but none is installed and ready.</summary>
public sealed class EmbeddingUnavailableException : Exception
{
    public EmbeddingUnavailableException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

/// <summary>
/// Turns text into vectors ("embeddings") with a local embedding model. Texts with similar meaning get similar vectors.
/// The Embed methods load the model on first use. Model-specific details (such as task prefixes) are handled inside the implementation.
/// </summary>
public interface IEmbeddingService
{
    /// <summary>The id of the installed embedding model that would be used, or null if none is installed and ready. Does not load anything.</summary>
    Task<string?> FindModelIdAsync(CancellationToken cancellationToken = default);

    /// <summary>Loads the model if needed and returns its id.</summary>
    /// <exception cref="EmbeddingUnavailableException">No embedding model is ready.</exception>
    Task<string> PrepareAsync(CancellationToken cancellationToken = default);

    /// <summary>Embeds a question that will be searched for.</summary>
    Task<float[]> EmbedQueryAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>Embeds pieces of documents. Returns one vector per text, in the same order.</summary>
    Task<IReadOnlyList<float[]>> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default);

    /// <summary>Frees the model's memory. The next Embed call loads it again.</summary>
    Task UnloadAsync(CancellationToken cancellationToken = default);
}
