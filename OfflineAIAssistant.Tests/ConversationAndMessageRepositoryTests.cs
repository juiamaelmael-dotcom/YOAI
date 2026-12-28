using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using DbValues = OfflineAIAssistant.Models.DBValues;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ConversationAndMessageRepositoryTests
{
    private static readonly DateTimeOffset Old = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Conversation Conversation(string id, DateTimeOffset updated) =>
        new(id, "Chat " + id, null, updated, updated);

    [Fact]
    public async Task Messages_get_increasing_order_numbers_and_touch_the_conversation()
    {
        using var db = new TestDatabase();
        var conversations = new ConversationRepository(db.Factory);
        var messages = new MessageRepository(db.Factory);
        await conversations.AddAsync(Conversation("c1", Old));

        var first = await messages.AddAsync(new NewMessage("c1", DbValues.MessageRole.User, "Hello"));
        var second = await messages.AddAsync(new NewMessage("c1", DbValues.MessageRole.Assistant, "Hi there"));

        Assert.Equal(0, first.Seq);
        Assert.Equal(1, second.Seq);
        Assert.True((await conversations.GetByIdAsync("c1"))!.UpdatedAt > Old);

        var stored = await messages.ListByConversationAsync("c1");
        Assert.Equal(new[] { "Hello", "Hi there" }, stored.Select(m => m.Content));
    }

    [Fact]
    public async Task Order_numbers_are_counted_per_conversation()
    {
        using var db = new TestDatabase();
        var conversations = new ConversationRepository(db.Factory);
        var messages = new MessageRepository(db.Factory);
        await conversations.AddAsync(Conversation("c1", Old));
        await conversations.AddAsync(Conversation("c2", Old));

        await messages.AddAsync(new NewMessage("c1", DbValues.MessageRole.User, "one"));
        await messages.AddAsync(new NewMessage("c1", DbValues.MessageRole.User, "two"));
        var other = await messages.AddAsync(new NewMessage("c2", DbValues.MessageRole.User, "first in c2"));

        Assert.Equal(0, other.Seq);
    }

    [Fact]
    public async Task Adding_a_message_to_a_missing_conversation_fails_and_saves_nothing()
    {
        using var db = new TestDatabase();
        var messages = new MessageRepository(db.Factory);

        var exception = await Assert.ThrowsAsync<SqliteException>(
            () => messages.AddAsync(new NewMessage("missing", DbValues.MessageRole.User, "hi")));

        Assert.Equal(SqliteCodes.ForeignKey, exception.SqliteExtendedErrorCode);
        Assert.Equal(0, db.Count("messages"));
    }

    [Fact]
    public async Task Conversations_are_listed_most_recently_updated_first()
    {
        using var db = new TestDatabase();
        var conversations = new ConversationRepository(db.Factory);
        await conversations.AddAsync(Conversation("older", Old));
        await conversations.AddAsync(Conversation("newer", Old.AddDays(10)));

        var list = await conversations.ListAsync();

        Assert.Equal(new[] { "newer", "older" }, list.Select(c => c.Id));
    }

    [Fact]
    public async Task Renaming_changes_the_title_and_rejects_an_empty_one()
    {
        using var db = new TestDatabase();
        var conversations = new ConversationRepository(db.Factory);
        await conversations.AddAsync(Conversation("c1", Old));

        Assert.True(await conversations.RenameAsync("c1", "Trip planning"));
        Assert.Equal("Trip planning", (await conversations.GetByIdAsync("c1"))!.Title);

        var exception = await Assert.ThrowsAsync<SqliteException>(() => conversations.RenameAsync("c1", ""));
        Assert.Equal(SqliteCodes.Check, exception.SqliteExtendedErrorCode);
        Assert.False(await conversations.RenameAsync("missing", "x"));
    }

    [Fact]
    public async Task Deleting_a_conversation_through_the_repository_removes_its_messages()
    {
        using var db = new TestDatabase();
        var conversations = new ConversationRepository(db.Factory);
        var messages = new MessageRepository(db.Factory);
        await conversations.AddAsync(Conversation("c1", Old));
        await messages.AddAsync(new NewMessage("c1", DbValues.MessageRole.User, "hello"));

        Assert.True(await conversations.DeleteAsync("c1"));

        Assert.Empty(await messages.ListByConversationAsync("c1"));
        Assert.Equal(0, db.Count("messages"));
    }
}
