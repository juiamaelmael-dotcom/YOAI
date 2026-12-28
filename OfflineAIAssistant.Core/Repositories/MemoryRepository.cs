using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public sealed class MemoryRepository : RepositoryBase, IMemoryRepository
{
    private const int UniqueConstraintCode = 2067;   // SQLITE_CONSTRAINT_UNIQUE

    private const string Columns = "id, scope, conversation_id, content, source, is_enabled, created_at, updated_at";

    private readonly TimeProvider _timeProvider;

    public MemoryRepository(IDbConnectionFactory factory, TimeProvider? timeProvider = null) : base(factory)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public Task<MemoryEntry> AddAsync(NewMemory memory, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            var now = _timeProvider.GetUtcNow();
            var id = Guid.NewGuid().ToString("N");

            try
            {
                using var command = connection.Command(
                    @"INSERT INTO memory_entries (id, scope, conversation_id, content, content_hash, source, is_enabled, created_at, updated_at)
                      VALUES ($id, $scope, $conversation, $content, $hash, $source, 1, $now, $now)",
                    ("$id", id),
                    ("$scope", memory.Scope),
                    ("$conversation", memory.ConversationId),
                    ("$content", memory.Content),
                    ("$hash", memory.ContentHash),
                    ("$source", memory.Source),
                    ("$now", now));
                command.ExecuteNonQuery();
            }
            catch (SqliteException ex) when (ex.SqliteExtendedErrorCode == UniqueConstraintCode)
            {
                throw new DuplicateMemoryException(ex);
            }

            return new MemoryEntry(id, memory.Scope, memory.ConversationId, memory.Content, memory.Source, true, now, now);
        }, cancellationToken);

    public Task<MemoryEntry?> GetAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync<MemoryEntry?>(connection =>
        {
            using var command = connection.Command($"SELECT {Columns} FROM memory_entries WHERE id = $id", ("$id", id));
            using var reader = command.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }, cancellationToken);

    public Task<IReadOnlyList<MemoryEntry>> ListAsync(string? conversationId, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<MemoryEntry>>(connection =>
        {
            using var command = connection.Command(
                $@"SELECT {Columns} FROM memory_entries
                   WHERE scope = 'global' OR conversation_id = $conversation
                   ORDER BY created_at, rowid",
                ("$conversation", conversationId));
            using var reader = command.ExecuteReader();

            var items = new List<MemoryEntry>();
            while (reader.Read())
            {
                items.Add(Map(reader));
            }

            return items;
        }, cancellationToken);

    public Task<bool> UpdateContentAsync(
        string id, string content, string contentHash, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            try
            {
                using var command = connection.Command(
                    "UPDATE memory_entries SET content = $content, content_hash = $hash, updated_at = $now WHERE id = $id",
                    ("$content", content),
                    ("$hash", contentHash),
                    ("$now", _timeProvider.GetUtcNow()),
                    ("$id", id));
                return command.ExecuteNonQuery() > 0;
            }
            catch (SqliteException ex) when (ex.SqliteExtendedErrorCode == UniqueConstraintCode)
            {
                throw new DuplicateMemoryException(ex);
            }
        }, cancellationToken);

    public Task<bool> SetEnabledAsync(string id, bool enabled, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            using var command = connection.Command(
                "UPDATE memory_entries SET is_enabled = $enabled, updated_at = $now WHERE id = $id",
                ("$enabled", enabled ? 1 : 0),
                ("$now", _timeProvider.GetUtcNow()),
                ("$id", id));
            return command.ExecuteNonQuery() > 0;
        }, cancellationToken);

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            using var command = connection.Command("DELETE FROM memory_entries WHERE id = $id", ("$id", id));
            return command.ExecuteNonQuery() > 0;
        }, cancellationToken);

    public Task<int> DeleteAllAsync(string scope, string? conversationId, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            using var command = scope == MemoryScope.Global
                ? connection.Command("DELETE FROM memory_entries WHERE scope = 'global'")
                : connection.Command(
                    "DELETE FROM memory_entries WHERE scope = 'conversation' AND conversation_id = $conversation",
                    ("$conversation", conversationId));
            return command.ExecuteNonQuery();
        }, cancellationToken);

    private static MemoryEntry Map(SqliteDataReader r) => new(
        r.Str("id"),
        r.Str("scope"),
        r.StrOrNull("conversation_id"),
        r.Str("content"),
        r.Str("source"),
        r.Bool("is_enabled"),
        r.Time("created_at"),
        r.Time("updated_at"));
}
