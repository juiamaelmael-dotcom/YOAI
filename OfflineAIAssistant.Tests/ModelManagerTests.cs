using System.Security.Cryptography;
using System.Text;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Device;
using OfflineAIAssistant.Services.ModelManagement;
using DbValues = OfflineAIAssistant.Models.DBValues;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ModelManagerTests
{
    private const long Gib = 1024L * 1024L * 1024L;
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("twenty bytes of data");
    private static readonly string ContentHash = Convert.ToHexString(SHA256.HashData(Content)).ToLowerInvariant();

    private static string Root(TestDatabase db) => Path.Combine(db.Directory_, "app");
    private static string ModelsDir(TestDatabase db) => Path.Combine(Root(db), "models");

    private static ModelManager CreateManager(TestDatabase db, DeviceTier tier = DeviceTier.Recommended) =>
        new(
            new InstalledModelRepository(db.Factory),
            new LicenseRepository(db.Factory),
            new FakeDeviceManager(tier),
            db.Factory,
            new ModelStorageOptions(Root(db)));

    private static async Task SeedAsync(
        TestDatabase db,
        string id,
        byte[]? fileContent,
        string status = DbValues.ModelStatus.Installed,
        string? sha256 = null,
        int createdDay = 1)
    {
        var licenses = new LicenseRepository(db.Factory);
        if (await licenses.GetByIdAsync("lic") is null)
        {
            await licenses.AddAsync(new License(
                "lic", "Apache-2.0", "Apache-2.0", null, DbValues.CommercialUse.Allowed, true, null, null,
                new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)));
        }

        Directory.CreateDirectory(ModelsDir(db));
        if (fileContent is not null)
        {
            await File.WriteAllBytesAsync(Path.Combine(ModelsDir(db), id + ".gguf"), fileContent);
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
            Sha256: sha256,
            SourceUrl: null,
            Status: status,
            IsDefault: false,
            InstalledAt: null,
            LastUsedAt: null,
            CreatedAt: new DateTimeOffset(2026, 12, createdDay, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public async Task Listing_reports_whether_each_file_is_present_missing_or_the_wrong_size()
    {
        using var db = new TestDatabase();
        await SeedAsync(db, "a", Content, sha256: ContentHash);
        await SeedAsync(db, "b", fileContent: null, sha256: ContentHash);
        await SeedAsync(db, "c", Content[..5], sha256: ContentHash);

        var list = await CreateManager(db).ListAsync();

        Assert.Equal(ModelFileState.Present, list.Single(model => model.Model.Id == "a").FileState);
        Assert.Equal(ModelFileState.Missing, list.Single(model => model.Model.Id == "b").FileState);
        Assert.Equal(ModelFileState.WrongSize, list.Single(model => model.Model.Id == "c").FileState);
        Assert.Equal("Apache-2.0", list[0].License!.Name);
    }

    [Fact]
    public async Task The_earliest_installed_model_becomes_the_only_default_and_it_can_be_changed()
    {
        using var db = new TestDatabase();
        await SeedAsync(db, "a", Content, sha256: ContentHash, createdDay: 1);
        await SeedAsync(db, "b", Content, sha256: ContentHash, createdDay: 2);
        var manager = CreateManager(db);

        var first = await manager.ListAsync();
        Assert.Equal(new[] { "a" }, first.Where(model => model.Model.IsDefault).Select(model => model.Model.Id));

        Assert.True(await manager.SetDefaultAsync("b"));

        var second = await manager.ListAsync();
        Assert.Equal(new[] { "b" }, second.Where(model => model.Model.IsDefault).Select(model => model.Model.Id));
        Assert.Equal("b", (await manager.GetDefaultAsync())!.Model.Id);
    }

    [Fact]
    public async Task Removing_a_model_deletes_its_files_and_row_but_keeps_conversations()
    {
        using var db = new TestDatabase();
        await SeedAsync(db, "a", Content, sha256: ContentHash);
        var partial = Path.Combine(ModelsDir(db), "a.gguf.partial");
        await File.WriteAllBytesAsync(partial, new byte[3]);
        db.InsertConversation("c1", "a");
        db.InsertMessage("m1", "c1", 0, "a", "Model a");

        await CreateManager(db).RemoveAsync("a");

        Assert.False(File.Exists(Path.Combine(ModelsDir(db), "a.gguf")));
        Assert.False(File.Exists(partial));
        Assert.Equal(0, db.Count("installed_models"));
        Assert.Equal(1, db.Count("conversations"));
        Assert.Equal(1, db.Count("messages"));
        Assert.Equal(DBNull.Value, db.Scalar("SELECT model_id FROM conversations WHERE id = 'c1'"));
    }

    [Fact]
    public async Task Removing_the_default_lets_another_installed_model_take_over()
    {
        using var db = new TestDatabase();
        await SeedAsync(db, "a", Content, sha256: ContentHash, createdDay: 1);
        await SeedAsync(db, "b", Content, sha256: ContentHash, createdDay: 2);
        var manager = CreateManager(db);
        await manager.ListAsync();

        await manager.RemoveAsync("a");

        Assert.Equal("b", (await manager.GetDefaultAsync())!.Model.Id);
    }

    [Fact]
    public async Task The_storage_summary_adds_up_model_and_unfinished_download_bytes()
    {
        using var db = new TestDatabase();
        await SeedAsync(db, "a", Content, sha256: ContentHash);
        await File.WriteAllBytesAsync(Path.Combine(ModelsDir(db), "a.gguf.partial"), new byte[5]);

        var summary = await CreateManager(db).GetStorageSummaryAsync();

        Assert.Equal(20, summary.ModelBytes);
        Assert.Equal(5, summary.PartialDownloadBytes);
        Assert.Equal(50 * Gib, summary.FreeBytes);
        Assert.Equal(225 * Gib, summary.TotalBytes);
        Assert.True(summary.DatabaseBytes > 0);
    }

    [Fact]
    public async Task Orphans_are_files_that_no_record_refers_to_and_can_be_deleted()
    {
        using var db = new TestDatabase();
        await SeedAsync(db, "a", Content, sha256: ContentHash);
        await SeedAsync(db, "b", fileContent: null, status: DbValues.ModelStatus.Downloading);
        var stray = Path.Combine(ModelsDir(db), "stray.bin");
        var leftover = Path.Combine(ModelsDir(db), "a.gguf.partial");
        var resumable = Path.Combine(ModelsDir(db), "b.gguf.partial");
        await File.WriteAllBytesAsync(stray, new byte[7]);
        await File.WriteAllBytesAsync(leftover, new byte[3]);
        await File.WriteAllBytesAsync(resumable, new byte[4]);
        var manager = CreateManager(db);

        var orphans = await manager.FindOrphansAsync();

        Assert.Equal(
            new[] { Path.GetFullPath(leftover), Path.GetFullPath(stray) }.OrderBy(path => path),
            orphans.Select(orphan => orphan.FilePath).OrderBy(path => path));

        var freed = await manager.DeleteOrphansAsync();

        Assert.Equal(10, freed);
        Assert.False(File.Exists(stray));
        Assert.False(File.Exists(leftover));
        Assert.True(File.Exists(resumable));
        Assert.True(File.Exists(Path.Combine(ModelsDir(db), "a.gguf")));
    }

    [Fact]
    public async Task Integrity_check_accepts_an_intact_file()
    {
        using var db = new TestDatabase();
        await SeedAsync(db, "a", Content, sha256: ContentHash);

        var result = await CreateManager(db).VerifyIntegrityAsync("a");

        Assert.Equal(IntegrityOutcome.Verified, result.Outcome);
    }

    [Fact]
    public async Task Integrity_check_catches_a_changed_file_and_marks_the_model_failed()
    {
        using var db = new TestDatabase();
        await SeedAsync(db, "a", Content, sha256: ContentHash);
        await File.WriteAllBytesAsync(Path.Combine(ModelsDir(db), "a.gguf"), Encoding.UTF8.GetBytes("TWENTY BYTES OF DATA"));

        var result = await CreateManager(db).VerifyIntegrityAsync("a");

        Assert.Equal(IntegrityOutcome.Mismatch, result.Outcome);
        Assert.Equal(DbValues.ModelStatus.Failed, (await new InstalledModelRepository(db.Factory).GetByIdAsync("a"))!.Status);
    }

    [Fact]
    public async Task Integrity_check_reports_a_missing_file_and_a_missing_checksum()
    {
        using var db = new TestDatabase();
        await SeedAsync(db, "gone", fileContent: null, sha256: ContentHash);
        await SeedAsync(db, "nosum", Content, sha256: null);
        var manager = CreateManager(db);

        Assert.Equal(IntegrityOutcome.FileMissing, (await manager.VerifyIntegrityAsync("gone")).Outcome);
        Assert.Equal(IntegrityOutcome.NoChecksumRecorded, (await manager.VerifyIntegrityAsync("nosum")).Outcome);
    }

    [Fact]
    public async Task The_load_check_combines_file_and_device_state()
    {
        using var db = new TestDatabase();
        await SeedAsync(db, "good", Content, sha256: ContentHash);
        await SeedAsync(db, "gone", fileContent: null, sha256: ContentHash);

        var supported = CreateManager(db);
        Assert.True((await supported.CheckBeforeLoadAsync("good")).CanLoad);
        Assert.False((await supported.CheckBeforeLoadAsync("gone")).CanLoad);
        Assert.False((await supported.CheckBeforeLoadAsync("unknown")).CanLoad);
        Assert.False((await CreateManager(db, DeviceTier.Unsupported).CheckBeforeLoadAsync("good")).CanLoad);
    }

    private sealed class FakeDeviceManager : IDeviceCapabilityManager
    {
        private readonly DeviceTier _tier;

        public FakeDeviceManager(DeviceTier tier)
        {
            _tier = tier;
        }

        public Task<DeviceCapabilityReport> EvaluateAsync()
        {
            var info = new DeviceInfoSnapshot(
                "Test", "Device", "16", 36, new[] { "arm64-v8a" }, 8, 11 * Gib, 6 * Gib, false, 225 * Gib, 50 * Gib);
            return Task.FromResult(new DeviceCapabilityReport(info, _tier, ModelCategory.Standard, Array.Empty<string>()));
        }
    }
}
