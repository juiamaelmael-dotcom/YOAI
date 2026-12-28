namespace OfflineAIAssistant.Data;

public sealed record Migration(int Version, string Name, string Sql);