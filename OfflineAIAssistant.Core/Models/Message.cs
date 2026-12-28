namespace OfflineAIAssistant.Models;

public sealed record Message(
   string Id,
   string ConversationId,
   int Seq,
   string Role,
   string Content,
   string Status,
   string? ErrorMessage,
   string? ModelId,
   string? ModelNameSnapshot,
   int? TokenCount,
   DateTimeOffset CreatedAt);