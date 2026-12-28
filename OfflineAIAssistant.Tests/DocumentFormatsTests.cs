using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Documents;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class DocumentFormatsTests
{
    [Theory]
    [InlineData("notes.txt", DBValues.DocumentType.Txt)]
    [InlineData("README.MD", DBValues.DocumentType.MarkDown)]
    [InlineData("guide.markdown", DBValues.DocumentType.MarkDown)]
    [InlineData("Paper.PDF", DBValues.DocumentType.Pdf)]
    [InlineData("photo.JPG", DBValues.DocumentType.Jpeg)]
    [InlineData("photo.jpeg", DBValues.DocumentType.Jpeg)]
    [InlineData("diagram.PNG", DBValues.DocumentType.Png)]
    [InlineData("my.file.name.txt", DBValues.DocumentType.Txt)]
    public void Supported_extensions_are_recognised_in_any_case(string fileName, string expected)
    {
        Assert.True(DocumentFormats.TryGetFileType(fileName, out var type));
        Assert.Equal(expected, type);
    }

    [Theory]
    [InlineData("photo.webp")]
    [InlineData("model.gguf")]
    [InlineData("archive.zip")]
    [InlineData("noextension")]
    [InlineData("")]
    [InlineData(null)]
    public void Other_files_are_not_supported(string? fileName)
    {
        Assert.False(DocumentFormats.TryGetFileType(fileName, out _));
    }

    [Fact]
    public void Pdf_files_get_the_larger_size_limit()
    {
        var options = new DocumentStorageOptions("root");

        Assert.Equal(DocumentFormats.DefaultMaxPdfBytes, DocumentFormats.MaxBytes(DBValues.DocumentType.Pdf, options));
        Assert.Equal(DocumentFormats.DefaultMaxImageBytes, DocumentFormats.MaxBytes(DBValues.DocumentType.Jpeg, options));
        Assert.Equal(DocumentFormats.DefaultMaxImageBytes, DocumentFormats.MaxBytes(DBValues.DocumentType.Png, options));
        Assert.Equal(DocumentFormats.DefaultMaxTextBytes, DocumentFormats.MaxBytes(DBValues.DocumentType.Txt, options));
        Assert.Equal(DocumentFormats.DefaultMaxTextBytes, DocumentFormats.MaxBytes(DBValues.DocumentType.MarkDown, options));
    }
}
