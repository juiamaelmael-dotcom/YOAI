using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Inference;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ConversationTrimmerTests
{
    private static ChatTurn System(string text) => new(DBValues.MessageRole.System, text);
    private static ChatTurn User(string text) => new(DBValues.MessageRole.User, text);
    private static ChatTurn Assistant(string text) => new(DBValues.MessageRole.Assistant, text);

    // Budget used below: (100 - 10 - 64) * 3 = 78 characters; each turn costs its text plus 16.

    [Fact]
    public void A_short_conversation_is_left_alone()
    {
        var turns = new[] { User("hi") };

        var result = ConversationTrimmer.Trim(turns, 2048, 128);

        Assert.Equal(turns, result);
    }

    [Fact]
    public void The_oldest_turns_are_dropped_and_the_system_turn_and_newest_message_are_kept()
    {
        var turns = new[]
        {
            System("S"),
            User("aaaaaaaaaa"),
            Assistant("bbbbbbbbbb"),
            User("cccccccccc")
        };

        var result = ConversationTrimmer.Trim(turns, 100, 10);

        Assert.Equal(new[] { System("S"), User("cccccccccc") }, result);
    }

    [Fact]
    public void A_single_message_that_is_too_long_is_rejected()
    {
        var turns = new[] { User(new string('x', 100)) };

        Assert.Throws<InferenceException>(() => ConversationTrimmer.Trim(turns, 100, 10));
    }

    [Fact]
    public void A_reply_length_larger_than_the_context_is_rejected()
    {
        Assert.Throws<InferenceException>(() => ConversationTrimmer.Trim(new[] { User("hi") }, 100, 100));
    }

    [Fact]
    public void A_conversation_with_no_user_message_is_rejected()
    {
        Assert.Throws<InferenceException>(() => ConversationTrimmer.Trim(new[] { System("S") }, 2048, 128));
    }
}
