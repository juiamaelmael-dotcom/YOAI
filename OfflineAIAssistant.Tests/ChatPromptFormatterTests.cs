using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Inference;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ChatPromptFormatterTests
{
    private static ChatTurn User(string text) => new(DBValues.MessageRole.User, text);
    private static ChatTurn Assistant(string text) => new(DBValues.MessageRole.Assistant, text);

    [Fact]
    public void ChatMl_wraps_each_turn_and_opens_the_assistant_reply()
    {
        var prompt = ChatPromptFormatter.Format(new[] { User("Hi") }, PromptFormat.ChatMl, "Be brief.");

        Assert.Equal(
            "<|im_start|>system\nBe brief.<|im_end|>\n<|im_start|>user\nHi<|im_end|>\n<|im_start|>assistant\n",
            prompt);
    }

    [Fact]
    public void The_no_think_format_adds_an_empty_thinking_block()
    {
        var prompt = ChatPromptFormatter.Format(new[] { User("Hi") }, PromptFormat.ChatMlNoThink);

        Assert.EndsWith("<|im_start|>assistant\n<think>\n\n</think>\n\n", prompt);
    }

    [Fact]
    public void An_existing_system_turn_is_not_duplicated_by_the_system_prompt()
    {
        var turns = new[] { new ChatTurn(DBValues.MessageRole.System, "Rules"), User("Hi") };

        var prompt = ChatPromptFormatter.Format(turns, PromptFormat.ChatMl, "Ignored");

        Assert.Contains("Rules", prompt);
        Assert.DoesNotContain("Ignored", prompt);
    }

    [Fact]
    public void Turns_keep_their_order_and_surrounding_whitespace_is_trimmed()
    {
        var turns = new[] { User("  one  "), Assistant("two"), User("three") };

        var prompt = ChatPromptFormatter.Format(turns, PromptFormat.ChatMl);

        Assert.Equal(
            "<|im_start|>user\none<|im_end|>\n<|im_start|>assistant\ntwo<|im_end|>\n<|im_start|>user\nthree<|im_end|>\n<|im_start|>assistant\n",
            prompt);
    }

    [Fact]
    public void The_stop_sequences_include_the_end_of_turn_marker()
    {
        Assert.Contains("<|im_end|>", ChatPromptFormatter.StopSequences);
    }

    [Fact]
    public void Earlier_assistant_turns_carry_the_empty_thinking_block_in_the_no_think_format()
    {
        var prompt = ChatPromptFormatter.Format(
            new[] { User("Hi"), Assistant("Hello"), User("Bye") }, PromptFormat.ChatMlNoThink);

        Assert.Contains("<|im_start|>assistant\n<think>\n\n</think>\n\nHello<|im_end|>\n", prompt);
    }

    [Theory]
    [InlineData(PromptFormat.ChatMl)]
    [InlineData(PromptFormat.ChatMlNoThink)]
    public void A_continuation_adds_exactly_what_a_full_prompt_would_contain(PromptFormat format)
    {
        var first = User("Hi");
        var later = User("Bye");

        var full = ChatPromptFormatter.Format(new[] { first, Assistant("Hello"), later }, format, "Be brief.");
        var stepwise =
            ChatPromptFormatter.Format(new[] { first }, format, "Be brief.")
            + "Hello"
            + ChatPromptFormatter.FormatContinuation(later, format);

        Assert.Equal(full, stepwise);
    }
}
