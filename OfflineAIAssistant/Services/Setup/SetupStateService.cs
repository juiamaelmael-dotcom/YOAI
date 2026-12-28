using Microsoft.Maui.Storage;

namespace OfflineAIAssistant.Services.Setup;

public sealed class SetupStateService : ISetupStateService
{
    private const string Key = "setup_completed";

    public bool IsCompleted => Preferences.Default.Get(Key, false);

    public void MarkCompleted() => Preferences.Default.Set(Key, true);
}
