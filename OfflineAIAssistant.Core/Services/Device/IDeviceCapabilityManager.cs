using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Device;

public interface IDeviceCapabilityManager
{
    Task<DeviceCapabilityReport> EvaluateAsync();
}