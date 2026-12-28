using System.Security.Cryptography;
using System.Text;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using DbValues = OfflineAIAssistant.Models.DBValues;

namespace OfflineAIAssistant.Tests;

/// <summary>Adds installed-model rows (and optionally their files) to a test database.</summary>
public static class ModelSeeder
{
    /// <summary>Every seeded model expects exactly these 20 bytes.</summary>
    public static readonly byte[] Content = Encoding.UTF8.GetBytes("twenty bytes of data");

    public static readonly string ContentHash = Convert.ToHexString(SHA256.HashData(Content)).ToLowerInvariant();

    public static string Root(TestDatabase db) => Path.Combine(db.Directory_, "app");

    public static async Task SeedAsync(
        TestDatabase db,
        string id,
        bool withFile = true,
        string status = DbValues.ModelStatus.Installed,
        bool recordChecksum = true)
    {
        var licenses = new LicenseRepository(db.Factory);
        if (await licenses.GetByIdAsync("lic") is null)
        {
            await licenses.AddAsync(new License(
                "lic", "Apache-2.0", "Apache-2.0", null, DbValues.CommercialUse.Allowed, true, null, null,
                new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)));
        }

        var modelsDirectory = Path.Combine(Root(db), "models");
        Directory.CreateDirectory(modelsDirectory);
        if (withFile)
        {
            await File.WriteAllBytesAsync(Path.Combine(modelsDirectory, id + ".gguf"), Content);
        }

        await new InstalledModelRepository(db.Factory).AddAsync(new InstalledModel(
            Id: id,
            LicenseId: "lic",
            Name: id,
            DisplayName: "Model " + id,
            ModelType: DbValues.ModelType.Chat,
            Format: DbValues.ModelFormat.Gguf,
            Quantization: "Q4",
            ParameterCount: null,
            ContextLength: null,
            FileName: id + ".gguf",
            RelativePath: "models/" + id + ".gguf",
            SizeBytes: Content.Length,
            DownloadedBytes: 0,
            Sha256: recordChecksum ? ContentHash : null,
            SourceUrl: null,
            Status: status,
            IsDefault: false,
            InstalledAt: null,
            LastUsedAt: null,
            CreatedAt: new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero)));
    }
}
