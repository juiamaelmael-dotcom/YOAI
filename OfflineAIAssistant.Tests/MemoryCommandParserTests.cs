using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Memory;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class MemoryCommandParserTests
{
    [Theory]
    [InlineData("Remember that I live in Davao.", "I live in Davao.")]
    [InlineData("remember: my favorite color is blue", "my favorite color is blue")]
    [InlineData("Please remember my dog is called Max", "my dog is called Max")]
    [InlineData("Remember, I prefer short answers", "I prefer short answers")]
    [InlineData("remember   that    I like tea", "I like tea")]
    public void Remember_commands_are_global_and_give_the_fact(string message, string expected)
    {
        var command = MemoryCommandParser.Parse(message);

        Assert.NotNull(command);
        Assert.Equal(MemoryCommandKind.Remember, command!.Kind);
        Assert.Equal(MemoryScope.Global, command.Scope);
        Assert.Equal(expected, command.Text);
    }

    [Theory]
    [InlineData("Remember for this chat: the budget is 5k", "the budget is 5k")]
    [InlineData("remember for this conversation that the deadline is Friday", "the deadline is Friday")]
    public void Remember_for_this_chat_is_conversation_memory(string message, string expected)
    {
        var command = MemoryCommandParser.Parse(message);

        Assert.NotNull(command);
        Assert.Equal(MemoryCommandKind.Remember, command!.Kind);
        Assert.Equal(MemoryScope.Conversation, command.Scope);
        Assert.Equal(expected, command.Text);
    }

    [Theory]
    [InlineData("Forget that I live in Davao.", "I live in Davao.")]
    [InlineData("forget about the meeting", "the meeting")]
    [InlineData("Please forget my old address", "my old address")]
    public void Forget_commands_give_what_to_forget(string message, string expected)
    {
        var command = MemoryCommandParser.Parse(message);

        Assert.NotNull(command);
        Assert.Equal(MemoryCommandKind.Forget, command!.Kind);
        Assert.Equal(expected, command.Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("What is the capital of France?")]
    [InlineData("Do you remember my name?")]
    [InlineData("remember?")]
    [InlineData("Remember that I live in Davao, ok?")]
    [InlineData("I will remember that")]
    [InlineData("remembering my keys is hard")]
    [InlineData("forgetful people are common")]
    [InlineData("I forget my password sometimes.")]
    [InlineData("remember")]
    [InlineData("Remember that")]
    [InlineData("forget it")]
    [InlineData("Forget that.")]
    public void Ordinary_messages_and_questions_are_not_commands(string message)
    {
        Assert.Null(MemoryCommandParser.Parse(message));
    }

    [Fact]
    public void Null_is_not_a_command()
    {
        Assert.Null(MemoryCommandParser.Parse(null));
    }
}
