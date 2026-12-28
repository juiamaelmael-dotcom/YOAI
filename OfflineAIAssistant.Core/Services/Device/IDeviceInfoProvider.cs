using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Device;

/// <summary>Reads raw device facts. The Android implementation lives in Platforms/Android.</summary>
public interface IDeviceInfoProvider
{
    Task<DeviceInfoSnapshot> GetSnapshotAsync();
}