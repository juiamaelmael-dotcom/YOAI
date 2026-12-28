namespace OfflineAIAssistant.Services.Chat;

/// <summary>Tells other screens (such as Memory) which conversation the chat screen is showing.</summary>
public interface ICurrentConversationState
{
    string? ConversationId { get; }
    string? Title { get; }

    void Set(string? conversationId, string? title);
}

public sealed class CurrentConversationState : ICurrentConversationState
{
    public string? ConversationId { get; private set; }
    public string? Title { get; private set; }

    public void Set(string? conversationId, string? title)
    {
        ConversationId = conversationId;
        Title = title;
    }
}
