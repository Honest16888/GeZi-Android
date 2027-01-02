using CoreGraphics;
using Foundation;
using UIKit;
using WebKit;

namespace GeZi.Mobile.Backend;

/// <summary>
/// iOS 夸克专用隐藏 WKWebView：与 Android QuarkWv 保持相同接口签名，
/// 在真实 pan.quark.cn 同源页面上下文里执行 fetch（共享 WKWebsiteDataStore Cookie）。
/// </summary>
public static class QuarkWv
{
    static WKWebView _wv;
    static TaskCompletionSource<bool> _loadTcs;
    static volatile bool _loaded;
    static readonly SemaphoreSlim _fetchGate = new SemaphoreSlim(1, 1);
    const string _uaDesktop = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

    public static bool Ready => _wv != null && _loaded;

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
                    CustomUserAgent = _uaDesktop,
                    NavigationDelegate = new WvNavDelegate(),
                };
                hostView.InsertSubview(_wv, 0);
                _wv.LoadRequest(new NSUrlRequest(new NSUrl("https://pan.quark.cn/")));
            }
            catch (Exception ex) { LogStore.E("[夸克WKWebView] 初始化失败: " + ex.Message); }
        });
    }

    sealed class WvNavDelegate : WKNavigationDelegate
    {
        public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation)
        {
            var url = webView?.Url?.AbsoluteString ?? "";
            if (url.StartsWith("https://pan.quark.cn", StringComparison.Ordinal))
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
        _loadTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            try { _wv?.LoadRequest(new NSUrlRequest(new NSUrl("https://pan.quark.cn/"))); }
            catch { _loadTcs?.TrySetResult(false); }
        });
        var done = await Task.WhenAny(_loadTcs.Task, Task.Delay(timeoutMs)).ConfigureAwait(false);
        return done == _loadTcs.Task && await _loadTcs.Task.ConfigureAwait(false);
    }

    /// <summary>在夸克页面上下文里发 fetch，返回响应文本；失败返回 "ERR:..."。</summary>
    public static async Task<string> FetchAsync(string method, string url, string jsonBody, int timeoutMs = 15000)
    {
        if (!await EnsureLoadedAsync().ConfigureAwait(false)) return "ERR:页面未就绪";
        await _fetchGate.WaitAsync().ConfigureAwait(false);
        try { return await FetchCoreAsync(method, url, jsonBody, timeoutMs).ConfigureAwait(false); }
        finally { _fetchGate.Release(); }
    }

    /// <summary>临时把隐藏 WKWebView 的 CustomUserAgent 换成夸克客户端 UA 再 fetch，结束后恢复。</summary>
    public static async Task<string> FetchWithUaAsync(string method, string url, string jsonBody, string userAgent, int timeoutMs = 20000)
    {
        if (string.IsNullOrEmpty(userAgent)) return await FetchAsync(method, url, jsonBody, timeoutMs).ConfigureAwait(false);
        if (!await EnsureLoadedAsync().ConfigureAwait(false)) return "ERR:页面未就绪";
        await _fetchGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await SetUserAgentAsync(userAgent).ConfigureAwait(false);
            await Task.Delay(150).ConfigureAwait(false);
            try { return await FetchCoreAsync(method, url, jsonBody, timeoutMs).ConfigureAwait(false); }
            finally
            {
                await SetUserAgentAsync(_uaDesktop).ConfigureAwait(false);
                await Task.Delay(100).ConfigureAwait(false);
            }
        }
        finally { _fetchGate.Release(); }
    }

    static Task SetUserAgentAsync(string ua)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            try { if (_wv != null) _wv.CustomUserAgent = ua; } catch { }
            finally { tcs.TrySetResult(true); }
        });
        return tcs.Task;
    }

    static async Task<string> FetchCoreAsync(string method, string url, string jsonBody, int timeoutMs)
    {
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
            await EvalAsync(p1, 4000).ConfigureAwait(false);
            long deadline = Environment.TickCount64 + Math.Max(2000, timeoutMs);
            while (Environment.TickCount64 < deadline)
            {
                await Task.Delay(250).ConfigureAwait(false);
                var v = await EvalAsync(p2, 4000).ConfigureAwait(false);
                if (string.IsNullOrEmpty(v) || v == "null" || v == "PENDING") continue;
                return v;
            }
            return "ERR:取响应超时";
        }
        catch (Exception ex) { return "ERR:" + ex.Message; }
    }

    /// <summary>在夸克页面上下文里 GET 一个同源地址，返回耗时(ms)与响应字节数（测速用）。</summary>
    public static async Task<(bool ok, long ms, long bytes, string err)> FetchTimedAsync(string url, int timeoutMs = 10000)
    {
        if (!await EnsureLoadedAsync().ConfigureAwait(false)) return (false, 0, 0, "页面未就绪");
        await _fetchGate.WaitAsync().ConfigureAwait(false);
        try
        {
            var urlJs = System.Text.Json.JsonSerializer.Serialize(url ?? "");
            var p1 = @"(function(){
  window.__gezi_qt = null;
  var t0 = performance.now();
  try {
    fetch(" + urlJs + @", { credentials: 'include' })
      .then(function(r){ return r.arrayBuffer().then(function(b){ window.__gezi_qt = JSON.stringify({ ok: r.ok, ms: Math.round(performance.now() - t0), len: b.byteLength }); }); })
      .catch(function(e){ window.__gezi_qt = JSON.stringify({ ok: false, err: String(e) }); });
  } catch(e) { window.__gezi_qt = JSON.stringify({ ok: false, err: String(e) }); }
  return 'P';
})()";
            var p2 = @"(function(){ return (typeof window.__gezi_qt === 'string') ? window.__gezi_qt : 'PENDING'; })()";
            try
            {
                await EvalAsync(p1, 4000).ConfigureAwait(false);
                long deadline = Environment.TickCount64 + Math.Max(2000, timeoutMs);
                while (Environment.TickCount64 < deadline)
                {
                    await Task.Delay(100).ConfigureAwait(false);
                    var v = await EvalAsync(p2, 4000).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(v) || v == "null" || v == "PENDING") continue;
                    using var d = System.Text.Json.JsonDocument.Parse(v);
                    var root = d.RootElement;
                    bool ok = root.TryGetProperty("ok", out var oe) && oe.ValueKind == System.Text.Json.JsonValueKind.True;
                    long ms = root.TryGetProperty("ms", out var me) && me.TryGetInt64(out var m) ? m : 0;
                    long len = root.TryGetProperty("len", out var le) && le.TryGetInt64(out var l) ? l : 0;
                    string err = root.TryGetProperty("err", out var ee) && ee.ValueKind == System.Text.Json.JsonValueKind.String ? ee.GetString() ?? "" : "";
                    return (ok, ms, len, err);
                }
                return (false, 0, 0, "取响应超时");
            }
            catch (Exception ex) { return (false, 0, 0, ex.Message); }
        }
        finally { _fetchGate.Release(); }
    }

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
                    if (err != null) { tcs.TrySetResult("ERR:" + err.LocalizedDescription); return; }
                    tcs.TrySetResult(JsObjToString(res));
                });
            }
            catch (Exception ex) { tcs.TrySetResult("ERR:" + ex.Message); }
        });
        var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs)).ConfigureAwait(false);
        return done == tcs.Task ? await tcs.Task.ConfigureAwait(false) : "";
    }

    internal static string JsObjToString(NSObject res)
    {
        if (res == null || res is NSNull) return "";
        if (res is NSString ns) return ns.ToString();
        if (res is NSDictionary || res is NSArray)
        {
            try
            {
                var data = NSJsonSerialization.Serialize(res, 0, out _);
                if (data != null) return NSString.FromData(data, NSStringEncoding.UTF8)?.ToString() ?? "";
            }
            catch { }
        }
        return res.ToString() ?? "";
    }
}
