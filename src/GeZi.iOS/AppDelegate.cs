using Foundation;
using GeZi.Mobile.Backend;
using UIKit;

namespace GeZi.Mobile;

[Register("AppDelegate")]
public class AppDelegate : UIApplicationDelegate
{
    public override UIWindow Window { get; set; }
    MainViewController _rootVc;
    nint _bgTaskId = UIApplication.BackgroundTaskInvalid;

    public override bool FinishedLaunching(UIApplication application, NSDictionary launchOptions)
    {
        // 1) 启动本地 API 服务（127.0.0.1:49527）
        ApiServer.Start();

        // 2) 注入宿主剪贴板读取（供前端「粘贴」按钮调用）
        ApiServer.ClipboardReader = () =>
        {
            string text = "";
            using var done = new ManualResetEventSlim(false);
            NSRunLoop.Main.BeginInvokeOnMainThread(() =>
            {
                try { text = UIPasteboard.General.String ?? ""; }
                catch { text = ""; }
                finally { done.Set(); }
            });
            done.Wait(2000);
            return text;
        };

        // 3) 创建主窗口与 WKWebView 宿主
        _rootVc = new MainViewController();
        ApiServer.ExternalOpener = (dest, streamUrl) => _rootVc.OpenExternal(dest, streamUrl);
        ApiServer.UiThemeChanged = dark => NSRunLoop.Main.BeginInvokeOnMainThread(() => _rootVc.ApplyTheme(dark));
        ApiServer.LoginOpener = kind => _rootVc.OpenLogin(kind);
        ApiServer.WebDataCleaner = kind => LoginViewController.ClearWebDataForKind(kind);

        Window = new UIWindow(UIScreen.MainScreen.Bounds)
        {
            RootViewController = _rootVc,
            BackgroundColor = UIColor.SystemBackground,
        };
        Window.MakeKeyAndVisible();

        ApiServer.StartValidators();
        LogStore.I("GeZi.iOS 已启动，下载目录: " + DownloadService.EffectiveOutDir());
        return true;
    }

    public override void DidEnterBackground(UIApplication application)
    {
        // 申请短暂后台时间片，确保在途状态与断点表安全落盘
        EndBgTask(application);
        _bgTaskId = application.BeginBackgroundTask("GeZiBackgroundFlush", () => EndBgTask(application));
        LogStore.I("应用进入后台（iOS 系统挂起前将保持当前任务断点记录）");
    }

    public override void WillEnterForeground(UIApplication application)
    {
        EndBgTask(application);
    }

    void EndBgTask(UIApplication application)
    {
        if (_bgTaskId != UIApplication.BackgroundTaskInvalid)
        {
            application.EndBackgroundTask(_bgTaskId);
            _bgTaskId = UIApplication.BackgroundTaskInvalid;
        }
    }
}
