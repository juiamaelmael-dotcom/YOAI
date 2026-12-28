using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Theme;

public interface IThemeService
{ 
    ThemePreference CurrentPreference { get; }

    void Apply(ThemePreference preference);

    void ApplySavedPreference();
}
