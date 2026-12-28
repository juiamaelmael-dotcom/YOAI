using OfflineAIAssistant.Services.Rag;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class TextChunkerTests
{
    private static List<TextChunk> Chunks(string text, bool paged = false, ChunkingOptions? options = null) =>
        TextChunker.Split(text, paged, options).ToList();

    private static void AssertOffsetsMatch(string text, IReadOnlyList<TextChunk> chunks)
    {
        for (var i = 0; i < chunks.Count; i++)
        {
            Assert.Equal(i, chunks[i].Index);
            Assert.Equal(text[chunks[i].CharStart..chunks[i].CharEnd], chunks[i].Content);
        }
    }

    private static void AssertEveryVisibleCharacterIsCovered(string text, IReadOnlyList<TextChunk> chunks)
    {
        var covered = new bool[text.Length];
        foreach (var chunk in chunks)
        {
            for (var i = chunk.CharStart; i < chunk.CharEnd; i++)
            {
                covered[i] = true;
            }
        }

        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsWhiteSpace(text[i]) && text[i] != TextChunker.PageSeparator)
            {
                Assert.True(covered[i], $"Character at position {i} is not part of any chunk.");
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\n  \t ")]
    public void Text_without_visible_characters_gives_no_chunks(string text)
    {
        Assert.Empty(Chunks(text));
    }

    [Fact]
    public void A_short_text_is_one_trimmed_chunk_with_correct_offsets()
    {
        var chunks = Chunks("  Hello world.  \n");

        var chunk = Assert.Single(chunks);
        Assert.Equal("Hello world.", chunk.Content);
        Assert.Equal(2, chunk.CharStart);
        Assert.Equal(14, chunk.CharEnd);
        Assert.Null(chunk.PageNumber);
    }

    [Fact]
    public void Offsets_point_into_the_original_text_and_indexes_count_up()
    {
        var text = string.Concat(Enumerable.Repeat("This is a sentence of moderate length. ", 120));

        var chunks = Chunks(text);

        Assert.True(chunks.Count > 3);
        AssertOffsetsMatch(text, chunks);
    }

    [Fact]
    public void No_chunk_is_longer_than_the_target()
    {
        var text = string.Concat(Enumerable.Repeat("Some words here without much punctuation ", 300));

        var chunks = Chunks(text);

        Assert.All(chunks, chunk => Assert.True(chunk.Content.Length <= 1000));
    }

    [Fact]
    public void A_paragraph_break_is_preferred_over_other_cut_points()
    {
        var first = string.Join(' ', Enumerable.Repeat("alpha", 100));     // 599 characters
        var second = string.Join(' ', Enumerable.Repeat("beta", 130));     // 649 characters
        var text = first + "\n\n" + second;

        var chunks = Chunks(text);

        Assert.Equal(2, chunks.Count);
        Assert.Equal(first, chunks[0].Content);
        Assert.Equal(text.Length, chunks[1].CharEnd);
    }

    [Fact]
    public void Sentence_ends_are_preferred_over_cutting_inside_a_sentence()
    {
        var text = string.Concat(Enumerable.Repeat("This is a sentence of moderate length. ", 40));

        var chunks = Chunks(text);

        Assert.True(chunks.Count >= 2);
        Assert.All(chunks, chunk => Assert.EndsWith(".", chunk.Content));
    }

    [Fact]
    public void Consecutive_chunks_overlap_by_at_most_the_configured_amount()
    {
        var text = string.Concat(Enumerable.Repeat("Another sentence that keeps the text going. ", 100));
        var options = new ChunkingOptions(TargetChars: 1000, OverlapChars: 150);

        var chunks = Chunks(text, options: options);

        for (var i = 1; i < chunks.Count; i++)
        {
            var overlap = chunks[i - 1].CharEnd - chunks[i].CharStart;
            Assert.InRange(overlap, 1, 150);
        }
    }

    [Fact]
    public void With_no_overlap_chunks_do_not_share_text()
    {
        var text = string.Concat(Enumerable.Repeat("Another sentence that keeps the text going. ", 100));

        var chunks = Chunks(text, options: new ChunkingOptions(TargetChars: 1000, OverlapChars: 0));

        for (var i = 1; i < chunks.Count; i++)
        {
            Assert.True(chunks[i].CharStart >= chunks[i - 1].CharEnd);
        }

        AssertEveryVisibleCharacterIsCovered(text, chunks);
    }

    [Fact]
    public void Every_visible_character_belongs_to_some_chunk()
    {
        var text = string.Concat(Enumerable.Repeat("Words, words and more words!\n\nA new paragraph starts here. ", 150));

        AssertEveryVisibleCharacterIsCovered(text, Chunks(text));
    }

    [Fact]
    public void Pdf_pages_are_separated_and_numbered_and_no_chunk_crosses_a_page()
    {
        var text = "Page one text.\fPage two text.\f\fPage four text.";

        var chunks = Chunks(text, paged: true);

        Assert.Equal(new int?[] { 1, 2, 4 }, chunks.Select(c => c.PageNumber));
        Assert.Equal(new[] { "Page one text.", "Page two text.", "Page four text." }, chunks.Select(c => c.Content));
        Assert.All(chunks, chunk => Assert.DoesNotContain(TextChunker.PageSeparator, chunk.Content));
        AssertOffsetsMatch(text, chunks);
    }

    [Fact]
    public void Long_pages_are_split_inside_the_page_and_keep_their_page_number()
    {
        var page = string.Concat(Enumerable.Repeat("Sentence number one is here. ", 80));
        var text = page + "\f" + page;

        var chunks = Chunks(text, paged: true);

        Assert.Contains(chunks, c => c.PageNumber == 1);
        Assert.Contains(chunks, c => c.PageNumber == 2);
        Assert.True(chunks.Count(c => c.PageNumber == 1) > 1);
        Assert.All(chunks, chunk => Assert.DoesNotContain(TextChunker.PageSeparator, chunk.Content));
    }

    [Fact]
    public void Text_files_have_no_page_numbers_even_if_they_contain_a_form_feed()
    {
        var chunks = Chunks("before\fafter", paged: false);

        Assert.All(chunks, chunk => Assert.Null(chunk.PageNumber));
    }

    [Fact]
    public void A_very_long_word_is_cut_hard_but_nothing_is_lost()
    {
        var text = new string('x', 5000);

        var chunks = Chunks(text);

        Assert.True(chunks.Count >= 5);
        Assert.All(chunks, chunk => Assert.True(chunk.Content.Length <= 1000));
        AssertOffsetsMatch(text, chunks);
        AssertEveryVisibleCharacterIsCovered(text, chunks);
    }

    [Fact]
    public void Emoji_are_never_split_in_half()
    {
        var text = string.Concat(Enumerable.Repeat("😀", 3000));   // each emoji is two UTF-16 characters

        var chunks = Chunks(text);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk =>
        {
            Assert.False(char.IsLowSurrogate(chunk.Content[0]), "A chunk starts with half an emoji.");
            Assert.False(char.IsHighSurrogate(chunk.Content[^1]), "A chunk ends with half an emoji.");
        });
    }

    [Fact]
    public void Large_messy_text_is_chunked_without_getting_stuck()
    {
        var random = new Random(7);
        string[] words = ["alpha", "beta", "gamma", "delta", "epsilon", "zeta", "eta", "theta"];
        var builder = new System.Text.StringBuilder();
        while (builder.Length < 300_000)
        {
            builder.Append(words[random.Next(words.Length)]);
            builder.Append(random.Next(30) switch { 0 => ".\n\n", 1 => ". ", 2 => "\n", _ => " " });
        }

        var text = builder.ToString();

        var chunks = Chunks(text);

        Assert.True(chunks.Count > 200);
        Assert.All(chunks, chunk => Assert.True(chunk.Content.Length <= 1000));
        AssertOffsetsMatch(text, chunks);
        AssertEveryVisibleCharacterIsCovered(text, chunks);
    }

    [Fact]
    public void Invalid_options_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TextChunker.Split("x", false, new ChunkingOptions(TargetChars: 100, OverlapChars: 10)));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextChunker.Split("x", false, new ChunkingOptions(TargetChars: 1000, OverlapChars: 500)));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextChunker.Split("x", false, new ChunkingOptions(TargetChars: 1000, OverlapChars: -1)));
    }
}
