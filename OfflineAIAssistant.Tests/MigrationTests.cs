using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Data;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class MigrationTests
{
    /// <summary>The newest version the app ships. Tests use this instead of a fixed number, so adding a migration does not break them.</summary>
    private static int LatestVersion => EmbeddedMigrations.Load()[^1].Version;

    [Fact]
    public void Embedded_migrations_are_found_and_start_at_version_one()
    {
        var migrations = EmbeddedMigrations.Load();

        Assert.NotEmpty(migrations);
        Assert.Equal(1, migrations[0].Version);
    }

    [Fact]
    public async Task Running_migrations_again_is_safe_and_keeps_data()
    {
        using var db = new TestDatabase();
        db.InsertLicense("lic");

        await new DatabaseMigrator(db.Factory).MigrateAsync();

        var info = await new DatabaseDiagnosticsService(db.Factory).RunAsync();
        Assert.Equal(LatestVersion, info.SchemaVersion);
        Assert.Equal(1, db.Count("licenses"));
    }

    [Fact]
    public async Task A_fresh_database_is_not_backed_up()
    {
        using var db = new TestDatabase();

        await Task.CompletedTask;

        Assert.Empty(Directory.GetFiles(db.Directory_, "*.backup-v*"));
    }

    [Fact]
    public async Task Upgrading_applies_only_new_migrations_and_creates_a_backup()
    {
        using var db = new TestDatabase();   // already at the latest version
        db.InsertLicense("lic");
        var latest = LatestVersion;

        var upgraded = EmbeddedMigrations.Load()
            .Append(new Migration(latest + 1, "add_extra", "CREATE TABLE extra_table (id TEXT PRIMARY KEY);"))
            .ToList();

        await new DatabaseMigrator(db.Factory, upgraded).MigrateAsync();

        var info = await new DatabaseDiagnosticsService(db.Factory).RunAsync();
        Assert.Equal(latest + 1, info.SchemaVersion);
        Assert.Contains("extra_table", info.Tables);
        Assert.Equal(1, db.Count("licenses"));   // existing data survived

        // The backup holds the database as it was before the upgrade.
        var backupPath = DatabaseMigrator.GetBackupPath(db.DatabasePath, latest);
        Assert.True(File.Exists(backupPath));

        using var backup = new SqliteConnection($"Data Source={backupPath};Pooling=False");
        backup.Open();
        using var command = backup.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM licenses";
        Assert.Equal(1L, command.ExecuteScalar());
    }

    [Fact]
    public async Task Upgrading_a_version_one_database_adds_the_chunks_table_and_keeps_the_data()
    {
        using var db = new TestDatabase(migrate: false);

        // Build the database exactly as version 1 shipped, with a document in it.
        var versionOne = EmbeddedMigrations.Load().Where(m => m.Version == 1).ToList();
        await new DatabaseMigrator(db.Factory, versionOne).MigrateAsync();
        db.InsertDocument("doc1", new string('a', 64));
        Assert.Equal(0L, db.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE name = 'document_chunks'"));

        await new DatabaseMigrator(db.Factory).MigrateAsync();

        Assert.Equal(1L, db.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE name = 'document_chunks'"));
        Assert.Equal(1L, db.Count("documents"));
        Assert.True(File.Exists(DatabaseMigrator.GetBackupPath(db.DatabasePath, 1)));
    }

    [Fact]
    public async Task Upgrading_a_version_three_database_keeps_documents_and_chunks_and_allows_images()
    {
        using var db = new TestDatabase(migrate: false);
        var versionThree = EmbeddedMigrations.Load().Take(3).ToList();
        await new DatabaseMigrator(db.Factory, versionThree).MigrateAsync();
        db.InsertDocument("old-doc", new string('a', 64));
        db.Execute(
            "INSERT INTO document_chunks (id, document_id, chunk_index, content, char_start, char_end) VALUES ('old-chunk', 'old-doc', 0, 'kept text', 0, 9)");

        await new DatabaseMigrator(db.Factory).MigrateAsync();

        db.Execute(
            "INSERT INTO documents (id, display_name, file_type, size_bytes, content_hash, original_path) VALUES ('jpg-doc', 'photo.jpg', 'jpg', 12, $hash, 'documents/jpg/original.jpg')",
            ("$hash", new string('b', 64)));
        db.Execute(
            "INSERT INTO documents (id, display_name, file_type, size_bytes, content_hash, original_path) VALUES ('png-doc', 'scan.png', 'png', 12, $hash, 'documents/png/original.png')",
            ("$hash", new string('c', 64)));

        Assert.Equal(3L, db.Count("documents"));
        Assert.Equal(1L, db.Count("document_chunks"));
        Assert.Equal("kept text", db.Scalar("SELECT content FROM document_chunks WHERE id = 'old-chunk'"));
        Assert.Equal(1L, db.Scalar("SELECT COUNT(*) FROM documents WHERE file_type = 'jpg'"));
        Assert.Equal(1L, db.Scalar("SELECT COUNT(*) FROM documents WHERE file_type = 'png'"));
        Assert.True(File.Exists(DatabaseMigrator.GetBackupPath(db.DatabasePath, 3)));
    }

    [Fact]
    public async Task A_failing_migration_rolls_back_and_keeps_the_previous_version()
    {
        using var db = new TestDatabase(migrate: false);
        var latest = LatestVersion;

        var migrations = EmbeddedMigrations.Load()
            .Append(new Migration(latest + 1, "good", "CREATE TABLE good_table (id TEXT);"))
            .Append(new Migration(latest + 2, "bad", "CREATE TABLE half_done (id TEXT); THIS IS NOT VALID SQL;"))
            .ToList();

        var exception = await Assert.ThrowsAsync<MigrationException>(
            () => new DatabaseMigrator(db.Factory, migrations).MigrateAsync());

        Assert.Equal(latest + 2, exception.Version);

        var info = await new DatabaseDiagnosticsService(db.Factory).RunAsync();
        Assert.Equal(latest + 1, info.SchemaVersion);
        Assert.Contains("good_table", info.Tables);
        Assert.DoesNotContain("half_done", info.Tables);   // the half-finished migration left nothing behind
    }

    [Fact]
    public async Task A_database_newer_than_the_app_is_rejected()
    {
        using var db = new TestDatabase();
        db.Execute("PRAGMA user_version = 99;");

        var exception = await Assert.ThrowsAsync<MigrationException>(
            () => new DatabaseMigrator(db.Factory).MigrateAsync());

        Assert.Equal(99, exception.Version);
    }

    [Fact]
    public void Gaps_in_migration_versions_are_rejected()
    {
        using var db = new TestDatabase(migrate: false);
        var withGap = new List<Migration>
        {
            new(1, "first", "CREATE TABLE a (id TEXT);"),
            new(3, "third", "CREATE TABLE c (id TEXT);")
        };

        Assert.Throws<ArgumentException>(() => new DatabaseMigrator(db.Factory, withGap));
    }
}
