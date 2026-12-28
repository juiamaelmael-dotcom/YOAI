namespace OfflineAIAssistant.Models;

/// <summary>One message in a conversation. Role is one of the DBValues.MessageRole values.</summary>
public sealed record ChatTurn(string Role, string Content);
