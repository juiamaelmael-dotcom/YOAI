using OfflineAIAssistant.Helpers;

namespace OfflineAIAssistant.Services.ModelManagement;

public sealed class InsufficientStorageException : Exception
{
    public InsufficientStorageException(long requiredBytes, long availableBytes)
        : base($"Not enough free storage. About {ByteSizeFormatter.Format(requiredBytes)} is needed, but only {ByteSizeFormatter.Format(availableBytes)} is free.")
    {
        RequiredBytes = requiredBytes;
        AvailableBytes = availableBytes;
    }

    public long RequiredBytes { get; }
    public long AvailableBytes { get; }
}
