using Android.App;
using Android.Content;
using Android.OS;
using GeZi.Mobile.Backend;

namespace GeZi.Mobile;

/// <summary>前台服务：保活下载进程 + 通知栏进度。</summary>
[Service(Label = "鸽子下载", Exported = false,
    ForegroundServiceType = Android.Content.PM.ForegroundService.TypeDataSync)]
public class DownloadForegroundService : Service
{
    const string ChanId = "gezi_downloads";
    const int NotifId = 1001;
    Handler _handler;
    Java.Lang.IRunnable _tick;

    sealed class TickRunner : Java.Lang.Object, Java.Lang.IRunnable
    {
        readonly Action _a;
        public TickRunner(Action a) => _a = a;
        public void Run() => _a();
    }

    public override IBinder OnBind(Intent intent) => null;

    public override StartCommandResult OnStartCommand(Intent intent, StartCommandFlags flags, int startId)
    {
        CreateChannel();
        StartForeground(NotifId, BuildNotification("准备就绪…"));
        _handler = new Handler(Looper.MainLooper);
        _tick = new TickRunner(Tick);
        _handler.PostDelayed(_tick, 1000);
        return StartCommandResult.Sticky;
    }

    void CreateChannel()
    {
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
        {
            var ch = new NotificationChannel(ChanId, "下载", NotificationImportance.Low);
            ch.SetShowBadge(false);
            var nm = GetSystemService(NotificationService) as NotificationManager;
            nm?.CreateNotificationChannel(ch);
        }
    }

    void Tick()
    {
        try
        {
            var tasks = Backend.DownloadService.Snapshot();
            var active = tasks.Where(t => t.State == "Downloading" || t.State == "Queued" || t.State == "Paused").ToList();
            string text;
            if (active.Count == 0)
                text = "无进行中的任务";
            else
            {
                var dl = active.Count(t => t.State == "Downloading");
                var speed = active.Sum(t => t.Speed);
                text = $"{active.Count} 个任务（{dl} 下载中）· {FmtSpeed(speed)}";
            }
            var nm = GetSystemService(NotificationService) as NotificationManager;
            nm?.Notify(NotifId, BuildNotification(text));
        }
        catch { }
        _handler?.PostDelayed(_tick, 2000);
    }

    static string FmtSpeed(double bps)
    {
        if (bps >= 1024 * 1024) return (bps / 1024 / 1024).ToString("0.0") + " MB/s";
        if (bps >= 1024) return (bps / 1024).ToString("0") + " KB/s";
        return bps.ToString("0") + " B/s";
    }

    Notification BuildNotification(string text)
    {
        var pi = PendingIntent.GetActivity(this, 0,
            new Intent(this, typeof(MainActivity)), PendingIntentFlags.Immutable);
        var builder = Build.VERSION.SdkInt >= BuildVersionCodes.O
            ? new Notification.Builder(this, ChanId)
            : new Notification.Builder(this);
        return builder
            .SetContentTitle("鸽子下载")
            .SetContentText(text)
            .SetSmallIcon(Android.Resource.Drawable.StatSysDownload)
            .SetContentIntent(pi)
            .SetOnlyAlertOnce(true)
            .Build();
    }

    public override void OnDestroy()
    {
        try { _handler?.RemoveCallbacks(_tick); } catch { }
        base.OnDestroy();
    }
}
