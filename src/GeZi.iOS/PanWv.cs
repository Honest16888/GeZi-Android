using CoreGraphics;
using Foundation;
using UIKit;
using WebKit;

namespace GeZi.Mobile.Backend;

/// <summary>
/// iOS 隐藏的常驻 WKWebView：在真实页面上下文里抓取百度运行时参数（locals/yunData 的 sign/timestamp/bdstoken）。
/// 与 Android PanWv 保持完全一致的静态方法签名。
/// </summary>
public static class PanWv
{
    static WKWebView _wv;
    static TaskCompletionSource<bool> _loadTcs;
    static string _wantPrefix = "";

    public static bool Ready => _wv != null;

    public static void Init(UIView hostView)
    {
        if (_wv != null || hostView == null) return;
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            if (_wv != null) return;
            try
            {
                var cfg = new WKWebViewConfiguration
                {
                    WebsiteDataStore = WKWebsiteDataStore.DefaultDataStore,
                };
                cfg.DefaultWebpagePreferences.PreferredContentMode = WKContentMode.Desktop;
                _wv = new WKWebView(new CGRect(0, 0, 1, 1), cfg)
                {
                    Alpha = 0.01f,
                    UserInteractionEnabled = false,
                    CustomUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
                    NavigationDelegate = new Cls(),
                };
                hostView.InsertSubview(_wv, 0);
            }
            catch (Exception ex) { LogStore.E("[百度WKWebView] 初始化失败: " + ex.Message); }
        });
    }

    sealed class Cls : WKNavigationDelegate
    {
        public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation)
        {
            var url = webView?.Url?.AbsoluteString ?? "";
            var tcs = _loadTcs;
            if (tcs != null && _wantPrefix.Length > 0 && url.StartsWith(_wantPrefix, StringComparison.Ordinal))
            {
                _loadTcs = null;
                tcs.TrySetResult(true);
            }
        }
    }

    /// <summary>导航到 url 并等待前缀匹配的页面加载完成；超时返回 false。</summary>
    public static async Task<bool> LoadAndWaitAsync(string url, string wantPrefix, int timeoutMs)
    {
        if (_wv == null) return false;
        var old = _loadTcs;
        old?.TrySetResult(false);
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _loadTcs = tcs;
        _wantPrefix = wantPrefix ?? "";
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            try { _wv?.LoadRequest(new NSUrlRequest(new NSUrl(url))); }
            catch { tcs.TrySetResult(false); }
        });
        var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs)).ConfigureAwait(false);
        if (done != tcs.Task) { _loadTcs = null; return false; }
        return await tcs.Task.ConfigureAwait(false);
    }

    /// <summary>在当前页面上下文执行 JS 并取回字符串/JSON；超时返回 ""。</summary>
    public static async Task<string> EvalAsync(string js, int timeoutMs)
    {
        if (_wv == null) return "";
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            try
            {
                _wv.EvaluateJavaScript(js, (res, err) =>
                {
                    if (err != null) { tcs.TrySetResult(""); return; }
                    tcs.TrySetResult(QuarkWv.JsObjToString(res));
                });
            }
            catch { tcs.TrySetResult(""); }
        });
        var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs)).ConfigureAwait(false);
        return done == tcs.Task ? await tcs.Task.ConfigureAwait(false) : "";
    }
}
