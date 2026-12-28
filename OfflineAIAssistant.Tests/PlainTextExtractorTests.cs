using System.Text;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Documents;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class PlainTextExtractorTests
{
    private static async Task<(string Text, ExtractionResult Result)> ExtractAsync(byte[] bytes)
    {
        using var dir = new TempDirectory();
        var path = dir.Combine("input.txt");
        await File.WriteAllBytesAsync(path, bytes);

        var output = new StringWriter();
        var result = await new PlainTextExtractor(DBValues.DocumentType.Txt)
            .ExtractAsync(path, output, null, CancellationToken.None);
        return (output.ToString(), result);
    }

    [Fact]
    public async Task Utf8_text_is_read_and_counted()
    {
        var (text, result) = await ExtractAsync(Encoding.UTF8.GetBytes("Héllo wörld ✓"));

        Assert.Equal("Héllo wörld ✓", text);
        Assert.Equal(text.Length, result.CharCount);
        Assert.Null(result.PageCount);
    }

    [Fact]
    public async Task Utf8_byte_order_mark_is_removed()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("Hello")).ToArray();

        var (text, _) = await ExtractAsync(bytes);

        Assert.Equal("Hello", text);
    }

    [Fact]
    public async Task Windows_line_endings_become_plain_line_feeds()
    {
        var (text, _) = await ExtractAsync(Encoding.UTF8.GetBytes("one\r\ntwo\rthree\nfour"));

        Assert.Equal("one\ntwo\nthree\nfour", text);
    }

    [Fact]
    public async Task Old_single_byte_files_fall_back_to_latin1()
    {
        // 0xE9 is "é" in Latin-1 but an invalid byte sequence in UTF-8.
        var (text, _) = await ExtractAsync(new byte[] { 0x63, 0x61, 0x66, 0xE9 });

        Assert.Equal("café", text);
    }

    [Fact]
    public async Task Utf16_files_with_a_byte_order_mark_are_read()
    {
        var bytes = new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes("Hi there")).ToArray();

        var (text, _) = await ExtractAsync(bytes);

        Assert.Equal("Hi there", text);
    }

    [Fact]
    public async Task Binary_files_are_rejected()
    {
        var error = await Assert.ThrowsAsync<DocumentImportException>(
            () => ExtractAsync(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x00, 0x01, 0x02 }));

        Assert.Equal(DocumentImportError.Unreadable, error.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n\t  ")]
    public async Task Files_without_any_text_are_rejected(string content)
    {
        var error = await Assert.ThrowsAsync<DocumentImportException>(
            () => ExtractAsync(Encoding.UTF8.GetBytes(content)));

        Assert.Equal(DocumentImportError.Empty, error.Error);
    }
}
