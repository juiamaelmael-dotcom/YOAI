namespace OfflineAIAssistant.Models;

/// <summary>What the device reported at one moment. Null numbers mean "could not be read".</summary>
public sealed record DeviceInfoSnapshot(
    string Manufacturer,
    string Model,
    string AndroidRelease,
    int ApiLevel,
    IReadOnlyList<string> SupportedAbis,
    int CpuCoreCount,
    long? TotalRamBytes,
    long? AvailableRamBytes,
    bool IsLowRamDevice,
    long? TotalStorageBytes,
    long? AvailableStorageBytes)
{
    public bool SupportsArm64 => SupportedAbis.Contains("arm64-v8a");

    public string PrimaryAbi => SupportedAbis.Count > 0 ? SupportedAbis[0] : "unknown";
}