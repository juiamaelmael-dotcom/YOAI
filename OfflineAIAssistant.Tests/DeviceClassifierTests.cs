using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Device;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class DeviceClassifierTests
{
    private const long Gib = 1024L * 1024L * 1024L;

    private static DeviceInfoSnapshot Snapshot(
        int api = 36,
        long? ram = 11 * Gib,
        bool lowRamDevice = false,
        long? freeStorage = 32 * Gib,
        string[]? abis = null,
        string release = "16") => new(
            Manufacturer: "Test",
            Model: "Device",
            AndroidRelease: release,
            ApiLevel: api,
            SupportedAbis: abis ?? new[] { "arm64-v8a", "armeabi-v7a" },
            CpuCoreCount: 8,
            TotalRamBytes: ram,
            AvailableRamBytes: ram is null ? null : ram / 4,
            IsLowRamDevice: lowRamDevice,
            TotalStorageBytes: 225 * Gib,
            AvailableStorageBytes: freeStorage);

    [Fact]
    public void A_strong_modern_device_is_recommended_with_large_models_and_no_warnings()
    {
        var report = DeviceClassifier.Classify(Snapshot());

        Assert.Equal(DeviceTier.Recommended, report.Tier);
        Assert.Equal(ModelCategory.Large, report.RecommendedCategory);
        Assert.Empty(report.Warnings);
    }

    [Fact]
    public void Eight_gib_recommended_devices_get_standard_models()
    {
        var report = DeviceClassifier.Classify(Snapshot(ram: 8 * Gib));

        Assert.Equal(DeviceTier.Recommended, report.Tier);
        Assert.Equal(ModelCategory.Standard, report.RecommendedCategory);
    }

    [Theory]
    [InlineData(3 * Gib - 1, DeviceTier.Unsupported)]
    [InlineData(3 * Gib, DeviceTier.Limited)]
    [InlineData(5 * Gib - 1, DeviceTier.Limited)]
    [InlineData(5 * Gib, DeviceTier.Minimum)]
    [InlineData(7 * Gib - 1, DeviceTier.Minimum)]
    [InlineData(7 * Gib, DeviceTier.Recommended)]
    public void Memory_boundaries_decide_the_tier(long ram, DeviceTier expected)
    {
        var report = DeviceClassifier.Classify(Snapshot(ram: ram));

        Assert.Equal(expected, report.Tier);
    }

    [Fact]
    public void Unsupported_devices_get_no_model_category_and_a_reason()
    {
        var report = DeviceClassifier.Classify(Snapshot(ram: 2 * Gib));

        Assert.Equal(DeviceTier.Unsupported, report.Tier);
        Assert.Equal(ModelCategory.None, report.RecommendedCategory);
        Assert.Single(report.Warnings);
    }

    [Fact]
    public void Android_older_than_10_is_unsupported()
    {
        var report = DeviceClassifier.Classify(Snapshot(api: 28, release: "9"));

        Assert.Equal(DeviceTier.Unsupported, report.Tier);
    }

    [Fact]
    public void Android_10_is_accepted_but_capped_at_minimum()
    {
        var report = DeviceClassifier.Classify(Snapshot(api: 29, release: "10"));

        Assert.Equal(DeviceTier.Minimum, report.Tier);
        Assert.NotEmpty(report.Warnings);
    }

    [Fact]
    public void Android_13_with_enough_memory_can_be_recommended()
    {
        var report = DeviceClassifier.Classify(Snapshot(api: 33, ram: 8 * Gib, release: "13"));

        Assert.Equal(DeviceTier.Recommended, report.Tier);
    }

    [Fact]
    public void A_device_without_arm64_is_unsupported()
    {
        var report = DeviceClassifier.Classify(Snapshot(abis: new[] { "x86_64" }));

        Assert.Equal(DeviceTier.Unsupported, report.Tier);
    }

    [Fact]
    public void Androids_low_ram_flag_caps_the_tier_at_limited()
    {
        var report = DeviceClassifier.Classify(Snapshot(lowRamDevice: true));

        Assert.Equal(DeviceTier.Limited, report.Tier);
        Assert.Equal(ModelCategory.Compact, report.RecommendedCategory);
    }

    [Theory]
    [InlineData(4 * Gib - 1, DeviceTier.Limited)]
    [InlineData(4 * Gib, DeviceTier.Recommended)]
    public void Free_storage_below_four_gib_caps_the_tier_at_limited(long freeStorage, DeviceTier expected)
    {
        var report = DeviceClassifier.Classify(Snapshot(freeStorage: freeStorage));

        Assert.Equal(expected, report.Tier);
    }

    [Fact]
    public void Unreadable_memory_is_treated_as_limited_with_a_warning()
    {
        var report = DeviceClassifier.Classify(Snapshot(ram: null));

        Assert.Equal(DeviceTier.Limited, report.Tier);
        Assert.NotEmpty(report.Warnings);
    }

    [Fact]
    public void Unreadable_storage_adds_a_warning_without_lowering_the_tier()
    {
        var report = DeviceClassifier.Classify(Snapshot(freeStorage: null));

        Assert.Equal(DeviceTier.Recommended, report.Tier);
        Assert.Single(report.Warnings);
    }
}
