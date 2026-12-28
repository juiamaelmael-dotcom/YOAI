using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;

namespace OfflineAIAssistant.Services.Chat;

/// <summary>
/// Makes the model stop using the earlier messages of a conversation. It adds a short notice to the conversation;
/// everything before that notice stays visible on screen but is no longer sent to the model (see ChatHistoryBuilder).
/// Used when memory is changed, so a fact that was switched off or deleted cannot live on in earlier answers of the same chat.
/// </summary>
public sealed class ChatContextResetter
{
    public const string DefaultNotice = "Memory changed, so I no longer use the earlier messages of this chat.";

    private readonly IMessageRepository _messages;

    public ChatContextResetter(IMessageRepository messages)
    {
        _messages = messages;
    }

    public Task ClearAsync(string conversationId, string notice = DefaultNotice, CancellationToken cancellationToken = default) =>
        _messages.AddAsync(
            new NewMessage(
                conversationId,
                DBValues.MessageRole.Assistant,
                notice,
                DBValues.MessageStatus.Complete,
                ModelNameSnapshot: ChatHistoryBuilder.MemoryForgetSource),
            cancellationToken);
}
