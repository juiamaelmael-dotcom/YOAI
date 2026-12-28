namespace OfflineAIAssistant.Helpers;

public static class ByteSizeFormatter
{
    private const double Kib = 1024d;
    private const double Mib = Kib * 1024d;
    private const double Gib = Mib * 1024d;

    /// <summary>Formats a byte count using binary units (1 GiB = 1024^3 bytes).</summary>
    public static string Format(long? bytes)
    {
        if (bytes is null)
        {
            return "Unknown";
        }

        var value = (double)bytes.Value;

        if (value >= Gib)
        {
            return $"{value / Gib:0.0} GiB";
        }

        if (value >= Mib)
        {
            return $"{value / Mib:0} MiB";
        }

        return $"{bytes.Value} bytes";
    }
}