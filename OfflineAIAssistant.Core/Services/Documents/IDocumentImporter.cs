namespace OfflineAIAssistant.Services.Documents;

/// <summary>Reports what the importer is doing. Fraction goes from 0 to 1 for the whole import of one file.</summary>
public sealed record ImportProgress(string Text, double Fraction);

public interface IDocumentImporter
{
    /// <summary>
    /// Imports one document: copies it into app-private storage, checks for duplicates, extracts the text and saves the metadata.
    /// If anything fails, nothing is left behind (no files and no database row).
    /// </summary>
    /// <exception cref="DocumentImportException">The file cannot be imported. The message can be shown to the user.</exception>
    Task<OfflineAIAssistant.Models.ImportedDocument> ImportAsync(
        string fileName,
        Func<Task<Stream>> openRead,
        IProgress<ImportProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
