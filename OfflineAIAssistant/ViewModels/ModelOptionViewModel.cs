using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.ViewModels;

/// <summary>One selectable model card in the wizard.</summary>
public partial class ModelOptionViewModel : ObservableObject
{
    private readonly Action<ModelOptionViewModel> _onSelected;

    public ModelOptionViewModel(
        ModelCatalogEntry entry,
        string warningText,
        bool isAvailable,
        Action<ModelOptionViewModel> onSelected)
    {
        Entry = entry;
        WarningText = warningText;
        IsAvailable = isAvailable;
        _onSelected = onSelected;
    }

    public ModelCatalogEntry Entry { get; }

    public string Title => $"{Entry.Label}: {Entry.DisplayName}";
    public string Description => Entry.Description;
    public string SizeText => $"{ByteSizeFormatter.Format(Entry.SizeBytes)} download";
    public string LicenseText => $"License: {Entry.LicenseName}";
    public string WarningText { get; }
    public bool HasWarning => !string.IsNullOrEmpty(WarningText);
    public bool IsAvailable { get; }
    public double CardOpacity => IsAvailable ? 1.0 : 0.5;

    [ObservableProperty]
    private bool isSelected;

    [RelayCommand]
    private void Select()
    {
        if (IsAvailable)
        {
            _onSelected(this);
        }
    }
}
