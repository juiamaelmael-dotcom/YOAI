namespace OfflineAIAssistant.Data;

public sealed record DatabaseDiagnostics(
    string SqliteVersion,
    bool ForeignKeysEnabled,
    string JournalMode,
    int SchemaVersion,
    IReadOnlyList<string> Tables,
    int ForeignKeyViolations);