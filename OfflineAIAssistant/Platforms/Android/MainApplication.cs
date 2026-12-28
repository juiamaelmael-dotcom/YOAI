using Android.App;
using Android.Content;
using Android.Runtime;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Services.Inference;

namespace OfflineAIAssistant;

[Application]
public class MainApplication : MauiApplication
{
    public MainApplication(IntPtr handle, JniHandleOwnership ownership)
        : base(handle, ownership)
    {
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    // Android tells the app when the system is short of memory. A loaded AI model is the biggest thing to give back.
    public override void OnTrimMemory([GeneratedEnum] TrimMemory level)
    {
        base.OnTrimMemory(level);

        switch (level)
        {
            case TrimMemory.UiHidden:
                Notify(MemoryPressure.AppBackgrounded);
                break;

            case TrimMemory.RunningCritical:
            case TrimMemory.Background:
            case TrimMemory.Moderate:
            case TrimMemory.Complete:
                Notify(MemoryPressure.MemoryLow);
                break;
        }
    }

    public override void OnLowMemory()
    {
        base.OnLowMemory();
        Notify(MemoryPressure.MemoryLow);
    }

    private static void Notify(MemoryPressure pressure)
    {
        var service = IPlatformApplication.Current?.Services.GetService<IInferenceService>();
        if (service is not null)
        {
            _ = service.OnMemoryPressureAsync(pressure);
        }
    }
}
