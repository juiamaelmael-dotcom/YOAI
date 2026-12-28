using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Documents;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class DocumentDisplayTests
{
    private static ImportedDocument Document(string type, int? pages, long? chars) => new(
        "id", "name", type, 2048, new string('A', 64), "documents/id/original", "documents/id/text.txt",
        chars, pages, DBValues.DocumentStatus.Extracted, null, DateTimeOffset.UtcNow);

    [Theory]
    [InlineData(DBValues.DocumentType.Txt, "TXT")]
    [InlineData(DBValues.DocumentType.MarkDown, "Markdown")]
    [InlineData(DBValues.DocumentType.Pdf, "PDF")]
    public void Type_labels_are_readable(string type, string expected)
    {
        Assert.Equal(expected, DocumentDisplay.TypeLabel(type));
    }

    [Theory]
    [InlineData(1L, "1 byte")]
    [InlineData(512L, "512 bytes")]
    [InlineData(2048L, "2 KiB")]
    [InlineData(5L * 1024 * 1024, "5 MiB")]
    public void Sizes_use_binary_units(long bytes, string expected)
    {
        Assert.Equal(expected, DocumentDisplay.FormatSize(bytes));
    }

    [Fact]
    public void Summary_mentions_pages_only_for_formats_that_have_them()
    {
        var pdf = DocumentDisplay.Summary(Document(DBValues.DocumentType.Pdf, 3, 100));
        var one = DocumentDisplay.Summary(Document(DBValues.DocumentType.Pdf, 1, 100));
        var txt = DocumentDisplay.Summary(Document(DBValues.DocumentType.Txt, null, 100));

        Assert.Contains("PDF", pdf);
        Assert.Contains("3 pages", pdf);
        Assert.Contains("1 page", one);
        Assert.DoesNotContain("pages", one);
        Assert.DoesNotContain("page", txt);
    }
}
