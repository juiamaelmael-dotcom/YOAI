using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Time.Testing;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Device;
using OfflineAIAssistant.Services.ModelManagement;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ModelDownloaderTests
{
    private static readonly byte[] Content = Enumerable.Range(0, 1000).Select(i => (byte)(i % 251)).ToArray();
    private static readonly Uri Url = new("https://example.invalid/model.gguf");

    private static ModelDownloader CreateDownloader(
        FakeServerHandler handler,
        TimeProvider? timeProvider = null,
        TimeSpan? stallTimeout = null) => new(new HttpClient(handler), timeProvider, stallTimeout);

    private static ModelCatalogEntry CatalogEntry() => new(
        "download-test", "test", "Download test", "test model", "Q4", "model.gguf", Url.ToString(),
        Content.Length, Convert.ToHexString(SHA256.HashData(Content)), "Apache-2.0",
        "https://www.apache.org/licenses/LICENSE-2.0", "test");

    private static ModelInstaller CreateInstaller(TestDatabase db, FakeServerHandler handler, TimeProvider? clock = null) =>
        new(
            new InstalledModelRepository(db.Factory),
            new LicenseRepository(db.Factory),
            CreateDownloader(handler, clock, TimeSpan.FromSeconds(10)),
            new FakeDeviceInfo(),
            new ModelStorageOptions(Path.Combine(db.Directory_, "app")));

    [Fact]
    public async Task A_full_download_writes_the_file_and_reports_completion()
    {
        using var dir = new TempDirectory();
        var destination = dir.Combine("model.gguf");
        var progress = new ListProgress<DownloadProgress>();

        await CreateDownloader(new FakeServerHandler(Content)).DownloadAsync(Url, destination, Content.Length, progress);

        Assert.Equal(Content, await File.ReadAllBytesAsync(destination));
        Assert.False(File.Exists(destination + ".partial"));
        Assert.Equal(Content.Length, progress.Reports[^1].BytesDownloaded);
    }

    [Fact]
    public async Task A_partial_file_is_resumed_with_a_range_request()
    {
        using var dir = new TempDirectory();
        var destination = dir.Combine("model.gguf");
        await File.WriteAllBytesAsync(destination + ".partial", Content[..400]);
        var handler = new FakeServerHandler(Content);

        await CreateDownloader(handler).DownloadAsync(Url, destination, Content.Length);

        Assert.Equal(400, handler.LastRangeFrom);
        Assert.Equal(Content, await File.ReadAllBytesAsync(destination));
    }

    [Fact]
    public async Task A_server_that_ignores_range_requests_still_produces_a_correct_file()
    {
        using var dir = new TempDirectory();
        var destination = dir.Combine("model.gguf");
        await File.WriteAllBytesAsync(destination + ".partial", Content[..400]);
        var handler = new FakeServerHandler(Content) { SupportRange = false };

        await CreateDownloader(handler).DownloadAsync(Url, destination, Content.Length);

        Assert.Equal(Content, await File.ReadAllBytesAsync(destination));
    }

    [Fact]
    public async Task An_interrupted_download_keeps_its_partial_file_and_can_be_resumed()
    {
        using var dir = new TempDirectory();
        var destination = dir.Combine("model.gguf");
        var handler = new FakeServerHandler(Content) { TruncateTo = 100, ContentLengthOverride = Content.Length };
        var downloader = CreateDownloader(handler);

        await Assert.ThrowsAsync<DownloadException>(() => downloader.DownloadAsync(Url, destination, Content.Length));

        Assert.False(File.Exists(destination));
        Assert.Equal(100, new FileInfo(destination + ".partial").Length);

        handler.TruncateTo = null;
        handler.ContentLengthOverride = null;
        await downloader.DownloadAsync(Url, destination, Content.Length);

        Assert.Equal(100, handler.LastRangeFrom);
        Assert.Equal(Content, await File.ReadAllBytesAsync(destination));
    }

    [Fact]
    public async Task A_silent_download_times_out_keeps_its_partial_file_and_resumes_with_the_correct_hash()
    {
        using var dir = new TempDirectory();
        using var db = new TestDatabase();
        var root = Path.Combine(db.Directory_, "app");
        var destination = Path.Combine(root, "models", "model.gguf");
        var clock = new FakeTimeProvider();
        var handler = new FakeServerHandler(Content) { StallAfter = 200 };
        var installer = CreateInstaller(db, handler, clock);
        var entry = CatalogEntry();
        var install = installer.InstallAsync(entry);

        await handler.BlockedRead.Task;
        clock.Advance(TimeSpan.FromSeconds(10));
        var error = await Assert.ThrowsAsync<DownloadException>(() => install);

        Assert.Contains("stalled", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(destination));
        Assert.Equal(200, new FileInfo(destination + ".partial").Length);
        var failed = await new InstalledModelRepository(db.Factory).GetByIdAsync(entry.Id);
        Assert.Equal(DBValues.ModelStatus.Failed, failed!.Status);

        handler.StallAfter = null;
        var installed = await installer.InstallAsync(entry);

        Assert.Equal(200, handler.LastRangeFrom);
        Assert.Equal(DBValues.ModelStatus.Installed, installed.Status);
        var downloaded = await File.ReadAllBytesAsync(destination);
        Assert.Equal(Content, downloaded);
        Assert.Equal(entry.Sha256, Convert.ToHexString(SHA256.HashData(downloaded)));
    }

    [Fact]
    public async Task User_cancellation_during_a_stalled_read_remains_cancellation_and_keeps_the_partial()
    {
        using var dir = new TempDirectory();
        using var cancellation = new CancellationTokenSource();
        var destination = dir.Combine("model.gguf");
        var handler = new FakeServerHandler(Content) { StallAfter = 200 };
        var downloader = CreateDownloader(handler, new FakeTimeProvider(), TimeSpan.FromSeconds(10));
        var download = downloader.DownloadAsync(Url, destination, Content.Length, null, cancellation.Token);

        await handler.BlockedRead.Task;
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);
        Assert.False(File.Exists(destination));
        Assert.Equal(200, new FileInfo(destination + ".partial").Length);
    }

    [Fact]
    public async Task A_short_response_with_expected_content_length_keeps_the_partial_file()
    {
        using var dir = new TempDirectory();
        var destination = dir.Combine("model.gguf");
        var handler = new FakeServerHandler(Content) { TruncateTo = 400, ContentLengthOverride = Content.Length };

        var error = await Assert.ThrowsAsync<DownloadException>(
            () => CreateDownloader(handler).DownloadAsync(Url, destination, Content.Length));

        Assert.Contains("ended early", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(destination));
        Assert.Equal(400, new FileInfo(destination + ".partial").Length);
    }

    [Fact]
    public async Task An_oversized_response_is_rejected_and_its_partial_file_is_deleted()
    {
        using var dir = new TempDirectory();
        var destination = dir.Combine("model.gguf");
        var handler = new FakeServerHandler(Content) { ExtraBytes = 100, ContentLengthOverride = Content.Length };

        var error = await Assert.ThrowsAsync<DownloadException>(
            () => CreateDownloader(handler).DownloadAsync(Url, destination, Content.Length));

        Assert.Contains("more data than expected", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(destination));
        Assert.False(File.Exists(destination + ".partial"));
    }

    [Fact]
    public async Task A_content_length_that_differs_from_the_catalog_size_is_rejected_before_writing()
    {
        using var dir = new TempDirectory();
        var destination = dir.Combine("model.gguf");
        var handler = new FakeServerHandler(Content) { ContentLengthOverride = Content.Length - 1 };

        var error = await Assert.ThrowsAsync<DownloadException>(
            () => CreateDownloader(handler).DownloadAsync(Url, destination, Content.Length));

        Assert.Contains("reported a file size", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(destination));
        Assert.False(File.Exists(destination + ".partial"));
    }

    [Theory]
    [InlineData(400, 0, 1000, true, "ended early")]
    [InlineData(null, 100, 1000, false, "more data than expected")]
    [InlineData(null, 0, 999, false, "reported a file size")]
    public async Task The_installer_rejects_download_sizes_that_do_not_match_the_catalog(
        int? truncateTo, int extraBytes, int contentLength, bool keepPartial, string message)
    {
        using var db = new TestDatabase();
        var root = Path.Combine(db.Directory_, "app");
        var destination = Path.Combine(root, "models", "model.gguf");
        var handler = new FakeServerHandler(Content)
        {
            TruncateTo = truncateTo,
            ExtraBytes = extraBytes,
            ContentLengthOverride = contentLength,
        };
        var entry = CatalogEntry();
        var error = await Assert.ThrowsAsync<DownloadException>(
            () => CreateInstaller(db, handler).InstallAsync(entry));

        Assert.Contains(message, error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(destination));
        Assert.Equal(keepPartial, File.Exists(destination + ".partial"));
        if (keepPartial)
        {
            Assert.Equal(400, new FileInfo(destination + ".partial").Length);
        }

        var stored = await new InstalledModelRepository(db.Factory).GetByIdAsync(entry.Id);
        Assert.Equal(DBValues.ModelStatus.Failed, stored!.Status);
        Assert.NotEqual(DBValues.ModelStatus.Installed, stored.Status);
    }

    [Fact]
    public async Task A_full_size_download_with_the_wrong_hash_is_not_installed_and_its_file_is_removed()
    {
        using var db = new TestDatabase();
        var entry = CatalogEntry();
        var wrongBytes = Content.Reverse().ToArray();
        var handler = new FakeServerHandler(wrongBytes);

        await Assert.ThrowsAsync<ModelIntegrityException>(
            () => CreateInstaller(db, handler).InstallAsync(entry));

        var stored = await new InstalledModelRepository(db.Factory).GetByIdAsync(entry.Id);
        Assert.Equal(DBValues.ModelStatus.Failed, stored!.Status);
        Assert.Null(stored.Sha256);
        Assert.False(File.Exists(Path.Combine(db.Directory_, "app", "models", entry.FileName)));
    }

    [Fact]
    public async Task A_server_error_becomes_a_friendly_exception()
    {
        using var dir = new TempDirectory();
        var handler = new FakeServerHandler(Content) { ForcedStatus = HttpStatusCode.NotFound };

        var exception = await Assert.ThrowsAsync<DownloadException>(
            () => CreateDownloader(handler).DownloadAsync(Url, dir.Combine("model.gguf"), Content.Length));

        Assert.Contains("404", exception.Message);
    }

    [Fact]
    public async Task A_finished_file_of_the_right_size_is_not_downloaded_again()
    {
        using var dir = new TempDirectory();
        var destination = dir.Combine("model.gguf");
        await File.WriteAllBytesAsync(destination, Content);
        var handler = new FakeServerHandler(Content);

        await CreateDownloader(handler).DownloadAsync(Url, destination, Content.Length);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task A_cancelled_download_throws_a_cancellation_exception()
    {
        using var dir = new TempDirectory();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateDownloader(new FakeServerHandler(Content))
                .DownloadAsync(Url, dir.Combine("model.gguf"), Content.Length, null, cancellation.Token));
    }

    /// <summary>A fake web server that supports (or ignores) Range requests and can cut a response short.</summary>
    private sealed class FakeDeviceInfo : IDeviceInfoProvider
    {
        public Task<DeviceInfoSnapshot> GetSnapshotAsync() => Task.FromResult(new DeviceInfoSnapshot(
            "Test", "Device", "16", 36, new[] { "arm64-v8a" }, 8,
            11L * 1024 * 1024 * 1024, 4L * 1024 * 1024 * 1024, false,
            225L * 1024 * 1024 * 1024, 10L * 1024 * 1024 * 1024));
    }

    private sealed class FakeServerHandler : HttpMessageHandler
    {
        private readonly byte[] _content;

        public FakeServerHandler(byte[] content)
        {
            _content = content;
        }

        public bool SupportRange { get; set; } = true;
        public int? TruncateTo { get; set; }
        public int ExtraBytes { get; set; }
        public int? StallAfter { get; set; }
        public long? ContentLengthOverride { get; set; }
        public TaskCompletionSource BlockedRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public HttpStatusCode? ForcedStatus { get; set; }
        public int RequestCount { get; private set; }
        public long? LastRangeFrom { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequestCount++;

            if (ForcedStatus is { } status)
            {
                return Task.FromResult(new HttpResponseMessage(status));
            }

            var from = request.Headers.Range?.Ranges.FirstOrDefault()?.From;
            LastRangeFrom = from;

            if (from is long start && SupportRange)
            {
                if (start >= _content.Length)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));
                }

                var count = _content.Length - (int)start;
                if (TruncateTo is int limit)
                {
                    count = Math.Min(count, limit);
                }

                var response = new HttpResponseMessage(HttpStatusCode.PartialContent)
                {
                    Content = new ByteArrayContent(_content, (int)start, count)
                };
                if (ContentLengthOverride is long rangeLength)
                {
                    response.Content.Headers.ContentLength = rangeLength;
                }

                return Task.FromResult(response);
            }

            var payload = ExtraBytes == 0 ? _content : _content.Concat(new byte[ExtraBytes]).ToArray();
            var length = TruncateTo is int cut ? Math.Min(cut, payload.Length) : payload.Length;
            HttpContent content;
            if (StallAfter is int stallAfter)
            {
                content = new StreamContent(new StallStream(payload[..Math.Min(stallAfter, payload.Length)], BlockedRead));
                content.Headers.ContentLength = ContentLengthOverride ?? payload.Length;
            }
            else
            {
                content = new ByteArrayContent(payload, 0, length);
                if (ContentLengthOverride is long contentLength)
                {
                    content.Headers.ContentLength = contentLength;
                }
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }

        private sealed class StallStream(byte[] prefix, TaskCompletionSource blockedRead) : Stream
        {
            private int _position;

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if (_position < prefix.Length)
                {
                    var count = Math.Min(buffer.Length, prefix.Length - _position);
                    prefix.AsMemory(_position, count).CopyTo(buffer);
                    _position += count;
                    return ValueTask.FromResult(count);
                }

                blockedRead.TrySetResult();
                return WaitForeverAsync(cancellationToken);
            }

            private static async ValueTask<int> WaitForeverAsync(CancellationToken cancellationToken)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return 0;
            }
        }
    }
}
