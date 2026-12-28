using OfflineAIAssistant.Services.Navigation;
using OfflineAIAssistant.Views;

namespace OfflineAIAssistant;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // Pages that are pushed on top (not tabs) must be registered here.
        Routing.RegisterRoute(Routes.About, typeof(AboutPage));
        Routing.RegisterRoute(Routes.DeviceCompatibility, typeof(DeviceCompatibilityPage));
        Routing.RegisterRoute(Routes.Memory, typeof(MemoryPage));
        Routing.RegisterRoute(Routes.Legal, typeof(LegalPage));
    }
}
