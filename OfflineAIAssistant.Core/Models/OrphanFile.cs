namespace OfflineAIAssistant.Models;

/// <summary>A file in the models folder that no database record refers to.</summary>
public sealed record OrphanFile(string FilePath, long SizeBytes);
