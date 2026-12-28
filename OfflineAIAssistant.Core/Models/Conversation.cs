namespace OfflineAIAssistant.Models;

public sealed record Conversation(
    string Id,
    string Title,
    string? ModelId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);