namespace OfflineAIAssistant.Services.Documents;

/// <summary>
/// Uses Android's system file picker, so the app needs no storage permission:
/// the user hands over exactly the files they choose.
/// </summary>
public sealed class DocumentFilePicker : IDocumentFilePicker
{
    // "application/octet-stream" is included because some phones label .md files that way.
    // Files of the wrong kind are rejected with a clear message after they are chosen.
    private static readonly FilePickerFileType DocumentTypes = new(
        new Dictionary<DevicePlatform, IEnumerable<string>>
        {
            [DevicePlatform.Android] = new[]
            {
                "text/plain",
                "text/markdown",
                "text/x-markdown",
                "application/pdf",
                "image/jpeg",
                "image/png",
                "application/octet-stream",
            },
        });

    public async Task<IReadOnlyList<PickedDocument>> PickAsync()
    {
        var results = await FilePicker.Default.PickMultipleAsync(new PickOptions
        {
            PickerTitle = "Choose documents (TXT, Markdown, PDF, JPEG, PNG)",
            FileTypes = DocumentTypes,
        });

        return results?.Select(result => new PickedDocument(result.FileName, () => result.OpenReadAsync())).ToList()
               ?? new List<PickedDocument>();
    }
}
