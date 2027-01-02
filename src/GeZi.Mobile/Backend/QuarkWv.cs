#if ANDROID
using System;
using System.Threading;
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
    static readonly SemaphoreSlim _fetchGate = new SemaphoreSlim(1, 1);
    // 默认桌面浏览器 UA（QuarkWv 页面与普通 fetch 用）；file/download 取直链时临时换成夸克客户端 UA，结束后恢复
    const string _uaDesktop = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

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
                ws.UserAgentString = _uaDesktop;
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
        // 隐藏 WebView 只有一个 window.__gezi_qf 结果槽：启动时的登录复核与解析/取链并发会互相覆盖结果，这里串行化
        await _fetchGate.WaitAsync().ConfigureAwait(false);
        try { return await FetchCoreAsync(method, url, jsonBody, timeoutMs).ConfigureAwait(false); }
        finally { _fetchGate.Release(); }
    }

    /// <summary>临时把隐藏 WebView 的 User-Agent 换成指定值再 fetch，结束后恢复（同样串行在 _fetchGate 内）。
    /// 用于夸克 file/download：普通浏览器 UA 会被判受限客户端，大文件返回 23018「download file size limit」；
    /// 带 quark-cloud-drive 产品令牌的客户端 UA 才放行（仍在 pan.quark.cn 同源上下文，Cookie 不变）。</summary>
    public static async Task<string> FetchWithUaAsync(string method, string url, string jsonBody, string userAgent, int timeoutMs = 20000)
    {
        if (string.IsNullOrEmpty(userAgent)) return await FetchAsync(method, url, jsonBody, timeoutMs).ConfigureAwait(false);
        if (!await EnsureLoadedAsync()) return "ERR:页面未就绪";
        await _fetchGate.WaitAsync().ConfigureAwait(false);
        try
        {
            SetUserAgent(userAgent);
            await Task.Delay(150);   // 等 WebView 网络栈用上新 UA
            try { return await FetchCoreAsync(method, url, jsonBody, timeoutMs).ConfigureAwait(false); }
            finally
            {
                SetUserAgent(_uaDesktop);
                await Task.Delay(100);   // 等恢复生效后再放行下一次 fetch
            }
        }
        finally { _fetchGate.Release(); }
    }

    static void SetUserAgent(string ua)
    {
        try { _act?.RunOnUiThread(() => { try { _wv.Settings.UserAgentString = ua; } catch { } }); } catch { }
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
            await EvalAsync(p1, 4000);
            // 轮询等待 fetch 落地：EvaluateJavascript 返回的是 JSON 编码值（字符串带引号）；
            // 旧代码把 PENDING 的引号写错（""PENDING""），导致 fetch 稍慢（>400ms）时直接把 "PENDING" 当响应返回，
            // 上层 JSON 解析失败 → 被判「浏览器通道也失败」。这里统一先解 JSON 再判断 PENDING。
            // 等待上限跟随调用方传入的 timeoutMs（原来写死 8 秒，网络稍慢/被限流就会误报超时）。
            long deadline = Environment.TickCount64 + Math.Max(2000, timeoutMs);
            while (Environment.TickCount64 < deadline)
            {
                await Task.Delay(250);
                var v = await EvalAsync(p2, 4000);
                if (string.IsNullOrEmpty(v) || v == "null") continue;
                if (v.Length >= 2 && v[0] == '"') v = System.Text.Json.JsonSerializer.Deserialize<string>(v) ?? v;
                if (v.Length == 0 || v == "PENDING") continue;
                return v;
            }
            return "ERR:取响应超时";
        }
        catch (Exception ex) { return "ERR:" + ex.Message; }
    }

    /// <summary>在夸克页面上下文里 GET 一个同源地址，返回耗时(ms)与响应字节数（测速用：真实浏览器指纹 + 页面 Cookie）。</summary>
    public static async Task<(bool ok, long ms, long bytes, string err)> FetchTimedAsync(string url, int timeoutMs = 10000)
    {
        if (!await EnsureLoadedAsync()) return (false, 0, 0, "页面未就绪");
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
                await EvalAsync(p1, 4000);
                long deadline = Environment.TickCount64 + Math.Max(2000, timeoutMs);
                while (Environment.TickCount64 < deadline)
                {
                    await Task.Delay(100);
                    var v = await EvalAsync(p2, 4000);
                    if (string.IsNullOrEmpty(v) || v == "null") continue;
                    if (v.Length >= 2 && v[0] == '"') v = System.Text.Json.JsonSerializer.Deserialize<string>(v) ?? v;
                    if (v.Length == 0 || v == "PENDING") continue;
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
