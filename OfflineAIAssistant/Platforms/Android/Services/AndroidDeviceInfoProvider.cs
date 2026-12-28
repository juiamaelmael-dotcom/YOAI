using Android.App;
using Android.Content;
using Android.OS;
using Microsoft.Maui.Storage;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Device;

public sealed class AndroidDeviceInfoProvider : IDeviceInfoProvider
{
    // Run on a background thread so the UI never waits on system calls.
    public Task<DeviceInfoSnapshot> GetSnapshotAsync() => Task.Run(ReadSnapshot);

    private static DeviceInfoSnapshot ReadSnapshot()
    {
        long? totalRam = null;
        long? availableRam = null;
        var isLowRamDevice = false;

        var activityManager = Android.App.Application.Context
            .GetSystemService(Context.ActivityService) as ActivityManager;

        if (activityManager is not null)
        {
            var memoryInfo = new ActivityManager.MemoryInfo();
            activityManager.GetMemoryInfo(memoryInfo);
            totalRam = memoryInfo.TotalMem;
            availableRam = memoryInfo.AvailMem;
            isLowRamDevice = activityManager.IsLowRamDevice;
        }

        // Storage of the volume holding the app's private data (where models will live).
        long? totalStorage = null;
        long? availableStorage = null;
        try
        {
            using var statFs = new StatFs(FileSystem.AppDataDirectory);
            totalStorage = statFs.TotalBytes;
            availableStorage = statFs.AvailableBytes;
        }
        catch (Exception)
        {
            // Leave as null: the classifier reports "could not be read".
        }

        var abis = (Build.SupportedAbis ?? new List<string>()).OfType<string>().ToList();

        return new DeviceInfoSnapshot(
            Manufacturer: Build.Manufacturer ?? string.Empty,
            Model: Build.Model ?? string.Empty,
            AndroidRelease: Build.VERSION.Release ?? "unknown",
            ApiLevel: (int)Build.VERSION.SdkInt,
            SupportedAbis: abis,
            CpuCoreCount: System.Environment.ProcessorCount,
            TotalRamBytes: totalRam,
            AvailableRamBytes: availableRam,
            IsLowRamDevice: isLowRamDevice,
            TotalStorageBytes: totalStorage,
            AvailableStorageBytes: availableStorage);
    }
}