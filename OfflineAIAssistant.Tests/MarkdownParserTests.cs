using OfflineAIAssistant.Services.Chat;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class MarkdownParserTests
{
    private static MarkdownRun Plain(string text) => new(text, MarkdownStyle.None);
    private static MarkdownRun Bold(string text) => new(text, MarkdownStyle.Bold);
    private static MarkdownRun Italic(string text) => new(text, MarkdownStyle.Italic);
    private static MarkdownRun Code(string text) => new(text, MarkdownStyle.Code);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Nothing_gives_no_runs(string? text)
    {
        Assert.Empty(MarkdownParser.Parse(text));
    }

    [Fact]
    public void Plain_text_is_unchanged()
    {
        Assert.Equal(new[] { Plain("Hello world") }, MarkdownParser.Parse("Hello world"));
    }

    [Fact]
    public void Bold_inside_a_sentence_like_the_skeleton_answer()
    {
        var runs = MarkdownParser.Parse("An adult human skeleton usually has **206 bones**. This is a fact.");

        Assert.Equal(
            new[] { Plain("An adult human skeleton usually has "), Bold("206 bones"), Plain(". This is a fact.") },
            runs);
    }

    [Theory]
    [InlineData("the word *robota* comes from Czech")]
    [InlineData("the word _robota_ comes from Czech")]
    public void Italic_with_star_or_underscore(string text)
    {
        Assert.Equal(
            new[] { Plain("the word "), Italic("robota"), Plain(" comes from Czech") },
            MarkdownParser.Parse(text));
    }

    [Fact]
    public void Double_underscore_is_bold()
    {
        Assert.Equal(new[] { Bold("strong") }, MarkdownParser.Parse("__strong__"));
    }

    [Fact]
    public void Italic_can_sit_inside_bold()
    {
        var runs = MarkdownParser.Parse("**bold *and italic* text**");

        Assert.Equal(
            new[]
            {
                Bold("bold "),
                new MarkdownRun("and italic", MarkdownStyle.Bold | MarkdownStyle.Italic),
                Bold(" text"),
            },
            runs);
    }

    [Fact]
    public void Inline_code_keeps_stars_inside_it()
    {
        Assert.Equal(
            new[] { Plain("Use "), Code("a * b * c"), Plain(" here") },
            MarkdownParser.Parse("Use `a * b * c` here"));
    }

    [Fact]
    public void A_heading_is_shown_without_the_hash_signs()
    {
        var runs = MarkdownParser.Parse("# Title\nBody text");

        Assert.Equal(new MarkdownRun("Title", MarkdownStyle.Heading), runs[0]);
        Assert.Equal(Plain("\nBody text"), runs[1]);
    }

    [Fact]
    public void Bullets_become_dots_and_numbered_lists_stay_as_they_are()
    {
        Assert.Equal(new[] { Plain("• one\n• two\n• three") }, MarkdownParser.Parse("- one\n* two\n+ three"));
        Assert.Equal(new[] { Plain("1. one\n2. two") }, MarkdownParser.Parse("1. one\n2. two"));
    }

    [Fact]
    public void A_bullet_can_contain_bold()
    {
        Assert.Equal(
            new[] { Plain("• "), Bold("Mouse"), Plain(": made of wood") },
            MarkdownParser.Parse("- **Mouse**: made of wood"));
    }

    [Fact]
    public void A_code_block_is_shown_as_code_without_the_fences()
    {
        var runs = MarkdownParser.Parse("Before\n```csharp\nvar a = 1 * 2;\n```\nAfter");

        Assert.Equal(new[] { Plain("Before\n"), Code("var a = 1 * 2;\n"), Plain("After") }, runs);
    }

    [Theory]
    [InlineData("The answer is **2")]
    [InlineData("the word *rob")]
    [InlineData("a `half open code")]
    [InlineData("**")]
    public void Markers_that_are_not_closed_yet_stay_visible_as_text(string text)
    {
        Assert.Equal(new[] { Plain(text) }, MarkdownParser.Parse(text));
    }

    [Theory]
    [InlineData("2 * 3 * 4")]
    [InlineData("snake_case_name")]
    [InlineData("a * b")]
    public void Math_and_names_with_stars_or_underscores_are_not_emphasis(string text)
    {
        Assert.Equal(new[] { Plain(text) }, MarkdownParser.Parse(text));
    }

    [Fact]
    public void An_escaped_star_is_shown_as_a_star()
    {
        Assert.Equal(new[] { Plain("*not italic*") }, MarkdownParser.Parse(@"\*not italic\*"));
    }

    [Fact]
    public void A_link_shows_its_text_only()
    {
        Assert.Equal(new[] { Plain("see the docs now") }, MarkdownParser.Parse("see [the docs](https://example.com/page) now"));
    }

    [Fact]
    public void Windows_line_endings_are_handled()
    {
        Assert.Equal(new[] { Plain("one\ntwo") }, MarkdownParser.Parse("one\r\ntwo"));
    }

    [Fact]
    public void Parsing_a_long_reply_character_by_character_never_throws()
    {
        const string reply = "# Title\n\nAn **important** point with *emphasis*, `code`, [a link](http://x.y) and 2 * 3.\n- item **one**\n- item _two_\n```\nblock\n```\nDone.";

        for (var length = 0; length <= reply.Length; length++)
        {
            var runs = MarkdownParser.Parse(reply[..length]);
            Assert.NotNull(runs);
        }
    }
}
