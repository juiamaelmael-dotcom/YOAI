using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Rag;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class RagPromptBuilderTests
{
    private static RetrievedPassage Passage(string content, string document = "notes.txt", int? page = null, double score = 0.7) =>
        new(Guid.NewGuid().ToString("N"), "doc", document, page, content, score);

    [Fact]
    public void No_passages_give_no_prompt()
    {
        Assert.Null(RagPromptBuilder.Build("question", []));
    }

    [Fact]
    public void Passages_are_numbered_with_their_source_and_the_question_comes_last()
    {
        var prompt = RagPromptBuilder.Build(
            "What is a cell?",
            [Passage("The cell is the basic unit of life.", "biology.txt"), Passage("Cells divide by mitosis.", "guide.pdf", page: 7)]);

        Assert.NotNull(prompt);
        Assert.Contains("[1] biology.txt\nThe cell is the basic unit of life.", prompt!.UserTurn);
        Assert.Contains("[2] guide.pdf, page 7\nCells divide by mitosis.", prompt.UserTurn);
        Assert.EndsWith("Question: What is a cell?", prompt.UserTurn);
        Assert.Equal(2, prompt.UsedPassages.Count);
    }

    [Fact]
    public void Identical_and_blank_passages_are_skipped()
    {
        var prompt = RagPromptBuilder.Build(
            "q",
            [Passage("Same text."), Passage("   "), Passage("Same text.", "other.txt"), Passage("Different text.")]);

        Assert.Equal(new[] { "Same text.", "Different text." }, prompt!.UsedPassages.Select(p => p.Content));
        Assert.Contains("[2] notes.txt\nDifferent text.", prompt.UserTurn);
    }

    [Fact]
    public void Only_whole_passages_fit_after_the_first_and_the_budget_is_respected()
    {
        var passages = Enumerable.Range(1, 6).Select(i => Passage(new string((char)('a' + i), 900), $"file{i}.txt")).ToList();

        var prompt = RagPromptBuilder.Build("q", passages, maxContextChars: 2000);

        Assert.Equal(2, prompt!.UsedPassages.Count);   // two whole 900-character passages fit, a third would not
        Assert.All(prompt.UsedPassages, p => Assert.Equal(900, p.Content.Length));
        var excerptChars = prompt.UsedPassages.Sum(p => p.Content.Length);
        Assert.True(excerptChars <= 2000);
    }

    [Fact]
    public void A_first_passage_that_is_longer_than_the_budget_is_cut_at_a_word()
    {
        var long1 = string.Join(' ', Enumerable.Repeat("word", 500));   // 2,499 characters

        var prompt = RagPromptBuilder.Build("q", [Passage(long1)], maxContextChars: 400);

        var used = Assert.Single(prompt!.UsedPassages);
        Assert.True(used.Content.Length <= 400);
        Assert.EndsWith("…", used.Content);
        Assert.DoesNotContain("wor…", used.Content);   // cut after a whole word
    }

    [Fact]
    public void The_original_passages_are_not_changed_by_cutting()
    {
        var original = Passage(string.Join(' ', Enumerable.Repeat("word", 500)));

        RagPromptBuilder.Build("q", [original], maxContextChars: 300);

        Assert.Equal(2499, original.Content.Length);
    }

    [Fact]
    public void The_sources_line_matches_the_excerpt_numbers()
    {
        var prompt = RagPromptBuilder.Build(
            "q", [Passage("One.", "biology.txt"), Passage("Two.", "guide.pdf", page: 7)]);

        Assert.Equal(
            "Sources: [1] biology.txt · [2] guide.pdf, page 7",
            RagPromptBuilder.FormatSources(prompt!.UsedPassages));
        Assert.Equal(string.Empty, RagPromptBuilder.FormatSources([]));
    }

    [Fact]
    public void Only_the_last_user_turn_is_replaced()
    {
        IReadOnlyList<ChatTurn> turns =
        [
            new ChatTurn(DBValues.MessageRole.User, "first"),
            new ChatTurn(DBValues.MessageRole.Assistant, "answer"),
            new ChatTurn(DBValues.MessageRole.User, "second"),
        ];

        var result = RagPromptBuilder.ReplaceLastUserTurn(turns, "second with excerpts");

        Assert.Equal(new[] { "first", "answer", "second with excerpts" }, result.Select(t => t.Content));
        Assert.Equal("second", turns[2].Content);   // the input list is untouched
    }

    [Fact]
    public void Replacing_needs_a_conversation_that_ends_with_a_question()
    {
        Assert.Throws<ArgumentException>(() => RagPromptBuilder.ReplaceLastUserTurn([], "x"));
        Assert.Throws<ArgumentException>(
            () => RagPromptBuilder.ReplaceLastUserTurn([new ChatTurn(DBValues.MessageRole.Assistant, "a")], "x"));
    }
}
