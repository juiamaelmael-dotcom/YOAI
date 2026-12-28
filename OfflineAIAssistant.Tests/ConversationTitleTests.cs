using OfflineAIAssistant.Services.Chat;

namespace OfflineAIAssistant.Tests;

public class ConversationTitleTests
{
    [Fact]
    public void Short_message_becomes_the_title_unchanged()
    {
        Assert.Equal("Hello there", ConversationTitle.FromFirstMessage("Hello there"));
    }

    [Fact]
    public void Whitespace_and_line_breaks_are_collapsed()
    {
        Assert.Equal("Hello world", ConversationTitle.FromFirstMessage("  Hello\n\n  world  "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n  ")]
    public void Empty_message_gives_the_default_title(string? text)
    {
        Assert.Equal(ConversationTitle.Default, ConversationTitle.FromFirstMessage(text));
    }

    [Fact]
    public void Long_message_is_cut_at_a_word_boundary_with_an_ellipsis()
    {
        var title = ConversationTitle.FromFirstMessage("one two three four five six seven eight nine ten eleven twelve", maxLength: 20);

        Assert.Equal("one two three four…", title);
    }

    [Fact]
    public void Long_word_without_spaces_is_cut_at_the_limit()
    {
        var title = ConversationTitle.FromFirstMessage(new string('a', 50), maxLength: 10);

        Assert.Equal(new string('a', 10) + "…", title);
    }

    [Fact]
    public void Message_exactly_at_the_limit_is_not_shortened()
    {
        var text = new string('b', 40);

        Assert.Equal(text, ConversationTitle.FromFirstMessage(text));
    }

    [Fact]
    public void Generated_title_is_never_longer_than_limit_plus_ellipsis()
    {
        var title = ConversationTitle.FromFirstMessage("Explain in two sentences what a database index is and why it matters for queries");

        Assert.True(title.Length <= ConversationTitle.GeneratedMaxLength + 1);
        Assert.EndsWith("…", title);
        Assert.False(title.EndsWith(" …"));
    }

    [Fact]
    public void Cut_never_splits_an_emoji()
    {
        // "😀" is two UTF-16 characters. A cut between them would leave an invalid half character.
        var text = new string('x', 9) + "😀😀😀";

        var title = ConversationTitle.FromFirstMessage(text, maxLength: 10);

        Assert.Equal(new string('x', 9) + "…", title);
    }

    [Fact]
    public void Normalize_collapses_whitespace()
    {
        Assert.Equal("My chat", ConversationTitle.Normalize("  My   chat "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    public void Normalize_returns_null_when_nothing_is_left(string? text)
    {
        Assert.Null(ConversationTitle.Normalize(text));
    }

    [Fact]
    public void Normalize_cuts_very_long_titles_without_an_ellipsis()
    {
        var title = ConversationTitle.Normalize(new string('x', 100), maxLength: 80);

        Assert.Equal(80, title!.Length);
    }
}
