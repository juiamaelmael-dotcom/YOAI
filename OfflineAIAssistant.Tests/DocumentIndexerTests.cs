using OfflineAIAssistant.Services.Rag;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class DocumentIndexerTests
{
    private static string Sentences(int count) =>
        string.Concat(Enumerable.Range(1, count).Select(i => $"Sentence number {i} talks about subject {i % 7} in some detail. "));

    [Fact]
    public async Task A_document_is_chunked_embedded_and_reported_as_indexed()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportTextAsync("book.txt", Sentences(200));
        var reports = new List<IndexProgress>();

        var result = await harness.Indexer.IndexAsync(document, new SyncProgress<IndexProgress>(reports.Add));

        var chunks = await harness.Chunks.ListAsync(document.Id);
        Assert.True(chunks.Count > 10);
        Assert.Equal(chunks.Count, result.TotalChunks);
        Assert.Equal(chunks.Count, result.EmbeddedNow);
        Assert.False(result.WasAlreadyIndexed);
        Assert.Equal(chunks.Count, harness.Embedder.DocumentsEmbedded);
        Assert.True((await harness.Indexer.GetStatusAsync())[document.Id].IsIndexed);
        Assert.Equal(chunks.Count, reports[^1].Done);
        Assert.Equal(chunks.Count, reports[^1].Total);
        Assert.True(reports.Select(r => r.Done).SequenceEqual(reports.Select(r => r.Done).OrderBy(d => d)));
    }

    [Fact]
    public async Task Indexing_a_finished_document_again_does_no_work()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportTextAsync("book.txt", Sentences(50));
        await harness.Indexer.IndexAsync(document);
        var embeddedBefore = harness.Embedder.DocumentsEmbedded;

        var second = await harness.Indexer.IndexAsync(document);

        Assert.True(second.WasAlreadyIndexed);
        Assert.Equal(0, second.EmbeddedNow);
        Assert.Equal(embeddedBefore, harness.Embedder.DocumentsEmbedded);
    }

    [Fact]
    public async Task A_stopped_run_continues_where_it_left_off_without_cutting_the_text_again()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportTextAsync("book.txt", Sentences(400));
        using var cts = new CancellationTokenSource();
        harness.Embedder.OnTextInBatch = (batch, item) =>
        {
            if (batch == 2 && item == 1)
            {
                cts.Cancel();   // stop after embedding one text in the second batch
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.Indexer.IndexAsync(document, null, cts.Token));

        var chunksBefore = await harness.Chunks.ListAsync(document.Id);
        var statusBefore = (await harness.Indexer.GetStatusAsync())[document.Id];
        Assert.True(chunksBefore.Count > 16);
        Assert.Equal(8, statusBefore.EmbeddedChunks);   // the first batch was saved, the interrupted one was not
        Assert.False(statusBefore.IsIndexed);
        Assert.Equal(9, harness.Embedder.DocumentsEmbedded);   // eight saved plus one interrupted batch item

        harness.Embedder.OnTextInBatch = null;
        var resumed = await harness.Indexer.IndexAsync(document);

        var chunksAfter = await harness.Chunks.ListAsync(document.Id);
        Assert.Equal(chunksBefore.Select(c => c.Id), chunksAfter.Select(c => c.Id));   // same chunks, not re-created
        Assert.Equal(chunksBefore.Count - 8, resumed.EmbeddedNow);
        Assert.Equal(chunksBefore.Count + 1, harness.Embedder.DocumentsEmbedded);
        Assert.True((await harness.Indexer.GetStatusAsync())[document.Id].IsIndexed);
        Assert.Equal((long)chunksBefore.Count, harness.Db.Scalar("SELECT COUNT(*) FROM document_chunks WHERE embedding IS NOT NULL"));
        Assert.Equal(0L, harness.Db.Scalar("SELECT COUNT(*) FROM (SELECT id FROM document_chunks WHERE embedding IS NOT NULL GROUP BY id HAVING COUNT(*) > 1)"));
    }

    [Fact]
    public async Task Pdf_chunks_remember_their_page()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportPdfAsync("paper.pdf", "Introduction to the topic.", "Results of the experiment.");

        await harness.Indexer.IndexAsync(document);

        var chunks = await harness.Chunks.ListAsync(document.Id);
        Assert.Equal(new int?[] { 1, 2 }, chunks.Select(c => c.PageNumber));
    }

    [Fact]
    public async Task Without_an_embedding_model_indexing_reports_that_clearly_and_stores_nothing()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportTextAsync("book.txt", Sentences(20));
        harness.Embedder.ModelId = null;

        await Assert.ThrowsAsync<EmbeddingUnavailableException>(() => harness.Indexer.IndexAsync(document));

        Assert.Equal(0L, harness.Db.Count("document_chunks"));
        Assert.Empty(await harness.Indexer.GetStatusAsync());
    }

    [Fact]
    public async Task A_document_whose_text_is_blank_cannot_be_indexed()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportTextAsync("book.txt", Sentences(5));
        await File.WriteAllTextAsync(Path.Combine(harness.Dir.FullPath, document.TextPath!), "   \n\n  ");

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Indexer.IndexAsync(document));

        Assert.Equal(0L, harness.Db.Count("document_chunks"));
    }

    [Fact]
    public async Task A_document_whose_text_file_is_missing_cannot_be_indexed()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportTextAsync("book.txt", Sentences(5));
        File.Delete(Path.Combine(harness.Dir.FullPath, document.TextPath!));

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Indexer.IndexAsync(document));
    }

    [Fact]
    public async Task Switching_the_embedding_model_embeds_the_chunks_again_with_the_new_model()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportTextAsync("book.txt", Sentences(60));
        await harness.Indexer.IndexAsync(document);
        var total = (await harness.Chunks.ListAsync(document.Id)).Count;

        harness.Embedder.ModelId = "embed2";
        Assert.False((await harness.Indexer.GetStatusAsync())[document.Id].IsIndexed);
        var result = await harness.Indexer.IndexAsync(document);

        Assert.Equal(total, result.EmbeddedNow);
        Assert.True((await harness.Indexer.GetStatusAsync())[document.Id].IsIndexed);
        Assert.Equal((long)total, harness.Db.Scalar("SELECT COUNT(*) FROM document_chunks WHERE embedding_model_id = 'embed2'"));
    }

    [Fact]
    public async Task Deleting_a_document_removes_its_chunks_and_vectors()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportTextAsync("book.txt", Sentences(60));
        await harness.Indexer.IndexAsync(document);
        Assert.True(harness.Db.Count("document_chunks") > 0);

        await harness.Manager.DeleteAsync(document.Id);

        Assert.Equal(0L, harness.Db.Count("document_chunks"));
        Assert.Empty(await harness.Retriever.RetrieveAsync("Sentence number 3"));
    }

    [Fact]
    public async Task A_large_document_is_indexed_and_searchable()
    {
        using var harness = new RagHarness();
        var document = await harness.ImportTextAsync("large.txt", Sentences(20_000));   // about 1.2 MB of text

        var result = await harness.Indexer.IndexAsync(document);

        Assert.True(result.TotalChunks > 1000);
        Assert.Equal(result.TotalChunks, result.EmbeddedNow);
        var hits = await harness.Retriever.RetrieveAsync("Sentence number 9000 talks about subject");
        Assert.NotEmpty(hits);
    }
}
