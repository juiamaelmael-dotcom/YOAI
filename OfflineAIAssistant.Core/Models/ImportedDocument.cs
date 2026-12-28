namespace OfflineAIAssistant.Models;

public sealed record ImportedDocument(
    string Id,
    string DisplayName,
    string FileType,
    long SizeBytes,
    string ContentHash,
    string OriginalPath,
    string? TextPath,
    long? CharCount,
    int? PageCount,
    string Status,
    string? ErrorMessage,
    DateTimeOffset ImportedAt);