namespace OfflineAIAssistant.Models;

public sealed record StorageSummary(
    long ModelBytes,
    long PartialDownloadBytes,
    long DatabaseBytes,
    long? FreeBytes,
    long? TotalBytes);
