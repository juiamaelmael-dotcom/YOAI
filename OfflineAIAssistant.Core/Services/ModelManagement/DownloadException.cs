namespace OfflineAIAssistant.Services.ModelManagement;

/// <summary>A download problem with a message that is safe to show to the user.</summary>
public sealed class DownloadException : Exception
{
    public DownloadException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}
