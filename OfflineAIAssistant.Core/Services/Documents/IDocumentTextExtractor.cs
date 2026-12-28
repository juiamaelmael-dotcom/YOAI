namespace OfflineAIAssistant.Services.Documents;

/// <param name="CharCount">Number of characters written to the output.</param>
/// <param name="PageCount">Number of pages, or null for formats without pages.</param>
public sealed record ExtractionResult(long CharCount, int? PageCount);

/// <summary>Reads one kind of file and writes its text to a writer, so a large document never has to sit in memory as one string.</summary>
public interface IDocumentTextExtractor
{
    /// <summary>The file type this extractor handles (a DBValues.DocumentType value).</summary>
    string FileType { get; }

    /// <exception cref="DocumentImportException">The file is empty, has no readable text, or is damaged.</exception>
    Task<ExtractionResult> ExtractAsync(
        string originalPath,
        TextWriter output,
        IProgress<double>? progress,
        CancellationToken cancellationToken);
}
