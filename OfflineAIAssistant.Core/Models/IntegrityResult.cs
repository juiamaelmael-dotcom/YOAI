namespace OfflineAIAssistant.Models;

public sealed record IntegrityResult(IntegrityOutcome Outcome, string? ExpectedSha256, string? ActualSha256);
