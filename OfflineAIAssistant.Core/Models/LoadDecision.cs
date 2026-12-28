namespace OfflineAIAssistant.Models;

public sealed record LoadDecision(
    bool CanLoad,
    IReadOnlyList<string> BlockingReasons,
    IReadOnlyList<string> Warnings);
