using System.Text;

namespace OfflineAIAssistant.Services.Documents;

/// <summary>Extractor for TXT and Markdown files. Markdown is kept as plain text exactly as written.</summary>
public sealed class PlainTextExtractor : IDocumentTextExtractor
{
    public PlainTextExtractor(string fileType)
    {
        FileType = fileType;
    }

    public string FileType { get; }

    public async Task<ExtractionResult> ExtractAsync(
        string originalPath,
        TextWriter output,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(originalPath, cancellationToken);

        // Line endings are unified so later steps (chunking, search) only deal with "\n".
        var text = Decode(bytes).Replace("\r\n", "\n").Replace('\r', '\n');
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new DocumentImportException(DocumentImportError.Empty, "This file contains no text.");
        }

        await output.WriteAsync(text.AsMemory(), cancellationToken);
        progress?.Report(1.0);
        return new ExtractionResult(text.Length, null);
    }

    private static string Decode(byte[] bytes)
    {
        // UTF-16 files start with a byte order mark and contain zero bytes, so check them before the binary test.
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        // Real text files do not contain zero bytes. This catches renamed images, zip files and so on.
        if (Array.IndexOf(bytes, (byte)0) >= 0)
        {
            throw new DocumentImportException(
                DocumentImportError.Unreadable,
                "This file does not look like a text file.");
        }

        var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;

        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(bytes, start, bytes.Length - start);
        }
        catch (DecoderFallbackException)
        {
            // Older files are often Windows-1252 or Latin-1. Latin-1 reads every byte, so this never fails.
            return Encoding.Latin1.GetString(bytes, start, bytes.Length - start);
        }
    }
}
