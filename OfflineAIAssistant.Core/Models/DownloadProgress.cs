namespace OfflineAIAssistant.Models;

public readonly record struct DownloadProgress(long BytesDownloaded, long TotalBytes)
{
    public double Fraction => TotalBytes <= 0 ? 0 : Math.Min(1.0, (double)BytesDownloaded / TotalBytes);
}
