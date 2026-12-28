namespace OfflineAIAssistant.Models;

public sealed record InstalledModel(
    string Id,
    string LicenseId,
    string Name,
    string DisplayName,
    string ModelType,
    string Format,
    string? Quantization,
    long? ParameterCount,
    int? ContextLength,
    string FileName,
    string RelativePath,
    long SizeBytes,
    long DownloadedBytes,
    string? Sha256,
    string? SourceUrl,
    string Status,
    bool IsDefault,
    DateTimeOffset? InstalledAt,
    DateTimeOffset? LastUsedAt,
    DateTimeOffset CreatedAt);