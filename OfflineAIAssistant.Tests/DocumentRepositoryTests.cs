using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using DbValues = OfflineAIAssistant.Models.DBValues;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class DocumentRepositoryTests
{
    private static readonly DateTimeOffset Imported = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private static ImportedDocument Document(string id, string hash) => new(
        Id: id,
        DisplayName: id + ".txt",
        FileType: DbValues.DocumentType.Txt,
        SizeBytes: 12,
        ContentHash: hash,
        OriginalPath: "documents/" + id + ".txt",
        TextPath: null,
        CharCount: null,
        PageCount: null,
        Status: DbValues.DocumentStatus.Imported,
        ErrorMessage: null,
        ImportedAt: Imported);

    [Fact]
    public async Task A_document_round_trips_through_the_database()
    {
        using var db = new TestDatabase();
        var repository = new DocumentRepository(db.Factory);
        var document = Document("d1", new string('a', 64));

        await repository.AddAsync(document);

        Assert.Equal(document, await repository.GetByIdAsync("d1"));
        Assert.Equal(document, await repository.GetByHashAsync(new string('a', 64)));
    }

    [Fact]
    public async Task Importing_the_same_content_twice_throws_a_friendly_exception_and_stores_one_row()
    {
        using var db = new TestDatabase();
        var repository = new DocumentRepository(db.Factory);
        var hash = new string('a', 64);

        await repository.AddAsync(Document("d1", hash));
        var exception = await Assert.ThrowsAsync<DuplicateDocumentException>(
            () => repository.AddAsync(Document("d2", hash)));

        Assert.Equal(hash, exception.ContentHash);
        Assert.Equal(1, db.Count("documents"));
    }

    [Fact]
    public async Task Different_content_is_accepted_and_listed_newest_first()
    {
        using var db = new TestDatabase();
        var repository = new DocumentRepository(db.Factory);

        await repository.AddAsync(Document("d1", new string('a', 64)));
        await repository.AddAsync(Document("d2", new string('b', 64)) with { ImportedAt = Imported.AddMinutes(5) });

        var list = await repository.ListAsync();

        Assert.Equal(new[] { "d2", "d1" }, list.Select(d => d.Id));
    }

    [Fact]
    public async Task Deleting_a_document_removes_it_and_allows_reimport()
    {
        using var db = new TestDatabase();
        var repository = new DocumentRepository(db.Factory);
        var hash = new string('a', 64);
        await repository.AddAsync(Document("d1", hash));

        Assert.True(await repository.DeleteAsync("d1"));
        Assert.Null(await repository.GetByIdAsync("d1"));
        Assert.False(await repository.DeleteAsync("d1"));

        await repository.AddAsync(Document("d3", hash));
        Assert.Equal(1, db.Count("documents"));
    }
}
