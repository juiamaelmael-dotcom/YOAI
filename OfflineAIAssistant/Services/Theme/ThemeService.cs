using Microsoft.Maui.Storage;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Theme;

public sealed class ThemeService : IThemeService
{
    private const string PreferenceKey = "app_theme";

    public ThemePreference CurrentPreference { get; private set; } = ThemePreference.Dark;

    public void Apply(ThemePreference preference)
    {
        CurrentPreference = preference;
        Preferences.Default.Set(PreferenceKey, preference.ToString());
        SetAppTheme(preference);
    }

    public void ApplySavedPreference()
    {
        var saved = Preferences.Default.Get(PreferenceKey, ThemePreference.Dark.ToString());

        CurrentPreference = Enum.TryParse(saved, out ThemePreference parsed)
            ? parsed
            : ThemePreference.Dark;

        SetAppTheme(CurrentPreference);
    }

    private static void SetAppTheme(ThemePreference preference)
     {
        if (Application.Current is null)
        {
            return;
        }

        Application.Current.UserAppTheme = preference switch
        {
            ThemePreference.Light => AppTheme.Light,
            ThemePreference.Dark => AppTheme.Dark,
            _ => AppTheme.Unspecified,
        };
     }
}