using OfflineAIAssistant.Models;
using Xunit;
using OfflineAIAssistant.Services.Chat;

namespace OfflineAIAssistant.Tests;

public class ChatHistoryBuilderTests
{
    private static Message Msg(
        int seq, string role, string content, string status = DBValues.MessageStatus.Complete, string? modelName = null) =>
        new($"id{seq}", "c1", seq, role, content, status, null, null, modelName, null, DateTimeOffset.UtcNow);

    private static Message MemoryReply(int seq, string content) =>
        Msg(seq, DBValues.MessageRole.Assistant, content, modelName: ChatHistoryBuilder.MemoryReplySource);

    private const string User = DBValues.MessageRole.User;
    private const string Assistant = DBValues.MessageRole.Assistant;

    [Fact]
    public void Normal_conversation_is_passed_through_unchanged()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Hi"),
            Msg(1, Assistant, "Hello!"),
            Msg(2, User, "Thanks"),
        });

        Assert.Equal(
            new[] { new ChatTurn(User, "Hi"), new ChatTurn(Assistant, "Hello!"), new ChatTurn(User, "Thanks") },
            turns);
    }

    [Fact]
    public void Stored_text_is_not_trimmed_or_edited()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Hi"),
            Msg(1, Assistant, "Line one.\nLine two.  \n"),
            Msg(2, User, "Next"),
        });

        Assert.Equal("Line one.\nLine two.  \n", turns[1].Content);
    }

    [Fact]
    public void Messages_are_ordered_by_seq()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(2, User, "Second question"),
            Msg(0, User, "First question"),
            Msg(1, Assistant, "First answer"),
        });

        Assert.Equal(
            new[] { new ChatTurn(User, "First question"), new ChatTurn(Assistant, "First answer"), new ChatTurn(User, "Second question") },
            turns);
    }

    [Fact]
    public void Cancelled_reply_is_dropped_together_with_its_question()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Q1"),
            Msg(1, Assistant, "partial te", DBValues.MessageStatus.Cancelled),
            Msg(2, User, "Q2"),
        });

        Assert.Equal(new[] { new ChatTurn(User, "Q2") }, turns);
    }

    [Fact]
    public void Failed_reply_is_dropped_together_with_its_question()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Q1"),
            Msg(1, Assistant, string.Empty, DBValues.MessageStatus.Error),
            Msg(2, User, "Q2"),
        });

        Assert.Equal(new[] { new ChatTurn(User, "Q2") }, turns);
    }

    [Fact]
    public void Blank_reply_marked_complete_is_ignored()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Q1"),
            Msg(1, Assistant, "   "),
            Msg(2, User, "Q2"),
        });

        Assert.Equal(new[] { new ChatTurn(User, "Q2") }, turns);
    }

    [Fact]
    public void Earlier_good_exchanges_survive_a_later_failure()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Q1"),
            Msg(1, Assistant, "A1"),
            Msg(2, User, "Q2"),
            Msg(3, Assistant, "oops", DBValues.MessageStatus.Error),
            Msg(4, User, "Q3"),
        });

        Assert.Equal(
            new[] { new ChatTurn(User, "Q1"), new ChatTurn(Assistant, "A1"), new ChatTurn(User, "Q3") },
            turns);
    }

    [Fact]
    public void Last_question_is_kept_even_though_it_has_no_reply_yet()
    {
        var turns = ChatHistoryBuilder.Build(new[] { Msg(0, User, "Only question") });

        Assert.Equal(new[] { new ChatTurn(User, "Only question") }, turns);
    }

    [Fact]
    public void System_messages_are_ignored()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, DBValues.MessageRole.System, "You are a pirate."),
            Msg(1, User, "Hi"),
        });

        Assert.Equal(new[] { new ChatTurn(User, "Hi") }, turns);
    }

    [Fact]
    public void Two_replies_in_a_row_keep_only_the_first()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Q1"),
            Msg(1, Assistant, "A1"),
            Msg(2, Assistant, "A1 again"),
        });

        Assert.Equal(new[] { new ChatTurn(User, "Q1"), new ChatTurn(Assistant, "A1") }, turns);
    }

    [Fact]
    public void Empty_list_gives_empty_history()
    {
        Assert.Empty(ChatHistoryBuilder.Build(Array.Empty<Message>()));
    }

    [Fact]
    public void A_remember_or_forget_exchange_is_not_shown_to_the_model()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Hi"),
            Msg(1, Assistant, "Hello!", modelName: "Qwen3.5 2B"),
            Msg(2, User, "Remember that I live in Midsayap"),
            MemoryReply(3, "Okay, I will remember that: I live in Midsayap"),
            Msg(4, User, "Where do I live?"),
        });

        Assert.Equal(
            new[] { new ChatTurn(User, "Hi"), new ChatTurn(Assistant, "Hello!"), new ChatTurn(User, "Where do I live?") },
            turns);
    }

    [Fact]
    public void Memory_exchanges_at_the_start_or_the_end_are_left_out_too()
    {
        var atStart = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Remember that I like tea"),
            MemoryReply(1, "Okay, I will remember that: I like tea"),
            Msg(2, User, "Hi"),
        });
        var atEnd = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Hi"),
            Msg(1, Assistant, "Hello!", modelName: "Qwen3.5 2B"),
            Msg(2, User, "Forget that I like tea"),
            MemoryReply(3, "Okay, I have forgotten that."),
        });

        Assert.Equal(new[] { new ChatTurn(User, "Hi") }, atStart);
        Assert.Equal(new[] { new ChatTurn(User, "Hi"), new ChatTurn(Assistant, "Hello!") }, atEnd);
    }

    [Fact]
    public void Several_memory_exchanges_in_a_row_leave_no_trace()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Remember that I live in Midsayap"),
            MemoryReply(1, "Okay, I will remember that: I live in Midsayap"),
            Msg(2, User, "Forget that I live in Midsayap"),
            MemoryReply(3, "Okay, I have forgotten that."),
            Msg(4, User, "Where do I live?"),
        });

        Assert.Equal(new[] { new ChatTurn(User, "Where do I live?") }, turns);
    }

    [Fact]
    public void An_ordinary_reply_from_a_model_is_still_sent()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Hi"),
            Msg(1, Assistant, "Hello!", modelName: "Qwen3.5 2B"),
            Msg(2, User, "Thanks"),
        });

        Assert.Equal(3, turns.Count);
    }

    private static Message ForgetReply(int seq, string content) =>
        Msg(seq, DBValues.MessageRole.Assistant, content, modelName: ChatHistoryBuilder.MemoryForgetSource);

    [Fact]
    public void A_confirmed_forget_clears_everything_the_model_has_read_so_far()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Where do I live?"),
            Msg(1, Assistant, "You live in Midsayap.", modelName: "Qwen3.5 2B"),
            Msg(2, User, "Forget that I live in Midsayap"),
            ForgetReply(3, "Okay, I have forgotten that."),
            Msg(4, User, "Where do I live?"),
        });

        Assert.Equal(new[] { new ChatTurn(User, "Where do I live?") }, turns);
    }

    [Fact]
    public void Only_messages_after_the_forget_are_sent_afterwards()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "old question"),
            Msg(1, Assistant, "old answer", modelName: "Qwen3.5 2B"),
            Msg(2, User, "Forget that"),
            ForgetReply(3, "Okay, I have forgotten that."),
            Msg(4, User, "new question"),
            Msg(5, Assistant, "new answer", modelName: "Qwen3.5 2B"),
            Msg(6, User, "another question"),
        });

        Assert.Equal(
            new[] { new ChatTurn(User, "new question"), new ChatTurn(Assistant, "new answer"), new ChatTurn(User, "another question") },
            turns);
    }

    [Fact]
    public void Remembering_or_a_declined_forget_does_not_clear_the_conversation()
    {
        var turns = ChatHistoryBuilder.Build(new[]
        {
            Msg(0, User, "Hi"),
            Msg(1, Assistant, "Hello!", modelName: "Qwen3.5 2B"),
            Msg(2, User, "Remember that I like tea"),
            MemoryReply(3, "Okay, I will remember that: I like tea"),
            Msg(4, User, "Forget that I like coffee"),
            MemoryReply(5, "I could not find anything like that in my memory."),
            Msg(6, User, "Thanks"),
        });

        Assert.Equal(
            new[] { new ChatTurn(User, "Hi"), new ChatTurn(Assistant, "Hello!"), new ChatTurn(User, "Thanks") },
            turns);
    }
}
