namespace OfflineAIAssistant.Services.Rag;

/// <summary>
/// Model-specific settings for embeddings.
/// Some models were trained with a short instruction in front of the text ("search_query: ..."); without it the results get worse.
/// </summary>
/// <param name="QueryPrefix">Added in front of a question that is searched for.</param>
/// <param name="DocumentPrefix">Added in front of a piece of a document.</param>
/// <param name="ContextSize">How many tokens one text may have. Batch sizes are set to the same value.</param>
public sealed record EmbeddingProfile(string QueryPrefix, string DocumentPrefix, int ContextSize);

public static class EmbeddingProfiles
{
    /// <summary>For a model that is not known: no prefixes.</summary>
    public static EmbeddingProfile Default { get; } = new(string.Empty, string.Empty, 1024);

    private static readonly Dictionary<string, EmbeddingProfile> ByCatalogId = new(StringComparer.Ordinal)
    {
        // nomic-embed-text-v1.5 (task prefixes from the model card).
        ["nomic-embed-text-v1.5-q8_0"] = new EmbeddingProfile("search_query: ", "search_document: ", 1024),
    };

    /// <param name="installedModelName">The installed model's name, which equals its catalog id.</param>
    public static EmbeddingProfile For(string installedModelName) =>
        ByCatalogId.GetValueOrDefault(installedModelName) ?? Default;
}
