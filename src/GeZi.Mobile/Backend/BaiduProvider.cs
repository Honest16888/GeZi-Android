using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using GeZi.Core.Api;
using GeZi.Core.Models;

namespace GeZi.Mobile.Backend;

/// <summary>百度网盘的扩展常量（原仓库 PanKind 枚举只读，用 (PanKind)4 表示百度）。</summary>
public static class ExtraPan
{
    public const PanKind Baidu = (PanKind)4;
    public const string Ua = "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Mobile Safari/537.36";
    // 支持三种分享链接形态：/s/1<surl>、/wap/init?surl=<surl>、/share/init?surl=<surl>
    public static readonly Regex BaiduShare = new Regex(@"(?:[\w-]+\.)*baidu\.com/(?:s/1|(?:wap|share)/init\?(?:[^#\s]*?&)?surl=)([A-Za-z0-9_-]{4,64})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    public static readonly Regex BaiduPwdQuery = new Regex(@"[?&](?:pwd|password|passcode|code)=([A-Za-z0-9]{1,16})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    public static readonly Regex BaiduPwdCn = new Regex(@"(?<![/A-Za-z0-9])(?:提取码|提取碼|密码|密碼|访问码|訪問碼|分享码|口令)\s*[=:：]?\s*([A-Za-z0-9]{1,16})", RegexOptions.Compiled);
}

/// <summary>
/// 百度网盘 Provider：分享解析/列目录/免转存直链。
/// 实测协议（2026-12）：
///   1) POST /share/verify?surl={id} 表单 pwd=… → errno0 拿 randsk（即 Cookie BDCLND，分享凭证）；
///   2) GET /share/list?shorturl={id}&amp;root=1 | &amp;dir={urlencoded path}&amp;dlink=1 → 目录/直链；
///      子目录用 dir=全路径（parent_id/fid 参数无效）；shorturl 均为 /s/1 之后不含前导1；
///   3) 下载直链需登录：share/list?dlink=1 返回每文件 dlink；缺失时回退
///      /api/download?sign=&amp;timestamp=&amp;fid=&amp;uk=&amp;product=share；
///   4) dlink 必须用 UA pan.baidu.com 请求才302到真实 CDN（本类内解析 Location 后交给引擎 Range 下载）；
///   5) 无登录态时 list 可用（仅需 BDCLND），但取直链 errno -6；
///   6) 串行请求，避免风控9019。
/// </summary>
public sealed class BaiduProvider : IPanProvider
{
    static readonly HttpClient _api = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(15) };
    static readonly HttpClient _dl = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(30) };
    readonly SemaphoreSlim _gate = new(1, 1);

    string _randsk = "";
    int _lastErrno;

    public string LastError { get; private set; } = "";
    public string AccountName { get; private set; } = "";
    public string AccountId => "";
    public string AvatarUrl => "";

    public PanKind Kind => ExtraPan.Baidu;
    public string DisplayName => "百度网盘";
    public bool IsLoggedIn => Cookie.IndexOf("BDUSS=", StringComparison.Ordinal) >= 0;

    public PanCapabilities Capabilities => new PanCapabilities
    {
        TransferFree = true,
        NeedsCaptcha = false,
        NeedsSignature = false,
        SupportsPasscode = true,
        SupportsSubFolder = true,
        RequiresLogin = true,
        Note = "分享免转存直链需要登录 Cookie(BDUSS)；非会员限速；触发验证码时请浏览器过一次滑块",
    };

    /// <summary>当前账号 Cookie（每次现读，重登录即生效）。</summary>
    static string Cookie => AccountStore.Get(ExtraPan.Baidu)?.BaiduCookie ?? "";

    /// <summary>分享请求 Cookie = BDCLND(verify 发的分享凭证) + 账号 Cookie。</summary>
    string ShareCookie() => string.IsNullOrEmpty(_randsk) ? Cookie : $"BDCLND={_randsk}; {Cookie}";

    /// <summary>API UA：优先登录时捕获的 WebView UA（百度会话可能绑定 UA），其次安卓默认 WebView UA，兜底内置 UA。</summary>
    static string ApiUa()
    {
        var saved = AccountStore.Get(ExtraPan.Baidu)?.BaiduUa ?? "";
        if (saved.Length > 0) return saved;
#if ANDROID
        try
        {
            var def = Android.Webkit.WebSettings.GetDefaultUserAgent(Android.App.Application.Context);
            if (!string.IsNullOrEmpty(def)) return def + " GeZiMobile/1.0"; // 与登录页 ws.UserAgentString 变换一致
        }
        catch { }
#endif
        return ExtraPan.Ua;
    }

    /// <summary>会话页复核：disk/main 不被重定向到 passport 即会话有效；返回昵称（拿不到用兜底值）。</summary>
    async Task<string> SessionOkAsync(string cookie, CancellationToken cancel)
    {
        try
        {
            using var req = Req(HttpMethod.Get, "https://pan.baidu.com/disk/main", cookie);
            using var resp = await _api.SendAsync(req, cancel);
            var final = resp.RequestMessage?.RequestUri?.Host ?? "";
            if (final.Contains("passport") || final.Contains("login")) return "";
            var html = await resp.Content.ReadAsStringAsync(cancel);
            var u = Grab(html, "username", 32);
            if (u.Length == 0 || u == "null") u = Grab(html, "netdisk_username", 32);
            if (u.Length > 0 && u != "null") return u;
            return ""; // 拿不到账号名 = 会话不可信，宁可判失败也不误判成功
        }
        catch { return ""; }
    }

    static string SavedTok() => AccountStore.Get(ExtraPan.Baidu)?.BaiduToken ?? "";

    static void SaveTok(string t)
    {
        try
        {
            var rec = AccountStore.Get(ExtraPan.Baidu);
            if (rec != null && rec.BaiduToken != t) { rec.BaiduToken = t; AccountStore.Save(ExtraPan.Baidu, rec); }
        }
        catch { }
    }

    /// <summary>bdstoken：api/list、api/download 缺它会被判未登录。先用已存的，没有就从 disk/main 页自愈抓取。</summary>
    async Task<string> ResolveTokenAsync(string cookie, CancellationToken cancel)
    {
        var tok = SavedTok();
        if (tok.Length > 0) return tok;
        foreach (var page in new[] { "https://pan.baidu.com/disk/main", "https://pan.baidu.com/" })
        {
            try
            {
                using var req = Req(HttpMethod.Get, page, cookie);
                using var resp = await _api.SendAsync(req, cancel);
                var html = await resp.Content.ReadAsStringAsync(cancel);
                tok = Grab(html, "bdstoken", 80);
                if (tok.Length > 0 && tok != "null") { SaveTok(tok); return tok; }
            }
            catch { }
        }
        return "";
    }

    static int BduLen(string ck)
    {
        var i = ck.IndexOf("BDUSS=", StringComparison.Ordinal);
        if (i < 0) return 0;
        var v = ck.Substring(i + 6);
        var j = v.IndexOf(';');
        if (j >= 0) v = v.Substring(0, j);
        return v.Trim().Length;
    }

    /// <summary>只列 Cookie 名字（不含值），用于诊断「有效页面会话但接口报未登录」。</summary>
    static string CookieNames(string ck)
    {
        var names = new List<string>();
        foreach (var p in ck.Split(';'))
        {
            var eq = p.IndexOf('=');
            if (eq > 0) names.Add(p.Substring(0, eq).Trim());
        }
        var head = names.Count > 10 ? string.Join(",", names.Take(10)) + "…" : string.Join(",", names);
        return head + "（" + names.Count + "项）";
    }

    static HttpRequestMessage Req(HttpMethod m, string url, string cookie)
    {
        var req = new HttpRequestMessage(m, url);
        req.Headers.TryAddWithoutValidation("User-Agent", ApiUa());
        req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/");
        req.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
        if (!string.IsNullOrEmpty(cookie)) req.Headers.TryAddWithoutValidation("Cookie", cookie);
        return req;
    }

    static int ReadErrno(string json)
    {
        try { using var d = JsonDocument.Parse(json); return d.RootElement.TryGetProperty("errno", out var e) && e.ValueKind == JsonValueKind.Number ? e.GetInt32() : -999; }
        catch { return -999; }
    }

    static string ErrnoMsg(int errno) => errno switch
    {
        -12 or -9 => "提取码错误，请输入正确提取码",
        -62 => "需要验证码，请在浏览器打开该链接完成验证",
        -6 => "未登录或 Cookie 已失效，请到「账号」页退出后重新登录",
        105 or -7 or -11 or -2 or 2 => "分享链接无效或已失效",
        113 => "签名校验失败（uk/参数不匹配）",
        118 => "百度风控拦截（分享凭证/签名缺失或失效）",
        8001 => "百度接口拒绝（参数或权限异常）",
        9019 => "分享验证失效，请重试",
        _ => $"百度返回 errno {errno}",
    };

    static string JStr(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return "";
        return v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.GetRawText();
    }

    static long JLong(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return 0;
        if (v.ValueKind == JsonValueKind.String) { long.TryParse(v.GetString(), out var x); return x; }
        return v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;
    }

    static PanFileEntry MapEntry(JsonElement e)
    {
        var isDir = JStr(e, "isdir") == "1";
        var path = JStr(e, "path");
        return new PanFileEntry
        {
            Fid = isDir ? path : JStr(e, "fs_id"),
            Name = JStr(e, "server_filename"),
            Size = JLong(e, "size"),
            IsDir = isDir,
            Token = path,
            Md5 = JStr(e, "md5"),
        };
    }

    /// <summary>换分享凭证（BDCLND）。失败时写 LastError 并返回 false。</summary>
    async Task<bool> VerifyAsync(PanShareRef s, CancellationToken cancel)
    {
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["pwd"] = s.Passcode ?? "",
            ["vcode"] = "",
            ["vcode_str"] = "",
            ["channel"] = "chunlei",
            ["clienttype"] = "0",
            ["web"] = "1",
        });
        using var req = new HttpRequestMessage(HttpMethod.Post,
            $"https://pan.baidu.com/share/verify?surl={Uri.EscapeDataString(s.ShareId)}") { Content = form };
        req.Headers.TryAddWithoutValidation("User-Agent", ApiUa());
        req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/");
        if (Cookie.Length > 0) req.Headers.TryAddWithoutValidation("Cookie", Cookie);
        using var resp = await _api.SendAsync(req, cancel);
        var body = await resp.Content.ReadAsStringAsync(cancel);
        var errno = ReadErrno(body);
        _lastErrno = errno;
        if (errno == 0)
        {
            try
            {
                using var d = JsonDocument.Parse(body);
                _randsk = d.RootElement.TryGetProperty("randsk", out var r) ? r.GetString() ?? "" : "";
            }
            catch { _randsk = ""; }
            LastError = "";
            return true;
        }
        LastError = ErrnoMsg(errno);
        return false;
    }

    public async Task<ShareProbeResult> ProbeShareAsync(PanShareRef shareRef, CancellationToken cancel = default)
    {
        await _gate.WaitAsync(cancel);
        try
        {
            if (await VerifyAsync(shareRef, cancel))
                return new ShareProbeResult { Status = ShareProbeStatus.Alive, Reason = "" };
            return _lastErrno switch
            {
                -12 or -9 => new ShareProbeResult { Status = ShareProbeStatus.Invalid, Reason = "提取码错误，请输入正确提取码" },
                -62 => new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = "需要验证码，请在浏览器打开该链接完成验证" },
                105 or -7 or -11 or -2 or 2 => new ShareProbeResult { Status = ShareProbeStatus.Invalid, Reason = "分享链接无效或已失效" },
                _ => new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = $"百度返回 errno {_lastErrno}" },
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = "网络没通：" + ex.Message }; }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<PanFileEntry>> ListShareAsync(PanShareRef shareRef, string parentFid, CancellationToken cancel = default)
    {
        await _gate.WaitAsync(cancel);
        try
        {
            var all = new List<PanFileEntry>();
            long curTotal = -1;
            int page = 1;
            while (page <= 50)
            {
                int items = 0;
                bool done = false;
                for (int attempt = 0; attempt < 2 && !done; attempt++)
                {
                    if (!await VerifyAsync(shareRef, cancel)) throw new Exception(LastError);
                    var url = $"https://pan.baidu.com/share/list?shorturl={Uri.EscapeDataString(shareRef.ShareId)}&page={page}&num=100&channel=chunlei&clienttype=0&web=1";
                    if (string.IsNullOrEmpty(parentFid) || parentFid == "0") url += "&root=1";
                    else url += "&dir=" + Uri.EscapeDataString(parentFid);
                    using var req = Req(HttpMethod.Get, url, ShareCookie());
                    using var resp = await _api.SendAsync(req, cancel);
                    var body = await resp.Content.ReadAsStringAsync(cancel);
                    var errno = ReadErrno(body);
                    if (errno == 0)
                    {
                        using var d = JsonDocument.Parse(body);
                        var root = d.RootElement;
                        if (curTotal < 0 && root.TryGetProperty("cur_total", out var ct))
                            curTotal = ct.ValueKind == JsonValueKind.Number ? ct.GetInt64() : (long.TryParse(ct.GetString(), out var x) ? x : -1);
                        if (root.TryGetProperty("list", out var arr) && arr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var it in arr.EnumerateArray()) { all.Add(MapEntry(it)); items++; }
                        }
                        done = true;
                    }
                    else if (errno == -9 || errno == 9019) continue; // 凭证过期 → 重新 verify 再试
                    else throw new Exception(ErrnoMsg(errno));
                }
                if (!done) throw new Exception("百度列表验证失败，请重试");
                if (items == 0) break;
                if (curTotal >= 0 && all.Count >= curTotal) break;
                page++;
            }
            return all;
        }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<DownloadLink>> GetShareDownloadLinksAsync(PanShareRef shareRef, IList<PanFileEntry> files, CancellationToken cancel = default)
    {
        await _gate.WaitAsync(cancel);
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (!IsLoggedIn) throw new Exception("百度网盘 未登录，请先到「账号」页登录");
            if (!await VerifyAsync(shareRef, cancel)) throw new Exception(LastError);
            var meta = await GetPageMetaAsync(shareRef, cancel);
            LogStore.I("[百度取链] 页参数 sign=" + meta.Sign.Length + " ts=" + meta.Timestamp.Length + " tok=" + meta.Bdstoken.Length + " shareid=" + meta.ShareId.Length);

            // 按父目录分组（UI 单次选择均来自同一目录视图，通常只有一个父目录）
            var parents = new HashSet<string>();
            var wanted = new Dictionary<string, HashSet<string>>();
            foreach (var f in files)
            {
                if (f.IsDir) continue;
                var p = f.Token ?? "";
                var i = p.LastIndexOf('/');
                var parent = i <= 0 ? "" : p.Substring(0, i);
                parents.Add(parent);
                if (!wanted.TryGetValue(parent, out var set)) wanted[parent] = set = new HashSet<string>();
                set.Add(f.Fid);
            }
            LogStore.I("[百度取链] 目录组 " + (parents.Count == 0 ? "(空)" : string.Join(" | ", parents)));

            var dlinks = new Dictionary<string, string>();
            bool loggedFields = false;
            string uk = "";

            foreach (var parent in parents)
            {
                var need = wanted[parent];
                // 先 root=1（子夹分享的基目录等于根，dir=基目录 会 errno2），找不到再试 dir=父目录
                var variants = new List<string> { "" };
                if (parent.Length > 0)
                {
                    // 分享根可能在路径中段：share/list 的 dir 要的是「分享内相对路径」，
                    // 绝对路径会 errno2 —— 按后缀逐级截断重试（root → 完整 → 去前缀1段 → 去2段…）
                    var segs = parent.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int k = 0; k < segs.Length; k++)
                        variants.Add("/" + string.Join("/", segs.Skip(k)));
                }
                foreach (var dir in variants)
                {
                    int page = 1;
                    while (page <= 3 && need.Count > 0)
                    {
                        JsonDocument doc = null;
                        for (int attempt = 0; attempt < 2 && doc == null; attempt++)
                        {
                            bool vok;
                            try { vok = await VerifyAsync(shareRef, cancel); }
                            catch (OperationCanceledException) { throw new Exception("取链超时(15秒)，请稍后重试"); }
                            if (!vok) throw new Exception("准备下载(verify)：" + LastError);
                            var url = $"https://pan.baidu.com/share/list?shorturl={Uri.EscapeDataString(shareRef.ShareId)}&page={page}&num=100&dlink=1&channel=chunlei&clienttype=0&web=1";
                            if (dir.Length == 0) url += "&root=1";
                            else url += "&dir=" + Uri.EscapeDataString(dir);
                            var btt = meta.Bdstoken.Length > 0 ? meta.Bdstoken : SavedTok();
                        if (btt.Length > 0) url += "&bdstoken=" + Uri.EscapeDataString(btt);
                            using var req = Req(HttpMethod.Get, url, ShareCookie());
                            HttpResponseMessage resp;
                            try { resp = await _api.SendAsync(req, cancel); }
                            catch (OperationCanceledException) { throw new Exception("取链超时(15秒)，请稍后重试"); }
                            using (resp)
                            {
                            var body = await resp.Content.ReadAsStringAsync(cancel);
                            var errno = ReadErrno(body);
                            if (errno == 0) doc = JsonDocument.Parse(body);
                            else if (errno == -9 || errno == 9019) continue;
                            else { LogStore.E("百度列直链放弃(dir=" + (dir.Length == 0 ? "root" : dir) + ", errno " + errno + ")"); break; }
                            }
                        }
                        if (doc == null) break;
                        int items = 0;
                        using (doc)
                        {
                            var root = doc.RootElement;
                            if (uk.Length == 0) uk = DeepGet(root, "uk");
                            if (meta.Sign.Length == 0) meta.Sign = DeepGet(root, "sign");
                            if (meta.Timestamp.Length == 0) meta.Timestamp = DeepGet(root, "timestamp");
                            if (root.TryGetProperty("list", out var arr) && arr.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var it in arr.EnumerateArray())
                                {
                                    items++;
                                    if (items == 1 && !loggedFields)
                                    {
                                        loggedFields = true;
                                        try
                                        {
                                            var names = new List<string>();
                                            foreach (var pp in it.EnumerateObject()) names.Add(pp.Name);
                                            LogStore.I("[百度取链] 列表首项字段: " + string.Join(",", names));
                                        }
                                        catch { }
                                    }
                                    var fid = DeepGet(it, "fs_id");
                                    if (it.TryGetProperty("dlink", out var dl))
                                    {
                                        var v = dl.ValueKind == JsonValueKind.String ? dl.GetString() ?? "" : "";
                                        if (v.Length > 0 && need.Contains(fid)) { dlinks[fid] = v; need.Remove(fid); }
                                    }
                                }
                            }
                        }
                        if (items == 0) break;
                        page++;
                    }
                    if (need.Count == 0) break;
                    LogStore.I("[百度取链] dir=" + (dir.Length == 0 ? "root" : dir) + " 剩余未取=" + need.Count);
                }
            }

            if (uk.Length == 0 || uk == "0") uk = meta.Uk;
            var result = new List<DownloadLink>();
            await FetchTplConfigAsync(shareRef, uk, meta, cancel);
            foreach (var f in files)
            {
                if (f.IsDir) continue;
                if (!dlinks.TryGetValue(f.Fid, out var dl) || dl.Length == 0)
                {
                    if (meta.FileLinks.TryGetValue(f.Fid, out var fldl) && fldl.Length > 0)
                    {
                        dl = fldl; // 分享页 yunData.file_list 自带 dlink（仅根目录文件，老分享可能仍有）
                        LogStore.I("[百度取链] file_list dlink 命中 fid=" + f.Fid);
                    }
                    else
                    {
                    try
                    {
                        // 官方分享页现用接口：POST /api/sharedownload（sekey + share_uk + shareid + sign/timestamp/jsToken）
                        dl = await SharedownloadAsync(f, uk, shareRef.ShareId, meta, cancel);
                    }
                    catch (OperationCanceledException) { throw new Exception("取链超时(15秒)，请稍后重试"); }
                    catch (Exception ex1)
                    {
                        try { dl = await ApiDownloadAsync(f, uk, meta, cancel); } // 旧接口兜底
                        catch (OperationCanceledException) { throw new Exception("取链超时(15秒)，请稍后重试"); }
                        catch (Exception ex2)
                        {
                            // 直链接口都被拦(118/8001等) → 转存到自己网盘再取直链（#9）
                            dl = await TransferRouteAsync(f, uk, shareRef, meta, cancel, ex1.Message + " → " + ex2.Message);
                        }
                    }
                    }
                }
                var final = await ResolveAsync(dl, cancel);
                result.Add(new DownloadLink { Fid = f.Fid, DownloadUrl = final, Name = f.Name, Size = f.Size, Md5 = f.Md5 });
            }
            LogStore.I("[百度取链] 完成 " + result.Count + " 条，耗时 " + sw.ElapsedMilliseconds + "ms");
            return result;
        }
        finally { _gate.Release(); }
    }

    /// <summary>在 JSON 里递归找第一个指定键（任意嵌套；值为字符串或数字都取）。</summary>
    /// <summary>官方 ajaxSend 同款 logid：base64(BAIDUID)。</summary>
    string LogId()
    {
        try
        {
            var ck = ShareCookie();
            var i = ck.IndexOf("BAIDUID=", StringComparison.Ordinal);
            if (i < 0) return "";
            var end = ck.IndexOf(';', i);
            var v = end > i ? ck.Substring(i + 8, end - i - 8) : ck.Substring(i + 8);
            return v.Length > 0 ? Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(v)) : "";
        }
        catch { return ""; }
    }

    /// <summary>从分享 Cookie 里取 STOKEN（sharedownload 的 sekey 参数用）。</summary>
    string ExtractStoken()
    {
        try
        {
            var ck = ShareCookie();
            var i = ck.IndexOf("STOKEN=", StringComparison.Ordinal);
            if (i < 0) return "";
            var end = ck.IndexOf(';', i);
            return end > i ? ck.Substring(i + 7, end - i - 7) : ck.Substring(i + 7);
        }
        catch { return ""; }
    }

    static string DeepGet(JsonElement el, string key)
    {
        if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in el.EnumerateObject())
            {
                if (string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase))
                {
                    if (p.Value.ValueKind == JsonValueKind.String) return p.Value.GetString() ?? "";
                    if (p.Value.ValueKind == JsonValueKind.Number) return p.Value.GetRawText();
                }
                var r = DeepGet(p.Value, key);
                if (r.Length > 0) return r;
            }
        }
        else if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var it in el.EnumerateArray())
            {
                var r = DeepGet(it, key);
                if (r.Length > 0) return r;
            }
        }
        return "";
    }

    /// <summary>转存分享文件到自己网盘再取直链——sharedownload 被风控(118/8001)时的最终解法（#9，方案来自 kotiyaNH iOS 实测）。
    /// GET /share/transfer（官方参数：shareid/from/bdstoken/fs_id/item_num，本机探针实测参数形态通过校验），
    /// 成功后用返回的新 fs_id + tplconfig 的 sign 走 api/download 出 PCS 直链。</summary>
    async Task<string> TransferRouteAsync(PanFileEntry f, string uk, PanShareRef shareRef, PageMeta meta, CancellationToken ct, string prevErr)
    {
        var sid = meta.ShareId.Length > 0 ? meta.ShareId : (shareRef.ShareId ?? "");
        var tok = meta.Bdstoken.Length > 0 ? meta.Bdstoken : SavedTok();
        var url = "https://pan.baidu.com/share/transfer?app_id=250528&channel=chunlei&clienttype=0&web=1"
            + "&shareid=" + Uri.EscapeDataString(sid)
            + "&from=" + Uri.EscapeDataString(uk)
            + "&bdstoken=" + Uri.EscapeDataString(tok)
            + "&fs_id=" + Uri.EscapeDataString("[" + f.Fid + "]")
            + "&item_num=1";
        string body;
        try
        {
            using var req = Req(HttpMethod.Get, url, ShareCookie());
            req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/s/1" + shareRef.ShareId);
            req.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
            using var resp = await _api.SendAsync(req, ct);
            body = await resp.Content.ReadAsStringAsync(ct);
        }
        catch (OperationCanceledException) { throw new Exception(prevErr + " → 取链超时(15秒)，请稍后重试"); }
        var errno = ReadErrno(body);
        if (errno != 0)
            throw new Exception(prevErr + " → 转存(/share/transfer) errno " + errno + "：" + ErrnoMsg(errno));
        string newFid;
        using (var d = JsonDocument.Parse(body))
        {
            newFid = "";
            if (d.RootElement.TryGetProperty("list", out var la) && la.ValueKind == JsonValueKind.Array && la.GetArrayLength() > 0)
                newFid = DeepGet(la[0], "fs_id");
            if (newFid.Length == 0) newFid = DeepGet(d.RootElement, "fs_id");
            if (newFid.Length == 0)
                throw new Exception(prevErr + " → 转存成功但未返回新 fs_id raw=" + body.Substring(0, Math.Min(200, body.Length)));
        }
        LogStore.I("[百度取链] 转存成功 fid=" + f.Fid + " → " + newFid + "，改走自有盘直链");
        var nf = new PanFileEntry { Fid = newFid, Name = f.Name, Size = f.Size, Md5 = f.Md5 };
        var dl2 = await ApiDownloadAsync(nf, uk, meta, ct);
        if (string.IsNullOrEmpty(dl2)) throw new Exception(prevErr + " → 转存后取直链为空");
        return dl2;
    }

    // 分享页二阶段：读取 locals 适配器异步 get 回填的 sign/timestamp（#9 的 sign=0 根因候选）
    const string ScrapePhase2Js = @"(function(){ try { var s = window.__gezi_sig; return s ? s : {}; } catch(e){ return {}; } })()";

    /// <summary>新版分享页 sign/timestamp 不在页面运行时里，由 tplconfig 接口下发。
    /// 实测：shareid 传分享码 post-auth 报 -12 —— 按参数形态依次重试（短码 shorturl / 数字 id + uk，带 pwd）。</summary>
    async Task FetchTplConfigAsync(PanShareRef share, string uk, PageMeta meta, CancellationToken ct)
    {
        if (meta.Sign.Length > 0 && meta.Timestamp.Length > 0) return;
        var pwd = string.IsNullOrEmpty(share.Passcode) ? "" : "&pwd=" + Uri.EscapeDataString(share.Passcode);
        var ukp = string.IsNullOrEmpty(uk) ? "" : "&uk=" + Uri.EscapeDataString(uk);
        var forms = new (string name, string q)[]
        {
            ("shorturl", "shorturl=" + Uri.EscapeDataString(share.ShareId) + ukp + pwd),
            ("shareid+uk", "shareid=" + Uri.EscapeDataString(meta.ShareId) + ukp + pwd),
        };
        var lastErr = "";
        foreach (var (name, q) in forms)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    var url = "https://pan.baidu.com/share/tplconfig?" + q
                        + "&fields=" + Uri.EscapeDataString("sign,timestamp")
                        + "&app_id=250528&channel=chunlei&clienttype=0&web=1";
                    using var req = Req(HttpMethod.Get, url, ShareCookie());
                    req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/s/1" + share.ShareId);
                    req.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
                    using var resp = await _api.SendAsync(req, ct);
                    var body = await resp.Content.ReadAsStringAsync(ct);
                    var errno = ReadErrno(body);
                    if (errno == 9019 && attempt == 0) { await VerifyAsync(share, ct); continue; }
                    if (errno == 0)
                    {
                        using var d = JsonDocument.Parse(body);
                        var root = d.RootElement;
                        var s2 = DeepGet(root, "sign");
                        var t3 = DeepGet(root, "timestamp"); if (t3.Length == 0) t3 = DeepGet(root, "ts");
                        if (s2.Length > 0 && t3.Length > 0)
                        {
                            meta.Sign = s2;      // 成对同源：sign/ts 必须来自同一次 tplconfig 响应
                            meta.Timestamp = t3;
                        }
                        LogStore.I("[百度取链] tplconfig(" + name + ") sign=" + meta.Sign.Length + " ts=" + meta.Timestamp.Length
                            + " raw=" + body.Substring(0, Math.Min(400, body.Length)));
                        if (meta.Sign.Length > 0 && meta.Timestamp.Length > 0) return;
                    }
                    lastErr = name + " errno " + errno;
                    break;
                }
                catch (OperationCanceledException) { throw new Exception("取链超时(15秒)，请稍后重试"); }
                catch (Exception ex) { lastErr = name + " " + ex.Message; break; }
            }
            if (meta.Sign.Length > 0 && meta.Timestamp.Length > 0) return;
        }
        LogStore.E("[百度取链] tplconfig 全部形态失败: " + lastErr);
    }

    /// <summary>分享页 locals 里的取链参数（登录后 sign/timestamp/bdstoken 才有真实值）。</summary>
    sealed class PageMeta
    {
        public string Sign = "";
        public string Timestamp = "";
        public string Bdstoken = "";
        public string Uk = "";      // 分享者 share_uk（不是当前登录用户的 uk）
        public string ShareId = ""; // 数字 shareid（分享接口的 primaryid）
        public string JsToken = "";
        public string Sekey = "";   // 分享凭证（decode 后的 randsk / currentSekey / BDCLND）
        public string Vip = "0";
        public System.Collections.Generic.Dictionary<string, string> FileLinks = new();
    }

    readonly Dictionary<string, PageMeta> _metaCache = new();

    /// <summary>从 HTML 抓 "key":"value" 或 "key":value，取不到返回空串。</summary>
    static string Grab(string html, string key, int maxLen)
    {
        var k = "\"" + key + "\"";
        var i = html.IndexOf(k, StringComparison.Ordinal);
        if (i < 0) return "";
        var j = html.IndexOf(':', i + k.Length);
        if (j < 0) return "";
        j++;
        while (j < html.Length && (html[j] == ' ' || html[j] == '"')) j++;
        var e = j;
        while (e < html.Length && e - j < maxLen && html[e] != '"' && html[e] != ',' && html[e] != '}') e++;
        var v = html.Substring(j, e - j).Trim();
        return v == "null" ? "" : v;
    }

    const string ScrapeJs = @"(function(){
  var o={}, g=[window.locals, window.yunData, window.__locals];
  for (var i=0;i<g.length;i++){
    var x=g[i]; if(!x) continue;
    if(!o.sign && x.sign) o.sign=x.sign;
    if(!o.ts && (x.timestamp||x.ts)) o.ts=x.timestamp||x.ts;
    if(!o.tok && x.bdstoken) o.tok=x.bdstoken;
    if(!o.uk && x.share_uk && String(x.share_uk)!=='0') o.uk=String(x.share_uk);
    if(!o.uk && x.uk && String(x.uk)!=='0') o.uk=String(x.uk);
    if(!o.sid && x.shareid) o.sid=String(x.shareid);
    if(!o.sekey && (x.currentSekey || x.sekey)) o.sekey=String(x.currentSekey || x.sekey);
    if(!o.vip && String(x.is_svip)==='1') o.vip='2';
    if(!o.vip && String(x.is_vip)==='1') o.vip='1';
  }
  if(!o.sekey && window.currentSekey) o.sekey=String(window.currentSekey);
  if(!o.tok){
    try{
      var ss=document.getElementsByTagName('script');
      for(var j=0;j<ss.length&&!o.tok;j++){
        var m=(ss[j].textContent||'').match(/bdstoken[^A-Za-z0-9]{1,6}([A-Za-z0-9_-]{16,})/);
        if(m) o.tok=m[1];
      }
    }catch(e){}
  }
  if(!o.tok){
    try{ for(var k in window){ if(k.toLowerCase().indexOf('bdstoken')>=0&&typeof window[k]==='string'&&window[k].length>8){o.tok=window[k];break;} } }catch(e){}
  }
  try{
    var fl=(window.yunData&&window.yunData.file_list)||null;
    o.fl={};
    if(fl&&fl.length){ for(var i=0;i<fl.length;i++){ var e=fl[i]; if(e&&e.fs_id!=null&&e.dlink) o.fl[String(e.fs_id)]=e.dlink; } }
    var flhit=0; if(fl){ for(var k=0;k<fl.length;k++){ if(fl[k]&&fl[k].dlink) flhit++; } }
    o.jt = window.jsToken ? String(window.jsToken) : '';
    o.dbg = 'fl:' + (fl?fl.length:'none') + ' hit:' + flhit
      + ' | fl0fn:' + (fl&&fl[0]?(fl[0].server_filename||'-'):'-')
      + ' isdir:' + (fl&&fl[0]?fl[0].isdir:'-')
      + ' dlen:' + (fl&&fl[0]&&fl[0].dlink?String(fl[0].dlink).length:0)
      + ' jt:' + o.jt.length
      + ' | yd:' + (window.yunData ? Object.keys(window.yunData).slice(0,15).join(',') : 'none');
  }catch(e){ o.dbg = 'err:' + e.message; }
  try{
    var L = window.locals;
    if (L && typeof L.get === 'function') {
      var put = function(k, v){ if (v && (typeof v === 'string' || typeof v === 'number')) { window.__gezi_sig = window.__gezi_sig || {}; window.__gezi_sig[k] = String(v); } };
      var fire = function(k){
        try {
          var r = L.get(k, function(v){ put(k, v); });
          if (r && typeof r.then === 'function') r.then(function(v){ put(k, v); });
          else if (typeof r === 'string' || typeof r === 'number') put(k, r);
        } catch(e){}
      };
      fire('sign'); fire('timestamp'); fire('ts'); fire('currentSekey'); fire('sekey');
    }
  }catch(e){}
  return o;
})()";

    async Task<PageMeta> GetPageMetaAsync(PanShareRef s, CancellationToken cancel)
    {
        if (_metaCache.TryGetValue(s.ShareId, out var hit) && (hit.Sign.Length > 0 || hit.Bdstoken.Length > 0)) return hit;
        var meta = new PageMeta();
#if ANDROID || IOS
        // 运行时抓取：隐藏 WebView 打开分享页，页面 JS 跑完后从 locals/yunData 取 sign/timestamp/bdstoken
        try
        {
            if (PanWv.Ready)
            {
                var page = "https://pan.baidu.com/s/1" + s.ShareId + (string.IsNullOrEmpty(s.Passcode) ? "" : "?pwd=" + Uri.EscapeDataString(s.Passcode));
                if (await PanWv.LoadAndWaitAsync(page, "https://pan.baidu.com/s/1", 12000))
                {
                    for (int tries = 0; tries < 3 && meta.Sign.Length == 0; tries++)
                    {
                        if (tries > 0) await Task.Delay(1500);
                        var j = await PanWv.EvalAsync(ScrapeJs, 6000);
                        if (string.IsNullOrEmpty(j) || j == "null") continue;
                        using var d = JsonDocument.Parse(j);
                        var root = d.RootElement;
                        Func<string, string> g = k => root.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                        var sg = g("sign"); if (sg.Length > 0) meta.Sign = sg;
                        var tsv = g("ts"); if (tsv.Length > 0) meta.Timestamp = tsv;
                        var tk = g("tok"); if (tk.Length > 0) meta.Bdstoken = tk;
                        var ukv = g("uk"); if (ukv.Length > 0 && ukv != "0") meta.Uk = ukv;
                        var sidv = g("sid"); if (sidv.Length > 0) meta.ShareId = sidv;
                        if (root.TryGetProperty("fl", out var flo) && flo.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var pp in flo.EnumerateObject())
                                if (pp.Value.ValueKind == JsonValueKind.String) meta.FileLinks[pp.Name] = pp.Value.GetString() ?? "";
                        }
                        var jtv = g("jt"); if (jtv.Length > 0) meta.JsToken = jtv;
                        var skv = g("sekey"); if (skv.Length > 0) meta.Sekey = skv;
                        var vpv = g("vip"); if (vpv.Length > 0) meta.Vip = vpv;
                        if (tries == 2 || meta.Sign.Length > 0)
                            LogStore.I("[百度取链] 运行时参数 sign=" + meta.Sign.Length + " ts=" + meta.Timestamp.Length + " tok=" + meta.Bdstoken.Length
                                + " jt=" + meta.JsToken.Length + " uk=" + meta.Uk.Length + " sekey=" + meta.Sekey.Length + " dbg=" + g("dbg"));
                    }
                    // locals 是 get(key, cb) 异步适配器，同步属性读不到 sign —— 二阶段轮询取回（#9）
                    if (meta.Sign.Length == 0)
                    {
                        for (int p = 0; p < 3 && meta.Sign.Length == 0; p++)
                        {
                            await Task.Delay(1200);
                            var j2 = await PanWv.EvalAsync(ScrapePhase2Js, 4000).ConfigureAwait(false);
                            if (string.IsNullOrEmpty(j2) || j2 == "null" || j2 == "{}") continue;
                            try
                            {
                                using var d2 = JsonDocument.Parse(j2);
                                var sg2 = DeepGet(d2.RootElement, "sign");
                                var ts2 = DeepGet(d2.RootElement, "timestamp");
                                if (ts2.Length == 0) ts2 = DeepGet(d2.RootElement, "ts");
                                if (sg2.Length > 0 && ts2.Length > 0)
                                {
                                    meta.Sign = sg2;
                                    meta.Timestamp = ts2;
                                    LogStore.I("[百度取链] locals.get 取回 sign=" + sg2.Length + " ts=" + ts2.Length);
                                }
                                if (meta.Sekey.Length == 0)
                                {
                                    var sk2 = DeepGet(d2.RootElement, "currentSekey");
                                    if (sk2.Length == 0) sk2 = DeepGet(d2.RootElement, "sekey");
                                    if (sk2.Length > 0) meta.Sekey = sk2;
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
        }
        catch (Exception ex) { LogStore.E("[百度取链] 运行时抓取失败: " + ex.Message); }
#endif
        try
        {
            var url = "https://pan.baidu.com/s/1" + s.ShareId + (string.IsNullOrEmpty(s.Passcode) ? "" : "?pwd=" + Uri.EscapeDataString(s.Passcode));
            using var req = Req(HttpMethod.Get, url, ShareCookie());
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            using var resp = await _api.SendAsync(req, cancel);
            var html = await resp.Content.ReadAsStringAsync(cancel);
            if (meta.Sign.Length == 0) meta.Sign = Grab(html, "sign", 120);
            if (meta.Timestamp.Length == 0) meta.Timestamp = Grab(html, "timestamp", 14);
            if (meta.Bdstoken.Length == 0) meta.Bdstoken = Grab(html, "bdstoken", 80);
            if (meta.Uk.Length == 0) meta.Uk = Grab(html, "share_uk", 20);
            if (meta.ShareId.Length == 0) meta.ShareId = Grab(html, "shareid", 20);
            if (meta.Sign.Length == 0 && meta.Bdstoken.Length == 0)
                LogStore.I("[百度取链] 页面片段: " + html.Substring(0, Math.Min(400, html.Length)));
        }
        catch { }
        // 分享凭证兜底：verify 返回的 randsk 是 URL 编码的 BDCLND，解码后即 extra.sekey 要的值
        if (meta.Sekey.Length == 0 && !string.IsNullOrEmpty(_randsk))
        {
            try { meta.Sekey = Uri.UnescapeDataString(_randsk); } catch { meta.Sekey = _randsk; }
        }
        _metaCache[s.ShareId] = meta;
        return meta;
    }

    /// <summary>回退：/api/download 带分享页 sign/timestamp/bdstoken 换 dlink。</summary>
    async Task<string> ApiDownloadAsync(PanFileEntry f, string uk, PageMeta meta, CancellationToken cancel)
    {
        var bt = meta.Bdstoken.Length > 0 ? meta.Bdstoken : SavedTok();
        var url = $"https://pan.baidu.com/api/download?fid={Uri.EscapeDataString(f.Fid)}&uk={Uri.EscapeDataString(uk)}&product=share&channel=chunlei&clienttype=0&web=1";
        if (meta.Sign.Length > 0) url += "&sign=" + Uri.EscapeDataString(meta.Sign);
        if (meta.Timestamp.Length > 0) url += "&timestamp=" + Uri.EscapeDataString(meta.Timestamp);
        if (bt.Length > 0) url += "&bdstoken=" + Uri.EscapeDataString(bt);
        if (meta.JsToken.Length > 0) url += "&jsToken=" + Uri.EscapeDataString(meta.JsToken);
        var lg1 = LogId(); if (lg1.Length > 0) url += "&logid=" + lg1;
        using var req = Req(HttpMethod.Get, url, ShareCookie());
        using var resp = await _api.SendAsync(req, cancel);
        var body = await resp.Content.ReadAsStringAsync(cancel);
        var errno = ReadErrno(body);
        if (errno != 0) throw new Exception($"取直链(api/download) errno {errno}：" + ErrnoMsg(errno) + "（bdstoken " + bt.Length + "字）");
        using var d = JsonDocument.Parse(body);
        var link = d.RootElement.TryGetProperty("dlink", out var e) ? e.GetString() ?? "" : "";
        if (link.Length == 0) throw new Exception("百度未返回直链（可能超出非会员下载限制）");
        return link;
    }

    /// <summary>官方分享页现用的取链接口：POST /api/sharedownload。
    /// 关键参数（2026-12 实测）：uk=分享者 share_uk（不是登录用户 uk）、primaryid=数字 shareid、
    /// extra={"sekey": decode 后的 randsk/currentSekey/BDCLND}、type=dlink（单文件）、fid_list=JSON 数组、
    /// 查询串带 sign/timestamp/bdstoken/jsToken/logid/channel/web/app_id/clienttype。
    /// 缺 sekey 会 errno 118「违规操作，无法下载」；uk 用错会 errno 113；缺 sign/timestamp 会 errno 2。</summary>
    async Task<string> SharedownloadAsync(PanFileEntry f, string uk, string shareId, PageMeta meta, CancellationToken cancel)
    {
        var tok = meta.Bdstoken.Length > 0 ? meta.Bdstoken : SavedTok();
        var pid = meta.ShareId.Length > 0 ? meta.ShareId : shareId;
        var shareUk = meta.Uk.Length > 0 ? meta.Uk : uk;
        var sekey = "";
        if (!string.IsNullOrEmpty(_randsk))
        {
            try { sekey = Uri.UnescapeDataString(_randsk); } catch { sekey = _randsk; }
        }
        if (sekey.Length == 0) sekey = meta.Sekey ?? "";
        if (sekey.Length == 0) sekey = ExtractStoken();
        var url = "https://pan.baidu.com/api/sharedownload?channel=chunlei&web=1&app_id=250528&clienttype=0"
            + "&bdstoken=" + Uri.EscapeDataString(tok);
        var lg2 = LogId(); if (lg2.Length > 0) url += "&logid=" + Uri.EscapeDataString(lg2);
        if (meta.JsToken.Length > 0) url += "&jsToken=" + Uri.EscapeDataString(meta.JsToken);
        if (meta.Sign.Length > 0) url += "&sign=" + Uri.EscapeDataString(meta.Sign);
        if (meta.Timestamp.Length > 0) url += "&timestamp=" + Uri.EscapeDataString(meta.Timestamp);
        var extra = JsonSerializer.Serialize(new Dictionary<string, string> { ["sekey"] = sekey });
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["encrypt"] = "0",
            ["type"] = "dlink",
            ["product"] = "share",
            ["uk"] = shareUk,
            ["primaryid"] = pid,
            ["fid_list"] = JsonSerializer.Serialize(new[] { f.Fid ?? "" }),
            ["extra"] = extra,
            ["vip"] = meta.Vip.Length > 0 ? meta.Vip : "0",
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        req.Headers.TryAddWithoutValidation("User-Agent", ApiUa());
        req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/s/1" + (shareId ?? ""));
        req.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
        var ck = ShareCookie();
        if (ck.Length > 0) req.Headers.TryAddWithoutValidation("Cookie", ck);
        using var resp = await _api.SendAsync(req, cancel);
        var rb = await resp.Content.ReadAsStringAsync(cancel);
        var errno = ReadErrno(rb);
        if (errno != 0)
        {
            var msg = "";
            try { using var ed = JsonDocument.Parse(rb); msg = JStr(ed.RootElement, "show_msg"); if (msg.Length == 0) msg = JStr(ed.RootElement, "errmsg"); } catch { }
            throw new Exception($"取直链(sharedownload) errno {errno}：" + ErrnoMsg(errno) + (msg.Length > 0 ? "（" + msg + "）" : "") + "（bdstoken " + tok.Length + "字 sekey " + sekey.Length + "字）");
        }
        using var d = JsonDocument.Parse(rb);
        var root = d.RootElement;
        var link = root.TryGetProperty("dlink", out var e1) ? e1.GetString() ?? "" : "";
        if (link.Length == 0 && root.TryGetProperty("list", out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() > 0)
            link = arr[0].TryGetProperty("dlink", out var e2) ? e2.GetString() ?? "" : "";
        if (link.Length == 0) throw new Exception("sharedownload 未返回直链（bdstoken " + tok.Length + "字 sekey " + sekey.Length + "字）");
        LogStore.I("[百度取链] sharedownload 命中 dlen=" + link.Length);
        return link;
    }

    /// <summary>dlink 必须用 UA pan.baidu.com 才会302到真实 CDN；这里直接取 Location。</summary>
    async Task<string> ResolveAsync(string dlink, CancellationToken cancel)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, dlink);
        req.Headers.TryAddWithoutValidation("User-Agent", "pan.baidu.com");
        req.Headers.TryAddWithoutValidation("Referer", "https://pan.baidu.com/");
        if (Cookie.Length > 0) req.Headers.TryAddWithoutValidation("Cookie", Cookie);
        using var resp = await _dl.SendAsync(req, cancel);
        var code = (int)resp.StatusCode;
        if (code >= 300 && code < 400 && resp.Headers.Location != null)
            return new Uri(new Uri("https://pan.baidu.com"), resp.Headers.Location).ToString();
        var ctype = resp.Content.Headers.ContentType?.MediaType ?? "";
        if (ctype.Contains("json"))
        {
            var body = await resp.Content.ReadAsStringAsync(cancel);
            var er = ReadErrno(body);
            throw new Exception($"解析直链(CDN) errno {er}：" + ErrnoMsg(er));
        }
        if (code == 200 && (dlink.Contains("baidupcs.com") || dlink.Contains("pcs.baidu.com"))) return dlink;
        throw new Exception($"获取直链失败 (HTTP {code})");
    }

    public async Task<(bool ok, string nick)> ValidateAsync(CancellationToken cancel = default)
    {
        LastError = "";
        var cookie = Cookie;
        if (cookie.IndexOf("BDUSS=", StringComparison.Ordinal) < 0) { LastError = "Cookie 缺少 BDUSS"; return (false, ""); }
        try
        {
            var tok = await ResolveTokenAsync(cookie, cancel);
            var listUrl = "https://pan.baidu.com/api/list?dir=%2F&order=time&desc=1&start=0&limit=1&app_id=250528&channel=chunlei&clienttype=0&web=1"
                + (tok.Length > 0 ? "&bdstoken=" + Uri.EscapeDataString(tok) : "");
            using var req = Req(HttpMethod.Get, listUrl, cookie);
            using var resp = await _api.SendAsync(req, cancel);
            var body = await resp.Content.ReadAsStringAsync(cancel);
            var errno = ReadErrno(body);
            if (errno == -6) // api/list 说未登录时，换 quota 端点复核一次
            {
                var quotaUrl = "https://pan.baidu.com/api/quota?app_id=250528&channel=chunlei&clienttype=0&web=1"
                    + (tok.Length > 0 ? "&bdstoken=" + Uri.EscapeDataString(tok) : "");
                using var req2 = Req(HttpMethod.Get, quotaUrl, cookie);
                using var resp2 = await _api.SendAsync(req2, cancel);
                errno = ReadErrno(await resp2.Content.ReadAsStringAsync(cancel));
            }
            if (errno == -6) // 端点仍说未登录 → 用 disk/main 会话页复核（页面能开即会话有效）
            {
                var sess = await SessionOkAsync(cookie, cancel);
                if (sess.Length > 0) { AccountName = sess; return (true, sess); }
            }
            if (errno == 0)
            {
                var nick = await TryNickAsync(cookie, cancel);
                AccountName = nick;
                return (true, nick);
            }
            LastError = errno == -6
                ? "Cookie 无效或已过期（BDUSS " + BduLen(cookie) + "字；bdstoken " + tok.Length + "字；" + CookieNames(cookie) + "），请退出后重新登录"
                : $"百度返回 errno {errno}";
            return (false, "");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { LastError = ex.Message; return (false, ""); }
    }

    /// <summary>昵称兜底：disk/main 页里取 username；失败返回兜底值。</summary>
    async Task<string> TryNickAsync(string cookie, CancellationToken cancel)
    {
        try
        {
            using var req = Req(HttpMethod.Get, "https://pan.baidu.com/disk/main", cookie);
            using var resp = await _api.SendAsync(req, cancel);
            var html = await resp.Content.ReadAsStringAsync(cancel);
            var idx = html.IndexOf("username", StringComparison.Ordinal);
            while (idx >= 0)
            {
                var colon = html.IndexOf(':', idx + 8);
                if (colon > 0 && colon - idx < 40)
                {
                    var q1 = colon + 1;
                    while (q1 < html.Length && html[q1] == ' ') q1++;
                    if (q1 < html.Length && html[q1] == '"')
                    {
                        var start = q1 + 1;
                        var end = html.IndexOf('"', start);
                        if (end > start && end - start <= 32) return html.Substring(start, end - start);
                    }
                }
                idx = html.IndexOf("username", idx + 8, StringComparison.Ordinal);
            }
        }
        catch { }
        return "百度网盘用户";
    }

    public async Task<IReadOnlyList<QuarkFileEntry>> ListOwnDirAsync(string parentId, CancellationToken cancel = default)
    {
        var dir = string.IsNullOrEmpty(parentId) || parentId == "0" ? "%2F" : Uri.EscapeDataString(parentId);
        var url = $"https://pan.baidu.com/api/list?dir={dir}&order=time&desc=1&start=0&limit=100&app_id=250528&channel=chunlei&clienttype=0&web=1";
        using var req = Req(HttpMethod.Get, url, Cookie);
        using var resp = await _api.SendAsync(req, cancel);
        var body = await resp.Content.ReadAsStringAsync(cancel);
        var errno = ReadErrno(body);
        if (errno != 0) throw new Exception(ErrnoMsg(errno));
        using var d = JsonDocument.Parse(body);
        var list = new List<QuarkFileEntry>();
        if (d.RootElement.TryGetProperty("list", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var it in arr.EnumerateArray())
            {
                list.Add(new QuarkFileEntry
                {
                    Fid = JStr(it, "fs_id"),
                    Name = JStr(it, "server_filename"),
                    Size = JLong(it, "size"),
                    IsDir = JStr(it, "isdir") == "1",
                    Token = JStr(it, "path"),
                });
            }
        }
        return list;
    }

    public async Task<PanSpaceInfo> GetSpaceAsync(CancellationToken cancel = default)
    {
        using var req = Req(HttpMethod.Get,
            "https://pan.baidu.com/api/quota?app_id=250528&channel=chunlei&clienttype=0&web=1", Cookie);
        using var resp = await _api.SendAsync(req, cancel);
        var body = await resp.Content.ReadAsStringAsync(cancel);
        if (ReadErrno(body) != 0) return new PanSpaceInfo();
        using var d = JsonDocument.Parse(body);
        return new PanSpaceInfo { Total = JLong(d.RootElement, "total"), Used = JLong(d.RootElement, "used") };
    }

    public Task<IReadOnlyList<DownloadLink>> GetOwnDownloadLinksAsync(IList<PanFileEntry> files, CancellationToken cancel = default)
        => throw new NotSupportedException("百度网盘请通过分享链接下载");

    public Task DeleteFilesAsync(IList<string> fileIds, CancellationToken cancel = default)
        => throw new NotSupportedException("请到网页端删除文件");

    public Task CleanupStoredAsync(IList<string> storedIds, CancellationToken cancel = default)
        => Task.CompletedTask; // 免转存，无临时文件

    public void Dispose() { }
}
