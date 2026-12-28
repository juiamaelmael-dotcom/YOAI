using System.Security.Cryptography;
using System.Text;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Documents;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class DocumentImporterTests
{
    private static (DocumentImporter Importer, DocumentManager Manager, DocumentRepository Repository) Create(
        TestDatabase db, string root, long? maxTextBytes = null)
    {
        var repository = new DocumentRepository(db.Factory);
        var options = new DocumentStorageOptions(root, MaxTextBytes: maxTextBytes ?? DocumentFormats.DefaultMaxTextBytes);
        var extractors = new IDocumentTextExtractor[]
        {
            new PlainTextExtractor(DBValues.DocumentType.Txt),
            new PlainTextExtractor(DBValues.DocumentType.MarkDown),
            new PdfTextExtractor(),
            new TestImageTextExtractor(DBValues.DocumentType.Jpeg),
            new TestImageTextExtractor(DBValues.DocumentType.Png),
        };

        return (new DocumentImporter(repository, options, extractors), new DocumentManager(repository, options), repository);
    }

    private static Func<Task<Stream>> Open(byte[] bytes) => () => Task.FromResult<Stream>(new MemoryStream(bytes));

    private static Func<Task<Stream>> Open(string text) => Open(Encoding.UTF8.GetBytes(text));

    private static string DocumentsFolder(string root) => Path.Combine(root, "documents");

    /// <summary>Folders of real documents (the temporary _incoming folder is not counted).</summary>
    private static string[] DocumentFolders(string root) =>
        Directory.Exists(DocumentsFolder(root))
            ? Directory.GetDirectories(DocumentsFolder(root)).Where(d => Path.GetFileName(d) != "_incoming").ToArray()
            : [];

    private static string[] IncomingFiles(string root)
    {
        var incoming = Path.Combine(DocumentsFolder(root), "_incoming");
        return Directory.Exists(incoming) ? Directory.GetFiles(incoming) : [];
    }

    [Fact]
    public async Task A_text_file_is_copied_hashed_extracted_and_saved()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, repository) = Create(db, dir.FullPath);
        var content = "Hello\nfrom a text file";

        var document = await importer.ImportAsync("notes.txt", Open(content));

        Assert.Equal("notes.txt", document.DisplayName);
        Assert.Equal(DBValues.DocumentType.Txt, document.FileType);
        Assert.Equal(DBValues.DocumentStatus.Extracted, document.Status);
        Assert.Equal(Encoding.UTF8.GetByteCount(content), document.SizeBytes);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))), document.ContentHash);
        Assert.Equal(content.Length, document.CharCount);
        Assert.Null(document.PageCount);

        Assert.Equal($"documents/{document.Id}/original.txt", document.OriginalPath);
        Assert.Equal($"documents/{document.Id}/text.txt", document.TextPath);
        Assert.Equal(content, await File.ReadAllTextAsync(Path.Combine(dir.FullPath, document.TextPath!)));
        Assert.True(File.Exists(Path.Combine(dir.FullPath, document.OriginalPath)));
        var saved = await repository.GetByIdAsync(document.Id);
        Assert.NotNull(saved);
        Assert.Equal(document.Id, saved!.Id);
        Assert.Equal(document.ContentHash, saved.ContentHash);
        Assert.Equal(document.TextPath, saved.TextPath);
        Assert.Empty(IncomingFiles(dir.FullPath));
    }

    [Fact]
    public async Task A_markdown_file_is_kept_as_written()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, _) = Create(db, dir.FullPath);
        var markdown = "# Title\n\n- one\n- two\n";

        var document = await importer.ImportAsync("README.md", Open(markdown));

        Assert.Equal(DBValues.DocumentType.MarkDown, document.FileType);
        Assert.Equal(markdown, await File.ReadAllTextAsync(Path.Combine(dir.FullPath, document.TextPath!)));
    }

    [Fact]
    public async Task An_image_is_imported_with_its_extracted_text()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, repository) = Create(db, dir.FullPath);
        var imageBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };

        var document = await importer.ImportAsync("photo.png", Open(imageBytes));

        Assert.Equal(DBValues.DocumentType.Png, document.FileType);
        Assert.Equal(1, document.PageCount);
        Assert.Equal("Text recognized from the image.", await File.ReadAllTextAsync(Path.Combine(dir.FullPath, document.TextPath!)));
        Assert.True(File.Exists(Path.Combine(dir.FullPath, document.OriginalPath)));
        Assert.NotNull(await repository.GetByIdAsync(document.Id));
    }

    [Fact]
    public async Task A_pdf_is_imported_with_its_page_count()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, _) = Create(db, dir.FullPath);

        var document = await importer.ImportAsync("paper.pdf", Open(PdfTextExtractorTests.BuildPdf("Alpha", "Beta")));

        Assert.Equal(DBValues.DocumentType.Pdf, document.FileType);
        Assert.Equal(2, document.PageCount);
        Assert.Contains("Alpha", await File.ReadAllTextAsync(Path.Combine(dir.FullPath, document.TextPath!)));
    }

    [Fact]
    public async Task The_same_content_under_another_name_is_a_duplicate_and_leaves_nothing_behind()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, _) = Create(db, dir.FullPath);
        await importer.ImportAsync("first.txt", Open("same content"));

        var error = await Assert.ThrowsAsync<DocumentImportException>(
            () => importer.ImportAsync("copy-of-first.txt", Open("same content")));

        Assert.Equal(DocumentImportError.Duplicate, error.Error);
        Assert.Contains("first.txt", error.Message);
        Assert.Equal(1, db.Count("documents"));
        Assert.Single(DocumentFolders(dir.FullPath));
        Assert.Empty(IncomingFiles(dir.FullPath));
    }

    [Fact]
    public async Task Concurrent_identical_imports_on_one_importer_create_one_document_and_clean_up_the_duplicate()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, _) = Create(db, dir.FullPath);

        var results = await Task.WhenAll(
            CaptureImportAsync(importer.ImportAsync("first.txt", Open("same bytes"))),
            CaptureImportAsync(importer.ImportAsync("second.txt", Open("same bytes"))));

        Assert.Single(results, result => result.Document is not null);
        var duplicate = Assert.Single(results, result => result.Error is not null).Error!;
        Assert.Equal(DocumentImportError.Duplicate, duplicate.Error);
        Assert.Equal(1, db.Count("documents"));
        Assert.Single(DocumentFolders(dir.FullPath));
        Assert.Empty(IncomingFiles(dir.FullPath));
        Assert.Empty(Directory.GetFiles(Path.Combine(DocumentsFolder(dir.FullPath), "_incoming"), "*.tmp"));
    }

    [Fact]
    public async Task Concurrent_identical_imports_from_separate_importers_are_resolved_by_the_unique_constraint()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var realRepository = new DocumentRepository(db.Factory);
        var barrierRepository = new BarrierDocumentRepository(realRepository);
        var options = new DocumentStorageOptions(dir.FullPath);
        var extractors = new IDocumentTextExtractor[] { new PlainTextExtractor(DBValues.DocumentType.Txt) };
        var firstImporter = new DocumentImporter(barrierRepository, options, extractors);
        var secondImporter = new DocumentImporter(barrierRepository, options, extractors);

        var results = await Task.WhenAll(
            CaptureImportAsync(firstImporter.ImportAsync("first.txt", Open("same bytes"))),
            CaptureImportAsync(secondImporter.ImportAsync("second.txt", Open("same bytes"))));

        Assert.Single(results, result => result.Document is not null);
        var duplicate = Assert.Single(results, result => result.Error is not null).Error!;
        Assert.Equal(DocumentImportError.Duplicate, duplicate.Error);
        Assert.Equal(1, db.Count("documents"));
        Assert.Single(DocumentFolders(dir.FullPath));
        Assert.Empty(IncomingFiles(dir.FullPath));
        Assert.Empty(Directory.GetFiles(Path.Combine(DocumentsFolder(dir.FullPath), "_incoming"), "*.tmp"));
    }

    [Fact]
    public async Task Concurrent_different_documents_on_one_importer_are_both_kept()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, _) = Create(db, dir.FullPath);

        var documents = await Task.WhenAll(
            importer.ImportAsync("a.txt", Open("content a")),
            importer.ImportAsync("b.txt", Open("content b")));

        Assert.Equal(2, documents.Length);
        Assert.Equal(2, db.Count("documents"));
        Assert.Equal(2, DocumentFolders(dir.FullPath).Length);
        Assert.Empty(IncomingFiles(dir.FullPath));
    }

    private static async Task<ImportOutcome> CaptureImportAsync(Task<ImportedDocument> import)
    {
        try
        {
            return new ImportOutcome(await import, null);
        }
        catch (DocumentImportException ex)
        {
            return new ImportOutcome(null, ex);
        }
    }

    private sealed record ImportOutcome(ImportedDocument? Document, DocumentImportException? Error);

    private sealed class BarrierDocumentRepository : IDocumentRepository
    {
        private readonly IDocumentRepository _inner;
        private readonly TaskCompletionSource _bothChecked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _checkCount;

        public BarrierDocumentRepository(IDocumentRepository inner)
        {
            _inner = inner;
        }

        public Task AddAsync(ImportedDocument document, CancellationToken cancellationToken = default) =>
            _inner.AddAsync(document, cancellationToken);

        public Task<ImportedDocument?> GetByIdAsync(string id, CancellationToken cancellationToken = default) =>
            _inner.GetByIdAsync(id, cancellationToken);

        public async Task<ImportedDocument?> GetByHashAsync(string contentHash, CancellationToken cancellationToken = default)
        {
            var existing = await _inner.GetByHashAsync(contentHash, cancellationToken);
            if (Interlocked.Increment(ref _checkCount) == 2)
            {
                _bothChecked.TrySetResult();
            }

            await _bothChecked.Task.WaitAsync(cancellationToken);
            return existing;
        }

        public Task<IReadOnlyList<ImportedDocument>> ListAsync(CancellationToken cancellationToken = default) =>
            _inner.ListAsync(cancellationToken);

        public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
            _inner.DeleteAsync(id, cancellationToken);
    }

    [Fact]
    public async Task Unsupported_files_are_rejected_before_anything_is_stored()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, _) = Create(db, dir.FullPath);

        var error = await Assert.ThrowsAsync<DocumentImportException>(
            () => importer.ImportAsync("photo.webp", Open("data")));

        Assert.Equal(DocumentImportError.UnsupportedType, error.Error);
        Assert.Equal(0, db.Count("documents"));
        Assert.Empty(DocumentFolders(dir.FullPath));
    }

    [Fact]
    public async Task An_empty_file_is_rejected()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, _) = Create(db, dir.FullPath);

        var error = await Assert.ThrowsAsync<DocumentImportException>(
            () => importer.ImportAsync("empty.txt", Open(Array.Empty<byte>())));

        Assert.Equal(DocumentImportError.Empty, error.Error);
        Assert.Equal(0, db.Count("documents"));
        Assert.Empty(IncomingFiles(dir.FullPath));
    }

    [Fact]
    public async Task A_file_over_the_size_limit_is_rejected_and_leaves_nothing_behind()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, _) = Create(db, dir.FullPath, maxTextBytes: 10);

        var error = await Assert.ThrowsAsync<DocumentImportException>(
            () => importer.ImportAsync("big.txt", Open("this is more than ten bytes")));

        Assert.Equal(DocumentImportError.TooLarge, error.Error);
        Assert.Equal(0, db.Count("documents"));
        Assert.Empty(IncomingFiles(dir.FullPath));
    }

    [Fact]
    public async Task A_corrupted_pdf_leaves_no_files_and_no_database_row()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, _) = Create(db, dir.FullPath);

        var error = await Assert.ThrowsAsync<DocumentImportException>(
            () => importer.ImportAsync("broken.pdf", Open("%PDF-1.4 this is not really a pdf")));

        // Depending on how damaged the file is, the PDF reader reports it as unreadable or as having no text.
        Assert.True(error.Error is DocumentImportError.Unreadable or DocumentImportError.NoText);
        Assert.Equal(0, db.Count("documents"));
        Assert.Empty(DocumentFolders(dir.FullPath));
        Assert.Empty(IncomingFiles(dir.FullPath));
    }

    [Fact]
    public async Task A_cancelled_import_stores_nothing()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, _, _) = Create(db, dir.FullPath);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => importer.ImportAsync("a.txt", Open("content"), null, cts.Token));

        Assert.Equal(0, db.Count("documents"));
        Assert.Empty(DocumentFolders(dir.FullPath));
    }

    [Fact]
    public async Task Deleting_a_document_removes_its_row_and_files_and_allows_reimport()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, manager, repository) = Create(db, dir.FullPath);
        var document = await importer.ImportAsync("a.txt", Open("content"));

        Assert.True(await manager.DeleteAsync(document.Id));

        Assert.Null(await repository.GetByIdAsync(document.Id));
        Assert.Empty(DocumentFolders(dir.FullPath));
        Assert.False(await manager.DeleteAsync(document.Id));

        await importer.ImportAsync("a-again.txt", Open("content"));
        Assert.Equal(1, db.Count("documents"));
    }

    [Fact]
    public async Task The_preview_returns_the_start_of_the_text_and_marks_pdf_page_breaks()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, manager, _) = Create(db, dir.FullPath);
        var text = await importer.ImportAsync("long.txt", Open("0123456789ABCDEFGHIJ"));
        var pdf = await importer.ImportAsync("two.pdf", Open(PdfTextExtractorTests.BuildPdf("First", "Second")));

        Assert.Equal("0123456789", await manager.ReadPreviewAsync(text, 10));
        var pdfPreview = await manager.ReadPreviewAsync(pdf, 1000);
        Assert.DoesNotContain('\f', pdfPreview!);
        Assert.Contains("Second", pdfPreview);
    }

    [Fact]
    public async Task The_preview_is_null_when_the_text_file_is_missing()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, manager, _) = Create(db, dir.FullPath);
        var document = await importer.ImportAsync("a.txt", Open("content"));
        File.Delete(Path.Combine(dir.FullPath, document.TextPath!));

        Assert.Null(await manager.ReadPreviewAsync(document, 100));
    }

    private sealed class TestImageTextExtractor(string fileType) : IDocumentTextExtractor
    {
        public string FileType { get; } = fileType;

        public async Task<ExtractionResult> ExtractAsync(
            string originalPath,
            TextWriter output,
            IProgress<double>? progress,
            CancellationToken cancellationToken)
        {
            const string recognizedText = "Text recognized from the image.";
            cancellationToken.ThrowIfCancellationRequested();
            await output.WriteAsync(recognizedText.AsMemory(), cancellationToken);
            progress?.Report(1);
            return new ExtractionResult(recognizedText.Length, 1);
        }
    }

    [Fact]
    public async Task Storage_size_counts_the_stored_files()
    {
        using var db = new TestDatabase();
        using var dir = new TempDirectory();
        var (importer, manager, _) = Create(db, dir.FullPath);
        Assert.Equal(0, await manager.GetStorageBytesAsync());

        await importer.ImportAsync("a.txt", Open("content"));

        Assert.True(await manager.GetStorageBytesAsync() >= 2 * "content".Length);
    }
}
