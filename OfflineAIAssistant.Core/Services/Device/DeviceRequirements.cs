namespace OfflineAIAssistant.Services.Device;

/// <summary>
/// Every threshold used to classify a device, in one place so they are easy to tune.
/// RAM values are what Android REPORTS (lower than the marketed size).
/// </summary>
public static class DeviceRequirements
{
    private const long Gib = 1024L * 1024L * 1024L;

    public const int MinimumApiLevel = 29;       // Android 10
    public const int RecommendedApiLevel = 33;   // Android 13

    public const long UnsupportedBelowRamBytes = 3 * Gib;
    public const long MinimumRamBytes = 5 * Gib;       // meant to admit "6 GB" devices
    public const long RecommendedRamBytes = 7 * Gib;   // meant to admit "8 GB" devices
    public const long LargeModelRamBytes = 10 * Gib;

    public const long LowStorageBytes = 4 * Gib;
}