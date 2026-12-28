namespace OfflineAIAssistant.Models;

public static class MemoryScope
{
    public const string Global = "global";
    public const string Conversation = "conversation";
}

public static class MemorySource
{
    public const string User = "user";
    public const string Assistant = "assistant";
}

/// <summary>A fact the assistant was asked to remember.</summary>
/// <param name="ConversationId">Set for conversation memory, null for global memory.</param>
public sealed record MemoryEntry(
    string Id,
    string Scope,
    string? ConversationId,
    string Content,
    string Source,
    bool IsEnabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>What the service hands to the repository when saving a new memory.</summary>
public sealed record NewMemory(string Scope, string? ConversationId, string Content, string ContentHash, string Source);
