using Microsoft.Data.Sqlite;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Repositories;

public sealed class LicenseRepository : RepositoryBase, ILicenseRepository
{
    private const string Columns =
        "id, name, spdx_id, license_url, commercial_use, attribution_required, terms_summary, verified_at, created_at";

    public LicenseRepository(IDbConnectionFactory factory) : base(factory)
    {
    }

    public Task AddAsync(License license, CancellationToken cancellationToken = default) =>
        RunAsync(connection =>
        {
            using var command = connection.Command(
                $"INSERT INTO licenses ({Columns}) VALUES ($id, $name, $spdx, $url, $commercial, $attribution, $terms, $verified, $created)",
                ("$id", license.Id),
                ("$name", license.Name),
                ("$spdx", license.SpdxId),
                ("$url", license.LicenseUrl),
                ("$commercial", license.CommercialUse),
                ("$attribution", license.AttributionRequired),
                ("$terms", license.TermsSummary),
                ("$verified", license.VerifiedAt),
                ("$created", license.CreatedAt));
            command.ExecuteNonQuery();
        }, cancellationToken);

    public Task<License?> GetByIdAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync<License?>(connection =>
        {
            using var command = connection.Command($"SELECT {Columns} FROM licenses WHERE id = $id", ("$id", id));
            using var reader = command.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }, cancellationToken);

    public Task<IReadOnlyList<License>> ListAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<License>>(connection =>
        {
            using var command = connection.Command($"SELECT {Columns} FROM licenses ORDER BY name");
            using var reader = command.ExecuteReader();
            var items = new List<License>();
            while (reader.Read())
            {
                items.Add(Map(reader));
            }

            return items;
        }, cancellationToken);

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        RunAsync<bool>(connection =>
        {
            using var command = connection.Command("DELETE FROM licenses WHERE id = $id", ("$id", id));
            return command.ExecuteNonQuery() > 0;
        }, cancellationToken);

    private static License Map(SqliteDataReader r) => new(
        r.Str("id"),
        r.Str("name"),
        r.StrOrNull("spdx_id"),
        r.StrOrNull("license_url"),
        r.Str("commercial_use"),
        r.Bool("attribution_required"),
        r.StrOrNull("terms_summary"),
        r.TimeOrNull("verified_at"),
        r.Time("created_at"));
}
