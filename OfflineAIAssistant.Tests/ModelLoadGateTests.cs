using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.ModelManagement;
using DbValues = OfflineAIAssistant.Models.DBValues;
using Xunit;

namespace OfflineAIAssistant.Tests;

public class ModelLoadGateTests
{
    private const long Gib = 1024L * 1024L * 1024L;
    private const string Hash = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    private static readonly DateTimeOffset Created = new(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);

    private static License License(string commercial = DbValues.CommercialUse.Allowed) => new(
        "lic", "Apache-2.0", "Apache-2.0", null, commercial, true, null, null, Created);

    private static ManagedModel Managed(
        string status = DbValues.ModelStatus.Installed,
        string? sha256 = Hash,
        string format = DbValues.ModelFormat.Gguf,
        string type = DbValues.ModelType.Chat,
        ModelFileState state = ModelFileState.Present,
        License? license = null,
        bool useDefaultLicense = true) =>
        new(
            new InstalledModel(
                "m1", "lic", "m1", "Model 1", type, format, "Q4", null, null, "m1.gguf", "models/m1.gguf",
                1000, 1000, sha256, null, status, false, Created, null, Created),
            useDefaultLicense ? License() : license,
            state,
            1000,
            0);

    private static DeviceCapabilityReport Device(DeviceTier tier = DeviceTier.Recommended, long? freeRam = 8 * Gib) =>
        new(
            new DeviceInfoSnapshot("Test", "Device", "16", 36, new[] { "arm64-v8a" }, 8, 11 * Gib, freeRam, false, 225 * Gib, 50 * Gib),
            tier,
            ModelCategory.Standard,
            Array.Empty<string>());

    [Fact]
    public void A_healthy_model_on_a_supported_phone_can_load()
    {
        var decision = ModelLoadGate.Evaluate(Managed(), Device());

        Assert.True(decision.CanLoad);
        Assert.Empty(decision.BlockingReasons);
        Assert.Empty(decision.Warnings);
    }

    [Theory]
    [InlineData(ModelFileState.Missing)]
    [InlineData(ModelFileState.WrongSize)]
    public void A_missing_or_wrong_sized_file_blocks_loading(ModelFileState state)
    {
        var decision = ModelLoadGate.Evaluate(Managed(state: state), Device());

        Assert.False(decision.CanLoad);
        Assert.NotEmpty(decision.BlockingReasons);
    }

    [Theory]
    [InlineData(DbValues.ModelStatus.Downloading)]
    [InlineData(DbValues.ModelStatus.Verifying)]
    [InlineData(DbValues.ModelStatus.Failed)]
    public void A_model_that_is_not_fully_installed_cannot_load(string status)
    {
        Assert.False(ModelLoadGate.Evaluate(Managed(status: status), Device()).CanLoad);
    }

    [Fact]
    public void A_model_without_a_recorded_checksum_cannot_load()
    {
        Assert.False(ModelLoadGate.Evaluate(Managed(sha256: null), Device()).CanLoad);
    }

    [Fact]
    public void An_unsupported_phone_blocks_loading()
    {
        Assert.False(ModelLoadGate.Evaluate(Managed(), Device(DeviceTier.Unsupported)).CanLoad);
    }

    [Fact]
    public void Only_gguf_chat_models_are_loadable_by_the_chat_engine()
    {
        Assert.False(ModelLoadGate.Evaluate(Managed(format: "onnx"), Device()).CanLoad);
        Assert.False(ModelLoadGate.Evaluate(Managed(type: DbValues.ModelType.Embedding), Device()).CanLoad);
    }

    [Fact]
    public void Little_free_memory_only_warns()
    {
        var decision = ModelLoadGate.Evaluate(Managed(), Device(freeRam: 100));

        Assert.True(decision.CanLoad);
        Assert.Single(decision.Warnings);
    }

    [Fact]
    public void License_problems_warn_without_blocking()
    {
        var unverified = ModelLoadGate.Evaluate(Managed(license: License(DbValues.CommercialUse.Unverified), useDefaultLicense: false), Device());
        var missing = ModelLoadGate.Evaluate(Managed(license: null, useDefaultLicense: false), Device());

        Assert.True(unverified.CanLoad);
        Assert.Single(unverified.Warnings);
        Assert.True(missing.CanLoad);
        Assert.Single(missing.Warnings);
    }
}
