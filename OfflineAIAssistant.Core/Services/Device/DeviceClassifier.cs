using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Device;

/// <summary>Turns a device snapshot into a tier. Pure C#: no Android or MAUI types.</summary>
public static class DeviceClassifier
{
    public static DeviceCapabilityReport Classify(DeviceInfoSnapshot info)
    {
        // 1. Hard blockers.
        if (info.ApiLevel < DeviceRequirements.MinimumApiLevel)
        {
            return Unsupported(info, $"Android {info.AndroidRelease} is too old. Android 10 or newer is required.");
        }

        if (!info.SupportsArm64)
        {
            return Unsupported(info,
                "This device does not report a 64-bit ARM processor (arm64-v8a), which the on-device AI engine is expected to need.");
        }

        var warnings = new List<string>();
        var tier = DeviceTier.Recommended;

        // 2. Memory.
        if (info.TotalRamBytes is not long totalRam)
        {
            tier = Cap(tier, DeviceTier.Limited);
            warnings.Add("The device's memory size could not be read, so it is treated as limited.");
        }
        else if (totalRam < DeviceRequirements.UnsupportedBelowRamBytes)
        {
            return Unsupported(info,
                $"This device has too little memory ({ByteSizeFormatter.Format(totalRam)}) to run on-device AI models reliably.");
        }
        else if (totalRam < DeviceRequirements.MinimumRamBytes)
        {
            tier = Cap(tier, DeviceTier.Limited);
            warnings.Add("This device has limited memory. Only compact models are advisable, and the app may be slow.");
        }
        else if (totalRam < DeviceRequirements.RecommendedRamBytes)
        {
            tier = Cap(tier, DeviceTier.Minimum);
            warnings.Add("This device has less memory than recommended (8 GB or more). Larger models may be unreliable.");
        }

        // 3. Android version.
        if (info.ApiLevel < DeviceRequirements.RecommendedApiLevel)
        {
            tier = Cap(tier, DeviceTier.Minimum);
            warnings.Add($"Android 13 or newer is recommended. This device runs Android {info.AndroidRelease}.");
        }

        // 4. Android's own low-RAM flag.
        if (info.IsLowRamDevice)
        {
            tier = Cap(tier, DeviceTier.Limited);
            warnings.Add("Android reports this as a low-RAM device.");
        }

        // 5. Storage.
        if (info.AvailableStorageBytes is not long freeStorage)
        {
            warnings.Add("Free storage could not be read. Check that you have several GB free before downloading a model.");
        }
        else if (freeStorage < DeviceRequirements.LowStorageBytes)
        {
            tier = Cap(tier, DeviceTier.Limited);
            warnings.Add($"Free storage is low ({ByteSizeFormatter.Format(freeStorage)}). AI models need several GB, so free up space first.");
        }

        var category = tier switch
        {
            DeviceTier.Recommended when info.TotalRamBytes >= DeviceRequirements.LargeModelRamBytes => ModelCategory.Large,
            DeviceTier.Recommended => ModelCategory.Standard,
            _ => ModelCategory.Compact
        };

        return new DeviceCapabilityReport(info, tier, category, warnings);
    }

    private static DeviceTier Cap(DeviceTier current, DeviceTier max) => current > max ? max : current;

    private static DeviceCapabilityReport Unsupported(DeviceInfoSnapshot info, string reason) =>
        new(info, DeviceTier.Unsupported, ModelCategory.None, [reason]);
}