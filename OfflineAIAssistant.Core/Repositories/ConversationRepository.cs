using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public sealed class ConversationRepository : RepositoryBase, IConversationRepository
{
    private const string Columns = "id, title, model_id, created_at, updated_at";

    public ConversationRepository(IDbConnectionFactory factory) : base(factory)
    {
    }

    public Task AddAsync(Conversation conversation, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            using var command = connection.Command(
                $"INSERT INTO conversations ({Columns}) VALUES ($id, $title, $model, $created, $updated)",
                ("$id", conversation.Id),
                ("$title", conversation.Title),
                ("$model", conversation.ModelId),
                ("$created", conversation.CreatedAt),
                ("$updated", conversation.UpdatedAt));
            command.ExecuteNonQuery();
        }, cancellationToken);

    public Task<Conversation?> GetByIdAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync<Conversation?>(connection =>
        {
            using var command = connection.Command($"SELECT {Columns} FROM conversations WHERE id = $id", ("$id", id));
            using var reader = command.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }, cancellationToken);

    public Task<IReadOnlyList<Conversation>> ListAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<Conversation>>(connection =>
        {
            using var command = connection.Command($"SELECT {Columns} FROM conversations ORDER BY updated_at DESC, id");
            using var reader = command.ExecuteReader();
            var items = new List<Conversation>();
            while (reader.Read())
            {
                items.Add(Map(reader));
            }

            return items;
        }, cancellationToken);

    public Task<bool> RenameAsync(string id, string title, CancellationToken cancellationToken = default) =>
        RunAsync<bool>(connection =>
        {
            using var command = connection.Command(
                "UPDATE conversations SET title = $title, updated_at = $now WHERE id = $id",
                ("$id", id),
                ("$title", title),
                ("$now", DbTime.Now()));
            return command.ExecuteNonQuery() > 0;
        }, cancellationToken);

    public Task<bool> SetModelAsync(string id, string? modelId, CancellationToken cancellationToken = default) =>
        RunAsync<bool>(connection =>
        {
            using var command = connection.Command(
                "UPDATE conversations SET model_id = $model, updated_at = $now WHERE id = $id",
                ("$id", id),
                ("$model", modelId),
                ("$now", DbTime.Now()));
            return command.ExecuteNonQuery() > 0;
        }, cancellationToken);

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync<bool>(connection =>
        {
            using var command = connection.Command("DELETE FROM conversations WHERE id = $id", ("$id", id));
            return command.ExecuteNonQuery() > 0;
        }, cancellationToken);

    private static Conversation Map(SqliteDataReader r) => new(
        r.Str("id"),
        r.Str("title"),
        r.StrOrNull("model_id"),
        r.Time("created_at"),
        r.Time("updated_at"));
}
