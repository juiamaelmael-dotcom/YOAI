using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Device;
using OfflineAIAssistant.Services.ModelManagement;
using OfflineAIAssistant.Services.Navigation;
using OfflineAIAssistant.Services.Setup;

namespace OfflineAIAssistant.ViewModels;

public partial class SetupWizardViewModel : BaseViewModel
{
    private const int StepCount = 6;

    private readonly IDeviceCapabilityManager _deviceManager;
    private readonly IModelInstaller _installer;
    private readonly IModelFilePicker _filePicker;
    private readonly IBackgroundWorkService _backgroundDownload;
    private readonly ISetupStateService _setupState;
    private readonly INavigationService _navigation;

    private DeviceCapabilityReport? _deviceReport;
    private CancellationTokenSource? _cancellation;
    private ModelOptionViewModel? _selectedOption;
    private bool _lastWasImport;

    public SetupWizardViewModel(
        IDeviceCapabilityManager deviceManager,
        IModelInstaller installer,
        IModelFilePicker filePicker,
        IBackgroundWorkService backgroundDownload,
        ISetupStateService setupState,
        INavigationService navigation)
    {
        _deviceManager = deviceManager;
        _installer = installer;
        _filePicker = filePicker;
        _backgroundDownload = backgroundDownload;
        _setupState = setupState;
        _navigation = navigation;
        Title = "Setup";
    }

    // ----- Which step is showing -----

    [ObservableProperty]
    private SetupStep currentStep = SetupStep.Welcome;

    partial void OnCurrentStepChanged(SetupStep value) => RefreshNavigation();

    public bool IsWelcomeStep => CurrentStep == SetupStep.Welcome;
    public bool IsPrivacyStep => CurrentStep == SetupStep.Privacy;
    public bool IsDeviceStep => CurrentStep == SetupStep.Device;
    public bool IsModelStep => CurrentStep == SetupStep.Model;
    public bool IsDownloadStep => CurrentStep == SetupStep.Download;
    public bool IsDoneStep => CurrentStep == SetupStep.Done;

    public string StepText => $"Step {(int)CurrentStep + 1} of {StepCount}";
    public double StepProgress => ((int)CurrentStep + 1) / (double)StepCount;

    public string NextButtonText => CurrentStep switch
    {
        SetupStep.Welcome => "Get started",
        SetupStep.Privacy => "I understand",
        SetupStep.Device => "Continue",
        SetupStep.Model => "Download model",
        SetupStep.Done => "Enter the app",
        _ => "Next"
    };

    public bool ShowNext => CurrentStep != SetupStep.Download;
    public bool ShowBack => CurrentStep is SetupStep.Privacy or SetupStep.Device or SetupStep.Model or SetupStep.Download;
    public bool ShowCancel => IsInstalling;
    public bool ShowRetry => InstallFailed && !IsInstalling && !_lastWasImport;

    // ----- Device step -----

    [ObservableProperty]
    private bool isCheckingDevice;

    partial void OnIsCheckingDeviceChanged(bool value) => RefreshNavigation();

    [ObservableProperty]
    private bool deviceCheckComplete;

    partial void OnDeviceCheckCompleteChanged(bool value) => RefreshNavigation();

    [ObservableProperty]
    private bool isDeviceBlocked;

    partial void OnIsDeviceBlockedChanged(bool value) => RefreshNavigation();

    [ObservableProperty]
    private string deviceTitle = string.Empty;

    [ObservableProperty]
    private string deviceSummary = string.Empty;

    [ObservableProperty]
    private string deviceDetails = string.Empty;

    [ObservableProperty]
    private bool hasDeviceWarnings;

    public ObservableCollection<string> DeviceWarnings { get; } = [];

    // ----- Model step -----

    public ObservableCollection<ModelOptionViewModel> ModelOptions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImportMessage))]
    private string importMessage = string.Empty;

    public bool HasImportMessage => !string.IsNullOrEmpty(ImportMessage);

    // ----- Download step -----

    [ObservableProperty]
    private bool isInstalling;

    partial void OnIsInstallingChanged(bool value) => RefreshNavigation();

    [ObservableProperty]
    private bool installFailed;

    partial void OnInstallFailedChanged(bool value) => RefreshNavigation();

    [ObservableProperty]
    private string installStageText = "Preparing...";

    [ObservableProperty]
    private double installFraction;

    [ObservableProperty]
    private string installProgressText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrorText))]
    private string errorText = string.Empty;

    public bool HasErrorText => !string.IsNullOrEmpty(ErrorText);

    // ----- Done step -----

    [ObservableProperty]
    private string doneSummary = string.Empty;

    // ----- Commands -----

    private bool CanGoNext() => CurrentStep switch
    {
        SetupStep.Device => DeviceCheckComplete && !IsDeviceBlocked && !IsCheckingDevice,
        SetupStep.Model => _selectedOption is { IsAvailable: true },
        SetupStep.Download => false,
        _ => true
    };

    private bool CanGoBack() => ShowBack && !IsInstalling && !IsCheckingDevice;

    private bool CanImport() => CurrentStep == SetupStep.Model && !IsInstalling;

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextAsync()
    {
        switch (CurrentStep)
        {
            case SetupStep.Welcome:
                CurrentStep = SetupStep.Privacy;
                break;

            case SetupStep.Privacy:
                CurrentStep = SetupStep.Device;
                await CheckDeviceAsync();
                break;

            case SetupStep.Device:
                CurrentStep = SetupStep.Model;
                PrepareModelOptions();
                break;

            case SetupStep.Model:
                CurrentStep = SetupStep.Download;
                await StartInstallAsync();
                break;

            case SetupStep.Done:
                _setupState.MarkCompleted();
                await _navigation.GoToAsync(Routes.Chat);
                break;
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        CurrentStep = CurrentStep switch
        {
            SetupStep.Privacy => SetupStep.Welcome,
            SetupStep.Device => SetupStep.Privacy,
            SetupStep.Model => SetupStep.Device,
            SetupStep.Download => SetupStep.Model,
            _ => CurrentStep
        };
    }

    [RelayCommand]
    private Task RecheckDeviceAsync() => CheckDeviceAsync();

    [RelayCommand]
    private Task RetryDownloadAsync() => StartInstallAsync();

    [RelayCommand]
    private void CancelDownload() => _cancellation?.Cancel();

    [RelayCommand(CanExecute = nameof(CanImport))]
    private async Task ImportModelAsync()
    {
        var picked = await _filePicker.PickAsync();
        if (picked is null)
        {
            return;
        }

        var entry = ModelCatalog.FindChatByFileName(picked.FileName);
        if (entry is null)
        {
            ImportMessage =
                $"\"{picked.FileName}\" is not a supported model file. Supported files: " +
                string.Join(", ", ModelCatalog.ChatModels.Select(model => model.FileName)) + ".";
            return;
        }

        ImportMessage = string.Empty;
        var option = ModelOptions.FirstOrDefault(candidate => candidate.Entry.Id == entry.Id);
        if (option is not null)
        {
            Select(option);
        }

        CurrentStep = SetupStep.Download;
        await RunInstallAsync(entry, isImport: true, async (progress, token) =>
        {
            await using var stream = await picked.OpenReadAsync();
            return await _installer.ImportAsync(entry, stream, progress, token);
        });
    }

    // ----- Device check -----

    private async Task CheckDeviceAsync()
    {
        IsCheckingDevice = true;
        DeviceCheckComplete = false;

        try
        {
            var report = await _deviceManager.EvaluateAsync();
            _deviceReport = report;

            (DeviceTitle, DeviceSummary) = DescribeTier(report.Tier);
            DeviceDetails =
                $"{report.Info.Manufacturer} {report.Info.Model}, Android {report.Info.AndroidRelease}, " +
                $"{ByteSizeFormatter.Format(report.Info.TotalRamBytes)} memory, " +
                $"{ByteSizeFormatter.Format(report.Info.AvailableStorageBytes)} free storage";

            DeviceWarnings.Clear();
            foreach (var warning in report.Warnings)
            {
                DeviceWarnings.Add(warning);
            }

            HasDeviceWarnings = DeviceWarnings.Count > 0;
            IsDeviceBlocked = report.Tier == DeviceTier.Unsupported;
        }
        catch (Exception ex)
        {
            // Stability first: without a result, do not let setup continue.
            _deviceReport = null;
            DeviceTitle = "Could not check this device";
            DeviceSummary = ex.Message;
            DeviceDetails = string.Empty;
            DeviceWarnings.Clear();
            HasDeviceWarnings = false;
            IsDeviceBlocked = true;
        }
        finally
        {
            DeviceCheckComplete = true;
            IsCheckingDevice = false;
        }
    }

    private static (string Title, string Summary) DescribeTier(DeviceTier tier) => tier switch
    {
        DeviceTier.Recommended => ("Your phone is well suited", "It meets the recommended specifications for on-device AI."),
        DeviceTier.Minimum => ("Your phone meets the minimum requirements", "Smaller models are advised for stability."),
        DeviceTier.Limited => ("Your phone has limited resources", "The app can run, but only the smaller model is advisable."),
        _ => ("This phone is not supported", "It does not meet the requirements for running AI on the device reliably.")
    };

    // ----- Model choice -----

    private void PrepareModelOptions()
    {
        ModelOptions.Clear();
        _selectedOption = null;
        ImportMessage = string.Empty;

        var info = _deviceReport?.Info;
        var tier = _deviceReport?.Tier ?? DeviceTier.Limited;

        foreach (var entry in ModelCatalog.ChatModels)
        {
            var warning = string.Empty;
            var available = true;

            if (info is not null)
            {
                var fit = ModelFitChecker.Evaluate(entry, info);

                if (!fit.HasEnoughStorage)
                {
                    available = false;
                    warning =
                        $"Not enough free storage: {ByteSizeFormatter.Format(fit.RequiredStorageBytes)} needed, " +
                        $"{ByteSizeFormatter.Format(fit.AvailableStorageBytes)} free.";
                }
                else if (!fit.MemoryLooksSufficient)
                {
                    warning = "Your phone has little free memory right now. Close other apps first, or choose the Fast model.";
                }
                else if (tier == DeviceTier.Limited && entry.Id != ModelCatalog.Default.Id)
                {
                    warning = "This phone has limited resources, so the Fast model is recommended.";
                }
            }

            ModelOptions.Add(new ModelOptionViewModel(entry, warning, available, Select));
        }

        var first = ModelOptions.FirstOrDefault(o => o.IsAvailable);
        if (first is not null)
        {
            Select(first);
        }

        RefreshNavigation();
    }

    private void Select(ModelOptionViewModel option)
    {
        foreach (var candidate in ModelOptions)
        {
            candidate.IsSelected = ReferenceEquals(candidate, option);
        }

        _selectedOption = option;
        RefreshNavigation();
    }

    // ----- Download / import and verification -----

    private Task StartInstallAsync()
    {
        if (_selectedOption is null)
        {
            return Task.CompletedTask;
        }

        var entry = _selectedOption.Entry;
        return RunInstallAsync(entry, isImport: false, (progress, token) => _installer.InstallAsync(entry, progress, token));
    }

    private async Task RunInstallAsync(
        ModelCatalogEntry entry,
        bool isImport,
        Func<IProgress<InstallProgress>, CancellationToken, Task<InstalledModel>> operation)
    {
        if (IsInstalling)
        {
            return;
        }

        _lastWasImport = isImport;
        _cancellation = new CancellationTokenSource();
        IsInstalling = true;
        InstallFailed = false;
        ErrorText = string.Empty;
        InstallFraction = 0;
        InstallProgressText = string.Empty;
        InstallStageText = isImport ? "Preparing to copy the file..." : "Checking storage...";
        var backgroundServiceStarted = false;

        try
        {
            if (!isImport)
            {
                _backgroundDownload.Start($"Downloading {entry.DisplayName}");
                backgroundServiceStarted = true;
            }

            var progress = new Progress<InstallProgress>(OnInstallProgress);
            await operation(progress, _cancellation.Token);
            DoneSummary = $"{entry.Label}: {entry.DisplayName} ({ByteSizeFormatter.Format(entry.SizeBytes)}) is stored on this phone and has been verified.";
            CurrentStep = SetupStep.Done;
        }
        catch (OperationCanceledException)
        {
            InstallStageText = isImport ? "Copy cancelled." : "Download paused.";
            ErrorText = isImport ? "Go back to choose the file again." : "You can resume where it stopped.";
            InstallFailed = true;
        }
        catch (InsufficientStorageException ex)
        {
            InstallStageText = "Not enough storage.";
            ErrorText = ex.Message + " Free up space, then try again.";
            InstallFailed = true;
        }
        catch (ModelIntegrityException)
        {
            InstallStageText = "Verification failed.";
            ErrorText = isImport
                ? "This file did not pass the safety check and was deleted. It may be damaged or a different version. Go back and choose another file, or download the model instead."
                : "The downloaded file did not pass the safety check and was deleted. Tap Retry to download it again.";
            InstallFailed = true;
        }
        catch (ModelImportException ex)
        {
            InstallStageText = "Could not use this file.";
            ErrorText = ex.Message + " Go back to choose another file.";
            InstallFailed = true;
        }
        catch (DownloadException ex)
        {
            InstallStageText = "Download interrupted.";
            ErrorText = ex.Message;
            InstallFailed = true;
        }
        catch (Exception ex)
        {
            InstallStageText = "Something went wrong.";
            ErrorText = ex.Message;
            InstallFailed = true;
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
                IsInstalling = false;
                _cancellation?.Dispose();
                _cancellation = null;
            }
        }
    }

    private void OnInstallProgress(InstallProgress progress)
    {
        switch (progress.Stage)
        {
            case InstallStage.CheckingStorage:
                InstallStageText = "Checking storage...";
                InstallProgressText = string.Empty;
                break;

            case InstallStage.Downloading:
                InstallStageText = _lastWasImport ? "Copying the file..." : "Downloading the model...";
                if (!_lastWasImport)
                {
                    _backgroundDownload.UpdateProgress(
                        progress.BytesDone,
                        progress.BytesTotal,
                        progress.BytesTotal > 0
                            ? $"{ByteSizeFormatter.Format(progress.BytesDone)} of {ByteSizeFormatter.Format(progress.BytesTotal)}"
                            : "Downloading model...");
                }

                InstallFraction = progress.Fraction;
                InstallProgressText =
                    $"{ByteSizeFormatter.Format(progress.BytesDone)} of {ByteSizeFormatter.Format(progress.BytesTotal)} ({progress.Fraction:P0})";
                break;

            case InstallStage.Verifying:
                InstallStageText = "Verifying the download...";
                if (!_lastWasImport)
                {
                    _backgroundDownload.UpdateProgress(progress.BytesDone, progress.BytesTotal, "Verifying download...");
                }

                InstallFraction = progress.Fraction;
                InstallProgressText = $"{progress.Fraction:P0} checked";
                break;

            case InstallStage.Finishing:
                InstallStageText = "Finishing...";
                InstallFraction = 1;
                break;
        }
    }

    private void RefreshNavigation()
    {
        OnPropertyChanged(nameof(IsWelcomeStep));
        OnPropertyChanged(nameof(IsPrivacyStep));
        OnPropertyChanged(nameof(IsDeviceStep));
        OnPropertyChanged(nameof(IsModelStep));
        OnPropertyChanged(nameof(IsDownloadStep));
        OnPropertyChanged(nameof(IsDoneStep));
        OnPropertyChanged(nameof(StepText));
        OnPropertyChanged(nameof(StepProgress));
        OnPropertyChanged(nameof(NextButtonText));
        OnPropertyChanged(nameof(ShowNext));
        OnPropertyChanged(nameof(ShowBack));
        OnPropertyChanged(nameof(ShowCancel));
        OnPropertyChanged(nameof(ShowRetry));

        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
        ImportModelCommand.NotifyCanExecuteChanged();
    }
}
