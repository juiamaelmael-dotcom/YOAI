namespace OfflineAIAssistant.Services.Documents;

public enum DocumentImportError
{
    UnsupportedType,
    TooLarge,
    Empty,
    NoText,
    Unreadable,
    Duplicate,
}

/// <summary>An import that cannot succeed. The message is written for the user and can be shown as it is.</summary>
public sealed class DocumentImportException : Exception
{
    public DocumentImportException(DocumentImportError error, string message, Exception? inner = null)
        : base(message, inner)
    {
        Error = error;
    }

    public DocumentImportError Error { get; }
}
