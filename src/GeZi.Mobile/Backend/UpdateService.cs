using System.Text.Json;

namespace GeZi.Mobile.Backend;

/// <summary>
/// 应用内更新：检查 GitHub Release、经内置反代候选链下载 APK、拉起系统安装。
/// 反代链：自定义镜像前缀（设置可选）→ ghfast.top → gh-proxy.com → mirror.ghproxy.com → GitHub 直连。
/// </summary>
public static class UpdateService
{
    public const string Version = "1.4.33";
    public const int VersionCode = 81;
    const string Repo = "Honest16888/GeZi-Android";

    static readonly HttpClient _checkHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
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

    public static CheckResult Check()
    {
        try
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/" + Repo + "/releases/latest?_t=" + DateTime.UtcNow.Ticks);
            req.Headers.TryAddWithoutValidation("User-Agent", "GeZiMobile-Updater");
            using var resp = _checkHttp.SendAsync(req).GetAwaiter().GetResult();
            var body = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (!resp.IsSuccessStatusCode)
                return new CheckResult { ok = false, error = "GitHub API 返回 " + (int)resp.StatusCode + "（网络不通或频率限制）" };
            using var d = JsonDocument.Parse(body);
            var root = d.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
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
            if (apk.Length == 0)
                return new CheckResult { ok = false, error = "Release 里没有找到 APK 资产" };
            var latest = tag.TrimStart('v');
            return new CheckResult
            {
                ok = true,
                hasUpdate = IsNewer(latest, Version),
                current = Version,
                latest = tag,
                name = name,
                notes = notes,
                apkUrl = apk,
            };
        }
        catch (Exception ex)
        {
            return new CheckResult { ok = false, error = "检查更新失败：" + ex.GetBaseException().Message };
        }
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
#else
        return new CheckResult { ok = false, code = "HEADLESS",
            error = "无头版没有安装器：请在浏览器打开 Releases 手动下载 APK 更新" };
#endif
    }
}
