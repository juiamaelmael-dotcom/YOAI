using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.ModelManagement;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ModelFitCheckerTests
{
    private const long Mib = 1024L * 1024L;

    private static ModelCatalogEntry Entry(long size) => new(
        Id: "e", Label: "L", DisplayName: "D", Description: "d", Quantization: "Q",
        FileName: "f.gguf", DownloadUrl: "https://example.invalid/f.gguf", SizeBytes: size,
        Sha256: new string('A', 64), LicenseName: "Apache-2.0", LicenseUrl: "https://example.invalid", SourceName: "s");

    private static DeviceInfoSnapshot Device(long? freeStorage, long? freeRam) => new(
        "Test", "Device", "16", 36, new[] { "arm64-v8a" }, 8,
        11 * 1024 * Mib, freeRam, false, 225 * 1024 * Mib, freeStorage);

    [Fact]
    public void Storage_must_cover_the_download_plus_the_safety_margin()
    {
        var entry = Entry(100 * Mib);   // needs 100 + 512 = 612 MiB free

        Assert.True(ModelFitChecker.Evaluate(entry, Device(612 * Mib, null)).HasEnoughStorage);
        Assert.False(ModelFitChecker.Evaluate(entry, Device(612 * Mib - 1, null)).HasEnoughStorage);
    }

    [Fact]
    public void Bytes_already_downloaded_reduce_the_storage_needed()
    {
        var entry = Entry(100 * Mib);

        var result = ModelFitChecker.Evaluate(entry, Device(562 * Mib, null), alreadyDownloadedBytes: 50 * Mib);

        Assert.True(result.HasEnoughStorage);
        Assert.Equal(562 * Mib, result.RequiredStorageBytes);
    }

    [Fact]
    public void Unknown_free_storage_does_not_block()
    {
        Assert.True(ModelFitChecker.Evaluate(Entry(100 * Mib), Device(null, null)).HasEnoughStorage);
    }

    [Fact]
    public void Memory_estimate_is_file_size_times_1_25_plus_512_mib()
    {
        var entry = Entry(100 * Mib);

        Assert.Equal(637 * Mib, ModelFitChecker.EstimateMemoryBytes(entry));
        Assert.True(ModelFitChecker.Evaluate(entry, Device(null, 637 * Mib)).MemoryLooksSufficient);
        Assert.False(ModelFitChecker.Evaluate(entry, Device(null, 637 * Mib - 1)).MemoryLooksSufficient);
    }

    [Fact]
    public void The_measured_free_memory_fits_fast_and_balanced_but_not_advanced()
    {
        // On-device measurements: 3.1 GiB was free after loading the larger 2B model.
        var freeRam = (long)(3.1 * 1024 * Mib);

        Assert.True(ModelFitChecker.Evaluate(ModelCatalog.ChatModels.Single(entry => entry.Id == "qwen3.5-0.8b-q4_0"), Device(null, freeRam)).MemoryLooksSufficient);
        Assert.True(ModelFitChecker.Evaluate(ModelCatalog.ChatModels.Single(entry => entry.Id == "qwen3.5-2b-q4_k_m"), Device(null, freeRam)).MemoryLooksSufficient);
        Assert.False(ModelFitChecker.Evaluate(ModelCatalog.ChatModels.Single(entry => entry.Id == "qwen3.5-4b-q4_k_m"), Device(null, freeRam)).MemoryLooksSufficient);
    }
}
