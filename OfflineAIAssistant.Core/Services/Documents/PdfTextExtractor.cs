using OfflineAIAssistant.Models;
using UglyToad.PdfPig;

namespace OfflineAIAssistant.Services.Documents;

/// <summary>
/// Extracts the text of a PDF with PdfPig (managed code, Apache-2.0).
/// Pages are separated by a form feed character ('\f') so later steps can recover page numbers.
/// Scanned PDFs (pictures of pages) have no text layer and are rejected: OCR is not part of this app yet.
/// </summary>
public sealed class PdfTextExtractor : IDocumentTextExtractor
{
    public const char PageSeparator = '\f';

    public string FileType => DBValues.DocumentType.Pdf;

    public Task<ExtractionResult> ExtractAsync(
        string originalPath,
        TextWriter output,
        IProgress<double>? progress,
        CancellationToken cancellationToken) =>
        Task.Run(() => Extract(originalPath, output, progress, cancellationToken), cancellationToken);

    private static ExtractionResult Extract(
        string path,
        TextWriter output,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
            using var document = PdfDocument.Open(path);
            var pageCount = document.NumberOfPages;
            long chars = 0;
            var hasText = false;

            for (var number = 1; number <= pageCount; number++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var text = document.GetPage(number).Text;

                if (number > 1)
                {
                    output.Write(PageSeparator);
                    chars++;
                }

                output.Write(text);
                chars += text.Length;
                hasText |= !string.IsNullOrWhiteSpace(text);
                progress?.Report((double)number / pageCount);
            }

            if (!hasText)
            {
                throw new DocumentImportException(
                    DocumentImportError.NoText,
                    "This PDF has no readable text. It may be a scan made of pictures, which is not supported yet.");
            }

            return new ExtractionResult(chars, pageCount);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (DocumentImportException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new DocumentImportException(
                DocumentImportError.Unreadable,
                "This PDF could not be read. It may be damaged or protected by a password.",
                ex);
        }
    }
}
