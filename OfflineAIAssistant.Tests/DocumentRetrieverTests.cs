using OfflineAIAssistant.Services.Rag;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class DocumentRetrieverTests
{
    private const string Cells = "The mitochondria is the powerhouse of the cell and produces energy as ATP for the cell.";
    private const string History = "The treaty of Versailles ended the war in nineteen nineteen and reshaped the map of Europe.";
    private const string Bread = "To bake sourdough bread mix the flour with water and salt and let the dough rise overnight.";

    private static async Task<(RagHarness Harness, string CellsId, string HistoryId, string BreadId)> SetUpAsync()
    {
        var harness = new RagHarness();
        var cells = await harness.ImportTextAsync("biology.txt", Cells);
        var history = await harness.ImportTextAsync("history.txt", History);
        var bread = await harness.ImportTextAsync("cooking.txt", Bread);
        foreach (var document in new[] { cells, history, bread })
        {
            await harness.Indexer.IndexAsync(document);
        }

        return (harness, cells.Id, history.Id, bread.Id);
    }

    [Fact]
    public async Task The_most_relevant_passage_comes_first()
    {
        var (harness, _, _, breadId) = await SetUpAsync();
        using var _ = harness;

        var hits = await harness.Retriever.RetrieveAsync("How do I bake bread with flour and water?");

        Assert.NotEmpty(hits);
        Assert.Equal(breadId, hits[0].DocumentId);
        Assert.Equal("cooking.txt", hits[0].DocumentName);
        Assert.Contains("sourdough", hits[0].Content);
        Assert.True(hits[0].Score > 0.3);
    }

    [Fact]
    public async Task Different_questions_find_different_documents()
    {
        var (harness, cellsId, historyId, _) = await SetUpAsync();
        using var _ = harness;

        var biology = await harness.Retriever.RetrieveAsync("what produces energy in the cell");
        var war = await harness.Retriever.RetrieveAsync("when did the war end in Europe");

        Assert.Equal(cellsId, biology[0].DocumentId);
        Assert.Equal(historyId, war[0].DocumentId);
    }

    [Fact]
    public async Task Results_are_limited_to_top_k_and_sorted_by_score()
    {
        var (harness, _, _, _) = await SetUpAsync();
        using var _ = harness;

        var hits = await harness.Retriever.RetrieveAsync("the cell and the war and the bread", new RetrievalOptions(TopK: 2));

        Assert.Equal(2, hits.Count);
        Assert.True(hits[0].Score >= hits[1].Score);
    }

    [Fact]
    public async Task Weak_matches_can_be_filtered_out()
    {
        var (harness, _, _, _) = await SetUpAsync();
        using var _ = harness;

        var hits = await harness.Retriever.RetrieveAsync("zebra giraffe savannah", new RetrievalOptions(MinScore: 0.3));

        Assert.Empty(hits);
    }

    [Fact]
    public async Task The_search_can_be_limited_to_chosen_documents()
    {
        var (harness, cellsId, _, breadId) = await SetUpAsync();
        using var _ = harness;

        var hits = await harness.Retriever.RetrieveAsync(
            "bake bread with flour", new RetrievalOptions(TopK: 5, DocumentIds: [cellsId]));

        Assert.All(hits, hit => Assert.Equal(cellsId, hit.DocumentId));
        Assert.DoesNotContain(hits, hit => hit.DocumentId == breadId);
    }

    [Fact]
    public async Task Pdf_passages_report_their_page()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportPdfAsync("guide.pdf", "Chapter about apples and orchards.", "Chapter about submarines and the deep ocean.");
        await harness.Indexer.IndexAsync(document);

        var hits = await harness.Retriever.RetrieveAsync("deep ocean submarines");

        Assert.Equal(2, hits[0].PageNumber);
    }

    [Fact]
    public async Task Nothing_indexed_means_no_results_and_the_embedding_model_is_not_used()
    {
        using var harness = new RagHarness();
        await harness.ImportTextAsync("book.txt", Bread);   // imported but not indexed

        var hits = await harness.Retriever.RetrieveAsync("bake bread");

        Assert.Empty(hits);
        Assert.Equal(0, harness.Embedder.QueryCalls);
        Assert.Equal(0, harness.Embedder.PrepareCalls);
    }

    [Fact]
    public async Task Without_an_embedding_model_there_are_no_results_and_no_error()
    {
        var (harness, _, _, _) = await SetUpAsync();
        using var _ = harness;
        harness.Embedder.ModelId = null;

        Assert.Empty(await harness.Retriever.RetrieveAsync("bake bread"));
    }

    [Fact]
    public async Task Vectors_of_a_deleted_embedding_model_are_not_searched()
    {
        var (harness, _, _, _) = await SetUpAsync();
        using var _ = harness;

        harness.Db.Execute("DELETE FROM installed_models WHERE id = 'embed1'");

        Assert.Empty(await harness.Retriever.RetrieveAsync("bake bread"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_question_finds_nothing(string question)
    {
        var (harness, _, _, _) = await SetUpAsync();
        using var _ = harness;

        Assert.Empty(await harness.Retriever.RetrieveAsync(question));
        Assert.Equal(0, harness.Embedder.QueryCalls);
    }
}
