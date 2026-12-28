namespace OfflineAIAssistant.Services.ModelManagement;

/// <summary>A file the user chose. Its content is opened only when needed.</summary>
public sealed record PickedModelFile(string FileName, Func<Task<Stream>> OpenReadAsync);
