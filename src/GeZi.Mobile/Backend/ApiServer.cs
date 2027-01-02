using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using GeZi.Core.Api;
using GeZi.Providers.Shared;

namespace GeZi.Mobile.Backend;

/// <summary>本机 HTTP API：WebView 只访问 127.0.0.1，全部业务走这里。</summary>
public static class ApiServer
{
    static TcpListener _listener;
    static volatile bool _running;
    public static int Port { get; private set; }

    /// <summary>WebView 切换主题(浅色/深色)时回调宿主更新系统状态栏/导航栏；Headless 无宿主时为 null。</summary>
    public static Action<bool> UiThemeChanged;

    /// <summary>宿主剪贴板读取回调（iOS 宿主注入）。</summary>
    public static Func<string> ClipboardReader;

    /// <summary>宿主外部打开/分享回调（iOS 宿主注入，参数：本地落盘路径、本地流地址）。</summary>
    public static Func<string, string, (bool ok, string err)> ExternalOpener;

    /// <summary>宿主内嵌登录页打开回调（iOS 宿主注入）。</summary>
    public static Action<PanKind> LoginOpener;

    /// <summary>宿主退出账号时清理对应网盘 WebView 存储回调（iOS 宿主注入）。</summary>
    public static Action<PanKind> WebDataCleaner;

    static readonly JsonSerializerOptions JOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

    public static void Start(int port = 49527)
    {
        if (_running) return;
        // 固定端口:WebView origin 稳定,localStorage(须知同意标记)跨启动保留;被占用才回退随机口
        try
        {
#if ANDROID || IOS
            _listener = new TcpListener(IPAddress.Loopback, port);   // 仅本机(WebView 同源)
#else
            _listener = new TcpListener(IPAddress.Any, port);        // Docker/NAS: 局域网可访问
#endif
            _listener.Start();
        }
        catch (SocketException)
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            LogStore.I("端口 " + port + " 被占用,回退随机端口(下次启动尝试恢复)");
        }
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _running = true;
        DownloadService.Restore();
        _ = Task.Run(AcceptLoop);
        LogStore.I("API 服务已启动: http://127.0.0.1:" + Port);
    }

    /// <summary>启动3秒后后台复核各网盘登录态：过期 Cookie → 账号页如实显示未登录（仅判明确鉴权失败，网络异常保持已登录）。
    /// 失败原因优先取引擎 PanLoginState 分类结论（夸克等适配器的 LastError 恒为空，只读它就只能报「原因未知」）。</summary>
    public static void StartValidators()
    {
        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            await System.Threading.Tasks.Task.Delay(3000);
            foreach (var k in new[] { PanKind.Quark, PanKind.Uc, PanKind.Aliyun, PanKind.Xunlei, ExtraPan.Baidu, PanKind.Pan115 })
            {
                if (!AccountStore.IsLoggedIn(k)) continue;
                var name = ShareService.DisplayName(k);
                try
                {
#if ANDROID || IOS
                    // 夸克：Android/iOS 上 .NET HttpClient 被 TLS 指纹风控（ValidateAsync 内部 account/info→ListDir 会 30s×N 超时），
                    // 先走隐藏 WebView 浏览器通道（pan.quark.cn 同源 fetch account/info，真实 Chrome 指纹 + Cookie）
                    if (k == PanKind.Quark)
                    {
                        var bnick = await ShareService.QuarkBrowserValidateAsync(10000).ConfigureAwait(false);
                        if (!string.IsNullOrEmpty(bnick))
                        {
                            AccountStore.MarkAlive(k);
                            LogStore.I("登录态复核[" + name + "]: 有效(浏览器通道" + (bnick == "已登录用户" ? "" : ": " + bnick) + ")");
                            continue;
                        }
                    }
#endif
                    var p = ShareService.GetProvider(k);
                    using var cts = new System.Threading.CancellationTokenSource(12000);
                    var vt = p.ValidateAsync(cts.Token);
                    // 部分适配器（如夸克 QuarkClient.ValidateAsync）不响应取消令牌 → 加等待上限，避免卡住后续网盘的复核
                    var done = await System.Threading.Tasks.Task.WhenAny(vt, System.Threading.Tasks.Task.Delay(12000)).ConfigureAwait(false);
                    if (done != vt)
                    {
                        _ = vt.ContinueWith(t => { _ = t.Exception; }, System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
                        LogStore.I("登录态复核[" + name + "]: 接口校验超时，保持已登录");
                        continue;
                    }
                    var (ok, _) = await vt.ConfigureAwait(false);
                    var err = p.LastError ?? "";
                    var state = (p as IPanLoginStateSource)?.LoginState;
                    if (ok)
                    {
                        AccountStore.MarkAlive(k);
                        LogStore.I("登录态复核[" + name + "]: 有效");
                    }
                    else if (state != null && state.Status == PanLoginStatus.Expired)
                    {
                        AccountStore.MarkDead(k);
                        var why = !string.IsNullOrEmpty(state.Reason) ? state.Reason : (string.IsNullOrEmpty(err) ? "原因未知" : err);
                        LogStore.I("登录态复核[" + name + "]: 已失效(" + why + ")");
                    }
                    else if (state != null)
                    {
                        // Unknown / NetworkUnreachable：保留凭证稍后重试，但日志写出分类器给出的真实原因
                        var why = !string.IsNullOrEmpty(state.Reason) ? state.Reason : (string.IsNullOrEmpty(err) ? "原因未知" : err);
                        LogStore.I("登录态复核[" + name + "]: 结果存疑(" + why + ")，保持已登录");
                    }
                    else if (err.Contains("未登录") || err.Contains("无效") || err.Contains("过期") || err.Contains("失效") || err.Contains("401")
                        || err.Contains("invalid") || err.Contains("Invalid") || err.Contains("Expired") || err.Contains("expired")
                        || err.Contains("unauthenticated") || err.Contains("认证失败"))
                    {
                        AccountStore.MarkDead(k);
                        LogStore.I("登录态复核[" + name + "]: 已失效(" + err + ")");
                    }
                    else LogStore.I("登录态复核[" + name + "]: 结果存疑(" + (string.IsNullOrEmpty(err) ? "原因未知" : err) + ")，保持已登录");
                }
                catch (Exception ex) { LogStore.I("登录态复核[" + name + "]: 网络异常，保持已登录 " + ex.Message); }
            }
        });
    }

    public static void Stop()
    {
        _running = false;
        try { _listener?.Stop(); } catch { }
    }

    static async Task AcceptLoop()
    {
        while (_running)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(); }
            catch { break; }
            _ = Task.Run(() => Handle(client));
        }
    }

    static async Task Handle(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                var req = await ReadRequest(stream);
                if (req == null) return;
                if (req.Path.StartsWith("/api/stream/")) { await StreamFile(req, stream); return; }
                if (req.Method == "GET" && req.Path.StartsWith("/fonts/")) { await SendFont(req, stream); return; }
                var (status, body, ctype) = Route(req);
                var head = $"HTTP/1.1 {status} {(status == 200 ? "OK" : "ERR")}\r\n" +
                           $"Content-Type: {ctype}; charset=utf-8\r\n" +
                           $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n" +
                           "Cache-Control: no-store, no-cache, must-revalidate\r\n" +
                           "Connection: close\r\n\r\n";
                var buf = Encoding.UTF8.GetBytes(head + body);
                await stream.WriteAsync(buf);
                await stream.FlushAsync();
            }
            catch (Exception ex)
            {
                LogStore.E("API 处理异常: " + ex.Message);
            }
        }
    }

    sealed class Req
    {
        public string Method;
        public string Path;
        public string Body = "";
        public string Range = "";
    }

    static async Task<Req> ReadRequest(NetworkStream s)
    {
        var buf = new byte[8192];
        var ms = new MemoryStream();
        int headerEnd = -1;
        while (headerEnd < 0 && ms.Length < 32768)
        {
            int n = await s.ReadAsync(buf, 0, buf.Length);
            if (n <= 0) return null;
            ms.Write(buf, 0, n);
            var arr = ms.GetBuffer();
            for (int i = 0; i < ms.Length - 3; i++)
                if (arr[i] == '\r' && arr[i + 1] == '\n' && arr[i + 2] == '\r' && arr[i + 3] == '\n')
                { headerEnd = i; break; }
        }
        if (headerEnd < 0) return null;
        var headerText = Encoding.UTF8.GetString(ms.GetBuffer(), 0, headerEnd);
        var lines = headerText.Split("\r\n");
        var parts = lines[0].Split(' ');
        if (parts.Length < 2) return null;
        int contentLen = 0;
        string range = "";
        foreach (var l in lines.Skip(1))
        {
            var idx = l.IndexOf(':');
            if (idx <= 0) continue;
            var key = l[..idx].Trim();
            if (key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                int.TryParse(l[(idx + 1)..].Trim(), out contentLen);
            else if (key.Equals("Range", StringComparison.OrdinalIgnoreCase))
                range = l[(idx + 1)..].Trim();
        }
        var bodyStart = headerEnd + 4;
        var have = (int)ms.Length - bodyStart;
        var bodyBuf = new byte[Math.Max(contentLen, 0)];
        if (contentLen > 0)
        {
            if (have >= contentLen) Array.Copy(ms.GetBuffer(), bodyStart, bodyBuf, 0, contentLen);
            else
            {
                Array.Copy(ms.GetBuffer(), bodyStart, bodyBuf, 0, have);
                int off = have;
                while (off < contentLen)
                {
                    int n = await s.ReadAsync(bodyBuf, off, contentLen - off);
                    if (n <= 0) break;
                    off += n;
                }
            }
        }
        var qIdx = parts[1].IndexOf('?');
        return new Req
        {
            Method = parts[0],
            Path = qIdx > 0 ? parts[1][..qIdx] : parts[1],
            Body = contentLen > 0 ? Encoding.UTF8.GetString(bodyBuf) : "",
            Range = range,
        };
    }

    static string Ok(object data) => JsonSerializer.Serialize(data, JOpts);
    static string Err(string msg) => JsonSerializer.Serialize(new { error = msg }, JOpts);

    /// <summary>「使用前须知」同意标记写入 settings.json —— 比 localStorage 可靠(端口/来源变化不丢)。</summary>
    static string Agree()
    {
        var s = SettingsStore.Load();
        s.Agreed = true;
        SettingsStore.Save(s);
        return Ok(new { ok = true });
    }

    static string MimeOf(string path)
    {
        var ext = System.IO.Path.GetExtension(path ?? "").ToLowerInvariant();
        if (ext == ".mp4" || ext == ".m4v") return "video/mp4";
        if (ext == ".webm") return "video/webm";
        if (ext == ".mkv") return "video/x-matroska";
        if (ext == ".flv") return "video/x-flv";
        if (ext == ".mov") return "video/quicktime";
        if (ext == ".ts") return "video/mp2t";
        if (ext == ".avi") return "video/x-msvideo";
        return "application/octet-stream";
    }

    /// <summary>边下边播:按 Range 读目标文件(下载中的文件边长边供,支持 seek 等待)。</summary>
    static async Task StreamFile(Req req, NetworkStream s)
    {
        async Task Abort(int code, string reason, string extraHdr)
        {
            var b = Encoding.UTF8.GetBytes(reason);
            var h = "HTTP/1.1 " + code + " " + reason + "\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: " + b.Length + "\r\n" + (extraHdr ?? "") + "Connection: close\r\n\r\n";
            await s.WriteAsync(Encoding.UTF8.GetBytes(h));
            await s.WriteAsync(b);
            await s.FlushAsync();
        }

        var id = req.Path.Substring("/api/stream/".Length);
        var dest = DownloadService.GetDest(id);
        if (string.IsNullOrEmpty(dest) || !File.Exists(dest)) { await Abort(404, "Not Found", null); return; }

        long fileLen;
        try { fileLen = new FileInfo(dest).Length; } catch { await Abort(404, "Not Found", null); return; }
        long total = DownloadService.GetTotal(id);
        if (total <= 0) total = fileLen;

        long start = 0, end = -1;
        bool partial = !string.IsNullOrEmpty(req.Range);
        if (partial && req.Range.StartsWith("bytes="))
        {
            var spec = req.Range.Substring(6);
            var dash = spec.IndexOf('-');
            var a = dash >= 0 ? spec.Substring(0, dash) : "";
            var btxt = dash >= 0 ? spec.Substring(dash + 1) : "";
            if (a.Length == 0 && btxt.Length > 0)
            {
                long suf;
                if (long.TryParse(btxt, out suf) && suf > 0) { start = Math.Max(0, fileLen - suf); end = fileLen - 1; }
            }
            else
            {
                if (a.Length > 0) long.TryParse(a, out start);
                if (btxt.Length > 0) long.TryParse(btxt, out end);
            }
        }
        if (!partial) { start = 0; end = fileLen - 1; }
        if (end < 0 || end > total - 1) end = total - 1;

        // seek 到还没下到的位置:等文件长出来(最多 15s),模拟播放器拖进度条
        if (start >= fileLen)
        {
            var waited = 0;
            while (waited < 15000 && DownloadService.IsActive(id))
            {
                await Task.Delay(250); waited += 250;
                try { fileLen = new FileInfo(dest).Length; } catch { break; }
                if (start < fileLen) break;
            }
            try { fileLen = new FileInfo(dest).Length; } catch { }
            if (start >= fileLen)
            { await Abort(416, "Range Not Satisfiable", "Content-Range: bytes */" + total + "\r\n"); return; }
        }
        long serveEnd = Math.Min(end, fileLen - 1);
        if (serveEnd < start)
        { await Abort(416, "Range Not Satisfiable", "Content-Range: bytes */" + total + "\r\n"); return; }
        long want = serveEnd - start + 1;

        var mime = MimeOf(dest);
        var head = "HTTP/1.1 " + (partial ? "206 Partial Content" : "200 OK") + "\r\n"
            + "Content-Type: " + mime + "\r\n"
            + "Accept-Ranges: bytes\r\n"
            + (partial ? "Content-Range: bytes " + start + "-" + serveEnd + "/" + total + "\r\n" : "")
            + "Content-Length: " + want + "\r\n"
            + "Connection: close\r\n\r\n";
        await s.WriteAsync(Encoding.UTF8.GetBytes(head));
        if (req.Method == "HEAD") { await s.FlushAsync(); return; }

        using (var fs = new FileStream(dest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            fs.Seek(start, SeekOrigin.Begin);
            long remaining = want;
            var buf = new byte[64 * 1024];
            while (remaining > 0)
            {
                int n = await fs.ReadAsync(buf, 0, (int)Math.Min(buf.Length, remaining));
                if (n <= 0)
                {
                    if (DownloadService.IsActive(id)) { await Task.Delay(200); continue; }
                    break;
                }
                await s.WriteAsync(buf, 0, n);
                remaining -= n;
            }
        }
        await s.FlushAsync();
    }

    /// <summary>读系统剪贴板(应用内「粘贴」按钮用;WebView 长按粘贴在部分机型上不稳)。</summary>
    static string ClipRead()
    {
#if ANDROID
        try
        {
            var ctx = Android.App.Application.Context;
            var cm = ctx.GetSystemService(Android.Content.Context.ClipboardService)
                as Android.Content.ClipboardManager;
            var clip = cm == null ? null : cm.PrimaryClip;
            if (clip != null && clip.ItemCount > 0)
            {
                var t = clip.GetItemAt(0).CoerceToText(ctx);
                return Ok(new { text = t == null ? "" : t.ToString() });
            }
            return Ok(new { text = "" });
        }
        catch (Exception ex) { return Err(ex.Message); }
#elif IOS
        try
        {
            var text = ClipboardReader?.Invoke() ?? "";
            return Ok(new { text });
        }
        catch (Exception ex) { return Err(ex.Message); }
#else
        // headless: 服务端无剪贴板,标记 unsupported → 前端走 prompt 手动粘贴兜底
        return Ok(new { text = "", unsupported = true });
#endif
    }

    /// <summary>播放优先窗:把播放位置附近的分片提前下载(引擎 SetPlaybackPriority)。</summary>
    static string Priority(string body)
    {
        try
        {
            var d = JsonSerializer.Deserialize<JsonElement>(body);
            var id = d.GetProperty("id").GetString();
            var off = d.GetProperty("off").GetInt64();
            return Ok(new { ok = DownloadService.SetPlaybackPriority(id, off) });
        }
        catch (Exception ex) { return Err(ex.Message); }
    }

    /// <summary>用系统/外部播放器打开流地址。</summary>
    static string OpenExternal(string body)
    {
        try
        {
            var d = JsonSerializer.Deserialize<JsonElement>(body);
            var id = d.GetProperty("id").GetString();
            var dest = DownloadService.GetDest(id);
            if (string.IsNullOrEmpty(dest)) return Err("任务不存在");
#if ANDROID
            var url = "http://127.0.0.1:" + Port + "/api/stream/" + id;
            var intent = new Android.Content.Intent(Android.Content.Intent.ActionView);
            intent.SetDataAndType(Android.Net.Uri.Parse(url), MimeOf(dest));
            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            Android.App.Application.Context.StartActivity(intent);
            return Ok(new { ok = true });
#elif IOS
            var url = "http://127.0.0.1:" + Port + "/api/stream/" + id;
            if (ExternalOpener != null)
            {
                var (ok, err) = ExternalOpener(dest, url);
                return ok ? Ok(new { ok = true }) : Err(string.IsNullOrEmpty(err) ? "无法打开分享/外部播放器" : err);
            }
            return Ok(new { ok = true, url = "/api/stream/" + id });
#else
            // headless: 返回相对地址,浏览器新标签打开(同源)
            return Ok(new { ok = true, url = "/api/stream/" + id });
#endif
        }
        catch (Exception ex) { return Err("无法打开外部播放器: " + ex.Message); }
    }

    static readonly HttpClient _speedHttp = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(8) };

    /// <summary>网盘测速:测首字节延时(TTFB)+ 实测吞吐。读首页正文最多 512KB / 6 秒。</summary>
    /// <summary>网络自检:对五个网盘域名并行做 DNS → TCP443 → HTTPS 首页三段探测,定位 Connection refused 断在哪一层。</summary>
    static string NetCheck()
    {
        string[] hosts = { "pan.quark.cn", "drive.uc.cn", "www.alipan.com", "pan.xunlei.com", "pan.baidu.com" };
        var tasks = hosts.Select(h => Task.Run(() =>
        {
            string dns = ""; bool tcp = false; string http = ""; string error = "";
            try
            {
                var addrs = Dns.GetHostAddresses(h);
                dns = string.Join(",", addrs.Select(a => a.ToString()).Take(2));
                using (var c = new TcpClient())
                {
                    var t = c.ConnectAsync(h, 443);
                    tcp = t.Wait(5000) && c.Connected;
                }
                if (tcp)
                {
                    try
                    {
                        using var cts = new CancellationTokenSource(6000);
                        using var req = new HttpRequestMessage(HttpMethod.Get, "https://" + h + "/");
                        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120.0");
                        using var resp = _speedHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).GetAwaiter().GetResult();
                        http = ((int)resp.StatusCode).ToString();
                    }
                    catch (Exception ex2) { http = "fail: " + ex2.GetBaseException().Message; }
                }
            }
            catch (Exception ex) { error = ex.GetBaseException().Message; }
            return new { host = h, dns, tcp, http, error };
        })).ToArray();
        Task.WaitAll(tasks, 40000);
        var done = tasks.Select(t => t.IsCompleted
            ? (object)t.Result
            : (object)new { host = "?", dns = "", tcp = false, http = "", error = "timeout" }).ToList();
        return Ok(new { results = done });
    }

    static string SpeedTest(string body)
    {
        int kind = 0;
        try { kind = JsonSerializer.Deserialize<JsonElement>(body).GetProperty("kind").GetInt32(); } catch { }
        var targets = new (int k, string url)[]
        {
            (0, "https://pan.quark.cn/"),
            (1, "https://drive.uc.cn/"),
            (2, "https://www.alipan.com/"),
            (3, "https://pan.xunlei.com/"),
            (4, "https://pan.baidu.com/"),
            (5, "https://115.com/"),
        };
        string url = null;
        foreach (var t in targets) if (t.k == kind) url = t.url;
        if (url == null) return Err("未知网盘");

        try
        {
#if ANDROID || IOS
            // 夸克：Android/iOS .NET 直连 pan.quark.cn 被 TLS 指纹风控（_speedHttp 直接超时失败）→ 改在隐藏 WebView
            // 页面上下文里测（真实 Chrome 指纹 + 页面 Cookie，与浏览器同一条路径）
            if (kind == 0)
            {
                var (qtOk, qtMs, qtBytes, qtErr) = QuarkWv.FetchTimedAsync(url, 10000).GetAwaiter().GetResult();
                if (qtOk && qtMs > 0 && qtBytes > 0)
                {
                    double qtKbps = qtBytes / 1024.0 / (qtMs / 1000.0);
                    LogStore.I("[测速] 夸克走浏览器通道: " + qtMs + "ms, " + qtBytes + "B");
                    return Ok(new { kind, ok = true, latencyMs = qtMs, kbps = Math.Round(qtKbps, 1), bytes = qtBytes });
                }
                LogStore.I("[测速] 夸克浏览器通道测速失败(" + qtErr + ")，回退直连测速");
            }
#endif
            var sw = Stopwatch.StartNew();
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Mobile Safari/537.36");
            using var resp = _speedHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead)
                .GetAwaiter().GetResult();
            long ttfb = sw.ElapsedMilliseconds;

            long bytes = 0;
            var buf = new byte[8192];
            using (var stream = resp.Content.ReadAsStream())
            {
                var cap = Stopwatch.StartNew();
                while (bytes < 512 * 1024 && cap.ElapsedMilliseconds < 6000)
                {
                    int n = stream.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    bytes += n;
                }
            }
            long totalMs = sw.ElapsedMilliseconds;
            // 吞吐按「拿到正文后的耗时」算,扣掉 TTFB,避免延时虚增速度误差
            long xferMs = Math.Max(1, totalMs - ttfb);
            double kbps = bytes * 8.0 / xferMs; // kbit/s → 展示层再换算 KB/s 用 bytes
            double kbPerSec = bytes / 1024.0 / (xferMs / 1000.0);
            return Ok(new { kind, ok = true, latencyMs = ttfb, kbps = Math.Round(kbPerSec, 1), bytes });
        }
        catch (Exception ex)
        {
            return Ok(new { kind, ok = false, error = url + " → " + ex.GetBaseException().Message });
        }
    }

    static (int, string, string) Route(Req req)
    {
        try
        {
            var p = req.Path;
            if (req.Method == "GET" && (p == "/" || p == "/index.html"))
                return (200, LoadAsset("ui/index.html"), "text/html");
            if (req.Method == "GET" && p == "/app.js")
                return (200, LoadAsset("ui/app.js"), "application/javascript");
            if (req.Method == "GET" && p == "/style.css")
                return (200, LoadAsset("ui/style.css"), "text/css");
            if (req.Method == "GET" && p == "/monet.js")
                return (200, LoadAsset("ui/monet.js"), "application/javascript");

            if (p == "/api/state" && req.Method == "GET") return (200, Ok(State()), "application/json");
            if (p == "/api/parse" && req.Method == "POST") return (200, Parse(req.Body), "application/json");
            if (p == "/api/list" && req.Method == "POST") return (200, ListDir(req.Body), "application/json");
            if (p == "/api/download" && req.Method == "POST") return (200, Download(req.Body), "application/json");
            if (p == "/api/tasks" && req.Method == "GET") return (200, Ok(new { tasks = DownloadService.Snapshot() }), "application/json");
            if (p == "/api/task" && req.Method == "POST") return (200, TaskAction(req.Body), "application/json");
            if (p == "/api/settings" && req.Method == "GET") return (200, Ok(SettingsStore.Load()), "application/json");
            if (p == "/api/settings" && req.Method == "POST") return (200, SaveSettings(req.Body), "application/json");
            if (p == "/api/ui/theme" && req.Method == "POST") return (200, UiTheme(req.Body), "application/json");
            if (p == "/api/account" && req.Method == "POST") return (200, SaveAccount(req.Body), "application/json");
            if (p == "/api/account" && req.Method == "DELETE") return (200, DeleteAccount(req.Body), "application/json");
            if (p == "/api/login" && req.Method == "POST") return (200, OpenLogin(req.Body), "application/json");
            if (p == "/api/log" && req.Method == "GET") return (200, Ok(new { lines = LogStore.Tail() }), "application/json");
            if (p == "/api/tlprobe" && req.Method == "GET") return (200, TlsProbe(), "application/json");
            if (p == "/api/speedtest" && req.Method == "POST") return (200, SpeedTest(req.Body), "application/json");
            if (p == "/api/netcheck" && req.Method == "GET") return (200, NetCheck(), "application/json");
            if (p == "/api/update/check" && req.Method == "GET") return (200, Ok(UpdateService.Check()), "application/json");
            if (p == "/api/update/download" && req.Method == "POST")
            {
                var u = "";
                try { using var d1 = JsonDocument.Parse(req.Body); if (d1.RootElement.TryGetProperty("url", out var ue)) u = ue.GetString() ?? ""; } catch { }
                return (200, Ok(UpdateService.Download(u, new CancellationTokenSource(300000).Token)), "application/json");
            }
            if (p == "/api/update/install" && req.Method == "POST")
            {
                var f = "";
                try { using var d2 = JsonDocument.Parse(req.Body); if (d2.RootElement.TryGetProperty("path", out var pe)) f = pe.GetString() ?? ""; } catch { }
                return (200, Ok(UpdateService.Install(f)), "application/json");
            }
            if (p == "/api/update/progress" && req.Method == "GET") return (200, Ok(UpdateService.Progress()), "application/json");
            if (p == "/api/agree" && req.Method == "POST") return (200, Agree(), "application/json");
            if (p == "/api/clip" && req.Method == "GET") return (200, ClipRead(), "application/json");
            if (p == "/api/priority" && req.Method == "POST") return (200, Priority(req.Body), "application/json");
            if (p == "/api/open" && req.Method == "POST") return (200, OpenExternal(req.Body), "application/json");
            return (404, Err("not found"), "application/json");
        }
        catch (Exception ex)
        {
            LogStore.E("路由异常 " + req.Path + ": " + ex);
            return (500, Err(ex.Message), "application/json");
        }
    }

    /// <summary>UI 字体(woff2)是二进制，不能走字符串 Route：仅放行白名单里的两个本地字体文件。</summary>
    static async Task SendFont(Req req, NetworkStream s)
    {
        var name = req.Path.Substring("/fonts/".Length);
        var allowed = name == "Geist.woff2" || name == "GeistMono.woff2";
        var bytes = allowed ? LoadAssetBytes("ui/fonts/" + name) : null;
        if (bytes == null || bytes.Length == 0)
        {
            var nf = Encoding.UTF8.GetBytes("Not Found");
            var nfh = "HTTP/1.1 404 Not Found\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: " + nf.Length + "\r\nConnection: close\r\n\r\n";
            await s.WriteAsync(Encoding.UTF8.GetBytes(nfh));
            await s.WriteAsync(nf);
            await s.FlushAsync();
            return;
        }
        var head = "HTTP/1.1 200 OK\r\n"
            + "Content-Type: font/woff2\r\n"
            + "Content-Length: " + bytes.Length + "\r\n"
            + "Cache-Control: public, max-age=86400\r\n"
            + "Connection: close\r\n\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(head));
        await s.WriteAsync(bytes);
        await s.FlushAsync();
    }

    static byte[] LoadAssetBytes(string name)
    {
        try
        {
#if ANDROID
            using var s = Android.App.Application.Context.Assets.Open(name);
#elif IOS
            using var s = File.OpenRead(Path.Combine(Foundation.NSBundle.MainBundle.ResourcePath, name));
#else
            using var s = File.OpenRead(Path.Combine(AppContext.BaseDirectory, name));
#endif
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
        catch { return null; }
    }

    static string LoadAsset(string name)
    {
        try
        {
#if ANDROID
            using var s = Android.App.Application.Context.Assets.Open(name);
#elif IOS
            using var s = File.OpenRead(Path.Combine(Foundation.NSBundle.MainBundle.ResourcePath, name));
#else
            using var s = File.OpenRead(Path.Combine(AppContext.BaseDirectory, name));
#endif
            using var r = new StreamReader(s, Encoding.UTF8);
            return r.ReadToEnd();
        }
        catch (Exception ex) { return "/* asset missing: " + ex.Message + " */"; }
    }

    static object State()
    {
        var kinds = new[] { PanKind.Quark, PanKind.Uc, PanKind.Aliyun, PanKind.Xunlei, ExtraPan.Baidu, PanKind.Pan115 };
        return new
        {
            accounts = kinds.Select(k => new
            {
                kind = (int)k,
                name = ShareService.DisplayName(k),
                loggedIn = AccountStore.IsLoggedIn(k),
                account = AccountStore.Get(k)?.Name ?? "",
            }).ToList(),
            outDir = DownloadService.EffectiveOutDir(),
#if ANDROID
            platform = "android",
#elif IOS
            platform = "ios",
#else
            platform = "headless",
#endif
            version = UpdateService.Version,
            versionCode = UpdateService.VersionCode,
        };
    }

    sealed class ParseReq { public string url { get; set; } public string passcode { get; set; } }

    static string Parse(string body)
    {
        var rq = JsonSerializer.Deserialize<ParseReq>(body);
        var share = ShareService.Parse(rq?.url ?? "");
        if (!string.IsNullOrWhiteSpace(rq?.passcode)) share.Passcode = rq.passcode.Trim();
        var cts = new CancellationTokenSource(30000);
        var (probe, entries) = ShareService.ProbeAsync(share, cts.Token).GetAwaiter().GetResult();
        return Ok(new
        {
            share = new { kind = (int)share.Kind, shareId = share.ShareId, passcode = share.Passcode, rawUrl = share.RawUrl, startFid = share.StartFid },
            status = probe.Status.ToString(),
            reason = probe.Reason ?? "",
            entries = entries.Where(e => e.IsDir || !string.IsNullOrEmpty(e.Name)).Select(e => new
            {
                fid = e.Fid, name = e.Name, size = e.Size, isDir = e.IsDir,
                md5 = e.Md5, sha1 = e.Sha1, sha256 = e.Sha256, token = e.Token,
            }).ToList(),
        });
    }

    sealed class ListReq { public int kind { get; set; } public string shareId { get; set; } public string passcode { get; set; } public string rawUrl { get; set; } public string startFid { get; set; } public string parentFid { get; set; } }

    static string ListDir(string body)
    {
        var rq = JsonSerializer.Deserialize<ListReq>(body);
        var share = new PanShareRef
        {
            Kind = (PanKind)rq.kind, ShareId = rq.shareId ?? "", Passcode = rq.passcode ?? "",
            RawUrl = rq.rawUrl ?? "", StartFid = string.IsNullOrEmpty(rq.startFid) ? "0" : rq.startFid,
        };
        var cts = new CancellationTokenSource(30000);
        var entries = ShareService.ListAsync(share, rq.parentFid, cts.Token).GetAwaiter().GetResult();
        return Ok(new
        {
            entries = entries.Select(e => new
            {
                fid = e.Fid, name = e.Name, size = e.Size, isDir = e.IsDir,
                md5 = e.Md5, sha1 = e.Sha1, sha256 = e.Sha256, token = e.Token,
            }).ToList(),
        });
    }

    sealed class DlFile { public string fid { get; set; } public string name { get; set; } public long size { get; set; } public string md5 { get; set; } public string sha1 { get; set; } public string sha256 { get; set; } public string token { get; set; } }
    sealed class DlReq
    {
        public int kind { get; set; }
        public string shareId { get; set; }
        public string passcode { get; set; }
        public string rawUrl { get; set; }
        public string startFid { get; set; }
        public string relDir { get; set; }
        public string parentFid { get; set; }
        public List<DlFile> files { get; set; }
    }

    static string Download(string body)
    {
        var rq = JsonSerializer.Deserialize<DlReq>(body);
        if (rq?.files == null || rq.files.Count == 0) return Err("没有选中文件");
        var share = new PanShareRef
        {
            Kind = (PanKind)rq.kind, ShareId = rq.shareId ?? "", Passcode = rq.passcode ?? "",
            RawUrl = rq.rawUrl ?? "", StartFid = string.IsNullOrEmpty(rq.startFid) ? "0" : rq.startFid,
        };
        var files = rq.files.Select(f => new GeZi.Core.Api.PanFileEntry
        {
            Fid = f.fid, Name = f.name, Size = f.size, IsDir = false,
            Md5 = f.md5, Sha1 = f.sha1, Sha256 = f.sha256, Token = f.token,
        }).ToList();
        var cts = new CancellationTokenSource(60000);
        int n = DownloadService.EnqueueAsync(share, files, rq.relDir ?? "", rq.parentFid ?? "", cts.Token).GetAwaiter().GetResult();
        return Ok(new { queued = n });
    }

    sealed class TaskReq { public string id { get; set; } public string action { get; set; } }

    static string TaskAction(string body)
    {
        var rq = JsonSerializer.Deserialize<TaskReq>(body);
        if (rq == null || string.IsNullOrEmpty(rq.id)) return Err("缺少 id");
        switch (rq.action)
        {
            case "pause": DownloadService.Pause(rq.id); break;
            case "resume": DownloadService.Resume(rq.id); break;
            case "cancel": DownloadService.Cancel(rq.id); break;
            case "remove": DownloadService.Remove(rq.id); break;
            default: return Err("未知动作");
        }
        return Ok(new { ok = true });
    }

    static string SaveSettings(string body)
    {
        var cur = SettingsStore.Load();
        var s = JsonSerializer.Deserialize<AppSettings>(body, JOpts) ?? new AppSettings();
        s.Agreed = cur.Agreed || s.Agreed;
        SettingsStore.Save(s);
        return Ok(new { ok = true });
    }

    /// <summary>WebView 应用主题后通知宿主（MainActivity 据此同步系统栏颜色）；Headless 下无宿主回调，直接返回。</summary>
    static string UiTheme(string body)
    {
        try
        {
            bool dark = true;
            if (!string.IsNullOrEmpty(body))
            {
                using var d = JsonDocument.Parse(body);
                if (d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("dark", out var e))
                {
                    if (e.ValueKind == JsonValueKind.True) dark = true;
                    else if (e.ValueKind == JsonValueKind.False) dark = false;
                    else if (e.ValueKind == JsonValueKind.String) dark = e.GetString() != "0" && !string.Equals(e.GetString(), "false", StringComparison.OrdinalIgnoreCase);
                    else if (e.ValueKind == JsonValueKind.Number) dark = !e.TryGetInt32(out var n) || n != 0;
                }
            }
            try { UiThemeChanged?.Invoke(dark); } catch { }
            return Ok(new { ok = true, dark });
        }
        catch (Exception ex) { return Err(ex.Message); }
    }

    sealed class AcctReq
    {
        public int kind { get; set; }
        public string cookie { get; set; }
        public string refreshToken { get; set; }
        public string accessToken { get; set; }
        public string panToken { get; set; }
        public string captchaToken { get; set; }
        public string deviceId { get; set; }
        public string name { get; set; }
    }

    static string SaveAccount(string body)
    {
        var rq = JsonSerializer.Deserialize<AcctReq>(body);
        if (rq == null) return Err("参数错误");
        var kind = (PanKind)rq.kind;
        var rec = AccountStore.Get(kind) ?? new AccountRecord();
        if (!string.IsNullOrEmpty(rq.cookie))
        {
            RecCookie(kind, rec, rq.cookie);
            if ((kind == PanKind.Quark || kind == PanKind.Uc)
                && rq.cookie.IndexOf("__pus=", StringComparison.OrdinalIgnoreCase) < 0)
                LogStore.I("[" + ShareService.DisplayName(kind) + "] 提示: 导入的 Cookie 未包含 __pus，约3小时后可能无法自动续期；建议从 F12 Network 请求头复制完整 Cookie");
        }
        if (!string.IsNullOrEmpty(rq.refreshToken)) rec.RefreshToken = rq.refreshToken;
        if (!string.IsNullOrEmpty(rq.accessToken)) rec.AccessToken = rq.accessToken;
        if (!string.IsNullOrEmpty(rq.panToken)) rec.PanToken = rq.panToken;
        if (!string.IsNullOrEmpty(rq.captchaToken)) rec.CaptchaToken = rq.captchaToken;
        if (!string.IsNullOrEmpty(rq.deviceId)) rec.DeviceId = rq.deviceId;
        if (!string.IsNullOrEmpty(rq.name)) rec.Name = rq.name;
        AccountStore.Save(kind, rec);

        // 保存后立刻校验（拿昵称）
        try
        {
            var p = ShareService.GetProvider(kind);
            var t = new CancellationTokenSource(15000);
            var (ok, nick) = p.ValidateAsync(t.Token).GetAwaiter().GetResult();
            if (ok && !string.IsNullOrEmpty(nick))
            {
                rec.Name = nick;
                AccountStore.Save(kind, rec);
            }
            var why = ShareService.ValidateFailReason(p);
            return Ok(new { ok, nick, error = ok ? "" : (string.IsNullOrEmpty(why) ? "校验失败" : why) });
        }
        catch (Exception ex)
        {
            return Ok(new { ok = false, nick = "", error = ex.Message });
        }
    }

    static void RecCookie(PanKind kind, AccountRecord rec, string cookie)
    {
        if (kind == PanKind.Quark) rec.QuarkCookie = cookie;
        else if (kind == PanKind.Uc) rec.UcCookie = cookie;
        else if (kind == ExtraPan.Baidu) rec.BaiduCookie = cookie;
        else if (kind == PanKind.Pan115) rec.Pan115Cookie = cookie;
        else rec.QuarkCookie = cookie;
    }

    static string DeleteAccount(string body)
    {
        var rq = JsonSerializer.Deserialize<AcctReq>(body);
        if (rq != null) AccountStore.Remove((PanKind)rq.kind);
#if ANDROID
        // 退出登录同时清掉内建 WebView 的 Cookie，否则下次点「登录」网页仍处于已登录状态
        try
        {
            var cm = Android.Webkit.CookieManager.Instance;
            cm.RemoveAllCookies(null);
            cm.Flush();
        }
        catch { }
#elif IOS
        if (rq != null)
        {
            try { WebDataCleaner?.Invoke((PanKind)rq.kind); } catch { }
        }
#endif
        return Ok(new { ok = true });
    }

    /// <summary>TLS 指纹墙实测：.NET HttpClient 能否直达 pan.quark.cn。</summary>
    static string TlsProbe()
    {
        try
        {
            using var cts = new System.Threading.CancellationTokenSource(12000);
            using var http = new HttpClient();
            var resp = http.GetAsync("https://pan.quark.cn/", System.Net.Http.HttpCompletionOption.ResponseHeadersRead, cts.Token)
                .GetAwaiter().GetResult();
            return Ok(new { ok = true, status = (int)resp.StatusCode, server = resp.Headers.Server?.ToString() ?? "" });
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException ?? ex;
            return Ok(new { ok = false, error = inner.GetType().Name + ": " + inner.Message });
        }
    }

    sealed class LoginReq { public int kind { get; set; } }

    static string OpenLogin(string body)
    {
#if ANDROID
        var rq = JsonSerializer.Deserialize<LoginReq>(body);
        var intent = new Android.Content.Intent(Android.App.Application.Context, typeof(LoginActivity));
        intent.PutExtra("kind", rq?.kind ?? 0);
        intent.AddFlags(Android.Content.ActivityFlags.NewTask);
        Android.App.Application.Context.StartActivity(intent);
        return Ok(new { ok = true });
#elif IOS
        var rq = JsonSerializer.Deserialize<LoginReq>(body);
        if (LoginOpener == null) return Err("登录页宿主未就绪");
        LoginOpener((PanKind)(rq?.kind ?? 0));
        return Ok(new { ok = true });
#else
        return Err("Docker 版请在账号页点「导Cookie」粘贴导入");
#endif
    }
}
