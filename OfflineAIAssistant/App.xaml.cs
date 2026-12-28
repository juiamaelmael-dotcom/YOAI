using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Inference;
using OfflineAIAssistant.Services.Theme;

namespace OfflineAIAssistant;

public partial class App : Application
{
    private readonly IThemeService _themeService;
    private readonly IInferenceService _inference;

    public App(IThemeService themeService, IInferenceService inference)
    {
        InitializeComponent();
        _themeService = themeService;
        _inference = inference;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        _themeService.ApplySavedPreference();

        var window = new Window(new AppShell());

        // When the app leaves the screen, stop any running generation. The model stays loaded.
        window.Stopped += (sender, args) => _ = _inference.OnMemoryPressureAsync(MemoryPressure.AppBackgrounded);

        return window;
    }
}