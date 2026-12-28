namespace OfflineAIAssistant.Services.Navigation;

/// <summary>
/// Central list of navigation routes, so route strings are never typed by hand elsewhere.
/// A route starting with "//" is absolute (switches tab or page); one without is pushed on top.
/// </summary>
public static class Routes
{
    public const string Startup = "//StartupPage";
    public const string Setup = "//SetupPage";
    public const string Chat = "//ChatPage";
    public const string Models = "//ModelsPage";
    public const string Settings = "//SettingsPage";
    public const string About = "AboutPage";
    public const string DeviceCompatibility = "DeviceCompatibilityPage";
    public const string Memory = "MemoryPage";
    public const string Legal = "LegalPage";
}
