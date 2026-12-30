using System.Text.Json;

namespace GeZi.Mobile.Backend;

/// <summary>
/// 应用内更新：检查 GitHub Release、经内置反代候选链下载 APK、拉起系统安装。
/// 反代链：自定义镜像前缀（设置可选）→ ghfast.top → gh-proxy.com → mirror.ghproxy.com → GitHub 直连。
/// </summary>
public static class UpdateService
{
    public const string Version = "1.4.4";
    const string Repo = "Honest16888/GeZi-Android";

    static readonly HttpClient _checkHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
    static readonly HttpClient _dlHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true }) { Timeout = TimeSpan.FromSeconds(200) };

    static readonly string[] Mirrors =
    {
        "https://ghfast.top/",
        "https://gh-proxy.com/",
        "https://mirror.ghproxy.com/",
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
            var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/" + Repo + "/releases/latest");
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

            // 竞速下载：全部候选同时开跑，谁先吐出数据用谁 —— 修复「应用内更新下载慢」
            // （此前串行逐个试镜像，慢镜像会白白占满等待时间）
            var owns = new List<CancellationTokenSource>();
            var tasks = new List<Task<(string url, HttpResponseMessage resp, Stream stream, byte[] first, int n, CancellationTokenSource own)>>();
            foreach (var u in candidates)
            {
                var own = CancellationTokenSource.CreateLinkedTokenSource(ct);
                own.CancelAfter(TimeSpan.FromSeconds(180));
                owns.Add(own);
                var url = u;
                tasks.Add(Task.Run(async () =>
                {
                    var req = new HttpRequestMessage(HttpMethod.Get, url);
                    req.Headers.TryAddWithoutValidation("User-Agent", "GeZiMobile-Updater");
                    var resp = await _dlHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, own.Token).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        resp.Dispose();
                        throw new Exception("HTTP " + (int)resp.StatusCode);
                    }
                    var stream = await resp.Content.ReadAsStreamAsync(own.Token).ConfigureAwait(false);
                    var buf = new byte[81920];
                    int read = 0;
                    while (read == 0)
                        read = await stream.ReadAsync(buf.AsMemory(), own.Token).ConfigureAwait(false);
                    return (url, resp, stream, buf, read, own);
                }, own.Token));
            }

            (string url, HttpResponseMessage resp, Stream stream, byte[] first, int n, CancellationTokenSource own)? winner = null;
            var pending = new List<Task<(string url, HttpResponseMessage resp, Stream stream, byte[] first, int n, CancellationTokenSource own)>>(tasks);
            string lastErr = "";
            while (pending.Count > 0 && winner == null)
            {
                var t = Task.WhenAny(pending).GetAwaiter().GetResult();
                pending.Remove(t);
                if (t.IsCompletedSuccessfully) winner = t.Result;
                else lastErr += (t.Exception?.GetBaseException().Message ?? "未知错误") + "; ";
            }
            if (winner == null)
            {
                foreach (var o in owns) try { o.Dispose(); } catch { }
                return new CheckResult { ok = false, error = lastErr.Length > 0 ? "所有下载源都失败了：" + lastErr : "下载已取消" };
            }
            foreach (var o in owns)
                if (!ReferenceEquals(o, winner.Value.own)) try { o.Cancel(); } catch { }

            var w = winner.Value;
            LogStore.I("[更新] 竞速胜出: " + Short(w.url) + "（共 " + tasks.Count + " 路同时探测）");
            try
            {
                using (w.resp)
                using (w.stream)
                {
                    lock (_progLock)
                    {
                        _prog.active = true;
                        _prog.downloaded = w.n;
                        _prog.total = w.resp.Content.Headers.ContentLength ?? 0;
                        _prog.mirror = Short(w.url);
                    }
                    using var fs = File.Create(path);
                    var buf = w.first;
                    long total = 0, lastLog = 0;
                    int n = w.n;
                    while (n > 0)
                    {
                        fs.Write(buf, 0, n);
                        total += n;
                        lock (_progLock) { _prog.downloaded = total; }
                        if (total - lastLog >= 5 * 1024 * 1024)
                        {
                            lastLog = total;
                            LogStore.I("[更新] 已下载 " + (total / 1024 / 1024) + "MB ← " + Short(w.url));
                        }
                        n = w.stream.ReadAsync(buf.AsMemory(), w.own.Token).GetAwaiter().GetResult();
                    }
                    fs.Flush();
                    foreach (var o in owns) try { o.Dispose(); } catch { }
                    if (fs.Length < 1_000_000)
                        return new CheckResult { ok = false, error = "文件过小(" + fs.Length + "B，疑似错误页)" };
                    LogStore.I("[更新] 下载完成 " + (total / 1024 / 1024) + "MB ← " + Short(w.url));
                    return new CheckResult { ok = true, apkPath = path, usedMirror = w.url };
                }
            }
            catch (OperationCanceledException)
            {
                return new CheckResult { ok = false, error = "下载已取消" };
            }
            catch (Exception ex)
            {
                return new CheckResult { ok = false, error = ex.GetBaseException().Message };
            }
        }
        catch (Exception ex)
        {
            return new CheckResult { ok = false, error = ex.GetBaseException().Message };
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
