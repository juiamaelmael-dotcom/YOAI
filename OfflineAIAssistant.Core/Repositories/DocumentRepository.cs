using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public sealed class DocumentRepository : RepositoryBase, IDocumentRepository
{
    private const int UniqueConstraintCode = 2067;   // SQLITE_CONSTRAINT_UNIQUE

    private const string Columns =
        "id, display_name, file_type, size_bytes, content_hash, original_path, text_path, char_count, page_count, status, error_message, imported_at";

    public DocumentRepository(IDbConnectionFactory factory) : base(factory)
    {
    }

    public Task AddAsync(ImportedDocument document, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            try
            {
                using var command = connection.Command(
                    $@"INSERT INTO documents ({Columns})
                       VALUES ($id, $name, $type, $size, $hash, $original, $text, $chars, $pages, $status, $error, $imported)",
                    ("$id", document.Id),
                    ("$name", document.DisplayName),
                    ("$type", document.FileType),
                    ("$size", document.SizeBytes),
                    ("$hash", document.ContentHash),
                    ("$original", document.OriginalPath),
                    ("$text", document.TextPath),
                    ("$chars", document.CharCount),
                    ("$pages", document.PageCount),
                    ("$status", document.Status),
                    ("$error", document.ErrorMessage),
                    ("$imported", document.ImportedAt));
                command.ExecuteNonQuery();
            }
            catch (SqliteException ex) when (IsDuplicateHash(ex))
            {
                throw new DuplicateDocumentException(document.ContentHash, ex);
            }
        }, cancellationToken);

    public Task<ImportedDocument?> GetByIdAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync<ImportedDocument?>(connection =>
        {
            using var command = connection.Command($"SELECT {Columns} FROM documents WHERE id = $id", ("$id", id));
            using var reader = command.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }, cancellationToken);

    public Task<ImportedDocument?> GetByHashAsync(string contentHash, CancellationToken cancellationToken = default) =>
        RunAsync<ImportedDocument?>(connection =>
        {
            using var command = connection.Command(
                $"SELECT {Columns} FROM documents WHERE content_hash = $hash",
                ("$hash", contentHash));
            using var reader = command.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }, cancellationToken);

    public Task<IReadOnlyList<ImportedDocument>> ListAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<ImportedDocument>>(connection =>
        {
            using var command = connection.Command($"SELECT {Columns} FROM documents ORDER BY imported_at DESC, id");
            using var reader = command.ExecuteReader();
            var items = new List<ImportedDocument>();
            while (reader.Read())
            {
                items.Add(Map(reader));
            }

            return items;
        }, cancellationToken);

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync<bool>(connection =>
        {
            using var command = connection.Command("DELETE FROM documents WHERE id = $id", ("$id", id));
            return command.ExecuteNonQuery() > 0;
        }, cancellationToken);

    private static bool IsDuplicateHash(SqliteException ex) =>
        ex.SqliteExtendedErrorCode == UniqueConstraintCode &&
        ex.Message.Contains("documents.content_hash", StringComparison.Ordinal);

    private static ImportedDocument Map(SqliteDataReader r) => new(
        r.Str("id"),
        r.Str("display_name"),
        r.Str("file_type"),
        r.Long("size_bytes"),
        r.Str("content_hash"),
        r.Str("original_path"),
        r.StrOrNull("text_path"),
        r.LongOrNull("char_count"),
        r.IntOrNull("page_count"),
        r.Str("status"),
        r.StrOrNull("error_message"),
        r.Time("imported_at"));
}
