using System.Text;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;

namespace OfflineAIAssistant.Services.Documents;

public sealed class DocumentManager : IDocumentManager
{
    private readonly IDocumentRepository _repository;
    private readonly DocumentStorageOptions _options;

    public DocumentManager(IDocumentRepository repository, DocumentStorageOptions options)
    {
        _repository = repository;
        _options = options;
    }

    private string DocumentsRoot => Path.Combine(_options.RootDirectory, DocumentImporter.RootFolder);

    public Task<IReadOnlyList<ImportedDocument>> ListAsync(CancellationToken cancellationToken = default) =>
        _repository.ListAsync(cancellationToken);

    public async Task<string?> ReadPreviewAsync(
        ImportedDocument document,
        int maxChars,
        CancellationToken cancellationToken = default)
    {
        if (document.TextPath is null)
        {
            return null;
        }

        var path = Resolve(document.TextPath);
        if (!File.Exists(path))
        {
            return null;
        }

        using var reader = new StreamReader(path, Encoding.UTF8);
        var buffer = new char[maxChars];
        var read = await reader.ReadBlockAsync(buffer.AsMemory(), cancellationToken);

        // PDF pages are separated by a form feed in the stored text. Show a blank line instead.
        return new string(buffer, 0, read).Replace("\f", "\n\n");
    }

    public async Task<string?> ReadTextAsync(ImportedDocument document, CancellationToken cancellationToken = default)
    {
        if (document.TextPath is null)
        {
            return null;
        }

        var path = Resolve(document.TextPath);
        return File.Exists(path) ? await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken) : null;
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        // Database first: a row never points at missing files. If deleting the files fails, only an unused folder is left.
        var removed = await _repository.DeleteAsync(id, cancellationToken);

        var folder = Path.Combine(DocumentsRoot, id);
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return removed;
    }

    public Task<long> GetStorageBytesAsync(CancellationToken cancellationToken = default) =>
        Task.Run(
            () => Directory.Exists(DocumentsRoot)
                ? new DirectoryInfo(DocumentsRoot).EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length)
                : 0L,
            cancellationToken);

    /// <summary>Turns a stored relative path into a full path and makes sure it stays inside the app's folder.</summary>
    private string Resolve(string relativePath)
    {
        var root = Path.GetFullPath(_options.RootDirectory) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(_options.RootDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The stored document path points outside the app folder.");
        }

        return full;
    }
}
