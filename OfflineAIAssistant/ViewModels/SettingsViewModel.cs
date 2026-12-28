using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Navigation;
using OfflineAIAssistant.Services.Theme;

namespace OfflineAIAssistant.ViewModels;

public partial class SettingsViewModel : BaseViewModel
{
    private readonly IThemeService _themeService;
    private readonly INavigationService _navigation;

    public SettingsViewModel(IThemeService themeService, INavigationService navigation)
    {
        _themeService = themeService;
        _navigation = navigation;

        Title = "Settings";

        // Assigning the field (not the property) sets the starting value
        // without triggering OnSelectedThemeChanged.
        selectedTheme = _themeService.CurrentPreference;
    }

    public IReadOnlyList<ThemePreference> ThemeOptions { get; } =
        [ThemePreference.System, ThemePreference.Light, ThemePreference.Dark];

    [ObservableProperty]
    private ThemePreference selectedTheme;

    // Generated hook: runs whenever SelectedTheme changes.
    partial void OnSelectedThemeChanged(ThemePreference value) => _themeService.Apply(value);

    [RelayCommand]
    private Task OpenMemoryAsync() => _navigation.GoToAsync(Routes.Memory);

    [RelayCommand]
    private Task OpenDeviceCompatibilityAsync() => _navigation.GoToAsync(Routes.DeviceCompatibility);

    [RelayCommand]
    private Task OpenLegalAsync() => _navigation.GoToAsync(Routes.Legal);

    [RelayCommand]
    private Task OpenAboutAsync() => _navigation.GoToAsync(Routes.About);
}
