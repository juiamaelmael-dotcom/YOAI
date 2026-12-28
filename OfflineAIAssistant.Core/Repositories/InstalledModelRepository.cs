using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public sealed class InstalledModelRepository : RepositoryBase, IInstalledModelRepository
{
    private const string Columns =
        "id, license_id, name, display_name, model_type, format, quantization, parameter_count, context_length, " +
        "file_name, relative_path, size_bytes, downloaded_bytes, sha256, source_url, status, is_default, " +
        "installed_at, last_used_at, created_at";

    public InstalledModelRepository(IDbConnectionFactory factory) : base(factory)
    {
    }

    public Task AddAsync(InstalledModel model, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            using var command = connection.Command(
                $@"INSERT INTO installed_models ({Columns})
                   VALUES ($id, $license, $name, $display, $type, $format, $quant, $params, $context,
                           $file, $path, $size, $downloaded, $sha, $source, $status, $default,
                           $installed, $lastUsed, $created)",
                ("$id", model.Id),
                ("$license", model.LicenseId),
                ("$name", model.Name),
                ("$display", model.DisplayName),
                ("$type", model.ModelType),
                ("$format", model.Format),
                ("$quant", model.Quantization),
                ("$params", model.ParameterCount),
                ("$context", model.ContextLength),
                ("$file", model.FileName),
                ("$path", model.RelativePath),
                ("$size", model.SizeBytes),
                ("$downloaded", model.DownloadedBytes),
                ("$sha", model.Sha256),
                ("$source", model.SourceUrl),
                ("$status", model.Status),
                ("$default", model.IsDefault),
                ("$installed", model.InstalledAt),
                ("$lastUsed", model.LastUsedAt),
                ("$created", model.CreatedAt));
            command.ExecuteNonQuery();
        }, cancellationToken);

    public Task<InstalledModel?> GetByIdAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync<InstalledModel?>(connection =>
        {
            using var command = connection.Command($"SELECT {Columns} FROM installed_models WHERE id = $id", ("$id", id));
            using var reader = command.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }, cancellationToken);

    public Task<IReadOnlyList<InstalledModel>> ListAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<InstalledModel>>(connection =>
        {
            using var command = connection.Command($"SELECT {Columns} FROM installed_models ORDER BY created_at, id");
            using var reader = command.ExecuteReader();
            var items = new List<InstalledModel>();
            while (reader.Read())
            {
                items.Add(Map(reader));
            }

            return items;
        }, cancellationToken);

    public Task<bool> UpdateStatusAsync(string id, string status, long downloadedBytes, CancellationToken cancellationToken = default) =>
        RunAsync<bool>(connection =>
        {
            using var command = connection.Command(
                @"UPDATE installed_models
                  SET status = $status,
                      downloaded_bytes = $downloaded,
                      installed_at = CASE WHEN $status = 'installed' THEN COALESCE(installed_at, $now) ELSE installed_at END
                  WHERE id = $id",
                ("$id", id),
                ("$status", status),
                ("$downloaded", downloadedBytes),
                ("$now", DbTime.Now()));
            return command.ExecuteNonQuery() > 0;
        }, cancellationToken);

    public Task<bool> SetChecksumAsync(string id, string sha256, CancellationToken cancellationToken = default) =>
        RunAsync<bool>(connection =>
        {
            using var command = connection.Command(
                "UPDATE installed_models SET sha256 = $sha WHERE id = $id",
                ("$id", id),
                ("$sha", sha256));
            return command.ExecuteNonQuery() > 0;
        }, cancellationToken);

    public Task<bool> SetDefaultAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync<bool>(connection =>
        {
            using var transaction = connection.BeginTransaction();

            string? modelType;
            using (var read = transaction.Command("SELECT model_type FROM installed_models WHERE id = $id", ("$id", id)))
            {
                modelType = read.ExecuteScalar() as string;
            }

            if (modelType is null)
            {
                return false;
            }

            using (var clear = transaction.Command(
                "UPDATE installed_models SET is_default = 0 WHERE model_type = $type AND is_default = 1",
                ("$type", modelType)))
            {
                clear.ExecuteNonQuery();
            }

            using (var set = transaction.Command("UPDATE installed_models SET is_default = 1 WHERE id = $id", ("$id", id)))
            {
                set.ExecuteNonQuery();
            }

            transaction.Commit();
            return true;
        }, cancellationToken);

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync<bool>(connection =>
        {
            using var command = connection.Command("DELETE FROM installed_models WHERE id = $id", ("$id", id));
            return command.ExecuteNonQuery() > 0;
        }, cancellationToken);

    private static InstalledModel Map(SqliteDataReader r) => new(
        r.Str("id"),
        r.Str("license_id"),
        r.Str("name"),
        r.Str("display_name"),
        r.Str("model_type"),
        r.Str("format"),
        r.StrOrNull("quantization"),
        r.LongOrNull("parameter_count"),
        r.IntOrNull("context_length"),
        r.Str("file_name"),
        r.Str("relative_path"),
        r.Long("size_bytes"),
        r.Long("downloaded_bytes"),
        r.StrOrNull("sha256"),
        r.StrOrNull("source_url"),
        r.Str("status"),
        r.Bool("is_default"),
        r.TimeOrNull("installed_at"),
        r.TimeOrNull("last_used_at"),
        r.Time("created_at"));
}
