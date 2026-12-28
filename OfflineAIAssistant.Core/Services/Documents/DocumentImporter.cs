using System.Security.Cryptography;
using System.Text;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;

namespace OfflineAIAssistant.Services.Documents;

/// <summary>
/// Folder layout (everything is private to the app):
///   documents/_incoming/&lt;id&gt;.tmp      a file being copied (deleted if anything goes wrong)
///   documents/&lt;id&gt;/original.&lt;type&gt;  the file exactly as the user picked it
///   documents/&lt;id&gt;/text.txt            the extracted text (UTF-8)
/// The database stores the metadata and the SHA-256 hash; the text itself stays in the file.
/// </summary>
public sealed class DocumentImporter : IDocumentImporter
{
    internal const string RootFolder = "documents";
    internal const string IncomingFolder = "_incoming";
    internal const string TextFileName = "text.txt";

    private const int BufferSize = 81920;
    private const int MaxDisplayNameLength = 120;

    private readonly IDocumentRepository _repository;
    private readonly DocumentStorageOptions _options;
    private readonly Dictionary<string, IDocumentTextExtractor> _extractors;
    private readonly SemaphoreSlim _gate = new(1, 1);   // one import at a time

    public DocumentImporter(
        IDocumentRepository repository,
        DocumentStorageOptions options,
        IEnumerable<IDocumentTextExtractor> extractors)
    {
        _repository = repository;
        _options = options;
        _extractors = extractors.ToDictionary(extractor => extractor.FileType);
    }

    private string DocumentsRoot => Path.Combine(_options.RootDirectory, RootFolder);

    public async Task<ImportedDocument> ImportAsync(
        string fileName,
        Func<Task<Stream>> openRead,
        IProgress<ImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var displayName = CleanName(fileName);
        if (!DocumentFormats.TryGetFileType(displayName, out var fileType) ||
            !_extractors.TryGetValue(fileType, out var extractor))
        {
            throw new DocumentImportException(
                DocumentImportError.UnsupportedType,
                $"\"{displayName}\" is not a supported file. Choose TXT, Markdown (.md), PDF, JPEG or PNG.");
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var id = Guid.NewGuid().ToString("N");
            var incoming = Path.Combine(DocumentsRoot, IncomingFolder);
            var tempPath = Path.Combine(incoming, id + ".tmp");
            var folder = Path.Combine(DocumentsRoot, id);

            try
            {
                Directory.CreateDirectory(incoming);

                // 1. Copy the picked file into private storage and hash it on the way.
                progress?.Report(new ImportProgress("Copying and checking the file...", 0));
                long size;
                string hash;
                await using (var source = await openRead())
                {
                    var limit = DocumentFormats.MaxBytes(fileType, _options);
                    if (source.CanSeek && source.Length > limit)
                    {
                        throw TooLarge(fileType, limit);
                    }

                    (size, hash) = await CopyAndHashAsync(source, tempPath, limit, fileType, progress, cancellationToken);
                }

                // 2. Duplicate check (same bytes = same document, whatever the file is called).
                var existing = await _repository.GetByHashAsync(hash, cancellationToken);
                if (existing is not null)
                {
                    throw new DocumentImportException(
                        DocumentImportError.Duplicate,
                        $"This file was already imported as \"{existing.DisplayName}\".");
                }

                // 3. Move it to its permanent place.
                Directory.CreateDirectory(folder);
                var originalPath = Path.Combine(folder, "original." + fileType);
                File.Move(tempPath, originalPath);

                // 4. Extract the text straight into a file.
                var textPath = Path.Combine(folder, TextFileName);
                ExtractionResult result;
                var extractionProgress = progress is null
                    ? null
                    : new Progress<double>(fraction =>
                        progress.Report(new ImportProgress("Reading the text...", 0.2 + 0.7 * fraction)));

                await using (var writer = new StreamWriter(textPath, append: false, new UTF8Encoding(false), BufferSize))
                {
                    result = await extractor.ExtractAsync(originalPath, writer, extractionProgress, cancellationToken);
                    await writer.FlushAsync(cancellationToken);
                }

                // 5. Save the metadata. The UNIQUE constraint is the safety net if two imports of the same file ever race.
                progress?.Report(new ImportProgress("Saving...", 0.95));
                var document = new ImportedDocument(
                    Id: id,
                    DisplayName: displayName,
                    FileType: fileType,
                    SizeBytes: size,
                    ContentHash: hash,
                    OriginalPath: $"{RootFolder}/{id}/original.{fileType}",
                    TextPath: $"{RootFolder}/{id}/{TextFileName}",
                    CharCount: result.CharCount,
                    PageCount: result.PageCount,
                    Status: DBValues.DocumentStatus.Extracted,
                    ErrorMessage: null,
                    ImportedAt: DbTime.Now());

                try
                {
                    await _repository.AddAsync(document, cancellationToken);
                }
                catch (DuplicateDocumentException ex)
                {
                    throw new DocumentImportException(DocumentImportError.Duplicate, ex.Message, ex);
                }

                progress?.Report(new ImportProgress("Done", 1));
                return document;
            }
            catch
            {
                CleanUp(tempPath, folder);
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task<(long Size, string Hash)> CopyAndHashAsync(
        Stream source,
        string destination,
        long limit,
        string fileType,
        IProgress<ImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        await using var target = new FileStream(
            destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        var buffer = new byte[BufferSize];
        var knownLength = source.CanSeek ? source.Length : 0;
        long total = 0;
        int read;

        while ((read = await source.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
        {
            total += read;
            if (total > limit)
            {
                throw TooLarge(fileType, limit);
            }

            hash.AppendData(buffer, 0, read);
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);

            if (knownLength > 0)
            {
                progress?.Report(new ImportProgress("Copying and checking the file...", 0.2 * total / knownLength));
            }
        }

        if (total == 0)
        {
            throw new DocumentImportException(DocumentImportError.Empty, "This file is empty.");
        }

        return (total, Convert.ToHexString(hash.GetHashAndReset()));
    }

    private static DocumentImportException TooLarge(string fileType, long limit) =>
        new(
            DocumentImportError.TooLarge,
            $"This file is too large. {DocumentDisplay.TypeLabel(fileType)} files can be at most {ByteSizeFormatter.Format(limit)}.");

    private static string CleanName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Trim());
        if (string.IsNullOrWhiteSpace(name))
        {
            return "document";
        }

        if (name.Length > MaxDisplayNameLength)
        {
            var extension = Path.GetExtension(name);
            var stem = name[..(MaxDisplayNameLength - extension.Length)];
            name = stem + extension;
        }

        return name;
    }

    private static void CleanUp(string tempPath, string folder)
    {
        try
        {
            File.Delete(tempPath);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover file must not hide the real error. It stays in the app's private folder.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
