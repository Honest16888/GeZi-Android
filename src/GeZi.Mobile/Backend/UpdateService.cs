using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeZi.Mobile.Backend;

/// <summary>
/// 应用内更新：检查 GitHub Release、经内置反代候选链下载 APK、拉起系统安装。
/// 检查更新：GitHub API 优先；失败（未登录 60 次/时/IP 限流 403，或代理出口/代理规则导致的连接失败）自动回退到
///   github.com 非 API 通道（releases.atom / releases/latest 302 / expanded_assets，与浏览器打开 Release 页同一条路径，不限流），
///   依次尝试系统默认网络栈（Android 原生处理器，走系统代理）与 Sockets 直连（VPN/TUN 或直连），最后才是自定义镜像 / 内置反代。
/// 下载：反代链：自定义镜像前缀（设置可选）→ ghfast.top → gh-proxy.com → mirror.ghproxy.com → GitHub 直连；多源并行竞速选最快源。
/// </summary>
public static class UpdateService
{
    public const string Version = "1.4.38";
    public const int VersionCode = 86;
    const string Repo = "Honest16888/GeZi-Android";

    // 检查通道 1：平台默认处理器（Android 上为原生 AndroidMessageHandler，尊重系统 HTTP 代理）
    static readonly HttpClient _checkHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
    // 检查通道 2：SocketsHttpHandler（绕过系统 HTTP 代理，走 VPN/TUN 或直连；代理异常时的另一条路）
    static readonly HttpClient _checkSock = new HttpClient(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(8),
    }) { Timeout = TimeSpan.FromSeconds(20) };
    static readonly HttpClient _dlHttp = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = true, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(600) };

    static readonly string[] Mirrors =
    {
        // 并集策略：原始三源(用户网络历史可用) + 本机验证的两源 —— 镜像可用性因网络而异，
        // 不再按单一网络裁剪；竞速自动淘汰不通的，魔数校验兜底质量
        "https://ghfast.top/",
        "https://gh-proxy.com/",
        "https://mirror.ghproxy.com/",
        "https://gh.monlor.com/",
        "https://ghproxy.net/",
    };

    public sealed class CheckResult
    {
        public bool ok { get; set; }
        public bool hasUpdate { get; set; }
        public string current { get; set; } = "";
        public string latest { get; set; } = "";
        public string name { get; set; } = "";
        public string notes { get; set; } = "";
        public string apkUrl { get; set; } = "";
        public string apkPath { get; set; } = "";
        public string usedMirror { get; set; } = "";
        public string code { get; set; } = "";
        public string error { get; set; } = "";
    }

    static bool IsNewer(string latest, string current)
    {
        var a = (latest ?? "").TrimStart('v').Split('.');
        var b = (current ?? "").TrimStart('v').Split('.');
        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            int x = i < a.Length && int.TryParse(a[i], out var vx) ? vx : 0;
            int y = i < b.Length && int.TryParse(b[i], out var vy) ? vy : 0;
            if (x != y) return x > y;
        }
        return false;
    }

    /// <summary>检查最新版本：GitHub API 优先；403 限流 / 连接失败时自动回退到非 API 的 github.com 通道与镜像。</summary>
    public static CheckResult Check()
    {
        var errs = new List<string>();
        var tick = "?_t=" + DateTime.UtcNow.Ticks;

        // 1) GitHub API：字段最全，但未登录上限 60 次/时/IP —— 设备挂代理时共享出口 IP 常 403，或代理规则异常连接失败
        foreach (var (tname, http) in CheckTransports())
        {
            var f = Fetch(http, "https://api.github.com/repos/" + Repo + "/releases/latest" + tick,
                          "application/vnd.github+json", 8000);
            if (f.Error != null) { errs.Add("API/" + tname + " " + ErrText(f.Error)); }
            else if (f.Status == 200)
            {
                try
                {
                    var r = ParseApiRelease(f.Body);
                    if (r != null) { LogStore.I("[更新] 检查成功 ← GitHub API(" + tname + "): " + r.latest); return r; }
                    errs.Add("API/" + tname + " 响应无 APK 资产");
                }
                catch (Exception ex) { errs.Add("API/" + tname + " 解析失败 " + ex.GetBaseException().Message); }
            }
            else if (f.Status == 403 || f.Status == 429) { errs.Add("API/" + tname + " HTTP " + f.Status + (IsRateLimited(f) ? "(限流)" : "")); }
            else { errs.Add("API/" + tname + " HTTP " + f.Status); }
        }
        LogStore.I("[更新] GitHub API 通道未成功（" + string.Join("；", errs) + "），改用备用检查通道（github.com 网页 / 镜像）");

        // 2) 非 API 通道：与浏览器打开 Release 页同一条路径（github.com），不受 API 限流
        var gateways = new List<(string name, HttpClient http, string prefix)>
        {
            ("github.com/默认", _checkHttp, ""),   // Android 原生处理器：走系统 HTTP 代理（Clash 等系统代理模式）
            ("github.com/直连", _checkSock, ""),   // SocketsHttpHandler：绕过系统代理，走 VPN/TUN 或直连
        };
        var custom = "";
        try { custom = (SettingsStore.Load().UpdateMirror ?? "").Trim().TrimEnd('/'); } catch { }
        if (custom.Length > 0) gateways.Add(("自定义镜像", _checkHttp, custom + "/"));
        foreach (var m in Mirrors) gateways.Add(("镜像" + Short(m), _checkHttp, m));

        var sw = Stopwatch.StartNew();
        foreach (var g in gateways)
        {
            if (sw.ElapsedMilliseconds > 20000) break;
            var r = TryWebGateway(g.name, g.http, g.prefix, errs);
            if (r != null)
            {
                LogStore.I("[更新] 检查成功 ← " + g.name + ": " + r.latest);
                return r;
            }
        }
        return new CheckResult { ok = false, error = "所有检查通道均失败（" + string.Join("；", errs) + "）" };
    }

    static IEnumerable<(string name, HttpClient http)> CheckTransports()
    {
        yield return ("系统代理", _checkHttp);
        yield return ("直连", _checkSock);
    }

    /// <summary>非 API 通道：releases.atom（tag+说明）→ releases/latest 302（tag）→ expanded_assets（APK 资产）。</summary>
    static CheckResult TryWebGateway(string gname, HttpClient http, string prefix, List<string> errs)
    {
        var tick = "?_t=" + DateTime.UtcNow.Ticks;
        string tag = "", name = "", notes = "";

        // a) Atom feed：非 API，含最新 tag 和更新说明
        var fa = Fetch(http, prefix + "https://github.com/" + Repo + "/releases.atom" + tick, null, 6000);
        if (fa.Error == null && fa.Status == 200) ParseAtom(fa.Body, out tag, out name, out notes);

        // b) releases/latest：302 → /releases/tag/<tag>，只读响应头（不下载页面）
        FetchResult fl = null;
        if (tag.Length == 0)
        {
            fl = Fetch(http, prefix + "https://github.com/" + Repo + "/releases/latest" + tick, null, 6000, headersOnly: true);
            if (fl.Error == null && fl.Status >= 200 && fl.Status < 400)
                tag = TagFromUrl(fl.Location.Length > 0 ? fl.Location : fl.FinalUrl);
        }
        if (tag.Length == 0)
        {
            var why = fa.Error != null ? "atom " + ErrText(fa.Error) : "atom HTTP " + fa.Status;
            if (fl != null) why += "；latest " + (fl.Error != null ? ErrText(fl.Error) : "HTTP " + fl.Status);
            errs.Add(gname + "(" + why + ")");
            return null;
        }

        // c) APK 资产：网页 Release 页同款 expanded_assets 列表；取不到按固定命名 GeZiMobile-<tag>.apk 兜底
        var apk = "";
        var fe = Fetch(http, prefix + "https://github.com/" + Repo + "/releases/expanded_assets/" + Uri.EscapeDataString(tag) + tick, null, 6000);
        if (fe.Error == null && fe.Status == 200) apk = ParseExpandedAsset(fe.Body);
        if (apk.Length == 0)
            apk = "https://github.com/" + Repo + "/releases/download/" + Uri.EscapeDataString(tag) + "/GeZiMobile-" + Uri.EscapeDataString(tag) + ".apk";

        return new CheckResult
        {
            ok = true,
            hasUpdate = IsNewer(tag.TrimStart('v'), Version),
            current = Version,
            latest = tag,
            name = name,
            notes = notes,
            apkUrl = apk,
        };
    }

    sealed class FetchResult
    {
        public int Status;
        public string Body = "";
        public string FinalUrl = "";
        public string Location = "";
        public string RateRemaining = "";
        public Exception Error;
    }

    static FetchResult Fetch(HttpClient http, string url, string accept, int timeoutMs, bool headersOnly = false)
    {
        var r = new FetchResult();
        using var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", "GeZiMobile-Updater");
            if (!string.IsNullOrEmpty(accept)) req.Headers.TryAddWithoutValidation("Accept", accept);
            using var resp = http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).GetAwaiter().GetResult();
            r.Status = (int)resp.StatusCode;
            r.FinalUrl = resp.RequestMessage?.RequestUri?.ToString() ?? url;
            try
            {
                if (resp.Headers.TryGetValues("Location", out var loc)) r.Location = string.Join("", loc);
                if (resp.Headers.TryGetValues("x-ratelimit-remaining", out var rem)) r.RateRemaining = string.Join("", rem);
            }
            catch { }
            if (!headersOnly && r.Status != 304 && r.Status != 204)
            {
                try { r.Body = resp.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult(); } catch { }
            }
        }
        catch (OperationCanceledException) { r.Error = new TimeoutException("超时(" + Math.Max(1, timeoutMs / 1000) + "s)"); }
        catch (Exception ex) { r.Error = ex.GetBaseException(); }
        return r;
    }

    static bool IsRateLimited(FetchResult f)
    {
        if (f.RateRemaining == "0") return true;
        return !string.IsNullOrEmpty(f.Body) && f.Body.IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static string ErrText(Exception ex)
    {
        var m = ex.GetBaseException().Message ?? "";
        if (m.Length == 0) m = ex.GetType().Name;
        if (m.Length > 120) m = m.Substring(0, 120);
        return m;
    }

    static CheckResult ParseApiRelease(string body)
    {
        using var d = JsonDocument.Parse(body);
        var root = d.RootElement;
        var tag = root.TryGetProperty("tag_name", out var te) ? te.GetString() ?? "" : "";
        if (tag.Length == 0) return null;
        var name = root.TryGetProperty("name", out var ne) ? ne.GetString() ?? "" : "";
        var notes = root.TryGetProperty("body", out var be) ? be.GetString() ?? "" : "";
        if (notes.Length > 600) notes = notes.Substring(0, 600);
        var apk = "";
        if (root.TryGetProperty("assets", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in arr.EnumerateArray())
            {
                var an = a.TryGetProperty("name", out var an2) ? an2.GetString() ?? "" : "";
                if (an.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                {
                    apk = a.TryGetProperty("browser_download_url", out var u1) ? u1.GetString() ?? "" : "";
                    break;
                }
            }
        }
        if (apk.Length == 0) return null;
        return new CheckResult
        {
            ok = true,
            hasUpdate = IsNewer(tag.TrimStart('v'), Version),
            current = Version,
            latest = tag,
            name = name,
            notes = notes,
            apkUrl = apk,
        };
    }

    static readonly Regex TagInUrlRe = new Regex(@"/releases/tag/([^/?#\s""<>]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex LinkHrefRe = new Regex(@"<link[^>]*href=""([^""]+)""", RegexOptions.Compiled);
    static readonly Regex TitleRe = new Regex(@"<title[^>]*>(.*?)</title>", RegexOptions.Compiled | RegexOptions.Singleline);
    static readonly Regex EntryIdRe = new Regex(@"<id>[^<]*/([^/<>]+)</id>", RegexOptions.Compiled);
    static readonly Regex ContentRe = new Regex(@"<content[^>]*>(.*?)</content>", RegexOptions.Compiled | RegexOptions.Singleline);
    static readonly Regex ExpandedAssetRe = new Regex(@"/" + Regex.Escape(Repo) + @"/releases/download/([^/""?#<>]+)/([^/""?#<>]+\.apk)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex HtmlTagRe = new Regex(@"<[^>]+>", RegexOptions.Compiled);
    static readonly Regex WsRe = new Regex(@"\s+", RegexOptions.Compiled);

    static string TagFromUrl(string url)
    {
        if (string.IsNullOrEmpty(url)) return "";
        var m = TagInUrlRe.Match(url);
        return m.Success ? WebUtility.UrlDecode(m.Groups[1].Value) : "";
    }

    /// <summary>解析 releases.atom 第一条 entry：tag（来自 link href 或 id）、标题、更新说明（HTML→纯文本）。</summary>
    static void ParseAtom(string xml, out string tag, out string name, out string notes)
    {
        tag = ""; name = ""; notes = "";
        if (string.IsNullOrEmpty(xml)) return;
        int a = xml.IndexOf("<entry>", StringComparison.Ordinal);
        if (a < 0) return;
        int b = xml.IndexOf("</entry>", a, StringComparison.Ordinal);
        var e = b > a ? xml.Substring(a, b - a) : xml.Substring(a);
        var tm = TitleRe.Match(e);
        if (tm.Success) name = WebUtility.HtmlDecode(tm.Groups[1].Value).Trim();
        var lm = LinkHrefRe.Match(e);
        if (lm.Success) tag = TagFromUrl(lm.Groups[1].Value);
        if (tag.Length == 0) { var im = EntryIdRe.Match(e); if (im.Success) tag = im.Groups[1].Value.Trim(); }
        if (tag.Length == 0) return;
        var cm = ContentRe.Match(e);
        if (cm.Success) notes = HtmlToText(WebUtility.HtmlDecode(cm.Groups[1].Value));
        if (notes.Length > 600) notes = notes.Substring(0, 600);
    }

    static string HtmlToText(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var t = HtmlTagRe.Replace(html, " ");
        t = WebUtility.HtmlDecode(t);
        t = WsRe.Replace(t, " ").Trim();
        return t;
    }

    static string ParseExpandedAsset(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var m = ExpandedAssetRe.Match(html);
        if (!m.Success) return "";
        return "https://github.com/" + Repo + "/releases/download/" + m.Groups[1].Value + "/" + m.Groups[2].Value;
    }

    static int _busy;

    public sealed class ProgressInfo
    {
        public bool active { get; set; }
        public long downloaded { get; set; }
        public long total { get; set; }
        public string mirror { get; set; } = "";
    }

    static readonly object _progLock = new object();
    static readonly ProgressInfo _prog = new ProgressInfo();

    public static object Progress()
    {
        lock (_progLock)
        {
            return new ProgressInfo { active = _prog.active, downloaded = _prog.downloaded, total = _prog.total, mirror = _prog.mirror };
        }
    }

    /// <summary>按镜像候选链下载 APK：自定义前缀 → 内置反代 ×3 → GitHub 直连，逐个尝试。</summary>
    public static CheckResult Download(string apkUrl, CancellationToken ct)
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            return new CheckResult { ok = false, error = "已有下载正在进行，请稍后再试" };
        try
        {
            if (string.IsNullOrEmpty(apkUrl))
            {
                var c = Check();
                if (!c.ok) return c;
                apkUrl = c.apkUrl;
            }
            if (string.IsNullOrEmpty(apkUrl))
                return new CheckResult { ok = false, error = "没有可用的下载地址" };

            var custom = (SettingsStore.Load().UpdateMirror ?? "").Trim().TrimEnd('/');
            var candidates = new List<string>();
            if (custom.Length > 0) candidates.Add(custom + "/" + apkUrl);
            foreach (var m in Mirrors) candidates.Add(m + apkUrl);
            candidates.Add(apkUrl);

            var path = Path.Combine(Platform.DataDir, "update.apk");

            // 竞速下载 v3：并行 + 2.5s 吞吐窗口 + 零可用时整轮重试一次（网络瞬断兜底）+ 分源报错
            (string url, HttpResponseMessage resp, Stream stream, List<byte[]> chunks, long total, CancellationTokenSource own, bool apk)? winnerW = null;
            List<CancellationTokenSource> owns = null;
            List<Task<(string url, HttpResponseMessage resp, Stream stream, List<byte[]> chunks, long total, CancellationTokenSource own, bool apk)>> tasks = null;
            string lastErr = "";
            for (int round = 0; round < 2 && winnerW == null; round++)
            {
                if (round > 0)
                {
                    Task.Delay(1500).GetAwaiter().GetResult();
                    LogStore.I("[更新] 首轮窗口内无可用源，重试第2轮…");
                    lastErr += "[首轮窗口内全部无数据] ";
                }
                owns = new List<CancellationTokenSource>();
                tasks = new List<Task<(string url, HttpResponseMessage resp, Stream stream, List<byte[]> chunks, long total, CancellationTokenSource own, bool apk)>>();
                foreach (var u in candidates)
                {
                    var own = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    own.CancelAfter(TimeSpan.FromSeconds(180));
                    owns.Add(own);
                    var url = u;
                    tasks.Add(Task.Run(async () =>
                    {
                        // 窗口计时必须覆盖等响应头阶段——否则「连上但没响应」挂到180秒，选源时静默消失
                        using var win = CancellationTokenSource.CreateLinkedTokenSource(own.Token);
                        win.CancelAfter(TimeSpan.FromMilliseconds(round == 0 ? 2500 : 5000));
                        var req = new HttpRequestMessage(HttpMethod.Get, url);
                        req.Headers.TryAddWithoutValidation("User-Agent", "GeZiMobile-Updater");
                        HttpResponseMessage resp;
                        System.IO.Stream stream;
                        try
                        {
                            resp = await _dlHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, win.Token).ConfigureAwait(false);
                            if (!resp.IsSuccessStatusCode)
                            {
                                resp.Dispose();
                                throw new Exception("HTTP " + (int)resp.StatusCode);
                            }
                            stream = await resp.Content.ReadAsStreamAsync(win.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (!own.IsCancellationRequested)
                        {
                            throw new Exception("窗口内未收到响应头(连接停滞)");
                        }
                        var chunks = new List<byte[]>();
                        long total = 0;
                        var buf = new byte[81920];

                        try
                        {
                            while (true)
                            {
                                var n = await stream.ReadAsync(buf.AsMemory(), win.Token).ConfigureAwait(false);
                                if (n <= 0) break;
                                var piece = new byte[n];
                                Array.Copy(buf, piece, n);
                                chunks.Add(piece);
                                total += n;
                            }
                        }
                        catch (OperationCanceledException) when (!own.IsCancellationRequested) { /* 采样窗口到，正常结算 */ }
                        var head = new byte[4];
                        int hi = 0;
                        foreach (var c in chunks)
                        {
                            for (int ci = 0; ci < c.Length && hi < 4; ci++) head[hi++] = c[ci];
                            if (hi >= 4) break;
                        }
                        bool apk = hi >= 4 && head[0] == (byte)'P' && head[1] == (byte)'K';
                        return (url, resp, stream, chunks, total, own, apk);
                    }, own.Token));
                }
                Task.Delay(round == 0 ? 2500 : 5000).GetAwaiter().GetResult();
                if (ct.IsCancellationRequested)
                {
                    foreach (var o in owns) try { o.Cancel(); o.Dispose(); } catch { }
                    return new CheckResult { ok = false, error = "下载已取消" };
                }
                var scored = new List<(long total, int idx)>();
                for (int i = 0; i < tasks.Count; i++)
                {
                    var t = tasks[i];
                    var tag = "第" + (round + 1) + "轮 " + Short(candidates[i]);
                    if (t.IsCompletedSuccessfully && t.Result.total > 0 && t.Result.apk)
                    {
                        scored.Add((t.Result.total, i));
                        LogStore.I("[更新] " + tag + " → 真包候选(" + (t.Result.total / 1024) + "KB)");
                    }
                    else if (t.IsCompletedSuccessfully && t.Result.total > 0)
                    {
                        lastErr += Short(candidates[i]) + " → 返回非APK内容(疑似错误页); ";
                        LogStore.I("[更新] " + tag + " → 非APK内容(疑似错误页)");
                    }
                    else if (t.IsCompletedSuccessfully)
                    {
                        lastErr += Short(candidates[i]) + " → 连接了但窗口内无数据; ";
                        LogStore.I("[更新] " + tag + " → 窗口内无数据");
                    }
                    else if (t.IsFaulted)
                    {
                        var m = t.Exception?.GetBaseException().Message ?? "错误";
                        if (m.Contains("ObjectDisposed")) m = "连接被中止(SSL)";
                        lastErr += Short(candidates[i]) + " → " + m + "; ";
                        LogStore.I("[更新] " + tag + " → " + m);
                    }
                    else
                    {
                        LogStore.I("[更新] " + tag + " → 仍在进行(未返回)");
                    }
                }
                scored.Sort((a, b) => b.total.CompareTo(a.total));
                if (scored.Count == 0)
                {
                    foreach (var o in owns) try { o.Cancel(); o.Dispose(); } catch { }
                    continue;
                }
                var winIdx = scored[0].idx;
                winnerW = tasks[winIdx].Result;
                for (int i = 0; i < tasks.Count; i++)
                {
                    if (i == winIdx) continue;
                    try { owns[i].Cancel(); } catch { }
                    if (tasks[i].IsCompletedSuccessfully) { try { tasks[i].Result.resp.Dispose(); tasks[i].Result.stream.Dispose(); } catch { } }
                }
                LogStore.I("[更新] 竞速胜出: " + Short(winnerW.Value.url) + "（2.5s窗口 " + (winnerW.Value.total / 1024) + "KB，共 " + tasks.Count + " 路，第 " + (round + 1) + " 轮）");
            }
            if (winnerW == null)
            {
                return new CheckResult
                {
                    ok = false,
                    error = lastErr.Length > 0
                        ? "所有下载源都失败了：" + lastErr
                        : "所有下载源在窗口内都没吐数据（网络可能瞬断），已自动重试仍失败，请稍后重试",
                };
            }
            var w = winnerW.Value;
            // 根因修复：采样流在窗口截止时被取消 → SslStream 已中止，续用必抛 ObjectDisposed
            // （此前所有「竞速胜出后立刻失败」都是它）——选中后用全新连接重新拉真下载
            try
            {
                foreach (var o in owns) try { o.Cancel(); o.Dispose(); } catch { }
                foreach (var t in tasks)
                    if (t.IsCompletedSuccessfully) { try { t.Result.resp.Dispose(); t.Result.stream.Dispose(); } catch { } }
                LogStore.I("[更新] 采样流已释放，用新连接正式下载: " + Short(w.url));
                using var own2 = CancellationTokenSource.CreateLinkedTokenSource(ct);
                own2.CancelAfter(TimeSpan.FromSeconds(590));
                using var req2 = new HttpRequestMessage(HttpMethod.Get, w.url);
                req2.Headers.TryAddWithoutValidation("User-Agent", "GeZiMobile-Updater");
                using var resp2 = _dlHttp.SendAsync(req2, HttpCompletionOption.ResponseHeadersRead, own2.Token).GetAwaiter().GetResult();
                if (!resp2.IsSuccessStatusCode)
                    return new CheckResult { ok = false, error = "重拉失败 HTTP " + (int)resp2.StatusCode + " ← " + Short(w.url) };
                using var stream2 = resp2.Content.ReadAsStreamAsync(own2.Token).GetAwaiter().GetResult();
                lock (_progLock)
                {
                    _prog.active = true;
                    _prog.downloaded = 0;
                    _prog.total = resp2.Content.Headers.ContentLength ?? 0;
                    _prog.mirror = Short(w.url);
                }
                using var fs = File.Create(path);
                var buf = new byte[81920];
                long total = 0, lastLog = 0;
                int n;
                while ((n = stream2.ReadAsync(buf, 0, buf.Length, own2.Token).GetAwaiter().GetResult()) > 0)
                {
                    fs.Write(buf, 0, n);
                    total += n;
                    lock (_progLock) { _prog.downloaded = total; }
                    if (total - lastLog >= 5 * 1024 * 1024)
                    {
                        lastLog = total;
                        LogStore.I("[更新] 已下载 " + (total / 1024 / 1024) + "MB ← " + Short(w.url));
                    }
                }
                fs.Flush();
                if (fs.Length < 1_000_000)
                    return new CheckResult { ok = false, error = "文件过小(" + fs.Length + "B，疑似错误页) ← " + Short(w.url) };
                LogStore.I("[更新] 下载完成 " + (total / 1024 / 1024) + "MB ← " + Short(w.url));
                return new CheckResult { ok = true, apkPath = path, usedMirror = w.url };
            }
            catch (OperationCanceledException)
            {
                return new CheckResult { ok = false, error = "下载已取消" };
            }
            catch (Exception ex)
            {
                var baseEx = ex.GetBaseException();
                LogStore.E("[更新] 下载异常 " + baseEx.GetType().Name + ": " + baseEx.Message);
                var msg = baseEx.GetType().Name.Contains("ObjectDisposed") || baseEx.Message.Contains("ObjectDisposed")
                    ? "更新内部错误(连接被提前释放)，请重试；若反复出现把运行日志发我"
                    : baseEx.Message;
                return new CheckResult { ok = false, error = msg };
            }
        }
        catch (Exception ex)
        {
            var topEx = ex.GetBaseException();
            LogStore.E("[更新] 顶层异常 " + topEx.GetType().Name + ": " + topEx.Message);
            var topMsg = topEx.GetType().Name.Contains("ObjectDisposed") || topEx.Message.Contains("ObjectDisposed")
                ? "更新内部错误(连接被提前释放)，请重试；若反复出现把运行日志发我"
                : topEx.Message;
            return new CheckResult { ok = false, error = topMsg };
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
            lock (_progLock) { _prog.active = false; }
        }
    }

    static string Short(string u)
    {
        try { var i = u.IndexOf("github.com"); return i > 8 ? u.Substring(0, i + 10) + "…" : u; }
        catch { return u; }
    }

    /// <summary>拉起系统安装器。NEED_PERMISSION = 已自动打开「安装未知应用」设置页，授权后重试。</summary>
    public static CheckResult Install(string path)
    {
#if ANDROID
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return new CheckResult { ok = false, error = "APK 文件不存在，请先点下载" };
            var ctx = Android.App.Application.Context;
            if (Android.OS.Build.VERSION.SdkInt >= Android.OS.BuildVersionCodes.O && !ctx.PackageManager.CanRequestPackageInstalls())
            {
                try
                {
                    var s = new Android.Content.Intent(Android.Provider.Settings.ActionManageUnknownAppSources,
                        Android.Net.Uri.Parse("package:" + ctx.PackageName));
                    s.AddFlags(Android.Content.ActivityFlags.NewTask);
                    ctx.StartActivity(s);
                }
                catch (Exception ex) { LogStore.E("打开「安装未知应用」设置失败: " + ex.Message); }
                return new CheckResult { ok = false, code = "NEED_PERMISSION",
                    error = "请在系统设置里允许本应用「安装未知应用」，然后回来重试点安装" };
            }
            var file = new Java.IO.File(path);
            var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(ctx, ctx.PackageName + ".fileprovider", file);
            var intent = new Android.Content.Intent(Android.Content.Intent.ActionView);
            intent.SetDataAndType(uri, "application/vnd.android.package-archive");
            intent.AddFlags(Android.Content.ActivityFlags.GrantReadUriPermission | Android.Content.ActivityFlags.NewTask);
            ctx.StartActivity(intent);
            return new CheckResult { ok = true, code = "OK" };
        }
        catch (Exception ex)
        {
            return new CheckResult { ok = false, error = ex.GetBaseException().Message };
        }
#elif IOS
        return new CheckResult { ok = false, code = "IOS_MANUAL",
            error = "iOS 版暂不支持应用内安装：请在 Releases 页面下载最新 IPA 使用巨魔或自签工具更新" };
#else
        return new CheckResult { ok = false, code = "HEADLESS",
            error = "无头版没有安装器：请在浏览器打开 Releases 手动下载 APK 更新" };
#endif
    }
}
