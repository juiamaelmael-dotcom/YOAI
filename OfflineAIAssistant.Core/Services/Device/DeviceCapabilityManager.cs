using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Device;

public sealed class DeviceCapabilityManager : IDeviceCapabilityManager
{
    private readonly IDeviceInfoProvider _infoProvider;

    public DeviceCapabilityManager(IDeviceInfoProvider infoProvider)
    {
        _infoProvider = infoProvider;
    }

    public async Task<DeviceCapabilityReport> EvaluateAsync()
    {
        var info = await _infoProvider.GetSnapshotAsync();
        return DeviceClassifier.Classify(info);
    }
}