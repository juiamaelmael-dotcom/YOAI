using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Memory;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class MemoryRepositoryTests
{
    private static NewMemory Memory(string content, string scope = MemoryScope.Global, string? conversationId = null, string source = MemorySource.User) =>
        new(scope, conversationId, content, MemoryText.Hash(content), source);

    private static (TestDatabase Db, MemoryRepository Repository) Create(TimeProvider? timeProvider = null)
    {
        var db = new TestDatabase();
        db.InsertConversation("c1");
        db.InsertConversation("c2");
        return (db, new MemoryRepository(db.Factory, timeProvider));
    }

    [Fact]
    public void The_migration_creates_the_table_and_the_dedupe_index()
    {
        using var db = new TestDatabase();

        Assert.Equal(1L, db.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'memory_entries'"));
        Assert.Equal(1L, db.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'ux_memory_entries_dedupe'"));
    }

    [Fact]
    public async Task A_saved_memory_can_be_read_back()
    {
        var (db, repository) = Create();
        using var _ = db;

        var saved = await repository.AddAsync(Memory("I live in Davao"));
        var loaded = await repository.GetAsync(saved.Id);

        Assert.NotNull(loaded);
        Assert.Equal("I live in Davao", loaded!.Content);
        Assert.Equal(MemoryScope.Global, loaded.Scope);
        Assert.Null(loaded.ConversationId);
        Assert.Equal(MemorySource.User, loaded.Source);
        Assert.True(loaded.IsEnabled);
        Assert.Null(await repository.GetAsync("missing"));
    }

    [Fact]
    public async Task Listing_returns_global_memories_and_only_those_of_the_asked_conversation()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.AddAsync(Memory("global one"));
        await repository.AddAsync(Memory("chat one", MemoryScope.Conversation, "c1"));
        await repository.AddAsync(Memory("chat two", MemoryScope.Conversation, "c2"));

        Assert.Equal(new[] { "global one" }, (await repository.ListAsync(null)).Select(m => m.Content));
        Assert.Equal(new[] { "global one", "chat one" }, (await repository.ListAsync("c1")).Select(m => m.Content));
        Assert.Equal(new[] { "global one", "chat two" }, (await repository.ListAsync("c2")).Select(m => m.Content));
    }

    [Fact]
    public async Task The_same_fact_cannot_be_stored_twice_in_the_same_place()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.AddAsync(Memory("I like tea"));
        await repository.AddAsync(Memory("chat fact", MemoryScope.Conversation, "c1"));

        await Assert.ThrowsAsync<DuplicateMemoryException>(() => repository.AddAsync(Memory("I like tea")));
        await Assert.ThrowsAsync<DuplicateMemoryException>(
            () => repository.AddAsync(Memory("chat fact", MemoryScope.Conversation, "c1")));
    }

    [Fact]
    public async Task The_same_fact_is_allowed_in_different_places()
    {
        var (db, repository) = Create();
        using var _ = db;

        await repository.AddAsync(Memory("I like tea"));
        await repository.AddAsync(Memory("I like tea", MemoryScope.Conversation, "c1"));
        await repository.AddAsync(Memory("I like tea", MemoryScope.Conversation, "c2"));

        Assert.Equal(3L, db.Count("memory_entries"));
    }

    [Fact]
    public async Task Deleting_a_conversation_deletes_its_memories_but_not_the_global_ones()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.AddAsync(Memory("global"));
        await repository.AddAsync(Memory("only in c1", MemoryScope.Conversation, "c1"));
        await repository.AddAsync(Memory("only in c2", MemoryScope.Conversation, "c2"));

        db.Execute("DELETE FROM conversations WHERE id = 'c1'");

        Assert.Equal(new[] { "global", "only in c2" }, (await repository.ListAsync("c2")).Select(m => m.Content));
        Assert.Equal(2L, db.Count("memory_entries"));
    }

    [Fact]
    public async Task Memory_for_a_conversation_that_does_not_exist_is_refused()
    {
        var (db, repository) = Create();
        using var _ = db;

        var error = await Assert.ThrowsAsync<SqliteException>(
            () => repository.AddAsync(Memory("x", MemoryScope.Conversation, "nope")));

        Assert.Equal(SqliteCodes.ForeignKey, error.SqliteExtendedErrorCode);
    }

    [Fact]
    public void The_database_enforces_its_own_rules()
    {
        var (db, _) = Create();
        using var _ = db;
        var hash = new string('A', 64);
        string Insert(string scope, string? conversation, string content, string h, string source = "user", int enabled = 1) =>
            $"INSERT INTO memory_entries (id, scope, conversation_id, content, content_hash, source, is_enabled) " +
            $"VALUES ('{Guid.NewGuid():N}', '{scope}', {(conversation is null ? "NULL" : $"'{conversation}'")}, '{content}', '{h}', '{source}', {enabled})";

        SqliteCodes.AssertFails(SqliteCodes.Check, () => db.Execute(Insert("global", "c1", "x", hash)));           // global with a conversation
        SqliteCodes.AssertFails(SqliteCodes.Check, () => db.Execute(Insert("conversation", null, "x", hash)));    // conversation without one
        SqliteCodes.AssertFails(SqliteCodes.Check, () => db.Execute(Insert("project", null, "x", hash)));         // unknown scope
        SqliteCodes.AssertFails(SqliteCodes.Check, () => db.Execute(Insert("global", null, "", hash)));           // empty text
        SqliteCodes.AssertFails(SqliteCodes.Check, () => db.Execute(Insert("global", null, new string('x', 501), hash)));   // too long
        SqliteCodes.AssertFails(SqliteCodes.Check, () => db.Execute(Insert("global", null, "x", "SHORT")));       // hash is not 64 characters
        SqliteCodes.AssertFails(SqliteCodes.Check, () => db.Execute(Insert("global", null, "x", hash, source: "robot")));
        SqliteCodes.AssertFails(SqliteCodes.Check, () => db.Execute(Insert("global", null, "x", hash, enabled: 2)));
        db.Execute(Insert("global", null, "valid", hash));   // and a valid one works
        Assert.Equal(1L, db.Count("memory_entries"));
    }

    [Fact]
    public async Task Changing_the_text_updates_the_hash_and_the_time()
    {
        var clock = new FakeTimeProvider();
        var (db, repository) = Create(clock);
        using var _ = db;
        var saved = await repository.AddAsync(Memory("old text"));
        var before = (await repository.GetAsync(saved.Id))!;
        clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.True(await repository.UpdateContentAsync(saved.Id, "new text", MemoryText.Hash("new text")));

        var loaded = (await repository.GetAsync(saved.Id))!;
        Assert.Equal("new text", loaded.Content);
        Assert.True(loaded.UpdatedAt > before.UpdatedAt);
        Assert.Equal(before.CreatedAt, loaded.CreatedAt);
        Assert.False(await repository.UpdateContentAsync("missing", "x", MemoryText.Hash("x")));
    }

    [Fact]
    public async Task Changing_the_text_to_an_existing_memory_is_refused()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.AddAsync(Memory("first"));
        var second = await repository.AddAsync(Memory("second"));

        await Assert.ThrowsAsync<DuplicateMemoryException>(
            () => repository.UpdateContentAsync(second.Id, "First!", MemoryText.Hash("First!")));
    }

    [Fact]
    public async Task A_memory_can_be_switched_off_and_on()
    {
        var (db, repository) = Create();
        using var _ = db;
        var saved = await repository.AddAsync(Memory("fact"));

        Assert.True(await repository.SetEnabledAsync(saved.Id, false));
        Assert.False((await repository.GetAsync(saved.Id))!.IsEnabled);
        Assert.True(await repository.SetEnabledAsync(saved.Id, true));
        Assert.True((await repository.GetAsync(saved.Id))!.IsEnabled);
        Assert.False(await repository.SetEnabledAsync("missing", true));
    }

    [Fact]
    public async Task Delete_removes_one_memory_and_delete_all_removes_a_whole_place()
    {
        var (db, repository) = Create();
        using var _ = db;
        var g1 = await repository.AddAsync(Memory("g1"));
        await repository.AddAsync(Memory("g2"));
        await repository.AddAsync(Memory("c1 a", MemoryScope.Conversation, "c1"));
        await repository.AddAsync(Memory("c1 b", MemoryScope.Conversation, "c1"));
        await repository.AddAsync(Memory("c2 a", MemoryScope.Conversation, "c2"));

        Assert.True(await repository.DeleteAsync(g1.Id));
        Assert.False(await repository.DeleteAsync(g1.Id));
        Assert.Equal(2, await repository.DeleteAllAsync(MemoryScope.Conversation, "c1"));
        Assert.Equal(new[] { "g2", "c2 a" }, (await repository.ListAsync("c2")).Select(m => m.Content));
        Assert.Equal(1, await repository.DeleteAllAsync(MemoryScope.Global, null));
        Assert.Equal(1L, db.Count("memory_entries"));
    }
}
