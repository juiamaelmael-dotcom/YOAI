using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.ModelManagement;

public static class ModelFitChecker
{
    private const long Mib = 1024L * 1024L;

    /// <summary>Free space that must remain after the download.</summary>
    public const long StorageSafetyMarginBytes = 512 * Mib;

    /// <summary>Provisional memory rule: file size x 1.25 + 512 MiB (from two on-device measurements).</summary>
    public const double MemoryFileSizeFactor = 1.25;
    public const long MemoryBaseOverheadBytes = 512 * Mib;

    public static long EstimateMemoryBytes(ModelCatalogEntry entry) => EstimateMemoryBytes(entry.SizeBytes);

    public static long EstimateMemoryBytes(long modelSizeBytes) =>
        (long)(modelSizeBytes * MemoryFileSizeFactor) + MemoryBaseOverheadBytes;

    /// <param name="alreadyDownloadedBytes">Bytes already on disk from an earlier attempt (resumable).</param>
    public static ModelFitResult Evaluate(ModelCatalogEntry entry, DeviceInfoSnapshot device, long alreadyDownloadedBytes = 0)
    {
        var remaining = Math.Max(0, entry.SizeBytes - alreadyDownloadedBytes);
        var requiredStorage = remaining + StorageSafetyMarginBytes;

        // Unknown free storage cannot be proven insufficient, so it does not block.
        var enoughStorage = device.AvailableStorageBytes is not long freeStorage || freeStorage >= requiredStorage;

        var estimatedMemory = EstimateMemoryBytes(entry);
        var enoughMemory = device.AvailableRamBytes is not long freeRam || freeRam >= estimatedMemory;

        return new ModelFitResult(
            enoughStorage,
            requiredStorage,
            device.AvailableStorageBytes,
            enoughMemory,
            estimatedMemory,
            device.AvailableRamBytes);
    }
}
