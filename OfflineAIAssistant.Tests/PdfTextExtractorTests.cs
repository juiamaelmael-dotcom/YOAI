using System.Text;
using OfflineAIAssistant.Services.Documents;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class PdfTextExtractorTests
{
    /// <summary>Builds a small valid PDF with one page per text. An empty text gives a blank page.</summary>
    internal static byte[] BuildPdf(params string[] pageTexts)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);

        foreach (var text in pageTexts)
        {
            var page = builder.AddPage(PageSize.A4);
            if (text.Length > 0)
            {
                page.AddText(text, 12, new PdfPoint(25, 700), font);
            }
        }

        return builder.Build();
    }

    private static async Task<(string Text, ExtractionResult Result)> ExtractAsync(byte[] pdf)
    {
        using var dir = new TempDirectory();
        var path = dir.Combine("input.pdf");
        await File.WriteAllBytesAsync(path, pdf);

        var output = new StringWriter();
        var result = await new PdfTextExtractor().ExtractAsync(path, output, null, CancellationToken.None);
        return (output.ToString(), result);
    }

    [Fact]
    public async Task Text_of_a_single_page_pdf_is_extracted()
    {
        var (text, result) = await ExtractAsync(BuildPdf("Hello offline world"));

        Assert.Contains("Hello", text);
        Assert.Contains("world", text);
        Assert.Equal(1, result.PageCount);
        Assert.Equal(text.Length, result.CharCount);
    }

    [Fact]
    public async Task Pages_are_separated_by_a_form_feed_and_counted()
    {
        var (text, result) = await ExtractAsync(BuildPdf("First page", "Second page"));

        Assert.Equal(2, result.PageCount);
        var pages = text.Split(PdfTextExtractor.PageSeparator);
        Assert.Equal(2, pages.Length);
        Assert.Contains("First", pages[0]);
        Assert.Contains("Second", pages[1]);
    }

    [Fact]
    public async Task A_pdf_without_any_text_is_rejected_with_a_clear_reason()
    {
        var error = await Assert.ThrowsAsync<DocumentImportException>(() => ExtractAsync(BuildPdf(string.Empty)));

        Assert.Equal(DocumentImportError.NoText, error.Error);
    }

    [Fact]
    public async Task A_file_that_is_not_a_pdf_is_reported_as_unreadable()
    {
        var error = await Assert.ThrowsAsync<DocumentImportException>(
            () => ExtractAsync(Encoding.UTF8.GetBytes("this is not a pdf at all")));

        Assert.Equal(DocumentImportError.Unreadable, error.Error);
    }

    [Fact]
    public async Task Cancelling_stops_the_extraction()
    {
        using var dir = new TempDirectory();
        var path = dir.Combine("input.pdf");
        await File.WriteAllBytesAsync(path, BuildPdf("One", "Two", "Three"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new PdfTextExtractor().ExtractAsync(path, new StringWriter(), null, cts.Token));
    }
}
