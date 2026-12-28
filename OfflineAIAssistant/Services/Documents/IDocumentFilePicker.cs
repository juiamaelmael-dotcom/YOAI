namespace OfflineAIAssistant.Services.Documents;

/// <summary>A file the user chose. Its content is opened only when needed.</summary>
public sealed record PickedDocument(string FileName, Func<Task<Stream>> OpenReadAsync);

public interface IDocumentFilePicker
{
    /// <summary>Opens the system file picker. Returns an empty list if the user cancels.</summary>
    Task<IReadOnlyList<PickedDocument>> PickAsync();
}
