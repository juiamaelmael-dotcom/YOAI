using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Chat;
using OfflineAIAssistant.Services.Memory;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ChatRequestBuilderTests
{
    private const string ConversationId = "c1";
    private const string Fact = "I live in Midsayap";
    private const string Question = "where do i live?";
    private const string ModelReply = "You live in Midsayap.";

    private sealed class Scenario : IDisposable
    {
        public Scenario()
        {
            Db = new TestDatabase();
            Db.InsertConversation(ConversationId);
            Messages = new MessageRepository(Db.Factory);
            Memory = new MemoryService(new MemoryRepository(Db.Factory));
            Requests = new ChatRequestBuilder(Messages, Memory);
            Resetter = new ChatContextResetter(Messages);
            Commands = new MemoryCommandHandler(Memory);
        }

        public TestDatabase Db { get; }
        public MessageRepository Messages { get; }
        public MemoryService Memory { get; }
        public ChatRequestBuilder Requests { get; }
        public ChatContextResetter Resetter { get; }
        public MemoryCommandHandler Commands { get; }

        public async Task<MemoryEntry> SeedConversationAsync()
        {
            var entry = await Memory.AddAsync(MemoryScope.Global, null, Fact);
            await Messages.AddAsync(new NewMessage(ConversationId, DBValues.MessageRole.User, "Remember that " + Fact));
            await Messages.AddAsync(new NewMessage(
                ConversationId,
                DBValues.MessageRole.Assistant,
                "Okay, I will remember that: " + Fact,
                ModelNameSnapshot: ChatHistoryBuilder.MemoryReplySource));
            await Messages.AddAsync(new NewMessage(ConversationId, DBValues.MessageRole.User, Question));
            await Messages.AddAsync(new NewMessage(
                ConversationId,
                DBValues.MessageRole.Assistant,
                ModelReply,
                ModelNameSnapshot: "Qwen3.5 2B"));
            await Messages.AddAsync(new NewMessage(ConversationId, DBValues.MessageRole.User, Question));
            return entry;
        }

        public async Task<ChatRequest> AssertInitialRequestIncludesMemoryAndEarlierReplyAsync()
        {
            var request = await Requests.BuildAsync(ConversationId, memoryEnabled: true);

            Assert.Contains(Fact, request.SystemPrompt, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(request.Turns, turn => turn.Content == ModelReply);
            Assert.Contains(request.Turns, turn => turn.Content == Question);
            return request;
        }

        public void Dispose() => Db.Dispose();
    }

    [Fact]
    public async Task Switching_a_memory_off_and_resetting_the_chat_removes_it_from_the_next_request()
    {
        using var scenario = new Scenario();
        var entry = await scenario.SeedConversationAsync();
        await scenario.AssertInitialRequestIncludesMemoryAndEarlierReplyAsync();

        Assert.True(await scenario.Memory.SetEnabledAsync(entry.Id, enabled: false));
        await scenario.Resetter.ClearAsync(ConversationId);
        await scenario.Messages.AddAsync(new NewMessage(ConversationId, DBValues.MessageRole.User, Question));

        var request = await scenario.Requests.BuildAsync(ConversationId, memoryEnabled: true);

        Assert.DoesNotContain(Fact, request.SystemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(request.Turns, turn => turn.Content.Contains(Fact, StringComparison.OrdinalIgnoreCase));
        Assert.True(request.HistoryClearedByMarker);
    }

    [Fact]
    public async Task Deleting_a_memory_and_resetting_the_chat_removes_it_from_the_next_request()
    {
        using var scenario = new Scenario();
        var entry = await scenario.SeedConversationAsync();
        await scenario.AssertInitialRequestIncludesMemoryAndEarlierReplyAsync();

        Assert.True(await scenario.Memory.DeleteAsync(entry.Id));
        await scenario.Resetter.ClearAsync(ConversationId);
        await scenario.Messages.AddAsync(new NewMessage(ConversationId, DBValues.MessageRole.User, Question));

        var request = await scenario.Requests.BuildAsync(ConversationId, memoryEnabled: true);

        Assert.DoesNotContain(Fact, request.SystemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(request.Turns, turn => turn.Content.Contains(Fact, StringComparison.OrdinalIgnoreCase));
        Assert.True(request.HistoryClearedByMarker);
    }

    [Fact]
    public async Task Switching_master_memory_off_and_resetting_the_chat_removes_it_from_the_next_request()
    {
        using var scenario = new Scenario();
        await scenario.SeedConversationAsync();
        await scenario.AssertInitialRequestIncludesMemoryAndEarlierReplyAsync();

        await scenario.Resetter.ClearAsync(ConversationId);
        await scenario.Messages.AddAsync(new NewMessage(ConversationId, DBValues.MessageRole.User, Question));

        var request = await scenario.Requests.BuildAsync(ConversationId, memoryEnabled: false);

        Assert.DoesNotContain(Fact, request.SystemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(request.Turns, turn => turn.Content.Contains(Fact, StringComparison.OrdinalIgnoreCase));
        Assert.True(request.HistoryClearedByMarker);
    }

    [Fact]
    public async Task A_confirmed_forget_command_and_marker_remove_the_memory_from_the_next_request()
    {
        using var scenario = new Scenario();
        await scenario.SeedConversationAsync();
        await scenario.AssertInitialRequestIncludesMemoryAndEarlierReplyAsync();

        var forgetText = "Forget that " + Fact;
        await scenario.Messages.AddAsync(new NewMessage(ConversationId, DBValues.MessageRole.User, forgetText));
        var command = MemoryCommandParser.Parse(forgetText)!;
        var matches = await scenario.Commands.FindToForgetAsync(command, ConversationId);
        Assert.NotEmpty(matches);
        var reply = await scenario.Commands.ForgetAsync(matches);
        await scenario.Messages.AddAsync(new NewMessage(
            ConversationId,
            DBValues.MessageRole.Assistant,
            reply,
            ModelNameSnapshot: ChatHistoryBuilder.MemoryForgetSource));
        await scenario.Messages.AddAsync(new NewMessage(ConversationId, DBValues.MessageRole.User, Question));

        var request = await scenario.Requests.BuildAsync(ConversationId, memoryEnabled: true);

        Assert.DoesNotContain(Fact, request.SystemPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(request.Turns, turn => turn.Content.Contains(Fact, StringComparison.OrdinalIgnoreCase));
        Assert.True(request.HistoryClearedByMarker);
    }
}
