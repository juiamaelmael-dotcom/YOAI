using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.ViewModels;

/// <summary>One installed model card on the Models screen.</summary>
public partial class ModelItemViewModel : ObservableObject
{
    private readonly Func<ModelItemViewModel, Task> _verify;
    private readonly Func<ModelItemViewModel, Task> _setDefault;
    private readonly Func<ModelItemViewModel, Task> _remove;

    public ModelItemViewModel(
        ManagedModel managed,
        Func<ModelItemViewModel, Task> verify,
        Func<ModelItemViewModel, Task> setDefault,
        Func<ModelItemViewModel, Task> remove)
    {
        Managed = managed;
        _verify = verify;
        _setDefault = setDefault;
        _remove = remove;
    }

    public ManagedModel Managed { get; }
    public string Id => Managed.Model.Id;
    public string Title => Managed.Model.DisplayName;
    public bool IsDefault => Managed.Model.IsDefault;
    public bool CanSetDefault => !IsDefault && Managed.IsReady;

    public string Details =>
        $"{Managed.Model.Quantization ?? "unknown compression"} · {ByteSizeFormatter.Format(Managed.Model.SizeBytes)}";

    public string StatusText => Managed.Model.Status switch
    {
        DBValues.ModelStatus.Installed => "Installed",
        DBValues.ModelStatus.Downloading => "Download unfinished",
        DBValues.ModelStatus.Verifying => "Verification unfinished",
        _ => "Failed or damaged"
    };

    public string FileText => Managed.FileState switch
    {
        ModelFileState.Present => "File is on this phone.",
        ModelFileState.Missing => "File is missing.",
        _ => "File size does not match what was expected."
    };

    public string LicenseText
    {
        get
        {
            var license = Managed.License;
            if (license is null)
            {
                return "License: unknown";
            }

            var commercial = license.CommercialUse switch
            {
                DBValues.CommercialUse.Allowed => "allowed",
                DBValues.CommercialUse.Restricted => "restricted",
                DBValues.CommercialUse.Prohibited => "prohibited",
                _ => "not verified"
            };
            var attribution = license.AttributionRequired ? " · Attribution required" : string.Empty;
            return $"License: {license.Name} · Commercial use: {commercial}{attribution}";
        }
    }

    public string ChecksumText
    {
        get
        {
            var hash = Managed.Model.Sha256;
            return string.IsNullOrEmpty(hash)
                ? "No verified checksum recorded."
                : $"SHA-256 recorded at install: {hash}";
        }
    }

    [RelayCommand]
    private Task VerifyAsync() => _verify(this);

    [RelayCommand]
    private Task SetDefaultAsync() => _setDefault(this);

    [RelayCommand]
    private Task RemoveAsync() => _remove(this);
}
