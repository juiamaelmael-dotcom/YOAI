using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Chat;
using OfflineAIAssistant.Services.Memory;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class MemoryPromptBuilderTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static MemoryEntry Entry(string id, string content, int minute, bool enabled = true, string scope = MemoryScope.Global) =>
        new(id, scope, scope == MemoryScope.Global ? null : "c1", content, MemorySource.User, enabled, Start.AddMinutes(minute), Start.AddMinutes(minute));

    [Fact]
    public void Nothing_to_remember_gives_null()
    {
        Assert.Null(MemoryPromptBuilder.Build([]));
        Assert.Null(MemoryPromptBuilder.Build([Entry("a", "disabled fact", 1, enabled: false)]));
    }

    [Fact]
    public void Enabled_memories_are_listed_oldest_first_in_quotes_under_a_header()
    {
        var text = MemoryPromptBuilder.Build([Entry("b", "I like tea", 2), Entry("a", "i live in Midsayap", 1)]);

        Assert.NotNull(text);
        Assert.StartsWith("Things the user told you to remember", text);
        Assert.EndsWith("\n- \"i live in Midsayap\"\n- \"I like tea\"", text);
    }

    [Fact]
    public void Disabled_memories_are_left_out()
    {
        var text = MemoryPromptBuilder.Build([Entry("a", "keep me", 1), Entry("b", "skip me", 2, enabled: false)]);

        Assert.Contains("keep me", text);
        Assert.DoesNotContain("skip me", text);
    }

    [Fact]
    public void When_there_is_not_enough_room_the_newest_memories_win_but_the_order_stays_chronological()
    {
        var entries = new[]
        {
            Entry("1", new string('a', 200), 1),
            Entry("2", new string('b', 200), 2),
            Entry("3", new string('c', 200), 3),
        };

        var text = MemoryPromptBuilder.Build(entries, maxChars: 500);

        Assert.NotNull(text);
        Assert.DoesNotContain("aaaa", text);
        Assert.True(text!.IndexOf("bbbb", StringComparison.Ordinal) < text.IndexOf("cccc", StringComparison.Ordinal));
        Assert.True(text.Length <= 500);
    }

    [Fact]
    public void A_short_old_memory_can_still_fit_when_a_long_newer_one_does_not()
    {
        var entries = new[] { Entry("1", "short", 1), Entry("2", new string('x', 600), 2) };

        var text = MemoryPromptBuilder.Build(entries, maxChars: 300);

        Assert.Contains("short", text);
        Assert.DoesNotContain("xxxx", text);
    }

    [Fact]
    public void The_text_does_not_change_between_calls_with_the_same_memories()
    {
        var entries = new[] { Entry("1", "one", 1), Entry("2", "two", 2) };

        Assert.Equal(MemoryPromptBuilder.Build(entries), MemoryPromptBuilder.Build(entries.Reverse()));
    }

    [Fact]
    public void Compose_adds_the_memory_after_the_base_prompt_or_leaves_it_alone()
    {
        Assert.Equal("Base.", MemoryPromptBuilder.Compose("Base.", null));
        Assert.Equal("Base.\n\nMemory text", MemoryPromptBuilder.Compose("Base.", "Memory text"));
    }

    [Fact]
    public void The_full_system_prompt_without_memory_says_the_model_knows_nothing_about_the_user()
    {
        Assert.Equal(ChatPrompts.System, ChatPrompts.Build(null));
        Assert.Equal(ChatPrompts.System, ChatPrompts.Build(string.Empty));
        Assert.Contains("do not know", ChatPrompts.System);
    }

    [Fact]
    public void The_full_system_prompt_with_memory_has_the_facts_and_no_contradicting_sentence()
    {
        var block = MemoryPromptBuilder.Build([Entry("a", "i live in Midsayap", 1)]);

        var prompt = ChatPrompts.Build(block);

        Assert.StartsWith(ChatPrompts.Base, prompt);
        Assert.Contains("- \"i live in Midsayap\"", prompt);
        Assert.Contains("answer from these notes", prompt);
        Assert.DoesNotContain("You know nothing about the user", prompt);
        Assert.Equal(prompt, ChatPrompts.Build(block));   // same text every time, so the chat memory keeps continuing
    }
}
