namespace OfflineAIAssistant.Models;

public sealed record License(
    string Id,
    string Name,
    string? SpdxId,
    string? LicenseUrl,
    string CommercialUse,
    bool AttributionRequired,
    string? TermsSummary,
    DateTimeOffset? VerifiedAt,
    DateTimeOffset CreatedAt);