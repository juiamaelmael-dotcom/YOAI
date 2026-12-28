using Android.App;
using Android.Content;
using Android.OS;
using OfflineAIAssistant.Services.ModelManagement;
using Application = Android.App.Application;
using Notification = Android.App.Notification;

namespace OfflineAIAssistant.Platforms.Android.Services;

public sealed class AndroidBackgroundWorkService : IBackgroundWorkService
{
    private static readonly object Sync = new();
    private static int _activeWorkCount;

    public void Start(string modelName)
    {
        lock (Sync)
        {
            if (_activeWorkCount > 0)
            {
                _activeWorkCount++;
                BackgroundWorkNotification.Notify(Application.Context, "YOAI has more than one task running", 0, 0);
                return;
            }

            var intent = new Intent(Application.Context, typeof(BackgroundWorkForegroundService));
            intent.PutExtra("model_name", modelName);
            Application.Context.StartForegroundService(intent);
            _activeWorkCount = 1;
        }
    }

    public void UpdateProgress(long bytesDone, long bytesTotal, string status) =>
        BackgroundWorkNotification.Notify(Application.Context, status, bytesDone, bytesTotal);

    public void Stop()
    {
        lock (Sync)
        {
            if (_activeWorkCount == 0)
            {
                return;
            }

            _activeWorkCount--;
            if (_activeWorkCount == 0)
            {
                Application.Context.StopService(new Intent(Application.Context, typeof(BackgroundWorkForegroundService)));
            }
        }
    }
}

internal static class BackgroundWorkNotification
{
    private const string ChannelId = "background_work";
    private const int NotificationId = 4101;

    public static Notification Build(Context context, string status, long bytesDone, long bytesTotal)
    {
        EnsureChannel(context);
        var builder = new Notification.Builder(context, ChannelId)
            .SetSmallIcon(global::Android.Resource.Drawable.StatSysDownload)
            .SetContentTitle("YOAI is working")
            .SetContentText(status)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetCategory(Notification.CategoryProgress);

        if (bytesTotal > 0)
        {
            var progress = (int)Math.Clamp((double)bytesDone / bytesTotal * 100, 0, 100);
            builder.SetProgress(100, progress, false);
        }
        else
        {
            builder.SetProgress(0, 0, true);
        }

        return builder.Build();
    }

    public static void Notify(Context context, string status, long bytesDone, long bytesTotal)
    {
        var notification = Build(context, status, bytesDone, bytesTotal);
        (context.GetSystemService(Context.NotificationService) as NotificationManager)?.Notify(NotificationId, notification);
    }

    private static void EnsureChannel(Context context)
    {
        if (global::Android.OS.Build.VERSION.SdkInt < BuildVersionCodes.O)
        {
            return;
        }

        var channel = new NotificationChannel(ChannelId, "Background work", NotificationImportance.Low)
        {
            Description = "Shows progress while YOAI completes work in the background."
        };
        (context.GetSystemService(Context.NotificationService) as NotificationManager)?.CreateNotificationChannel(channel);
    }
}

[Service(
    Name = "com.companyname.offlineaiassistant.BackgroundWorkForegroundService",
    Exported = false,
    ForegroundServiceType = global::Android.Content.PM.ForegroundService.TypeDataSync)]
public sealed class BackgroundWorkForegroundService : Service
{
    private const int NotificationId = 4101;
    private static readonly object WakeLockSync = new();

    private PowerManager.WakeLock? _wakeLock;
    private string _modelName = "AI model";

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        _modelName = intent?.GetStringExtra("model_name") ?? "AI model";
        StartForeground(
            NotificationId,
            BackgroundWorkNotification.Build(this, $"Working: {_modelName}", 0, 0),
            global::Android.Content.PM.ForegroundService.TypeDataSync);
        AcquireWakeLock();
        return StartCommandResult.NotSticky;
    }

    public override void OnDestroy()
    {
        ReleaseWakeLock();
        base.OnDestroy();
    }

    private void AcquireWakeLock()
    {
        lock (WakeLockSync)
        {
            if (_wakeLock?.IsHeld == true)
            {
                return;
            }

            var powerManager = GetSystemService(PowerService) as PowerManager;
            _wakeLock = powerManager?.NewWakeLock(WakeLockFlags.Partial, "YOAI:BackgroundWork");
            _wakeLock?.Acquire();
        }
    }

    private void ReleaseWakeLock()
    {
        lock (WakeLockSync)
        {
            if (_wakeLock?.IsHeld == true)
            {
                _wakeLock.Release();
            }

            _wakeLock?.Dispose();
            _wakeLock = null;
        }
    }
}
