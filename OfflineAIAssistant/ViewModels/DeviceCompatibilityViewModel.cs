using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Device;

namespace OfflineAIAssistant.ViewModels;

public partial class DeviceCompatibilityViewModel : BaseViewModel
{
    private readonly IDeviceCapabilityManager _deviceCapabilityManager;

    public DeviceCompatibilityViewModel(IDeviceCapabilityManager deviceCapabilityManager)
    {
        _deviceCapabilityManager = deviceCapabilityManager;
        Title = "Device compatibility";
    }

    [ObservableProperty]
    private string resultTitle = "Checking your device...";

    [ObservableProperty]
    private string resultSummary = string.Empty;

    [ObservableProperty]
    private string deviceText = "-";

    [ObservableProperty]
    private string androidVersionText = "-";

    [ObservableProperty]
    private string processorText = "-";

    [ObservableProperty]
    private string totalRamText = "-";

    [ObservableProperty]
    private string availableRamText = "-";

    [ObservableProperty]
    private string storageText = "-";

    [ObservableProperty]
    private string modelCategoryText = "-";

    [ObservableProperty]
    private string modelCategoryDescription = string.Empty;

    [ObservableProperty]
    private bool hasWarnings;

    public ObservableCollection<string> Warnings { get; } = [];

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            IsBusy = true;
            var report = await _deviceCapabilityManager.EvaluateAsync();
            ApplyReport(report);
        }
        catch (Exception ex)
        {
            ResultTitle = "Could not check this device";
            ResultSummary = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyReport(DeviceCapabilityReport report)
    {
        var info = report.Info;

        (ResultTitle, ResultSummary) = DescribeTier(report.Tier);
        (ModelCategoryText, ModelCategoryDescription) = DescribeCategory(report.RecommendedCategory);

        DeviceText = $"{info.Manufacturer} {info.Model}".Trim();
        AndroidVersionText = $"Android {info.AndroidRelease} (API {info.ApiLevel})";
        ProcessorText = $"{info.PrimaryAbi}, {info.CpuCoreCount} cores";
        TotalRamText = ByteSizeFormatter.Format(info.TotalRamBytes);
        AvailableRamText = ByteSizeFormatter.Format(info.AvailableRamBytes);
        StorageText = info.AvailableStorageBytes is null
            ? "Unknown"
            : $"{ByteSizeFormatter.Format(info.AvailableStorageBytes)} free of {ByteSizeFormatter.Format(info.TotalStorageBytes)}";

        Warnings.Clear();
        foreach (var warning in report.Warnings)
        {
            Warnings.Add(warning);
        }

        HasWarnings = Warnings.Count > 0;
    }

    private static (string Title, string Summary) DescribeTier(DeviceTier tier) => tier switch
    {
        DeviceTier.Recommended => (
            "Recommended device",
            "This device meets the recommended specifications for on-device AI."),
        DeviceTier.Minimum => (
            "Minimum-compatible device",
            "This device meets the minimum requirements. Smaller models are advised for stability."),
        DeviceTier.Limited => (
            "Limited device",
            "The app can run, but only compact models are advisable and some features may be slow."),
        _ => (
            "Unsupported device",
            "This device does not meet the requirements for on-device AI. See the warnings below.")
    };

    private static (string Name, string Description) DescribeCategory(ModelCategory category) => category switch
    {
        ModelCategory.Large => (
            "Large models",
            "Larger compressed (quantized) models may be possible, depending on the model's actual size, your free storage, and engine support."),
        ModelCategory.Standard => (
            "Standard models",
            "Mid-sized compressed (quantized) models should be a reasonable fit, depending on free storage and engine support."),
        ModelCategory.Compact => (
            "Compact models",
            "Small, heavily compressed (quantized) models are the safest choice for stability on this device."),
        _ => (
            "None",
            "This device is not suitable for on-device AI models.")
    };
}