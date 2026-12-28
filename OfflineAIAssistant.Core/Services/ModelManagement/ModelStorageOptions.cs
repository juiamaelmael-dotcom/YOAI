namespace OfflineAIAssistant.Services.ModelManagement;

/// <summary>RootDirectory is the app's private data folder; models go in its "models" subfolder.</summary>
public sealed record ModelStorageOptions(string RootDirectory);
