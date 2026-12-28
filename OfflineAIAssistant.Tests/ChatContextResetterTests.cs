using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Chat;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ChatContextResetterTests
{
    private static async Task<IReadOnlyList<ChatTurn>> HistoryAsync(MessageRepository repository) =>
        ChatHistoryBuilder.Build(await repository.ListByConversationAsync("c1"));

    [Fact]
    public async Task After_a_reset_the_model_no_longer_sees_the_earlier_messages_but_they_are_kept()
    {
        using var db = new TestDatabase();
        db.InsertConversation("c1");
        var repository = new MessageRepository(db.Factory);
        await repository.AddAsync(new NewMessage("c1", DBValues.MessageRole.User, "Where do I live?"));
        await repository.AddAsync(new NewMessage("c1", DBValues.MessageRole.Assistant, "You live in Midsayap.", ModelNameSnapshot: "Qwen3.5 2B"));
        Assert.Equal(2, (await HistoryAsync(repository)).Count);

        await new ChatContextResetter(repository).ClearAsync("c1");

        Assert.Empty(await HistoryAsync(repository));
        var stored = await repository.ListByConversationAsync("c1");
        Assert.Equal(3, stored.Count);                                   // nothing was deleted
        Assert.Equal(ChatContextResetter.DefaultNotice, stored[^1].Content);
        Assert.Equal(ChatHistoryBuilder.MemoryForgetSource, stored[^1].ModelNameSnapshot);
    }

    [Fact]
    public async Task Messages_written_after_a_reset_are_sent_normally()
    {
        using var db = new TestDatabase();
        db.InsertConversation("c1");
        var repository = new MessageRepository(db.Factory);
        await repository.AddAsync(new NewMessage("c1", DBValues.MessageRole.User, "old question"));
        await repository.AddAsync(new NewMessage("c1", DBValues.MessageRole.Assistant, "old answer", ModelNameSnapshot: "Qwen3.5 2B"));
        await new ChatContextResetter(repository).ClearAsync("c1");
        await repository.AddAsync(new NewMessage("c1", DBValues.MessageRole.User, "new question"));

        var history = await HistoryAsync(repository);

        Assert.Equal(new[] { new ChatTurn(DBValues.MessageRole.User, "new question") }, history);
    }

    [Fact]
    public async Task A_reset_only_touches_its_own_conversation()
    {
        using var db = new TestDatabase();
        db.InsertConversation("c1");
        db.InsertConversation("c2");
        var repository = new MessageRepository(db.Factory);
        await repository.AddAsync(new NewMessage("c2", DBValues.MessageRole.User, "other chat"));

        await new ChatContextResetter(repository).ClearAsync("c1");

        Assert.Single(await repository.ListByConversationAsync("c2"));
    }
}
