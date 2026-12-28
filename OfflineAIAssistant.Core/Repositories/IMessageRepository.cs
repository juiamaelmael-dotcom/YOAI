using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public interface IMessageRepository
{
    /// <summary>Assigns the next sequence number, saves the message, and updates the conversation's updated_at, all in one transaction.</summary>
    Task<Message> AddAsync(NewMessage message, CancellationToken cancellationToken = default);

    /// <summary>Messages in conversation order.</summary>
    Task<IReadOnlyList<Message>> ListByConversationAsync(string conversationId, CancellationToken cancellationToken = default);
}
