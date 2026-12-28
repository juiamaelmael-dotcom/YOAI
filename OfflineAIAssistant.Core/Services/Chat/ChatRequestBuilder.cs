using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Memory;

namespace OfflineAIAssistant.Services.Chat;

/// <summary>The exact conversation and system prompt supplied to inference.</summary>
public sealed record ChatRequest(
    IReadOnlyList<ChatTurn> Turns,
    string SystemPrompt,
    bool HistoryClearedByMarker,
    int MemoryFactCount);

/// <summary>Builds a chat request from persisted conversation history and enabled memory.</summary>
public sealed class ChatRequestBuilder
{
    private readonly IMessageRepository _messages;
    private readonly IMemoryService _memory;

    public ChatRequestBuilder(IMessageRepository messages, IMemoryService memory)
    {
        _messages = messages;
        _memory = memory;
    }

    public async Task<ChatRequest> BuildAsync(
        string conversationId,
        bool memoryEnabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(conversationId);

        var stored = await _messages.ListByConversationAsync(conversationId, cancellationToken);
        var turns = ChatHistoryBuilder.Build(stored);
        var memoryBlock = memoryEnabled
            ? await _memory.BuildPromptBlockAsync(conversationId, cancellationToken: cancellationToken)
            : null;
        var historyCleared = stored.Any(message =>
            message.Role == DBValues.MessageRole.Assistant &&
            message.ModelNameSnapshot == ChatHistoryBuilder.MemoryForgetSource);
        var memoryFactCount = memoryBlock?.Count(character => character == '\n') ?? 0;

        return new ChatRequest(turns, ChatPrompts.Build(memoryBlock), historyCleared, memoryFactCount);
    }
}
