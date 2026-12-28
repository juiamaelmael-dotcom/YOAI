using OfflineAIAssistant.Services.Memory;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class MemoryTextTests
{
    [Theory]
    [InlineData("  I   live\n in Davao.  ", "I live in Davao.")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    public void Clean_trims_and_collapses_whitespace(string? input, string expected)
    {
        Assert.Equal(expected, MemoryText.Clean(input));
    }

    [Theory]
    [InlineData("I live in Davao.", "i live in davao")]
    [InlineData("  I LIVE   in DAVAO!!! ", "i live in davao")]
    [InlineData("Don't forget: 5k", "don t forget 5k")]
    [InlineData("???", "")]
    public void Key_keeps_only_lower_case_letters_and_numbers(string input, string expected)
    {
        Assert.Equal(expected, MemoryText.Key(input));
    }

    [Fact]
    public void Texts_that_differ_only_in_case_and_punctuation_have_the_same_hash()
    {
        Assert.Equal(MemoryText.Hash("I live in Davao."), MemoryText.Hash("i LIVE in davao"));
        Assert.NotEqual(MemoryText.Hash("I live in Davao"), MemoryText.Hash("I live in Cebu"));
    }

    [Fact]
    public void The_hash_is_64_upper_case_hex_characters()
    {
        var hash = MemoryText.Hash("anything");

        Assert.Equal(64, hash.Length);
        Assert.Matches("^[0-9A-F]{64}$", hash);
    }

    [Fact]
    public void Words_are_the_distinct_words_of_the_key()
    {
        Assert.Equal(new[] { "i", "like", "tea" }.OrderBy(w => w), MemoryText.Words("I like tea, TEA!").OrderBy(w => w));
    }
}
