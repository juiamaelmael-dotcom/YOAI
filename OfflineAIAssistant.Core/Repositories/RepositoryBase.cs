using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Data;

namespace OfflineAIAssistant.Repositories;

/// <summary>
/// Runs each database operation on a background thread with its own short-lived connection.
/// (Microsoft.Data.Sqlite's "async" methods are not truly asynchronous, so we move the work off
/// the calling thread ourselves, as agreed at gate 3.)
/// </summary>
public abstract class RepositoryBase
{
    private readonly IDbConnectionFactory _factory;

    protected RepositoryBase(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    protected Task<T> RunAsync<T>(Func<SqliteConnection, T> work, CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            using var connection = _factory.OpenConnection();
            return work(connection);
        }, cancellationToken);

    protected Task RunAsync(Action<SqliteConnection> work, CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            using var connection = _factory.OpenConnection();
            work(connection);
        }, cancellationToken);
}
