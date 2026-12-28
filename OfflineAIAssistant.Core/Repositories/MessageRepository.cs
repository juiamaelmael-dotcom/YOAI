using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public sealed class MessageRepository : RepositoryBase, IMessageRepository
{
    private const string Columns =
        "id, conversation_id, seq, role, content, status, error_message, model_id, model_name_snapshot, token_count, created_at";

    public MessageRepository(IDbConnectionFactory factory) : base(factory)
    {
    }

    public Task<Message> AddAsync(NewMessage newMessage, CancellationToken cancellationToken = default) =>
        RunAsync<Message>(connection =>
        {
            using var transaction = connection.BeginTransaction();

            long seq;
            using (var seqCommand = transaction.Command(
                "SELECT COALESCE(MAX(seq), -1) + 1 FROM messages WHERE conversation_id = $conversation",
                ("$conversation", newMessage.ConversationId)))
            {
                seq = Convert.ToInt64(seqCommand.ExecuteScalar());
            }

            var now = DbTime.Now();
            var message = new Message(
                Id: Guid.NewGuid().ToString("N"),
                ConversationId: newMessage.ConversationId,
                Seq: (int)seq,
                Role: newMessage.Role,
                Content: newMessage.Content,
                Status: newMessage.Status,
                ErrorMessage: newMessage.ErrorMessage,
                ModelId: newMessage.ModelId,
                ModelNameSnapshot: newMessage.ModelNameSnapshot,
                TokenCount: newMessage.TokenCount,
                CreatedAt: now);

            using (var insert = transaction.Command(
                $@"INSERT INTO messages ({Columns})
                   VALUES ($id, $conversation, $seq, $role, $content, $status, $error, $model, $snapshot, $tokens, $created)",
                ("$id", message.Id),
                ("$conversation", message.ConversationId),
                ("$seq", message.Seq),
                ("$role", message.Role),
                ("$content", message.Content),
                ("$status", message.Status),
                ("$error", message.ErrorMessage),
                ("$model", message.ModelId),
                ("$snapshot", message.ModelNameSnapshot),
                ("$tokens", message.TokenCount),
                ("$created", message.CreatedAt)))
            {
                insert.ExecuteNonQuery();
            }

            using (var touch = transaction.Command(
                "UPDATE conversations SET updated_at = $now WHERE id = $conversation",
                ("$now", now),
                ("$conversation", message.ConversationId)))
            {
                touch.ExecuteNonQuery();
            }

            transaction.Commit();
            return message;
        }, cancellationToken);

    public Task<IReadOnlyList<Message>> ListByConversationAsync(string conversationId, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<Message>>(connection =>
        {
            using var command = connection.Command(
                $"SELECT {Columns} FROM messages WHERE conversation_id = $conversation ORDER BY seq",
                ("$conversation", conversationId));
            using var reader = command.ExecuteReader();
            var items = new List<Message>();
            while (reader.Read())
            {
                items.Add(Map(reader));
            }

            return items;
        }, cancellationToken);

    private static Message Map(SqliteDataReader r) => new(
        r.Str("id"),
        r.Str("conversation_id"),
        r.Int("seq"),
        r.Str("role"),
        r.Str("content"),
        r.Str("status"),
        r.StrOrNull("error_message"),
        r.StrOrNull("model_id"),
        r.StrOrNull("model_name_snapshot"),
        r.IntOrNull("token_count"),
        r.Time("created_at"));
}
