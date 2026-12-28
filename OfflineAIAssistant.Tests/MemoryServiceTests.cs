using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Memory;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class MemoryServiceTests
{
    private static (TestDatabase Db, MemoryService Service) Create()
    {
        var db = new TestDatabase();
        db.InsertConversation("c1");
        db.InsertConversation("c2");
        return (db, new MemoryService(new MemoryRepository(db.Factory)));
    }

    [Fact]
    public async Task The_text_is_cleaned_before_it_is_saved()
    {
        var (db, service) = Create();
        using var _ = db;

        var saved = await service.AddAsync(MemoryScope.Global, null, "  I   live\nin  Davao.  ");

        Assert.Equal("I live in Davao.", saved.Content);
        Assert.Equal(MemorySource.User, saved.Source);
    }

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("?!?")]
    public async Task Text_without_letters_or_numbers_is_refused(string content)
    {
        var (db, service) = Create();
        using var _ = db;

        var error = await Assert.ThrowsAsync<MemoryException>(() => service.AddAsync(MemoryScope.Global, null, content));

        Assert.Equal(MemoryError.Empty, error.Error);
    }

    [Fact]
    public async Task Text_longer_than_500_characters_is_refused_and_exactly_500_is_fine()
    {
        var (db, service) = Create();
        using var _ = db;

        var error = await Assert.ThrowsAsync<MemoryException>(
            () => service.AddAsync(MemoryScope.Global, null, new string('x', 501)));
        await service.AddAsync(MemoryScope.Global, null, new string('y', 500));

        Assert.Equal(MemoryError.TooLong, error.Error);
        Assert.Equal(1L, db.Count("memory_entries"));
    }

    [Fact]
    public async Task Scope_and_conversation_must_fit_together()
    {
        var (db, service) = Create();
        using var _ = db;

        var a = await Assert.ThrowsAsync<MemoryException>(() => service.AddAsync(MemoryScope.Global, "c1", "x"));
        var b = await Assert.ThrowsAsync<MemoryException>(() => service.AddAsync(MemoryScope.Conversation, null, "x"));
        var c = await Assert.ThrowsAsync<MemoryException>(() => service.AddAsync("project", null, "x"));

        Assert.All(new[] { a, b, c }, error => Assert.Equal(MemoryError.InvalidScope, error.Error));
    }

    [Fact]
    public async Task The_same_fact_in_other_words_of_case_or_punctuation_is_a_duplicate()
    {
        var (db, service) = Create();
        using var _ = db;
        await service.AddAsync(MemoryScope.Global, null, "I live in Davao.");

        var error = await Assert.ThrowsAsync<MemoryException>(
            () => service.AddAsync(MemoryScope.Global, null, "  i LIVE in davao!! "));

        Assert.Equal(MemoryError.Duplicate, error.Error);
        await service.AddAsync(MemoryScope.Conversation, "c1", "I live in Davao.");   // another place: allowed
    }

    [Fact]
    public async Task Updating_changes_the_text_and_checks_the_same_rules()
    {
        var (db, service) = Create();
        using var _ = db;
        var first = await service.AddAsync(MemoryScope.Global, null, "I live in Davao");
        await service.AddAsync(MemoryScope.Global, null, "I like tea");

        var updated = await service.UpdateAsync(first.Id, "  I live in Cebu ");

        Assert.Equal("I live in Cebu", updated.Content);
        Assert.Equal(MemoryError.Duplicate, (await Assert.ThrowsAsync<MemoryException>(() => service.UpdateAsync(first.Id, "i like TEA"))).Error);
        Assert.Equal(MemoryError.Empty, (await Assert.ThrowsAsync<MemoryException>(() => service.UpdateAsync(first.Id, " "))).Error);
        Assert.Equal(MemoryError.NotFound, (await Assert.ThrowsAsync<MemoryException>(() => service.UpdateAsync("missing", "x"))).Error);
    }

    [Fact]
    public async Task The_prompt_block_has_only_enabled_global_memories_and_those_of_this_conversation()
    {
        var (db, service) = Create();
        using var _ = db;
        await service.AddAsync(MemoryScope.Global, null, "global enabled");
        var off = await service.AddAsync(MemoryScope.Global, null, "global disabled");
        await service.AddAsync(MemoryScope.Conversation, "c1", "chat one fact");
        await service.AddAsync(MemoryScope.Conversation, "c2", "chat two fact");
        await service.SetEnabledAsync(off.Id, false);

        var block = await service.BuildPromptBlockAsync("c1");

        Assert.Contains("global enabled", block);
        Assert.Contains("chat one fact", block);
        Assert.DoesNotContain("global disabled", block);
        Assert.DoesNotContain("chat two fact", block);
    }

    [Fact]
    public async Task Without_any_enabled_memory_there_is_no_prompt_block()
    {
        var (db, service) = Create();
        using var _ = db;
        var only = await service.AddAsync(MemoryScope.Global, null, "fact");
        await service.SetEnabledAsync(only.Id, false);

        Assert.Null(await service.BuildPromptBlockAsync(null));
    }

    [Fact]
    public async Task Forget_phrases_find_memories_that_contain_all_their_words()
    {
        var (db, service) = Create();
        using var _ = db;
        await service.AddAsync(MemoryScope.Global, null, "I live in Davao City");
        await service.AddAsync(MemoryScope.Global, null, "My birthday is March 3");
        await service.AddAsync(MemoryScope.Conversation, "c1", "The budget is 5k");

        Assert.Equal(new[] { "I live in Davao City" }, (await service.FindMatchesAsync("I live in Davao.", "c1")).Select(m => m.Content));
        Assert.Equal(new[] { "My birthday is March 3" }, (await service.FindMatchesAsync("my birthday", "c1")).Select(m => m.Content));
        Assert.Equal(new[] { "The budget is 5k" }, (await service.FindMatchesAsync("budget", "c1")).Select(m => m.Content));
        Assert.Empty(await service.FindMatchesAsync("budget", "c2"));          // another conversation's memory is not touched
        Assert.Empty(await service.FindMatchesAsync("I live in Manila", "c1"));
        Assert.Empty(await service.FindMatchesAsync("???", "c1"));
    }

    [Fact]
    public async Task Delete_all_clears_one_place_only()
    {
        var (db, service) = Create();
        using var _ = db;
        await service.AddAsync(MemoryScope.Global, null, "g");
        await service.AddAsync(MemoryScope.Conversation, "c1", "c1 fact");
        await service.AddAsync(MemoryScope.Conversation, "c2", "c2 fact");

        Assert.Equal(1, await service.DeleteAllAsync(MemoryScope.Conversation, "c1"));
        Assert.Equal(1, await service.DeleteAllAsync(MemoryScope.Global, null));
        Assert.Equal(1L, db.Count("memory_entries"));
        await Assert.ThrowsAsync<MemoryException>(() => service.DeleteAllAsync(MemoryScope.Conversation, null));
    }
}
