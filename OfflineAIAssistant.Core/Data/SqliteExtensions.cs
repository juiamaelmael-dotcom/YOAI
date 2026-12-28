using Microsoft.Data.Sqlite;

namespace OfflineAIAssistant.Data;

/// <summary>Small helpers that keep repository code short and always parameterized.</summary>
internal static class SqliteExtensions
{
    public static SqliteCommand Command(
        this SqliteConnection connection,
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        AddParameters(command, parameters);
        return command;
    }

    public static SqliteCommand Command(
        this SqliteTransaction transaction,
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        AddParameters(command, parameters);
        return command;
    }

    private static void AddParameters(SqliteCommand command, (string Name, object? Value)[] parameters)
    {
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, Normalize(value));
        }
    }

    private static object Normalize(object? value) => value switch
    {
        null => DBNull.Value,
        DateTimeOffset time => DbTime.ToDb(time),
        bool flag => flag ? 1 : 0,
        _ => value
    };

    // ----- Reading columns by name -----

    public static string Str(this SqliteDataReader reader, string column) =>
        reader.GetString(reader.GetOrdinal(column));

    public static string? StrOrNull(this SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    public static long Long(this SqliteDataReader reader, string column) =>
        reader.GetInt64(reader.GetOrdinal(column));

    public static long? LongOrNull(this SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);
    }

    public static int Int(this SqliteDataReader reader, string column) =>
        (int)reader.GetInt64(reader.GetOrdinal(column));

    public static int? IntOrNull(this SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : (int)reader.GetInt64(ordinal);
    }

    public static bool Bool(this SqliteDataReader reader, string column) =>
        reader.GetInt64(reader.GetOrdinal(column)) != 0;

    public static DateTimeOffset Time(this SqliteDataReader reader, string column) =>
        DbTime.FromDb(reader.GetString(reader.GetOrdinal(column)));

    public static DateTimeOffset? TimeOrNull(this SqliteDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : DbTime.FromDb(reader.GetString(ordinal));
    }
}