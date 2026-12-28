using Microsoft.Data.Sqlite;

namespace OfflineAIAssistant.Data;

/// <summary>
/// Brings the database file up to the latest schema version.
/// The current version is kept in SQLite's built-in "user_version" number.
/// </summary>
public sealed class DatabaseMigrator
{
    private readonly IDbConnectionFactory _factory;
    private readonly IReadOnlyList<Migration> _migrations;

    public DatabaseMigrator(IDbConnectionFactory factory)
        : this(factory, EmbeddedMigrations.Load())
    {
    }

    /// <summary>Lets tests supply their own list of migrations.</summary>
    public DatabaseMigrator(IDbConnectionFactory factory, IReadOnlyList<Migration> migrations)
    {
        _factory = factory;
        _migrations = migrations.OrderBy(m => m.Version).ToList();
        ValidateVersions(_migrations);
    }

    public static string GetBackupPath(string databasePath, int version) =>
        $"{databasePath}.backup-v{version}";

    public Task MigrateAsync(CancellationToken cancellationToken = default) =>
        Task.Run(Migrate, cancellationToken);

    private void Migrate()
    {
        using var connection = _factory.OpenConnection();

        // WAL mode is stored inside the database file, so it only needs setting once.
        using (var wal = connection.Command("PRAGMA journal_mode = WAL;"))
        {
            wal.ExecuteScalar();
        }

        var current = GetUserVersion(connection);
        var latest = _migrations.Count == 0 ? 0 : _migrations[^1].Version;

        if (current > latest)
        {
            throw new MigrationException(
                current,
                $"The database is at version {current}, which is newer than this app supports (version {latest}). Update the app.");
        }

        var pending = _migrations.Where(m => m.Version > current).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        // A brand-new database (version 0) has nothing worth backing up.
        if (current > 0)
        {
            Backup(connection, current);
        }

        foreach (var migration in pending)
        {
            Apply(connection, migration);
        }

        VerifyForeignKeys(connection);
    }

    private static void Apply(SqliteConnection connection, Migration migration)
    {
        // The whole migration is one transaction: if anything fails, nothing is kept.
        using var transaction = connection.BeginTransaction();
        try
        {
            using (var script = transaction.Command(migration.Sql))
            {
                script.ExecuteNonQuery();
            }

            using (var setVersion = transaction.Command($"PRAGMA user_version = {migration.Version};"))
            {
                setVersion.ExecuteNonQuery();
            }

            transaction.Commit();
        }
        catch (Exception ex)
        {
            throw new MigrationException(
                migration.Version,
                $"Migration {migration.Version} ({migration.Name}) failed and was rolled back. The database stays at the previous version.",
                ex);
        }
    }

    private void Backup(SqliteConnection source, int version)
    {
        var backupPath = GetBackupPath(_factory.DatabasePath, version);

        try
        {
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = backupPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ToString();

            using var destination = new SqliteConnection(connectionString);
            destination.Open();
            source.BackupDatabase(destination);
        }
        catch (Exception ex)
        {
            throw new MigrationException(
                version,
                "Could not back up the database before migrating, so the migration was not attempted.",
                ex);
        }
    }

    private static void VerifyForeignKeys(SqliteConnection connection)
    {
        using var command = connection.Command("PRAGMA foreign_key_check;");
        using var reader = command.ExecuteReader();
        if (reader.Read())
        {
            throw new MigrationException(0, "The database contains rows that break foreign-key rules after migration.");
        }
    }

    private static int GetUserVersion(SqliteConnection connection)
    {
        using var command = connection.Command("PRAGMA user_version;");
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static void ValidateVersions(IReadOnlyList<Migration> migrations)
    {
        for (var i = 0; i < migrations.Count; i++)
        {
            if (migrations[i].Version != i + 1)
            {
                throw new ArgumentException(
                    $"Migration versions must be 1, 2, 3... with no gaps or duplicates. Found version {migrations[i].Version} at position {i + 1}.");
            }
        }
    }
}