namespace OfflineAIAssistant.Models;

/// <summary>What the caller supplies when adding a message. The repository assigns the id, order and time.</summary>
public sealed record NewMessage(
    string ConversationId,
    string Role,
    string Content,
    string Status = DBValues.MessageStatus.Complete,
    string? ModelId = null,
    string? ModelNameSnapshot = null,
    int? TokenCount = null,
    string? ErrorMessage = null);
