namespace OfflineAIAssistant.Models;

/// <param name="ContextSize">How many tokens of conversation the model can hold.</param>
/// <param name="Threads">CPU threads to use, or null for the engine's own choice.</param>
public sealed record ModelLoadOptions(int ContextSize = 2048, int? Threads = null);
