using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Dialogs;
using OfflineAIAssistant.Services.ModelManagement;
using OfflineAIAssistant.Services.Navigation;

namespace OfflineAIAssistant.ViewModels;

public partial class ModelsViewModel : BaseViewModel
{
    private readonly IModelManager _manager;
    private readonly IModelInstaller _installer;
    private readonly IModelFilePicker _filePicker;
    private readonly IBackgroundWorkService _backgroundDownload;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;

    private CancellationTokenSource? _cancellation;

    public ModelsViewModel(
        IModelManager manager,
        IModelInstaller installer,
        IModelFilePicker filePicker,
        IBackgroundWorkService backgroundDownload,
        IDialogService dialogs,
        INavigationService navigation)
    {
        _manager = manager;
        _installer = installer;
        _filePicker = filePicker;
        _backgroundDownload = backgroundDownload;
        _dialogs = dialogs;
        _navigation = navigation;
        Title = "Models";
    }

    public ObservableCollection<ModelItemViewModel> Installed { get; } = [];
    public ObservableCollection<AvailableModelItemViewModel> Available { get; } = [];

    [ObservableProperty]
    private bool hasNoModels;

    [ObservableProperty]
    private bool hasAvailable;

    [ObservableProperty]
    private string modelsBytesText = "-";

    [ObservableProperty]
    private string partialBytesText = "-";

    [ObservableProperty]
    private string databaseBytesText = "-";

    [ObservableProperty]
    private string freeBytesText = "-";

    [ObservableProperty]
    private bool hasOrphans;

    [ObservableProperty]
    private string orphanText = string.Empty;

    [ObservableProperty]
    private bool isWorking;

    [ObservableProperty]
    private string operationText = string.Empty;

    [ObservableProperty]
    private double operationFraction;

    [ObservableProperty]
    private string operationProgressText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOperationMessage))]
    private string operationMessage = string.Empty;

    public bool HasOperationMessage => !string.IsNullOrEmpty(OperationMessage);

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var managed = await _manager.ListAsync();
            Installed.Clear();
            foreach (var model in managed)
            {
                Installed.Add(new ModelItemViewModel(model, VerifyModelAsync, SetDefaultModelAsync, RemoveModelAsync));
            }

            HasNoModels = Installed.Count == 0;
            Available.Clear();
            foreach (var entry in ModelCatalog.All.Where(entry => !managed.Any(model => model.Model.Id == entry.Id && model.IsReady)))
            {
                Available.Add(new AvailableModelItemViewModel(entry, DownloadModelAsync, ImportModelAsync));
            }

            HasAvailable = Available.Count > 0;
            var storage = await _manager.GetStorageSummaryAsync();
            ModelsBytesText = ByteSizeFormatter.Format(storage.ModelBytes);
            PartialBytesText = ByteSizeFormatter.Format(storage.PartialDownloadBytes);
            DatabaseBytesText = ByteSizeFormatter.Format(storage.DatabaseBytes);
            FreeBytesText = storage.FreeBytes is null
                ? "Unknown"
                : $"{ByteSizeFormatter.Format(storage.FreeBytes)} of {ByteSizeFormatter.Format(storage.TotalBytes)}";

            var orphans = await _manager.FindOrphansAsync();
            HasOrphans = orphans.Count > 0;
            OrphanText = $"{orphans.Count} unused file(s) using {ByteSizeFormatter.Format(orphans.Sum(orphan => orphan.SizeBytes))}.";
        }
        catch (Exception ex)
        {
            OperationMessage = $"Could not load the model list: {ex.Message}";
        }
    }

    private Task VerifyModelAsync(ModelItemViewModel item) =>
        RunAsync($"Checking {item.Title}...", async token =>
        {
            var progress = new Progress<double>(fraction =>
            {
                OperationFraction = fraction;
                OperationProgressText = $"{fraction:P0} checked";
            });
            var result = await _manager.VerifyIntegrityAsync(item.Id, progress, token);
            OperationMessage = result.Outcome switch
            {
                IntegrityOutcome.Verified => $"{item.Title}: the checksum matches. The file is intact. SHA-256: {result.ActualSha256}",
                IntegrityOutcome.Mismatch => $"{item.Title}: the file does not match its checksum and may be damaged. Remove it and download it again. Expected: {result.ExpectedSha256}; actual: {result.ActualSha256}",
                IntegrityOutcome.FileMissing => $"{item.Title}: the file is missing.",
                _ => $"{item.Title}: no checksum was recorded, so it cannot be checked."
            };
        });

    private async Task SetDefaultModelAsync(ModelItemViewModel item)
    {
        if (IsWorking)
        {
            return;
        }

        if (!await _manager.SetDefaultAsync(item.Id))
        {
            OperationMessage = $"Could not set {item.Title} as the default model.";
            return;
        }

        OperationMessage = $"{item.Title} is now the default model.";
        await LoadAsync();
    }

    private async Task RemoveModelAsync(ModelItemViewModel item)
    {
        if (IsWorking)
        {
            return;
        }

        var isOnlyUsableModel = item.Managed.IsReady && Installed.Count(model => model.Managed.IsReady) <= 1;
        var message =
            $"The file for {item.Title} ({ByteSizeFormatter.Format(item.Managed.Model.SizeBytes)}) will be deleted from this phone. " +
            "Your conversations are kept." +
            (isOnlyUsableModel ? " This is your only model, so you will need to set one up again to use the assistant." : string.Empty);
        if (!await _dialogs.ConfirmAsync("Remove model?", message, "Remove", "Keep"))
        {
            return;
        }

        await RunAsync($"Removing {item.Title}...", token => _manager.RemoveAsync(item.Id, token));
        if (!(await _manager.ListAsync()).Any(model => model.IsReady))
        {
            await _navigation.GoToAsync(Routes.Setup);
        }
    }

    private Task DownloadModelAsync(AvailableModelItemViewModel item) =>
        RunAsync($"Downloading {item.Entry.DisplayName}...", async token =>
        {
            await _installer.InstallAsync(item.Entry, new Progress<InstallProgress>(OnInstallProgress), token);
            OperationMessage = $"{item.Entry.DisplayName} is installed and verified.";
        }, backgroundDownload: true);

    private async Task ImportModelAsync(AvailableModelItemViewModel item)
    {
        if (IsWorking)
        {
            return;
        }

        var picked = await _filePicker.PickAsync();
        if (picked is null)
        {
            return;
        }

        if (!string.Equals(picked.FileName, item.Entry.FileName, StringComparison.OrdinalIgnoreCase))
        {
            OperationMessage = $"Please choose the file named {item.Entry.FileName}. You chose {picked.FileName}.";
            return;
        }

        await RunAsync($"Importing {item.Entry.DisplayName}...", async token =>
        {
            await using var stream = await picked.OpenReadAsync();
            await _installer.ImportAsync(item.Entry, stream, new Progress<InstallProgress>(OnInstallProgress), token);
            OperationMessage = $"{item.Entry.DisplayName} is installed and verified.";
        });
    }

    [RelayCommand]
    private async Task ImportCustomModelAsync()
    {
        if (IsWorking)
        {
            return;
        }

        var picked = await _filePicker.PickAsync();
        if (picked is null)
        {
            return;
        }

        await RunAsync($"Importing {picked.FileName}...", async token =>
        {
            await using var stream = await picked.OpenReadAsync();
            var model = await _installer.ImportCustomChatAsync(
                picked.FileName,
                stream,
                new Progress<InstallProgress>(OnInstallProgress),
                token);
            OperationMessage = $"{model.DisplayName} was imported. Check its license and ensure it uses a supported ChatML chat format before making it your default.";
        });
    }

    [RelayCommand]
    private async Task CleanUpAsync()
    {
        if (IsWorking)
        {
            return;
        }

        if (!await _dialogs.ConfirmAsync("Clean up unused files?", OrphanText, "Delete", "Keep"))
        {
            return;
        }

        await RunAsync("Cleaning up...", async token =>
        {
            var freed = await _manager.DeleteOrphansAsync(token);
            OperationMessage = $"Freed {ByteSizeFormatter.Format(freed)}.";
        });
    }

    [RelayCommand]
    private void CancelOperation() => _cancellation?.Cancel();

    private async Task RunAsync(string startText, Func<CancellationToken, Task> operation, bool backgroundDownload = false)
    {
        if (IsWorking)
        {
            return;
        }

        _cancellation = new CancellationTokenSource();
        IsWorking = true;
        OperationMessage = string.Empty;
        OperationText = startText;
        OperationFraction = 0;
        OperationProgressText = string.Empty;
        var backgroundServiceStarted = false;

        try
        {
            if (backgroundDownload)
            {
                _backgroundDownload.Start(startText);
                backgroundServiceStarted = true;
            }

            await operation(_cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            OperationMessage = "Cancelled. An unfinished download can be resumed later.";
        }
        catch (InsufficientStorageException ex)
        {
            OperationMessage = ex.Message + " Free up space and try again.";
        }
        catch (ModelIntegrityException)
        {
            OperationMessage = "The file did not pass the safety check and was deleted.";
        }
        catch (ModelImportException ex)
        {
            OperationMessage = ex.Message;
        }
        catch (DownloadException ex)
        {
            OperationMessage = ex.Message;
        }
        catch (Exception ex)
        {
            OperationMessage = $"Something went wrong: {ex.Message}";
        }
        finally
        {
            try
            {
                if (backgroundServiceStarted)
                {
                    _backgroundDownload.Stop();
                }
            }
            finally
            {
                IsWorking = false;
                _cancellation?.Dispose();
                _cancellation = null;
            }
        }

        await LoadAsync();
    }

    private void OnInstallProgress(InstallProgress progress)
    {
        switch (progress.Stage)
        {
            case InstallStage.CheckingStorage:
                OperationProgressText = "Checking storage...";
                break;
            case InstallStage.Downloading:
                OperationFraction = progress.Fraction;
                if (IsWorking && OperationText.StartsWith("Downloading ", StringComparison.Ordinal))
                {
                    _backgroundDownload.UpdateProgress(
                        progress.BytesDone,
                        progress.BytesTotal,
                        progress.BytesTotal > 0
                            ? $"{ByteSizeFormatter.Format(progress.BytesDone)} of {ByteSizeFormatter.Format(progress.BytesTotal)}"
                            : "Downloading model...");
                }

                OperationProgressText = progress.BytesTotal <= 0
                    ? $"{ByteSizeFormatter.Format(progress.BytesDone)} copied"
                    : $"{ByteSizeFormatter.Format(progress.BytesDone)} of {ByteSizeFormatter.Format(progress.BytesTotal)} ({progress.Fraction:P0})";
                break;
            case InstallStage.Verifying:
                OperationFraction = progress.Fraction;
                OperationProgressText = $"Verifying: {progress.Fraction:P0} checked";
                if (IsWorking && OperationText.StartsWith("Downloading ", StringComparison.Ordinal))
                {
                    _backgroundDownload.UpdateProgress(progress.BytesDone, progress.BytesTotal, "Verifying model...");
                }

                break;
            case InstallStage.Finishing:
                OperationFraction = 1;
                OperationProgressText = "Finishing...";
                break;
        }
    }
}
