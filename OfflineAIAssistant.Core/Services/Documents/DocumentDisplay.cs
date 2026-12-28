using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Documents;

/// <summary>Short texts used by the document screens.</summary>
public static class DocumentDisplay
{
    public static string TypeLabel(string fileType) => fileType switch
    {
        DBValues.DocumentType.Txt => "TXT",
        DBValues.DocumentType.MarkDown => "Markdown",
        DBValues.DocumentType.Pdf => "PDF",
        DBValues.DocumentType.Jpeg => "JPEG image",
        DBValues.DocumentType.Png => "PNG image",
        _ => fileType.ToUpperInvariant(),
    };

    public static string FormatSize(long bytes)
    {
        const double kib = 1024d;
        const double mib = kib * 1024d;

        if (bytes == 1)
        {
            return "1 byte";
        }

        if (bytes < kib)
        {
            return $"{bytes} bytes";
        }

        return bytes < mib ? $"{bytes / kib:0.#} KiB" : $"{bytes / mib:0.#} MiB";
    }

    /// <summary>For example: "PDF · 2 MiB · 12 pages · 31,204 characters".</summary>
    public static string Summary(ImportedDocument document)
    {
        var parts = new List<string> { TypeLabel(document.FileType), FormatSize(document.SizeBytes) };

        if (document.PageCount is { } pages)
        {
            parts.Add(pages == 1 ? "1 page" : $"{pages} pages");
        }

        if (document.CharCount is { } chars)
        {
            parts.Add($"{chars:N0} characters");
        }

        return string.Join(" · ", parts);
    }
}
