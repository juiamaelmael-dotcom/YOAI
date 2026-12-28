using Android.Gms.Extensions;
using Android.Graphics;
using Android.Media;
using OfflineAIAssistant.Models;
using Xamarin.Google.MLKit.Vision.Common;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Latin;

namespace OfflineAIAssistant.Services.Documents;

/// <summary>Reads text from a downsampled photo with the bundled, on-device Latin recognizer.</summary>
public sealed class ImageTextExtractor(string fileType) : IDocumentTextExtractor
{
    private const int MaxBitmapDimension = 2048;

    public string FileType { get; } = fileType;

    public async Task<ExtractionResult> ExtractAsync(
        string originalPath,
        TextWriter output,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(0.05);

        try
        {
            using var bitmap = await Task.Run(() => DecodeScaledBitmap(originalPath), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var rotation = ReadRotationDegrees(originalPath);
            using var image = InputImage.FromBitmap(bitmap, rotation);
            using var recognizer = TextRecognition.GetClient(TextRecognizerOptions.DefaultOptions);
            using var result = await recognizer.Process(image).AsAsync<Text>();

            cancellationToken.ThrowIfCancellationRequested();
            var recognizedText = result.GetText().Trim();
            if (string.IsNullOrWhiteSpace(recognizedText))
            {
                throw new DocumentImportException(
                    DocumentImportError.NoText,
                    "No readable text was found in this image. Try a sharper, well-lit photo with the text facing upright.");
            }

            await output.WriteAsync(recognizedText.AsMemory(), cancellationToken);
            progress?.Report(1);
            return new ExtractionResult(recognizedText.Length, 1);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (DocumentImportException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new DocumentImportException(
                DocumentImportError.Unreadable,
                "YOAI could not read this image. Check that it is a supported JPEG or PNG and try a clearer image.",
                ex);
        }
    }

    private static Bitmap DecodeScaledBitmap(string path)
    {
        using var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        _ = BitmapFactory.DecodeFile(path, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0)
        {
            throw new DocumentImportException(DocumentImportError.Unreadable, "This image could not be opened.");
        }

        var sampleSize = 1;
        while (Math.Max(bounds.OutWidth / sampleSize, bounds.OutHeight / sampleSize) > MaxBitmapDimension)
        {
            sampleSize *= 2;
        }

        using var options = new BitmapFactory.Options { InSampleSize = sampleSize };
        return BitmapFactory.DecodeFile(path, options)
            ?? throw new DocumentImportException(DocumentImportError.Unreadable, "This image could not be decoded.");
    }

    private static int ReadRotationDegrees(string path)
    {
        using var exif = new ExifInterface(path);
        return exif.GetAttributeInt("Orientation", 1) switch
        {
            3 => 180,
            6 => 90,
            8 => 270,
            _ => 0,
        };
    }
}
