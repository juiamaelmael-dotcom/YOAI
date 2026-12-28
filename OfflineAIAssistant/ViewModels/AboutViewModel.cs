using static Android.Icu.Text.CaseMap;

namespace OfflineAIAssistant.ViewModels;

public class AboutViewModel : BaseViewModel
{
    public AboutViewModel()
    {
        Title = "About";
        AppName = AppInfo.Current.Name;
        Version = AppInfo.Current.VersionString;
        Build = AppInfo.Current.BuildString;
        PackageName = AppInfo.Current.PackageName;
    }

    public string AppName { get; }
    public string Version { get; }
    public string Build { get; }
    public string PackageName { get; }
}