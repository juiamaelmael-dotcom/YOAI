namespace OfflineAIAssistant.Models;

public sealed record DeviceCapabilityReport(
    DeviceInfoSnapshot Info,
    DeviceTier Tier,
    ModelCategory RecommendedCategory,
    IReadOnlyList<string> Warnings);

