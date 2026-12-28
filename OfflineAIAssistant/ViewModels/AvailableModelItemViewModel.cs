using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.ViewModels;

/// <summary>A catalog model that is not installed yet, shown under "Add a model".</summary>
public partial class AvailableModelItemViewModel : ObservableObject
{
    private readonly Func<AvailableModelItemViewModel, Task> _download;
    private readonly Func<AvailableModelItemViewModel, Task> _import;

    public AvailableModelItemViewModel(
        ModelCatalogEntry entry,
        Func<AvailableModelItemViewModel, Task> download,
        Func<AvailableModelItemViewModel, Task> import)
    {
        Entry = entry;
        _download = download;
        _import = import;
    }

    public ModelCatalogEntry Entry { get; }
    public string Title => $"{Entry.Label}: {Entry.DisplayName}";
    public string Description => Entry.Description;
    public string SizeText => $"{ByteSizeFormatter.Format(Entry.SizeBytes)} download";
    public string LicenseText => $"License: {Entry.LicenseName}";

    [RelayCommand]
    private Task DownloadAsync() => _download(this);

    [RelayCommand]
    private Task ImportFileAsync() => _import(this);
}
