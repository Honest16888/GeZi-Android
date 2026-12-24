#if ANDROID
using System;
using System.Threading.Tasks;
using Android.App;
using Android.Views;
using Android.Webkit;

namespace GeZi.Mobile.Backend;

/// <summary>
/// 隐藏的常驻 WebView：在真实页面上下文里抓取百度运行时参数（locals/yunData 的 sign/timestamp/bdstoken）。
/// 静态 HTML 抓不到这些值（只有页面 JS 跑完才有），分享下载必须靠它。
/// </summary>
public static class PanWv
{
    static Activity _a;
    static WebView _wv;
    static TaskCompletionSource<bool> _loadTcs;
    static string _wantPrefix = "";

    public static bool Ready => _wv != null;

    public static void Init(Activity a)
    {
        if (_wv != null) return;
        _a = a;
        _wv = new WebView(a) { Visibility = ViewStates.Gone };
        var ws = _wv.Settings;
        ws.JavaScriptEnabled = true;
        ws.DomStorageEnabled = true;
        // 与登录页一致的 UA 变换，页面拿到的数据才一致
        ws.UserAgentString = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        _wv.SetWebViewClient(new Cls());
    }

    sealed class Cls : WebViewClient
    {
        public override void OnPageFinished(WebView view, string url)
        {
            base.OnPageFinished(view, url);
            var tcs = _loadTcs;
            if (tcs != null && url != null && _wantPrefix.Length > 0 && url.StartsWith(_wantPrefix))
            {
                _loadTcs = null;
                tcs.TrySetResult(true);
            }
        }
    }

    sealed class Clb : Java.Lang.Object, IValueCallback
    {
        readonly TaskCompletionSource<string> _t;
        public Clb(TaskCompletionSource<string> t) => _t = t;
        public void OnReceiveValue(Java.Lang.Object value) => _t.TrySetResult(value?.ToString() ?? "");
    }

    /// <summary>导航到 url 并等待前缀匹配的页面加载完成；超时返回 false。</summary>
    public static async Task<bool> LoadAndWaitAsync(string url, string wantPrefix, int timeoutMs)
    {
        if (_wv == null || _a == null) return false;
        var old = _loadTcs;
        old?.TrySetResult(false);
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _loadTcs = tcs;
        _wantPrefix = wantPrefix ?? "";
        _a.RunOnUiThread(() => { try { _wv.LoadUrl(url); } catch { tcs.TrySetResult(false); } });
        var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
        if (done != tcs.Task) { _loadTcs = null; return false; }
        return await tcs.Task;
    }

    /// <summary>在当前页面上下文执行 JS 并取回字符串；超时返回 ""。</summary>
    public static async Task<string> EvalAsync(string js, int timeoutMs)
    {
        if (_wv == null || _a == null) return "";
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _a.RunOnUiThread(() => { try { _wv.EvaluateJavascript(js, new Clb(tcs)); } catch { tcs.TrySetResult(""); } });
        var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
        return done == tcs.Task ? await tcs.Task : "";
    }
}
#endif
