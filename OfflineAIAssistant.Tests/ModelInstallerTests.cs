using System.Security.Cryptography;
using System.Text;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Device;
using OfflineAIAssistant.Services.ModelManagement;
using DbValues = OfflineAIAssistant.Models.DBValues;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ModelInstallerTests
{
    private const long Gib = 1024L * 1024L * 1024L;
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("pretend this is model data");

    private static ModelCatalogEntry Entry(string? sha256 = null) => new(
        Id: "test-model",
        Label: "Test",
        DisplayName: "Test model",
        Description: "d",
        Quantization: "Q4",
        FileName: "test-model.gguf",
        DownloadUrl: "https://example.invalid/test-model.gguf",
        SizeBytes: Content.Length,
        Sha256: sha256 ?? Convert.ToHexString(SHA256.HashData(Content)),
        LicenseName: "Apache-2.0",
        LicenseUrl: "https://www.apache.org/licenses/LICENSE-2.0",
        SourceName: "test");

    private static string Root(TestDatabase db) => Path.Combine(db.Directory_, "app");

    private static ModelInstaller CreateInstaller(TestDatabase db, IModelDownloader downloader, long? freeStorage = 10 * Gib) =>
        new(
            new InstalledModelRepository(db.Factory),
            new LicenseRepository(db.Factory),
            downloader,
            new FakeDeviceInfo(freeStorage),
            new ModelStorageOptions(Root(db)));

    [Fact]
    public async Task A_successful_install_records_the_license_the_model_and_the_checksum()
    {
        using var db = new TestDatabase();
        var entry = Entry();

        var installed = await CreateInstaller(db, new FakeDownloader()).InstallAsync(entry);

        Assert.Equal(DBValues.ModelStatus.Installed, installed.Status);
        Assert.Equal(entry.Sha256.ToLowerInvariant(), installed.Sha256);
        Assert.NotNull(installed.InstalledAt);
        Assert.True(File.Exists(Path.Combine(Root(db), "models", entry.FileName)));

        var license = await new LicenseRepository(db.Factory).GetByIdAsync("apache-2.0");
        Assert.NotNull(license);
        Assert.Equal(DBValues.CommercialUse.Allowed, license!.CommercialUse);
    }

    [Fact]
    public async Task Progress_goes_through_checking_downloading_verifying_and_finishing()
    {
        using var db = new TestDatabase();
        var progress = new ListProgress<InstallProgress>();

        await CreateInstaller(db, new FakeDownloader()).InstallAsync(Entry(), progress);

        var stages = progress.Reports.Select(r => r.Stage).Distinct().ToList();
        Assert.Equal(
            new[] { InstallStage.CheckingStorage, InstallStage.Downloading, InstallStage.Verifying, InstallStage.Finishing },
            stages);
    }

    [Fact]
    public async Task A_checksum_mismatch_deletes_the_file_and_marks_the_model_failed()
    {
        using var db = new TestDatabase();
        var entry = Entry(sha256: new string('0', 64));

        var exception = await Assert.ThrowsAsync<ModelIntegrityException>(
            () => CreateInstaller(db, new FakeDownloader()).InstallAsync(entry));

        Assert.Equal(new string('0', 64), exception.ExpectedSha256);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Content)), exception.ActualSha256);
        Assert.False(File.Exists(Path.Combine(Root(db), "models", entry.FileName)));

        var stored = await new InstalledModelRepository(db.Factory).GetByIdAsync(entry.Id);
        Assert.Equal(DBValues.ModelStatus.Failed, stored!.Status);
        Assert.Null(stored.Sha256);
    }

    [Fact]
    public async Task Too_little_storage_stops_before_any_download_or_database_row()
    {
        using var db = new TestDatabase();
        var downloader = new FakeDownloader();
        var entry = Entry();

        await Assert.ThrowsAsync<InsufficientStorageException>(
            () => CreateInstaller(db, downloader, freeStorage: 100L * 1024 * 1024).InstallAsync(entry));

        Assert.Equal(0, downloader.Calls);
        Assert.Null(await new InstalledModelRepository(db.Factory).GetByIdAsync(entry.Id));
    }

    [Fact]
    public async Task Installing_an_installed_model_again_does_not_download_again()
    {
        using var db = new TestDatabase();
        var downloader = new FakeDownloader();
        var installer = CreateInstaller(db, downloader);

        await installer.InstallAsync(Entry());
        await installer.InstallAsync(Entry());

        Assert.Equal(1, downloader.Calls);
    }

    [Fact]
    public async Task A_download_failure_marks_the_model_failed_and_a_retry_can_succeed()
    {
        using var db = new TestDatabase();
        var downloader = new FakeDownloader
        {
            Behavior = (_, _) => throw new DownloadException("network down")
        };
        var installer = CreateInstaller(db, downloader);
        var entry = Entry();

        await Assert.ThrowsAsync<DownloadException>(() => installer.InstallAsync(entry));
        Assert.Equal(
            DBValues.ModelStatus.Failed,
            (await new InstalledModelRepository(db.Factory).GetByIdAsync(entry.Id))!.Status);

        downloader.Behavior = null;
        var installed = await installer.InstallAsync(entry);

        Assert.Equal(DBValues.ModelStatus.Installed, installed.Status);
    }

    [Fact]
    public async Task Cancelling_leaves_the_model_marked_as_downloading_so_it_can_resume()
    {
        using var db = new TestDatabase();
        using var cancellation = new CancellationTokenSource();
        var downloader = new FakeDownloader
        {
            Behavior = (_, token) =>
            {
                cancellation.Cancel();
                token.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            }
        };
        var entry = Entry();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateInstaller(db, downloader).InstallAsync(entry, null, cancellation.Token));

        var stored = await new InstalledModelRepository(db.Factory).GetByIdAsync(entry.Id);
        Assert.Equal(DBValues.ModelStatus.Downloading, stored!.Status);
    }

    [Fact]
    public async Task Importing_a_matching_file_installs_it_without_downloading()
    {
        using var db = new TestDatabase();
        var downloader = new FakeDownloader();
        var entry = Entry();

        await using var source = new MemoryStream(Content);
        var installed = await CreateInstaller(db, downloader).ImportAsync(entry, source);

        var finalPath = Path.Combine(Root(db), "models", entry.FileName);
        Assert.Equal(DBValues.ModelStatus.Installed, installed.Status);
        Assert.Equal(0, downloader.Calls);
        Assert.True(File.Exists(finalPath));
        Assert.False(File.Exists(finalPath + ".partial"));
    }

    [Fact]
    public async Task Importing_a_file_of_the_wrong_size_is_rejected_and_nothing_is_left_behind()
    {
        using var db = new TestDatabase();
        var entry = Entry();

        await using var source = new MemoryStream(Content[..10]);
        await Assert.ThrowsAsync<ModelImportException>(() => CreateInstaller(db, new FakeDownloader()).ImportAsync(entry, source));

        var finalPath = Path.Combine(Root(db), "models", entry.FileName);
        Assert.False(File.Exists(finalPath));
        Assert.False(File.Exists(finalPath + ".partial"));
        Assert.Equal(
            DBValues.ModelStatus.Failed,
            (await new InstalledModelRepository(db.Factory).GetByIdAsync(entry.Id))!.Status);
    }

    [Fact]
    public async Task Importing_a_file_with_the_right_size_but_wrong_content_fails_the_checksum()
    {
        using var db = new TestDatabase();
        var entry = Entry();

        await using var source = new MemoryStream(Content.Reverse().ToArray());
        await Assert.ThrowsAsync<ModelIntegrityException>(() => CreateInstaller(db, new FakeDownloader()).ImportAsync(entry, source));

        Assert.False(File.Exists(Path.Combine(Root(db), "models", entry.FileName)));
    }

    [Fact]
    public async Task Importing_a_custom_chat_gguf_records_its_hash_and_unverified_license()
    {
        using var db = new TestDatabase();
        var content = new byte[64];
        Encoding.ASCII.GetBytes("GGUF").CopyTo(content, 0);
        content[4] = 3;
        Encoding.ASCII.GetBytes(" custom model data").CopyTo(content, 8);
        var installer = CreateInstaller(db, new FakeDownloader());

        await using var source = new MemoryStream(content);
        var installed = await installer.ImportCustomChatAsync("my-local-model.gguf", source);

        Assert.Equal("my-local-model", installed.DisplayName);
        Assert.Equal(DBValues.ModelStatus.Installed, installed.Status);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant(), installed.Sha256);
        Assert.StartsWith("custom-", installed.Id);
        var modelDirectory = Path.Combine(Root(db), "models");
        Assert.True(File.Exists(Path.Combine(modelDirectory, installed.FileName)));
        Assert.DoesNotContain(Directory.EnumerateFiles(modelDirectory), path => path.EndsWith(".importing", StringComparison.Ordinal));

        var license = await new LicenseRepository(db.Factory).GetByIdAsync("user-provided-unverified");
        Assert.NotNull(license);
        Assert.Equal(DBValues.CommercialUse.Unverified, license!.CommercialUse);
    }

    [Fact]
    public async Task Importing_a_non_gguf_custom_file_fails_and_leaves_no_file_or_model_row()
    {
        using var db = new TestDatabase();
        var installer = CreateInstaller(db, new FakeDownloader());

        await using var source = new MemoryStream(Encoding.ASCII.GetBytes("not a model"));
        await Assert.ThrowsAsync<ModelImportException>(() => installer.ImportCustomChatAsync("notes.txt", source));

        var modelDirectory = Path.Combine(Root(db), "models");
        Assert.False(Directory.Exists(modelDirectory) && Directory.EnumerateFiles(modelDirectory).Any());
        Assert.Empty(await new InstalledModelRepository(db.Factory).ListAsync());
    }

    [Fact]
    public async Task Importing_a_model_that_is_already_installed_does_not_read_the_file()
    {
        using var db = new TestDatabase();
        var installer = CreateInstaller(db, new FakeDownloader());
        var entry = Entry();
        await installer.InstallAsync(entry);

        await using var source = new UnreadableStream();
        var installed = await installer.ImportAsync(entry, source);

        Assert.Equal(DBValues.ModelStatus.Installed, installed.Status);
    }

    private sealed class UnreadableStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("The stream must not be read.");
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class FakeDownloader : IModelDownloader
    {
        public int Calls { get; private set; }

        /// <summary>Replaces the default behaviour (writing the correct content).</summary>
        public Func<string, CancellationToken, Task>? Behavior { get; set; }

        public async Task DownloadAsync(
            Uri url,
            string destinationPath,
            long expectedBytes,
            IProgress<DownloadProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Calls++;

            if (Behavior is not null)
            {
                await Behavior(destinationPath, cancellationToken);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            await File.WriteAllBytesAsync(destinationPath, Content, cancellationToken);
            progress?.Report(new DownloadProgress(Content.Length, Content.Length));
        }
    }

    private sealed class FakeDeviceInfo : IDeviceInfoProvider
    {
        private readonly long? _freeStorage;

        public FakeDeviceInfo(long? freeStorage)
        {
            _freeStorage = freeStorage;
        }

        public Task<DeviceInfoSnapshot> GetSnapshotAsync() => Task.FromResult(new DeviceInfoSnapshot(
            "Test", "Device", "16", 36, new[] { "arm64-v8a" }, 8,
            11 * Gib, 4 * Gib, false, 225 * Gib, _freeStorage));
    }
}
