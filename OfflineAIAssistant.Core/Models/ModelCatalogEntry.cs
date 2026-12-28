namespace OfflineAIAssistant.Models;

/// <summary>One model the app offers to download. Values must come from verified sources.</summary>
/// <param name="ModelType">A DBValues.ModelType value: "chat" (the default) or "embedding" (used for document search).</param>
public sealed record ModelCatalogEntry(
    string Id,
    string Label,
    string DisplayName,
    string Description,
    string Quantization,
    string FileName,
    string DownloadUrl,
    long SizeBytes,
    string Sha256,
    string LicenseName,
    string LicenseUrl,
    string SourceName,
    PromptFormat PromptFormat = PromptFormat.ChatMlNoThink,
    string ModelType = DBValues.ModelType.Chat);
