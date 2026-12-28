using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Navigation;
using OfflineAIAssistant.Services.Setup;

namespace OfflineAIAssistant.ViewModels;

/// <summary>Decides at launch whether to show the setup wizard or the main app.</summary>
public partial class StartupViewModel : BaseViewModel
{
    private readonly DatabaseMigrator _migrator;
    private readonly IInstalledModelRepository _models;
    private readonly ISetupStateService _setupState;
    private readonly INavigationService _navigation;

    public StartupViewModel(
        DatabaseMigrator migrator,
        IInstalledModelRepository models,
        ISetupStateService setupState,
        INavigationService navigation)
    {
        _migrator = migrator;
        _models = models;
        _setupState = setupState;
        _navigation = navigation;
        Title = "Starting";
    }

    [ObservableProperty]
    private string statusText = "Starting...";

    [ObservableProperty]
    private bool hasError;

    [RelayCommand]
    private async Task StartAsync()
    {
        try
        {
            IsBusy = true;
            HasError = false;
            StatusText = "Starting...";

            await _migrator.MigrateAsync();

            // The flag alone is not trusted: a verified model file must also exist.
            var installed = await _models.ListAsync();
            var hasUsableModel = installed.Any(m =>
                m.Status == DBValues.ModelStatus.Installed &&
                FileHasSize(Path.Combine(FileSystem.AppDataDirectory, m.RelativePath), m.SizeBytes));

            var destination = _setupState.IsCompleted && hasUsableModel ? Routes.Chat : Routes.Setup;
            await _navigation.GoToAsync(destination);
        }
        catch (Exception ex)
        {
            HasError = true;
            StatusText = $"The app could not start: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static bool FileHasSize(string path, long size) =>
        File.Exists(path) && new FileInfo(path).Length == size;
}
