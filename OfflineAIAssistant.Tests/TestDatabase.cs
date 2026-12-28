using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Data;
using Xunit;

namespace OfflineAIAssistant.Tests;

/// <summary>A throw-away SQLite file in the temp folder, migrated to the latest schema.</summary>
public sealed class TestDatabase : IDisposable
{
    private readonly string _directory;

    public TestDatabase(bool migrate = true)
    {
        _directory = Path.Combine(Path.GetTempPath(), "offlineai-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        DatabasePath = Path.Combine(_directory, "test.db");
        Factory = new SqliteConnectionFactory(DatabasePath);

        if (migrate)
        {
            new DatabaseMigrator(Factory).MigrateAsync().GetAwaiter().GetResult();
        }
    }

    public string DatabasePath { get; }
    public string Directory_ => _directory;
    public SqliteConnectionFactory Factory { get; }

    public SqliteConnection Open() => Factory.OpenConnection();

    public void Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        command.ExecuteNonQuery();
    }

    public object? Scalar(string sql, params (string Name, object? Value)[] parameters)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command.ExecuteScalar();
    }

    public long Count(string table) => Convert.ToInt64(Scalar($"SELECT COUNT(*) FROM {table}"));

    public List<string> QueryStrings(string sql)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var results = new List<string>();
        while (reader.Read())
        {
            results.Add(reader.GetString(0));
        }

        return results;
    }

    // ----- Minimal valid rows, inserted with raw SQL -----

    public void InsertLicense(string id, string? name = null) =>
        Execute("INSERT INTO licenses (id, name) VALUES ($id, $name)", ("$id", id), ("$name", name ?? "license-" + id));

    public void InsertModel(string id, string licenseId, string? relativePath = null, string modelType = "chat", bool isDefault = false) =>
        Execute(
            @"INSERT INTO installed_models (id, license_id, name, display_name, model_type, file_name, relative_path, size_bytes, is_default)
              VALUES ($id, $license, $name, $display, $type, $file, $path, 1000, $default)",
            ("$id", id),
            ("$license", licenseId),
            ("$name", "model-" + id),
            ("$display", "Model " + id),
            ("$type", modelType),
            ("$file", id + ".bin"),
            ("$path", relativePath ?? "models/" + id + ".bin"),
            ("$default", isDefault ? 1 : 0));

    public void InsertConversation(string id, string? modelId = null) =>
        Execute("INSERT INTO conversations (id, model_id) VALUES ($id, $model)", ("$id", id), ("$model", modelId));

    public void InsertMessage(string id, string conversationId, int seq, string? modelId = null, string? snapshot = null) =>
        Execute(
            @"INSERT INTO messages (id, conversation_id, seq, role, content, model_id, model_name_snapshot)
              VALUES ($id, $conversation, $seq, 'user', 'hello', $model, $snapshot)",
            ("$id", id),
            ("$conversation", conversationId),
            ("$seq", seq),
            ("$model", modelId),
            ("$snapshot", snapshot));

    public void InsertDocument(string id, string hash) =>
        Execute(
            @"INSERT INTO documents (id, display_name, file_type, size_bytes, content_hash, original_path)
              VALUES ($id, $name, 'txt', 10, $hash, $path)",
            ("$id", id),
            ("$name", id + ".txt"),
            ("$hash", hash),
            ("$path", "documents/" + id + ".txt"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            System.IO.Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // Temp files are cleaned by the OS eventually; a leftover must not fail a test.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>SQLite's extended result codes for constraint failures.</summary>
public static class SqliteCodes
{
    public const int Check = 275;
    public const int ForeignKey = 787;
    public const int ForeignKeyRestrict = 1811;
    public const int NotNull = 1299;
    public const int PrimaryKey = 1555;
    public const int Unique = 2067;

    public static void AssertFails(int expectedCode, Action action)
    {
        var exception = Assert.Throws<SqliteException>(action);
        Assert.Equal(expectedCode, exception.SqliteExtendedErrorCode);
    }
}
