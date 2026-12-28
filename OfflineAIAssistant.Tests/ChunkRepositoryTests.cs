using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Rag;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ChunkRepositoryTests
{
    private static string Hash(char c) => new(c, 64);

    private static NewChunk Chunk(int index, string content, int? page = null) =>
        new(index, content, index * 100, index * 100 + content.Length, page);

    private static (TestDatabase Db, ChunkRepository Repository) Create()
    {
        var db = new TestDatabase();
        db.InsertLicense("lic");
        db.InsertModel("embed1", "lic", modelType: "embedding", isDefault: true);
        db.InsertModel("embed2", "lic", modelType: "embedding");
        db.InsertDocument("doc1", Hash('a'));
        return (db, new ChunkRepository(db.Factory));
    }

    private static ChunkEmbedding Vec(DocumentChunk chunk, params float[] values) => new(chunk.Id, values);

    [Fact]
    public void The_migration_creates_the_chunks_table()
    {
        using var db = new TestDatabase();

        Assert.Equal(1L, db.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'document_chunks'"));
    }

    [Fact]
    public async Task Chunks_are_stored_and_listed_in_order()
    {
        var (db, repository) = Create();
        using var _ = db;

        await repository.ReplaceChunksAsync("doc1", [Chunk(1, "second", 2), Chunk(0, "first", 1), Chunk(2, "third")]);

        var chunks = await repository.ListAsync("doc1");
        Assert.Equal(new[] { "first", "second", "third" }, chunks.Select(c => c.Content));
        Assert.Equal(new int?[] { 1, 2, null }, chunks.Select(c => c.PageNumber));
        Assert.Equal(new[] { 0, 1, 2 }, chunks.Select(c => c.ChunkIndex));
    }

    [Fact]
    public async Task Replacing_chunks_removes_the_old_chunks_and_their_vectors()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "old")]);
        var old = (await repository.ListAsync("doc1"))[0];
        await repository.SetEmbeddingsAsync("embed1", [Vec(old, 1, 0)]);

        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "new a"), Chunk(1, "new b")]);

        Assert.Equal(2L, db.Count("document_chunks"));
        Assert.Equal(0L, db.Scalar("SELECT COUNT(*) FROM document_chunks WHERE embedding IS NOT NULL"));
    }

    [Fact]
    public async Task A_failed_replace_keeps_the_old_chunks()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "keep a"), Chunk(1, "keep b")]);

        // Two chunks with the same index break the UNIQUE (document_id, chunk_index) rule.
        var error = await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(
            () => repository.ReplaceChunksAsync("doc1", [Chunk(0, "x"), Chunk(0, "y")]));

        Assert.Equal(SqliteCodes.Unique, error.SqliteExtendedErrorCode);
        Assert.Equal(new[] { "keep a", "keep b" }, (await repository.ListAsync("doc1")).Select(c => c.Content));
    }

    [Fact]
    public async Task Deleting_a_document_deletes_its_chunks()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "a"), Chunk(1, "b")]);

        db.Execute("DELETE FROM documents WHERE id = 'doc1'");

        Assert.Equal(0L, db.Count("document_chunks"));
    }

    [Fact]
    public async Task Chunks_for_a_missing_document_are_rejected()
    {
        var (db, repository) = Create();
        using var _ = db;

        var error = await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(
            () => repository.ReplaceChunksAsync("no-such-document", [Chunk(0, "a")]));

        Assert.Equal(SqliteCodes.ForeignKey, error.SqliteExtendedErrorCode);
    }

    [Fact]
    public async Task Vectors_are_stored_scaled_to_length_one_with_their_dimension()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "a")]);
        var chunk = (await repository.ListAsync("doc1"))[0];

        await repository.SetEmbeddingsAsync("embed1", [Vec(chunk, 3, 4)]);

        Assert.Equal(2L, db.Scalar("SELECT embedding_dim FROM document_chunks"));
        var stored = VectorMath.FromBytes((byte[])db.Scalar("SELECT embedding FROM document_chunks")!);
        Assert.Equal(0.6f, stored[0], precision: 5);
        Assert.Equal(0.8f, stored[1], precision: 5);
        Assert.Equal("embed1", db.Scalar("SELECT embedding_model_id FROM document_chunks"));
    }

    [Fact]
    public async Task A_vector_that_cannot_be_used_is_rejected_and_nothing_is_saved()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "a"), Chunk(1, "b")]);
        var chunks = await repository.ListAsync("doc1");

        await Assert.ThrowsAsync<ArgumentException>(
            () => repository.SetEmbeddingsAsync("embed1", [Vec(chunks[0], 1, 0), Vec(chunks[1], 0, 0)]));

        Assert.Equal(0L, db.Scalar("SELECT COUNT(*) FROM document_chunks WHERE embedding IS NOT NULL"));
    }

    [Fact]
    public async Task Vectors_for_chunks_that_no_longer_exist_are_skipped()
    {
        var (db, repository) = Create();
        using var _ = db;

        await repository.SetEmbeddingsAsync("embed1", [new ChunkEmbedding("missing", [1f, 0f])]);

        Assert.Equal(0L, db.Count("document_chunks"));
    }

    [Fact]
    public async Task The_database_refuses_a_vector_whose_size_does_not_match_its_dimension()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "a")]);

        SqliteCodes.AssertFails(
            SqliteCodes.Check,
            () => db.Execute("UPDATE document_chunks SET embedding = x'0102030405', embedding_dim = 2"));
        SqliteCodes.AssertFails(
            SqliteCodes.Check,
            () => db.Execute("UPDATE document_chunks SET embedding_dim = 2"));
    }

    [Fact]
    public async Task Only_chunks_without_a_vector_from_this_model_need_embedding_and_the_limit_is_respected()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "a"), Chunk(1, "b"), Chunk(2, "c"), Chunk(3, "d")]);
        var chunks = await repository.ListAsync("doc1");
        await repository.SetEmbeddingsAsync("embed1", [Vec(chunks[0], 1, 0), Vec(chunks[1], 0, 1)]);

        var forModel1 = await repository.ListNeedingEmbeddingAsync("doc1", "embed1", 10);
        var forModel2 = await repository.ListNeedingEmbeddingAsync("doc1", "embed2", 10);
        var limited = await repository.ListNeedingEmbeddingAsync("doc1", "embed1", 1);

        Assert.Equal(new[] { "c", "d" }, forModel1.Select(c => c.Content));
        Assert.Equal(4, forModel2.Count);     // vectors made by another model do not count
        Assert.Equal(new[] { "c" }, limited.Select(c => c.Content));
    }

    [Fact]
    public async Task Index_status_counts_vectors_per_document_and_model()
    {
        var (db, repository) = Create();
        using var _ = db;
        db.InsertDocument("doc2", Hash('b'));
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "a"), Chunk(1, "b")]);
        await repository.ReplaceChunksAsync("doc2", [Chunk(0, "c")]);
        var doc1 = await repository.ListAsync("doc1");
        var doc2 = await repository.ListAsync("doc2");
        await repository.SetEmbeddingsAsync("embed1", [Vec(doc1[0], 1, 0), Vec(doc1[1], 0, 1), Vec(doc2[0], 1, 1)]);

        var status1 = await repository.GetIndexStatusAsync("embed1");
        var status2 = await repository.GetIndexStatusAsync("embed2");

        Assert.True(status1["doc1"].IsIndexed);
        Assert.True(status1["doc2"].IsIndexed);
        Assert.Equal(2, status1["doc1"].TotalChunks);
        Assert.False(status2["doc1"].IsIndexed);
        Assert.Equal(0, status2["doc1"].EmbeddedChunks);
    }

    [Fact]
    public async Task Search_ranks_by_similarity_and_returns_only_the_best()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "east", 1), Chunk(1, "north"), Chunk(2, "mostly east")]);
        var chunks = await repository.ListAsync("doc1");
        await repository.SetEmbeddingsAsync(
            "embed1",
            [Vec(chunks[0], 1, 0, 0), Vec(chunks[1], 0, 1, 0), Vec(chunks[2], 0.9f, 0.1f, 0)]);

        var all = await repository.SearchAsync([1f, 0f, 0f], "embed1", topK: 10);
        var best2 = await repository.SearchAsync([1f, 0f, 0f], "embed1", topK: 2);

        Assert.Equal(new[] { "east", "mostly east", "north" }, all.Select(hit => hit.Chunk.Content));
        Assert.Equal(1.0, all[0].Score, precision: 4);
        Assert.Equal(0.0, all[2].Score, precision: 4);
        Assert.Equal(new[] { "east", "mostly east" }, best2.Select(hit => hit.Chunk.Content));
        Assert.Equal("doc1.txt", best2[0].DocumentName);
        Assert.Equal(1, best2[0].Chunk.PageNumber);
    }

    [Fact]
    public async Task Search_ignores_vectors_of_another_model_or_another_length()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "three numbers"), Chunk(1, "two numbers"), Chunk(2, "other model")]);
        var chunks = await repository.ListAsync("doc1");
        await repository.SetEmbeddingsAsync("embed1", [Vec(chunks[0], 1, 0, 0), Vec(chunks[1], 1, 0)]);
        await repository.SetEmbeddingsAsync("embed2", [Vec(chunks[2], 1, 0, 0)]);

        var hits = await repository.SearchAsync([1f, 0f, 0f], "embed1", topK: 10);

        Assert.Equal("three numbers", Assert.Single(hits).Chunk.Content);
    }

    [Fact]
    public async Task Search_can_be_limited_to_some_documents()
    {
        var (db, repository) = Create();
        using var _ = db;
        db.InsertDocument("doc2", Hash('b'));
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "in doc1")]);
        await repository.ReplaceChunksAsync("doc2", [Chunk(0, "in doc2")]);
        await repository.SetEmbeddingsAsync("embed1", [
            Vec((await repository.ListAsync("doc1"))[0], 1, 0),
            Vec((await repository.ListAsync("doc2"))[0], 1, 0)]);

        var only2 = await repository.SearchAsync([1f, 0f], "embed1", 10, ["doc2"]);
        var none = await repository.SearchAsync([1f, 0f], "embed1", 10, Array.Empty<string>());
        var both = await repository.SearchAsync([1f, 0f], "embed1", 10, null);

        Assert.Equal("in doc2", Assert.Single(only2).Chunk.Content);
        Assert.Empty(none);
        Assert.Equal(2, both.Count);
    }

    [Fact]
    public async Task Deleting_the_embedding_model_leaves_the_chunks_but_their_vectors_stop_counting()
    {
        var (db, repository) = Create();
        using var _ = db;
        await repository.ReplaceChunksAsync("doc1", [Chunk(0, "a")]);
        var chunk = (await repository.ListAsync("doc1"))[0];
        await repository.SetEmbeddingsAsync("embed1", [Vec(chunk, 1, 0)]);

        db.Execute("DELETE FROM installed_models WHERE id = 'embed1'");

        Assert.Equal(1L, db.Count("document_chunks"));
        Assert.IsType<DBNull>(db.Scalar("SELECT embedding_model_id FROM document_chunks"));
        Assert.Equal(0, (await repository.GetIndexStatusAsync("embed1"))["doc1"].EmbeddedChunks);
        Assert.Empty(await repository.SearchAsync([1f, 0f], "embed1", 10));
        Assert.Single(await repository.ListNeedingEmbeddingAsync("doc1", "embed2", 10));
    }

    [Fact]
    public async Task Search_with_a_vector_that_cannot_be_used_is_rejected()
    {
        var (db, repository) = Create();
        using var _ = db;

        await Assert.ThrowsAsync<ArgumentException>(() => repository.SearchAsync([0f, 0f], "embed1", 5));
    }
}
