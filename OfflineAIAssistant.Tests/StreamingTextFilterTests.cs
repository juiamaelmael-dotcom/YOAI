using System.Text;
using OfflineAIAssistant.Services.Inference;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class StreamingTextFilterTests
{
    private static string Run(params string[] pieces)
    {
        var filter = new StreamingTextFilter();
        var output = new StringBuilder();

        foreach (var piece in pieces)
        {
            output.Append(filter.Push(piece));
        }

        output.Append(filter.Flush());
        return output.ToString();
    }

    private static string[] Characters(string text) => text.Select(c => c.ToString()).ToArray();

    [Fact]
    public void Plain_text_passes_through_unchanged()
    {
        Assert.Equal("Hello world", Run("Hello", " world"));
    }

    [Fact]
    public void An_empty_thinking_block_is_removed()
    {
        Assert.Equal("Hello", Run("<think>\n\n</think>\n\n", "Hello"));
    }

    [Fact]
    public void Reasoning_is_dropped_even_when_tags_are_split_across_pieces()
    {
        Assert.Equal("Answer", Run("<thi", "nk>some reasoning</thi", "nk>\n", "Answer"));
    }

    [Fact]
    public void End_of_turn_markers_are_removed_even_when_split()
    {
        Assert.Equal("Hello", Run("Hello<|im_", "end|>"));
    }

    [Fact]
    public void Text_that_only_looks_like_the_start_of_a_marker_is_kept()
    {
        Assert.Equal("a < b", Run("a <", " b"));
    }

    [Fact]
    public void An_unfinished_thinking_block_produces_no_text()
    {
        Assert.Equal(string.Empty, Run("<think>abc"));
    }

    [Fact]
    public void Leading_blank_space_is_trimmed_but_inner_spacing_is_kept()
    {
        Assert.Equal("Hi  there", Run("\n\nHi", "  there"));
    }

    [Fact]
    public void Everything_works_when_the_text_arrives_one_character_at_a_time()
    {
        Assert.Equal("Hi there", Run(Characters("<think></think>Hi there<|im_end|>")));
    }
}
