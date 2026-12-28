namespace OfflineAIAssistant.Data;

/// <summary>Reads facts about the live database. Used by the About page and by tests.</summary>
public sealed class DatabaseDiagnosticsService
{
    private readonly IDbConnectionFactory _factory;

    public DatabaseDiagnosticsService(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public Task<DatabaseDiagnostics> RunAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            using var connection = _factory.OpenConnection();

            object? Scalar(string sql)
            {
                using var command = connection.Command(sql);
                return command.ExecuteScalar();
            }

            var sqliteVersion = Convert.ToString(Scalar("SELECT sqlite_version();")) ?? "unknown";
            var foreignKeys = Convert.ToInt64(Scalar("PRAGMA foreign_keys;")) == 1;
            var journalMode = Convert.ToString(Scalar("PRAGMA journal_mode;")) ?? "unknown";
            var schemaVersion = Convert.ToInt32(Scalar("PRAGMA user_version;"));

            var tables = new List<string>();
            using (var command = connection.Command(
                "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name;"))
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    tables.Add(reader.GetString(0));
                }
            }

            var violations = 0;
            using (var command = connection.Command("PRAGMA foreign_key_check;"))
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    violations++;
                }
            }

            return new DatabaseDiagnostics(sqliteVersion, foreignKeys, journalMode, schemaVersion, tables, violations);
        }, cancellationToken);
}