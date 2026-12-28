namespace OfflineAIAssistant.Models;

public sealed record GenerationOptions(
    int MaxTokens = 512,
    string? SystemPrompt = null,
    IReadOnlyList<string>? StopSequences = null,
    PromptFormat? FormatOverride = null,
    bool FilterOutput = true);