using Microsoft.Data.Sqlite;

namespace OfflineAIAssistant.Data;

public interface IDbConnectionFactory
{
    string DatabasePath { get; }

    /// <summary>Opens a new connection with foreign keys enforced. The caller disposes it.</summary>
    SqliteConnection OpenConnection();
}