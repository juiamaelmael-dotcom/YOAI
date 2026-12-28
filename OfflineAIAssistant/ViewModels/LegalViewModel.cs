using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OfflineAIAssistant.Services.Legal;

namespace OfflineAIAssistant.ViewModels;

/// <summary>The "Privacy and licenses" screen: what the app does with your data, and the licenses of everything it is built from.</summary>
public partial class LegalViewModel : BaseViewModel
{
    private const string NoticesFile = "THIRD_PARTY_NOTICES.txt";

    public LegalViewModel()
    {
        Title = "Privacy and licenses";
        Libraries = LegalCatalog.Libraries.Select(entry => new NoticeItemViewModel(entry, OpenLinkAsync)).ToList();
        Models = LegalCatalog.Models.Select(entry => new NoticeItemViewModel(entry, OpenLinkAsync)).ToList();
    }

    public IReadOnlyList<string> PrivacyPoints => LegalCatalog.PrivacyPoints;
    public IReadOnlyList<NoticeItemViewModel> Libraries { get; }
    public IReadOnlyList<NoticeItemViewModel> Models { get; }

    [ObservableProperty]
    private bool showFullText;

    [ObservableProperty]
    private string fullText = string.Empty;

    [ObservableProperty]
    private string toggleText = "Show the full license texts";

    [RelayCommand]
    private async Task ToggleFullTextAsync()
    {
        if (ShowFullText)
        {
            ShowFullText = false;
            ToggleText = "Show the full license texts";
            return;
        }

        if (FullText.Length == 0)
        {
            try
            {
                // The file is part of the app (Resources/Raw), so this works offline.
                await using var stream = await FileSystem.OpenAppPackageFileAsync(NoticesFile);
                using var reader = new StreamReader(stream);
                FullText = await reader.ReadToEndAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                FullText = "The license file could not be read.";
            }
        }

        ShowFullText = true;
        ToggleText = "Hide the full license texts";
    }

    /// <summary>Opens a link in the browser. This is the only place on this screen that uses the internet, and only when you tap.</summary>
    private static async Task OpenLinkAsync(string url)
    {
        try
        {
            await Browser.Default.OpenAsync(new Uri(url), BrowserLaunchMode.External);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }
}
