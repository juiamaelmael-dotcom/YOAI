using System.Net;
using System.Net.Http.Headers;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.ModelManagement;

public sealed class ModelDownloader : IModelDownloader
{
    private const int BufferSize = 256 * 1024;
    private static readonly TimeSpan DefaultStallTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(250);

    private readonly HttpClient _http;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _stallTimeout;

    public ModelDownloader(HttpClient http, TimeProvider? timeProvider = null, TimeSpan? stallTimeout = null)
    {
        _http = http;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _stallTimeout = stallTimeout ?? DefaultStallTimeout;
        if (_stallTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(stallTimeout), "The stall timeout must be positive.");
        }
    }

    public async Task DownloadAsync(
        Uri url,
        string destinationPath,
        long expectedBytes,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var partialPath = destinationPath + ".partial";

        // A finished file of the right size means there is nothing to download.
        if (File.Exists(destinationPath))
        {
            if (new FileInfo(destinationPath).Length == expectedBytes)
            {
                progress?.Report(new DownloadProgress(expectedBytes, expectedBytes));
                return;
            }

            File.Delete(destinationPath);
        }

        try
        {
            var existing = File.Exists(partialPath) ? new FileInfo(partialPath).Length : 0L;
            if (existing > expectedBytes)
            {
                File.Delete(partialPath);   // cannot belong to this file
                existing = 0;
            }

            if (existing < expectedBytes)
            {
                await DownloadToPartialAsync(url, partialPath, existing, expectedBytes, progress, cancellationToken);
            }

            File.Move(partialPath, destinationPath, overwrite: true);
            progress?.Report(new DownloadProgress(expectedBytes, expectedBytes));
        }
        catch (HttpRequestException ex)
        {
            throw new DownloadException("Could not reach the download server. Check your internet connection and try again.", ex);
        }
        catch (IOException ex)
        {
            // Read errors are translated inside DownloadToPartialAsync, so this means writing failed.
            throw new DownloadException("Could not save the file. The phone may be out of storage.", ex);
        }
    }

    private async Task DownloadToPartialAsync(
        Uri url,
        string partialPath,
        long existing,
        long expectedBytes,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        var response = await SendAsync(url, existing, cancellationToken);

        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            // The server says our partial file does not fit this download: start over.
            response.Dispose();
            File.Delete(partialPath);
            existing = 0;
            response = await SendAsync(url, 0, cancellationToken);
        }

            long total = 0;

            using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new DownloadException($"The download server replied with an error ({(int)response.StatusCode}). Try again later.");
            }

            // 206 = the server honoured our Range request. 200 = it sent the whole file, so restart.
            var append = existing > 0 && response.StatusCode == HttpStatusCode.PartialContent;
            total = append ? existing : 0;
            var expectedResponseBytes = expectedBytes - total;
            if (response.Content.Headers.ContentLength is long contentLength && contentLength != expectedResponseBytes)
            {
                throw new DownloadException(
                    $"The server reported a file size of {contentLength} bytes, but {expectedResponseBytes} bytes are expected. Try again.");
            }

            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var target = new FileStream(
                partialPath,
                append ? FileMode.Append : FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                BufferSize,
                useAsync: true);

            // One timer that is reset before every read: a connection that goes silent counts as stalled.
            var buffer = new byte[BufferSize];
            var lastReportTimestamp = _timeProvider.GetTimestamp();

            progress?.Report(new DownloadProgress(total, expectedBytes));

            while (true)
            {
                int read;
                try
                {
                    read = await ReadWithTimeoutAsync(source, buffer, cancellationToken);
                }
                catch (DownloadException)
                {
                    throw;
                }
                catch (IOException ex)
                {
                    throw new DownloadException("The connection was interrupted. Tap Retry to resume.", ex);
                }

                if (read == 0)
                {
                    break;
                }

                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                total += read;

                if (_timeProvider.GetElapsedTime(lastReportTimestamp) >= ReportInterval)
                {
                    lastReportTimestamp = _timeProvider.GetTimestamp();
                    progress?.Report(new DownloadProgress(total, expectedBytes));
                }
            }

            await target.FlushAsync(cancellationToken);
        }

        if (total > expectedBytes)
        {
            File.Delete(partialPath);
            throw new DownloadException("The server sent more data than expected. Try again.");
        }

        if (total < expectedBytes)
        {
            // Keep the partial file: the next attempt resumes from here.
            throw new DownloadException("The download ended early. Tap Retry to resume where it stopped.");
        }
    }

    private async Task<int> ReadWithTimeoutAsync(Stream source, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        using var readCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var timeout = Task.Delay(_stallTimeout, _timeProvider, readCancellation.Token);
        var read = source.ReadAsync(buffer, readCancellation.Token).AsTask();
        var completed = await Task.WhenAny(read, timeout);

        if (completed == read)
        {
            readCancellation.Cancel();
            try
            {
                await timeout;
            }
            catch (OperationCanceledException)
            {
            }

            return await read;
        }

        var callerCancelled = cancellationToken.IsCancellationRequested;
        readCancellation.Cancel();
        try
        {
            await read;
        }
        catch (OperationCanceledException)
        {
        }
        catch (IOException)
        {
        }

        if (callerCancelled)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        throw new DownloadException("The download stalled. Check your connection and try again.");
    }

    private Task<HttpResponseMessage> SendAsync(Uri url, long from, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (from > 0)
        {
            request.Headers.Range = new RangeHeaderValue(from, null);
        }

        return _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }
}
