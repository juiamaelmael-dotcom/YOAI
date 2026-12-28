namespace OfflineAIAssistant.Services.Documents;

/// <summary>
/// RootDirectory is the app's private data folder; imported documents go in its "documents" subfolder.
/// The size limits protect a phone from a huge file filling the storage or the memory.
/// </summary>
public sealed record DocumentStorageOptions(
    string RootDirectory,
    long MaxTextBytes = DocumentFormats.DefaultMaxTextBytes,
    long MaxPdfBytes = DocumentFormats.DefaultMaxPdfBytes,
    long MaxImageBytes = DocumentFormats.DefaultMaxImageBytes);
