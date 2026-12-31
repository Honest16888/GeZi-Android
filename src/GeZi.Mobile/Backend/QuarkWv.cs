#if ANDROID
using System;
using System.Threading.Tasks;
using Android.App;
using Android.Views;
using Android.Webkit;

namespace GeZi.Mobile.Backend;

/// <summary>
/// 夸克专用隐藏 WebView：在真实 Chrome 页面上下文里执行 fetch ——
/// 解决 Android .NET 的 TLS 指纹被夸克风控拦截（桌面 SChannel 能过、本机过不去）导致
/// 「链接状态 Unknown（网络没通）」的问题：浏览器能开 = 这条路就能通。
/// 与 PanWv（百度）相互独立，互不抢页面。
/// </summary>
public static class QuarkWv
{
    static Activity _act;
    static WebView _wv;
    static TaskCompletionSource<bool> _loadTcs;
    static volatile bool _loaded;

    public static bool Ready => _wv != null && _loaded;

    public static void Init(Activity a)
    {
        if (_wv != null) return;
        _act = a;
        a.RunOnUiThread(() =>
        {
            try
            {
                _wv = new WebView(a);
                _wv.Visibility = ViewStates.Invisible;
                _wv.SetBackgroundColor(Android.Graphics.Color.Transparent);
                var ws = _wv.Settings;
                ws.JavaScriptEnabled = true;
                ws.DomStorageEnabled = true;
                ws.DatabaseEnabled = true;
                ws.UserAgentString =
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
                    "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";
                var cm = CookieManager.Instance;
                cm.SetAcceptCookie(true);
                cm.SetAcceptThirdPartyCookies(_wv, true);
                _wv.SetWebViewClient(new WvClient());
                var lp = new ViewGroup.LayoutParams(1, 1);
                a.AddContentView(_wv, lp);
                _wv.LoadUrl("https://pan.quark.cn/");
            }
            catch (Exception ex) { LogStore.E("[夸克WebView] 初始化失败: " + ex.Message); }
        });
    }

    sealed class WvClient : WebViewClient
    {
        public override void OnPageFinished(WebView view, string url)
        {
            base.OnPageFinished(view, url);
            if (url != null && url.StartsWith("https://pan.quark.cn", StringComparison.Ordinal))
            {
                _loaded = true;
                _loadTcs?.TrySetResult(true);
            }
        }
    }

    /// <summary>确保夸克主站页面已加载（fetch 必须在 pan.quark.cn 源里执行才有 Cookie/CORS）。</summary>
    public static async Task<bool> EnsureLoadedAsync(int timeoutMs = 15000)
    {
        if (Ready) return true;
        if (_wv == null) return false;
        _loadTcs = new TaskCompletionSource<bool>();
        _act?.RunOnUiThread(() => { try { _wv.LoadUrl("https://pan.quark.cn/"); } catch { } });
        var done = await Task.WhenAny(_loadTcs.Task, Task.Delay(timeoutMs));
        return done == _loadTcs.Task && await _loadTcs.Task;
    }

    /// <summary>在夸克页面上下文里发 fetch，返回响应文本；失败返回 "ERR:..."。</summary>
    public static async Task<string> FetchAsync(string method, string url, string jsonBody, int timeoutMs = 15000)
    {
        if (!await EnsureLoadedAsync()) return "ERR:页面未就绪";
        var bodyArg = string.IsNullOrEmpty(jsonBody) ? "null" : System.Text.Json.JsonSerializer.Serialize(jsonBody);
        var p1 = @"(function(){
  window.__gezi_qf = null;
  try {
    var opt = { method: '" + method + @"', credentials: 'include',
                headers: { 'Content-Type': 'application/json' } };
    if (" + bodyArg + @" !== null) opt.body = " + bodyArg + @";
    fetch('" + url + @"', opt)
      .then(function(r){ return r.text(); })
      .then(function(t){ window.__gezi_qf = t; })
      .catch(function(e){ window.__gezi_qf = 'ERR:' + e; });
  } catch(e) { window.__gezi_qf = 'ERR:' + e; }
  return 'P';
})()";
        var p2 = @"(function(){ return (typeof window.__gezi_qf === 'string') ? window.__gezi_qf : 'PENDING'; })()";
        try
        {
            await EvalAsync(p1, 4000);
            for (int i = 0; i < 20; i++)
            {
                await Task.Delay(400);
                var v = await EvalAsync(p2, 4000);
                if (v == "null" || string.IsNullOrEmpty(v)) continue;
                if (v == "\"\"PENDING\"\"") continue;
                if (v.Length >= 2 && v[0] == '"') v = System.Text.Json.JsonSerializer.Deserialize<string>(v) ?? v;
                return v;
            }
            return "ERR:取响应超时";
        }
        catch (Exception ex) { return "ERR:" + ex.Message; }
    }

    public static async Task<string> EvalAsync(string js, int timeoutMs)
    {
        var tcs = new TaskCompletionSource<string>();
        _act?.RunOnUiThread(() =>
        {
            try
            {
                _wv.EvaluateJavascript(js, new JsResult(v => tcs.TrySetResult(v ?? "")));
            }
            catch (Exception ex) { tcs.TrySetResult("ERR:" + ex.Message); }
        });
        var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
        return done == tcs.Task ? await tcs.Task : "";
    }

    sealed class JsResult : Java.Lang.Object, Android.Webkit.IValueCallback
    {
        readonly Action<string> _cb;
        public JsResult(Action<string> cb) => _cb = cb;
        public void OnReceiveValue(Java.Lang.Object value)
        {
            try { _cb(value?.ToString() ?? ""); } catch { _cb(""); }
        }
    }
}
#endif
