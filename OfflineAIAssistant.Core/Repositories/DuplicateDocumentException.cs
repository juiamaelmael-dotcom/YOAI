namespace OfflineAIAssistant.Repositories;

/// <summary>Thrown when a document with the same SHA-256 content hash was already imported.</summary>
public sealed class DuplicateDocumentException : Exception
{
    public DuplicateDocumentException(string contentHash, Exception? inner = null)
        : base("This document has already been imported.", inner)
    {
        ContentHash = contentHash;
    }

    public string ContentHash { get; }
}
