using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Documents;

/// <summary>Which files the app can import, decided by the file extension.</summary>
public static class DocumentFormats
{
    public const long DefaultMaxTextBytes = 5L * 1024 * 1024;
    public const long DefaultMaxPdfBytes = 25L * 1024 * 1024;
    public const long DefaultMaxImageBytes = 15L * 1024 * 1024;

    public static bool TryGetFileType(string? fileName, out string fileType)
    {
        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        switch (extension)
        {
            case ".txt":
                fileType = DBValues.DocumentType.Txt;
                return true;
            case ".md":
            case ".markdown":
                fileType = DBValues.DocumentType.MarkDown;
                return true;
            case ".pdf":
                fileType = DBValues.DocumentType.Pdf;
                return true;
            case ".jpg":
            case ".jpeg":
                fileType = DBValues.DocumentType.Jpeg;
                return true;
            case ".png":
                fileType = DBValues.DocumentType.Png;
                return true;
            default:
                fileType = string.Empty;
                return false;
        }
    }

    public static long MaxBytes(string fileType, DocumentStorageOptions options) => fileType switch
    {
        DBValues.DocumentType.Pdf => options.MaxPdfBytes,
        DBValues.DocumentType.Jpeg or DBValues.DocumentType.Png => options.MaxImageBytes,
        _ => options.MaxTextBytes,
    };
}
