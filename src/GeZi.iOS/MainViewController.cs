using CoreGraphics;
using Foundation;
using GeZi.Core.Api;
using GeZi.Mobile.Backend;
using UIKit;
using WebKit;

namespace GeZi.Mobile;

public sealed class MainViewController : UIViewController
{
    WKWebView _web;
    bool _isDark = true;
    NSTimer _idleTimer;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();

        _isDark = TraitCollection.UserInterfaceStyle != UIUserInterfaceStyle.Light;
        View.BackgroundColor = _isDark ? UIColor.Black : UIColor.White;

        var cfg = new WKWebViewConfiguration
        {
            AllowsInlineMediaPlayback = true,
            MediaTypesRequiringUserActionForPlayback = WKAudiovisualMediaTypes.None,
            WebsiteDataStore = WKWebsiteDataStore.DefaultDataStore,
        };

        _web = new WKWebView(View.Bounds, cfg)
        {
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
            Opaque = false,
            BackgroundColor = View.BackgroundColor,
            NavigationDelegate = new UiNavDelegate(),
            UIDelegate = new UiAlertDelegate(this),
        };
        // 让 CSS env(safe-area-inset-top/bottom) 直接接管全面屏安全区，避免重复留白
        _web.ScrollView.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never;
        _web.ScrollView.Bounces = false;
        _web.ScrollView.BackgroundColor = View.BackgroundColor;

        View.AddSubview(_web);

        // 初始化隐藏浏览器通道（夸克 / 百度，共享 DefaultDataStore Cookie）
        try { PanWv.Init(View); } catch (Exception ex) { LogStore.E("百度隐藏 WebView 初始化失败: " + ex.Message); }
        try { QuarkWv.Init(View); } catch (Exception ex) { LogStore.E("夸克隐藏 WebView 初始化失败: " + ex.Message); }

        var url = new NSUrl("http://127.0.0.1:" + ApiServer.Port + "/?v=" + UpdateService.Version);
        _web.LoadRequest(new NSUrlRequest(url));

        // 下载进行中保持屏幕常亮，避免锁屏导致 iOS 挂起下载引擎
        _idleTimer = NSTimer.CreateRepeatingScheduledTimer(TimeSpan.FromSeconds(5), _ =>
        {
            try
            {
                bool active = DownloadService.Snapshot().Any(t => t.State == "Downloading");
                UIApplication.SharedApplication.IdleTimerDisabled = active;
            }
            catch { }
        });
    }

    public override UIStatusBarStyle PreferredStatusBarStyle() =>
        _isDark ? UIStatusBarStyle.LightContent : UIStatusBarStyle.DarkContent;

    public void ApplyTheme(bool dark)
    {
        _isDark = dark;
        var bg = dark ? UIColor.Black : UIColor.White;
        if (View != null) View.BackgroundColor = bg;
        if (_web != null)
        {
            _web.BackgroundColor = bg;
            _web.ScrollView.BackgroundColor = bg;
        }
        SetNeedsStatusBarAppearanceUpdate();
    }

    /// <summary>弹出网盘登录 WKWebView，关闭后立刻刷新账号卡片与顶部状态栏。</summary>
    public void OpenLogin(PanKind kind)
    {
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            try
            {
                var loginVc = new LoginViewController(kind, RefreshAccounts);
                var nav = new UINavigationController(loginVc)
                {
                    ModalPresentationStyle = UIModalPresentationStyle.FullScreen,
                };
                PresentViewController(nav, true, null);
            }
            catch (Exception ex) { LogStore.E("打开登录页失败: " + ex.Message); }
        });
    }

    void RefreshAccounts()
    {
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            try
            {
                _web?.EvaluateJavaScript(
                    "try{if(typeof loadAccounts==='function')loadAccounts();if(typeof refreshState==='function')refreshState();}catch(e){}",
                    null);
            }
            catch { }
        });
    }

    /// <summary>分享本地已下载文件或打开本地流地址（用于外部播放器 / 保存到文件 / 隔空投送）。</summary>
    public (bool ok, string err) OpenExternal(string dest, string streamUrl)
    {
        try
        {
            NSRunLoop.Main.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    NSObject item = (!string.IsNullOrEmpty(dest) && File.Exists(dest))
                        ? NSUrl.FromFilename(dest)
                        : new NSUrl(streamUrl);
                    var avc = new UIActivityViewController(new[] { item }, null);
                    if (avc.PopoverPresentationController != null && View != null)
                    {
                        avc.PopoverPresentationController.SourceView = View;
                        avc.PopoverPresentationController.SourceRect = new CGRect(View.Bounds.GetMidX(), View.Bounds.GetMidY(), 1, 1);
                    }
                    PresentViewController(avc, true, null);
                }
                catch (Exception ex) { LogStore.E("拉起系统分享失败: " + ex.Message); }
            });
            return (true, "");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _idleTimer?.Invalidate();
            _idleTimer?.Dispose();
            _idleTimer = null;
        }
        base.Dispose(disposing);
    }

    sealed class UiNavDelegate : WKNavigationDelegate
    {
        public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, Action<WKNavigationActionPolicy> decisionHandler)
        {
            var url = navigationAction?.Request?.Url;
            var s = url?.AbsoluteString ?? "";
            if (string.IsNullOrEmpty(s) || s.StartsWith("http://127.0.0.1") || s.StartsWith("about:") || s.StartsWith("data:") || s.StartsWith("blob:"))
            {
                decisionHandler(WKNavigationActionPolicy.Allow);
                return;
            }
            // 外链（GitHub Releases / 巨魔安装协议等）交给系统打开
            try { UIApplication.SharedApplication.OpenUrl(url, new NSDictionary(), null); } catch { }
            decisionHandler(WKNavigationActionPolicy.Cancel);
        }
    }

    /// <summary>接管 JS alert/confirm/prompt，保证「导Cookie」等弹窗在 WKWebView 中正常可用。</summary>
    sealed class UiAlertDelegate : WKUIDelegate
    {
        readonly UIViewController _host;
        public UiAlertDelegate(UIViewController host) => _host = host;

        public override void RunJavaScriptAlertPanel(WKWebView webView, string message, WKFrameInfo frame, Action completionHandler)
        {
            var ac = UIAlertController.Create(null, message ?? "", UIAlertControllerStyle.Alert);
            ac.AddAction(UIAlertAction.Create("好", UIAlertActionStyle.Default, _ => completionHandler()));
            _host.PresentViewController(ac, true, null);
        }

        public override void RunJavaScriptConfirmPanel(WKWebView webView, string message, WKFrameInfo frame, Action<bool> completionHandler)
        {
            var ac = UIAlertController.Create(null, message ?? "", UIAlertControllerStyle.Alert);
            ac.AddAction(UIAlertAction.Create("取消", UIAlertActionStyle.Cancel, _ => completionHandler(false)));
            ac.AddAction(UIAlertAction.Create("确定", UIAlertActionStyle.Default, _ => completionHandler(true)));
            _host.PresentViewController(ac, true, null);
        }

        public override void RunJavaScriptTextInputPanel(WKWebView webView, string prompt, string defaultText, WKFrameInfo frame, Action<string> completionHandler)
        {
            var ac = UIAlertController.Create(null, prompt ?? "", UIAlertControllerStyle.Alert);
            ac.AddTextField(tf => tf.Text = defaultText ?? "");
            ac.AddAction(UIAlertAction.Create("取消", UIAlertActionStyle.Cancel, _ => completionHandler(null)));
            ac.AddAction(UIAlertAction.Create("确定", UIAlertActionStyle.Default, _ => completionHandler(ac.TextFields?[0]?.Text ?? "")));
            _host.PresentViewController(ac, true, null);
        }
    }
}
