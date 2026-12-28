using System.Security.Cryptography;

namespace OfflineAIAssistant.Services.ModelManagement;

public static class Sha256Verifier
{
    private const int BufferSize = 1024 * 1024;

    /// <summary>Hashes a file without loading it into memory. Returns upper-case hex.</summary>
    public static async Task<string> ComputeHexAsync(
        string path,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        var buffer = new byte[BufferSize];
        var total = stream.Length;
        long done = 0;
        var lastReported = 0.0;
        int read;

        while ((read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            done += read;

            var fraction = total == 0 ? 1.0 : (double)done / total;
            if (fraction - lastReported >= 0.01)
            {
                lastReported = fraction;
                progress?.Report(fraction);
            }
        }

        progress?.Report(1.0);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public static bool Matches(string expected, string actual) =>
        string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);
}
