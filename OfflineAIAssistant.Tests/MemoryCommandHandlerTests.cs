using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Chat;
using OfflineAIAssistant.Services.Memory;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class MemoryCommandHandlerTests
{
    private static (TestDatabase Db, MemoryService Service, MemoryCommandHandler Handler) Create()
    {
        var db = new TestDatabase();
        db.InsertConversation("c1");
        var service = new MemoryService(new MemoryRepository(db.Factory));
        return (db, service, new MemoryCommandHandler(service));
    }

    private static MemoryCommand Command(string message) => MemoryCommandParser.Parse(message)!;

    [Fact]
    public async Task Remembering_saves_a_global_fact_and_answers_with_it()
    {
        var (db, service, handler) = Create();
        using var _ = db;

        var reply = await handler.RememberAsync(Command("Remember that I live in Davao."), "c1");

        Assert.Equal("Okay, I will remember that: I live in Davao.", reply);
        var saved = Assert.Single(await service.ListAsync("c1"));
        Assert.Equal(MemoryScope.Global, saved.Scope);
        Assert.Null(saved.ConversationId);
    }

    [Fact]
    public async Task Remember_for_this_chat_saves_conversation_memory()
    {
        var (db, service, handler) = Create();
        using var _ = db;

        var reply = await handler.RememberAsync(Command("Remember for this chat: the budget is 5k"), "c1");

        Assert.Equal("Okay, I will remember that in this chat: the budget is 5k", reply);
        var saved = Assert.Single(await service.ListAsync("c1"));
        Assert.Equal(MemoryScope.Conversation, saved.Scope);
        Assert.Equal("c1", saved.ConversationId);
    }

    [Fact]
    public async Task Remembering_the_same_fact_twice_says_so()
    {
        var (db, service, handler) = Create();
        using var _ = db;
        await handler.RememberAsync(Command("Remember that I like tea"), "c1");

        var reply = await handler.RememberAsync(Command("remember: I LIKE tea."), "c1");

        Assert.Equal("I already remember that.", reply);
        Assert.Single(await service.ListAsync("c1"));
    }

    [Fact]
    public async Task Forgetting_first_finds_the_memories_and_only_deletes_after_the_second_step()
    {
        var (db, service, handler) = Create();
        using var _ = db;
        await handler.RememberAsync(Command("Remember that I live in Davao City"), "c1");
        await handler.RememberAsync(Command("Remember that I like tea"), "c1");

        var matches = await handler.FindToForgetAsync(Command("Forget that I live in Davao"), "c1");

        Assert.Equal(new[] { "I live in Davao City" }, matches.Select(m => m.Content));
        Assert.Equal(2, (await service.ListAsync("c1")).Count);   // nothing deleted yet

        var reply = await handler.ForgetAsync(matches);

        Assert.Equal("Okay, I have forgotten that.", reply);
        Assert.Equal(new[] { "I like tea" }, (await service.ListAsync("c1")).Select(m => m.Content));
    }

    [Fact]
    public async Task Forgetting_several_memories_reports_how_many()
    {
        var (db, service, handler) = Create();
        using var _ = db;
        await service.AddAsync(MemoryScope.Global, null, "tea is my favorite drink");
        await service.AddAsync(MemoryScope.Conversation, "c1", "I drink tea at noon");

        var matches = await handler.FindToForgetAsync(Command("forget tea"), "c1");
        var reply = await handler.ForgetAsync(matches);

        Assert.Equal("Okay, I have forgotten 2 things.", reply);
        Assert.Empty(await service.ListAsync("c1"));
    }

    [Fact]
    public async Task Forgetting_something_that_is_not_remembered_finds_nothing()
    {
        var (db, _, handler) = Create();
        using var _ = db;

        var matches = await handler.FindToForgetAsync(Command("forget my passport number"), "c1");

        Assert.Empty(matches);
        Assert.Equal(MemoryCommandHandler.NothingToForget, await handler.ForgetAsync(matches));
    }

    [Fact]
    public async Task A_remember_command_is_required_for_remembering()
    {
        var (db, _, handler) = Create();
        using var _ = db;

        await Assert.ThrowsAsync<ArgumentException>(
            () => handler.RememberAsync(Command("forget that I like tea"), "c1"));
    }

    [Fact]
    public void The_confirmation_lists_up_to_five_memories_and_counts_the_rest()
    {
        MemoryEntry Entry(int i, string scope = MemoryScope.Global) =>
            new($"id{i}", scope, scope == MemoryScope.Global ? null : "c1", $"fact {i}", MemorySource.User, true, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

        var few = MemoryCommandHandler.DescribeForConfirmation([Entry(1), Entry(2, MemoryScope.Conversation)]);
        var many = MemoryCommandHandler.DescribeForConfirmation(Enumerable.Range(1, 8).Select(i => Entry(i)).ToList());

        Assert.Equal("- fact 1\n- fact 2 (this chat only)", few);
        Assert.EndsWith("- fact 5\n...and 3 more.", many);
        Assert.DoesNotContain("fact 6", many);
    }

    [Fact]
    public void The_base_system_prompt_is_short_and_tells_the_model_not_to_invent_facts_about_the_user()
    {
        Assert.True(ChatPrompts.System.Length < 450);
        Assert.Contains("do not know", ChatPrompts.System);
    }

    [Fact]
    public void The_current_conversation_is_shared_between_screens()
    {
        var state = new CurrentConversationState();
        Assert.Null(state.ConversationId);

        state.Set("c1", "My chat");
        Assert.Equal("c1", state.ConversationId);
        Assert.Equal("My chat", state.Title);

        state.Set(null, null);
        Assert.Null(state.ConversationId);
    }
}
