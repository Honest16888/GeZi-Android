using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Providers;
using GeZi.Providers.Shared;

namespace GeZi.Mobile.Backend;

/// <summary>分享解析 / 目录取直链的服务层：按网盘种类缓存 provider 实例。</summary>
public static class ShareService
{
    static readonly object _lock = new();
    static readonly Dictionary<PanKind, IPanProvider> _providers = new();

    public static IPanProvider GetProvider(PanKind kind)
    {
        lock (_lock)
        {
            if (_providers.TryGetValue(kind, out var p)) return p;
            if (kind == ExtraPan.Baidu)
            {
                p = new BaiduProvider();
                _providers[kind] = p;
                return p;
            }
            var cred = AccountStore.ToCredential(kind);
            p = PanProviderRegistry.Create(kind, cred);
            _providers[kind] = p;
            return p;
        }
    }

    /// <summary>校验失败的可读原因：夸克/UC 适配器的 LastError 恒为空串（桌面端另有 Cookie 结构推断），
    /// 真实原因在引擎的 PanLoginState 分类结论里；统一在这里取出，日志与提示不再出现「原因未知」。</summary>
    public static string ValidateFailReason(IPanProvider p)
    {
        if (p == null) return "";
        try
        {
            var err = p.LastError ?? "";
            if (!string.IsNullOrEmpty(err)) return err;
        }
        catch { }
        try
        {
            var st = (p as IPanLoginStateSource)?.LoginState;
            if (st != null && !string.IsNullOrEmpty(st.Reason)) return st.Reason;
        }
        catch { }
        return "";
    }

    public static void InvalidateProvider(PanKind kind)
    {
        lock (_lock)
        {
            if (_providers.TryGetValue(kind, out var old))
            {
                try { (old as IDisposable)?.Dispose(); } catch { }
                _providers.Remove(kind);
            }
        }
    }

    public static PanShareRef Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new Exception("链接为空");
        var t = text.Trim();
        var bm = ExtraPan.BaiduShare.Match(t);
        if (bm.Success)
        {
            var pass = "";
            var mq = ExtraPan.BaiduPwdQuery.Match(t);
            if (mq.Success) pass = mq.Groups[1].Value;
            else { var mc = ExtraPan.BaiduPwdCn.Match(t); if (mc.Success) pass = mc.Groups[1].Value; }
            return new PanShareRef { Kind = ExtraPan.Baidu, ShareId = bm.Groups[1].Value, RawUrl = t, Passcode = pass };
        }
        var share = PanUrlParser.Parse(t);
        if (share == null)
        {
            try
            {
                var up = PanUrlParser.Parse(t);
                if (up != null && up.Kind == PanKind.Pan115) share = up;
            }
            catch { }
        }
        if (share == null) throw new Exception("无法识别的分享链接");
        return share;
    }

    public static async Task<(ShareProbeResult probe, List<PanFileEntry> entries)> ProbeAsync(
        PanShareRef share, CancellationToken ct)
    {
        var p = GetProvider(share.Kind);
        if (!p.IsLoggedIn) throw new Exception(DisplayName(share.Kind) + " 未登录，请先到「账号」页登录");
        ShareProbeResult probe;
        try { probe = await p.ProbeShareAsync(share, ct).ConfigureAwait(false); }
        catch (Exception ex)
        {
            // 网络抖动重试一次：死连接会被连接池丢弃，第二次走新连接（修「网页能开但解析说网络没通」）
            LogStore.I("[解析] 首次探测失败，1秒后重试：" + ex.Message);
            await System.Threading.Tasks.Task.Delay(1000, ct);
            probe = await p.ProbeShareAsync(share, ct).ConfigureAwait(false);
        }
#if ANDROID
        bool quarkBrowser = false;
        string quarkBrowserStoken = "";
        if (share.Kind == PanKind.Quark && probe != null && probe.Status == ShareProbeStatus.Unknown
            && probe.Reason != null && (probe.Reason.Contains("网络没通") || probe.Reason.Contains("换不到分享凭证")))
        {
            // Android .NET 的 TLS 指纹被夸克风控（桌面能过、本机过不去）→ 用真实浏览器上下文重试
            var st = await QuarkTokenAsync(share, ct).ConfigureAwait(false);
            if (st.Length > 0)
            {
                LogStore.I("[解析] 夸克浏览器通道取到凭证，HTTP 通道被风控");
                probe = new ShareProbeResult { Status = ShareProbeStatus.Alive };
                quarkBrowser = true;
                quarkBrowserStoken = st;
            }
            else probe = new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = "夸克云盘（浏览器通道也失败），过会儿再试" };
        }
#endif
        if (probe.Status != ShareProbeStatus.Alive)
            return (probe, new List<PanFileEntry>());
#if ANDROID
        if (share.Kind == PanKind.Quark)
        {
            if (quarkBrowser)
            {
                // HTTP 已被风控（浏览器通道刚拿到凭证）：列表也直接走浏览器通道，别再请求注定失败的 HTTP 接口
                try
                {
                    var wvList = await QuarkListFallbackAsync(share, null, null, ct, quarkBrowserStoken).ConfigureAwait(false);
                    return (probe, wvList);
                }
                catch (Exception ex)
                {
                    LogStore.E("[解析] 夸克浏览器通道列目录失败: " + ex.Message);
                    return (new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = "夸克云盘（浏览器通道列目录失败）：" + ex.Message }, new List<PanFileEntry>());
                }
            }
            try
            {
                var list2 = await p.ListShareAsync(share, null, ct).ConfigureAwait(false);
                return (probe, list2?.ToList() ?? new List<PanFileEntry>());
            }
            catch (Exception ex)
            {
                // 探测 HTTP 通了但列目录失败（连接抖动/风控）→ 同样用浏览器通道兜底
                try
                {
                    var wvList = await QuarkListFallbackAsync(share, null, ex, ct).ConfigureAwait(false);
                    return (probe, wvList);
                }
                catch (Exception ex2)
                {
                    LogStore.E("[解析] 夸克浏览器通道列目录失败: " + ex2.Message);
                    return (new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = "夸克云盘（浏览器通道列目录失败）：" + ex2.Message }, new List<PanFileEntry>());
                }
            }
        }
#endif
        var list = await p.ListShareAsync(share, null, ct).ConfigureAwait(false);
        return (probe, list?.ToList() ?? new List<PanFileEntry>());
    }

    public static async Task<List<PanFileEntry>> ListAsync(PanShareRef share, string parentFid, CancellationToken ct)
    {
        var p = GetProvider(share.Kind);
        try
        {
            var list = await p.ListShareAsync(share, parentFid, ct).ConfigureAwait(false);
            return list?.ToList() ?? new List<PanFileEntry>();
        }
        catch (Exception ex) when (share.Kind == PanKind.Quark)
        {
#if ANDROID
            return await QuarkListFallbackAsync(share, parentFid, ex, ct).ConfigureAwait(false);
#else
            throw;
#endif
        }
    }

    public static async Task<List<DownloadLink>> LinksAsync(PanShareRef share, List<PanFileEntry> files, string parentFid, CancellationToken ct)
    {
        // 夸克/UC：与桌面版一致 —— 同一个 stoken 既列目录又取直链，避免「新 stoken + 旧 file token」错配 401
        if (share.Kind == PanKind.Quark || share.Kind == PanKind.Uc)
            if (share.Kind == PanKind.Quark || share.Kind == PanKind.Uc)
        {
            if (share.Kind == PanKind.Quark)
            {
                try { return await LinksQuarkUcAsync(share, files, parentFid, ct).ConfigureAwait(false); }
#if ANDROID
                catch (Exception ex) { return await QuarkDlinkFallbackAsync(share, files, parentFid, ex, ct).ConfigureAwait(false); }
#else
                catch (Exception) { throw; }
#endif
            }
            return await LinksQuarkUcAsync(share, files, parentFid, ct).ConfigureAwait(false);
        }

        var p = GetProvider(share.Kind);
        try
        {
            var links = await p.GetShareDownloadLinksAsync(share, files, ct).ConfigureAwait(false);
            return links?.ToList() ?? new List<DownloadLink>();
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (IsAuthish(ex))
        {
            // stoken/登录态失效：provider 重建或 stoken 过期会丢分享状态 —— 重新列目录刷新后重试一次
            LogStore.I("取链失败(" + ex.Message + ")，刷新分享状态后重试");
            await p.ListShareAsync(share, null, ct).ConfigureAwait(false);
            var links2 = await p.GetShareDownloadLinksAsync(share, files, ct).ConfigureAwait(false);
            return links2?.ToList() ?? new List<DownloadLink>();
        }
    }

    /// <summary>夸克/UC 取直链：stoken 只取一次，用它重列父目录拿新鲜 file token，再取链 —— 与桌面版同构。</summary>
    static async Task<List<DownloadLink>> LinksQuarkUcAsync(PanShareRef share, List<PanFileEntry> files, string parentFid, CancellationToken ct)
    {
        var kind = share.Kind;
        string cookie = kind == PanKind.Uc
            ? (AccountStore.Get(PanKind.Uc)?.UcCookie ?? "")
            : (AccountStore.Get(PanKind.Quark)?.QuarkCookie ?? "");
        if (string.IsNullOrEmpty(cookie))
            throw new Exception(DisplayName(kind) + " 未登录，请先到「账号」页登录");

        using var client = new GeZi.Providers.Quark.QuarkClient(cookie, kind);
        // 续期成功即落盘（issue#3）：把 RefreshPuusAsync 换来的新 Cookie 写回 AccountStore
        client.CookieChanged += () =>
        {
            try
            {
                var rec = AccountStore.Get(kind);
                if (rec == null) return;
                var fresh = client.CookieStr ?? "";
                if (fresh.Length == 0) return;
                if (kind == PanKind.Uc) rec.UcCookie = fresh; else rec.QuarkCookie = fresh;
                AccountStore.Save(kind, rec);
                LogStore.I("[" + DisplayName(kind) + "] Cookie 已续期并写回");
            }
            catch (Exception ex) { LogStore.E("Cookie 落盘失败: " + ex.Message); }
        };
        // 夸克/UC 的 __puus 会轮换：取链前先刷新，否则旧凭证签出的直链被 CDN 一律412（重新取链也带旧凭证，永远失败）
        try { await client.RefreshPuusAsync().ConfigureAwait(false); }
        catch (Exception ex) { LogStore.I("刷新会话凭证失败(继续取链): " + ex.Message); }
        var stoken = await client.GetStokenAsync(share.ShareId, share.Passcode ?? "").ConfigureAwait(false);
        if (string.IsNullOrEmpty(stoken))
            throw new Exception("分享凭证获取失败（链接无效或提取码错误）");

        // 用同一个 stoken 重列父目录 → 拿与该 stoken 绑定的新鲜 file token
        var tok = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var pdir = string.IsNullOrEmpty(parentFid) ? "0" : parentFid;
            var entries = await client.ShareDetailAsync(share.ShareId, stoken, pdir).ConfigureAwait(false);
            if (entries != null)
                foreach (var e in entries)
                    if (!string.IsNullOrEmpty(e.Fid)) tok[e.Fid] = e.Token ?? "";
        }
        catch (Exception ex)
        {
            LogStore.I("刷新 file token 失败(用旧 token 继续): " + ex.Message);
        }

        var fids = new List<string>();
        var tokens = new List<string>();
        foreach (var f in files)
        {
            fids.Add(f.Fid);
            string fresh;
            tokens.Add(tok.TryGetValue(f.Fid, out fresh) && !string.IsNullOrEmpty(fresh) ? fresh : (f.Token ?? ""));
        }

        var links = await client.GetShareDownloadAsync(fids, tokens, share.ShareId, stoken).ConfigureAwait(false);
        return links ?? new List<DownloadLink>();
    }

    static bool IsAuthish(Exception ex)
    {
        var m = ex.Message ?? "";
        return m.Contains("401") || m.Contains("登录态") || m.Contains("登录")
            || m.IndexOf("stoken", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static string JStr(System.Text.Json.JsonElement e, string k) =>
        e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";
    static long JLong(System.Text.Json.JsonElement e, string k) =>
        e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Number ? v.GetInt64() : 0;
    static bool JBool(System.Text.Json.JsonElement e, string k) =>
        e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty(k, out var v)
        && (v.ValueKind == System.Text.Json.JsonValueKind.True
            || (v.ValueKind == System.Text.Json.JsonValueKind.Number && v.TryGetInt64(out var n) && n == 1));

#if ANDROID
    const string QuarkTokenUrl = "https://drive-pc.quark.cn/1/clouddrive/share/sharepage/token?pr=ucpro&fr=pc";
    const string QuarkDetailUrl = "https://drive-pc.quark.cn/1/clouddrive/share/sharepage/detail?pr=ucpro&fr=pc";
    // 完整身份档案参数（PanClientProfile Quark：pr/fr/sys/ve）——缺 sys/ve 会被判受限客户端，回 quark23018「download file size limit」
    const string QuarkDlinkUrl = "https://drive-pc.quark.cn/1/clouddrive/file/download?pr=ucpro&fr=pc&sys=win32&ve=3.14.2&entry=ft";

    /// <summary>浏览器通道取夸克分享凭证（stoken）；失败返回空串。</summary>
    static async Task<string> QuarkTokenAsync(PanShareRef share, CancellationToken ct)
    {
        var body = "{\"pwd_id\":\"" + (share.ShareId ?? "") + "\",\"passcode\":\"" + (share.Passcode ?? "") + "\"}";
        var r = await QuarkWv.FetchAsync("POST", QuarkTokenUrl, body, 15000).ConfigureAwait(false);
        if (string.IsNullOrEmpty(r) || r.StartsWith("ERR:") || r == "PENDING" || r == "\"PENDING\"") return "";
        try
        {
            using var d = System.Text.Json.JsonDocument.Parse(r);
            return JStr(d.RootElement.TryGetProperty("data", out var dd) ? dd : d.RootElement, "stoken");
        }
        catch { LogStore.I("[解析] 夸克浏览器通道 token 响应异常 raw=" + r.Substring(0, Math.Min(200, r.Length))); return ""; }
    }

    /// <summary>浏览器通道分页拉夸克分享列表（HTTP 被 TLS 指纹风控时的兜底）。</summary>
    static async Task<List<PanFileEntry>> QuarkListFallbackAsync(PanShareRef share, string parentFid, Exception cause, CancellationToken ct, string stoken = null)
    {
        LogStore.I("[解析] 夸克列表走浏览器通道（" + (cause == null ? "HTTP 通道被风控" : cause.Message) + "）");
        if (string.IsNullOrEmpty(stoken)) stoken = await QuarkTokenAsync(share, ct).ConfigureAwait(false);
        if (stoken.Length == 0) throw new Exception("夸克浏览器通道也取不到分享凭证");
        var pdir = string.IsNullOrEmpty(parentFid) ? "0" : parentFid;
        var out2 = new List<PanFileEntry>();
        for (int page = 1; page <= 20; page++)
        {
            ct.ThrowIfCancellationRequested();
            var url = QuarkDetailUrl
                + "&pwd_id=" + Uri.EscapeDataString(share.ShareId ?? "")
                + "&stoken=" + Uri.EscapeDataString(stoken)
                + "&pdir_fid=" + Uri.EscapeDataString(pdir)
                + "&force=0&_page=" + page + "&_size=50&_fetch_banner=0"
                + "&_sort=" + Uri.EscapeDataString("file_type:asc,updated_at:desc")
                + "&ver=2&fetch_share_full_path=0";
            var r = await QuarkWv.FetchAsync("GET", url, null, 15000).ConfigureAwait(false);
            if (string.IsNullOrEmpty(r) || r.StartsWith("ERR:")) throw new Exception("夸克浏览器通道列表失败：" + r);
            using var d = System.Text.Json.JsonDocument.Parse(r);
            var data = d.RootElement.TryGetProperty("data", out var dd) ? dd : d.RootElement;
            if (!data.TryGetProperty("list", out var arr) || arr.ValueKind != System.Text.Json.JsonValueKind.Array) break;
            foreach (var it in arr.EnumerateArray())
            {
                out2.Add(new PanFileEntry
                {
                    Fid = JStr(it, "fid"),
                    Name = JStr(it, "file_name"),
                    Size = JLong(it, "size"),
                    // 夸克分享 detail 返回的目录标记是布尔 dir（isdir/is_dir 仅旧字段兜底）
                    IsDir = JBool(it, "dir") || JLong(it, "isdir") == 1 || JLong(it, "is_dir") == 1,
                    Md5 = JStr(it, "md5"),
                    // 分享文件 token 必须带走：file/download 的 fids_token 为空会被拒（41020 token 校验异常）
                    Token = JStr(it, "share_fid_token"),
                });
            }
            if (arr.GetArrayLength() < 50) break;
        }
        int tokHit = out2.Count(x => !string.IsNullOrEmpty(x.Token));
        LogStore.I("[解析] 夸克浏览器通道列表 " + out2.Count + " 项，share_fid_token 命中 " + tokHit + " 项");
        return out2;
    }

    /// <summary>浏览器通道取夸克分享直链（file/download）。</summary>
    static async Task<List<DownloadLink>> QuarkDlinkFallbackAsync(PanShareRef share, List<PanFileEntry> files, string parentFid, Exception cause, CancellationToken ct)
    {
        var why = cause == null ? "" : cause.Message;
        LogStore.I("[解析] 夸克 HTTP 直链失败，改走浏览器通道：" + why);
        var stoken = await QuarkTokenAsync(share, ct).ConfigureAwait(false);
        if (stoken.Length == 0) throw new Exception("夸克浏览器通道也取不到分享凭证" + (why.Length > 0 ? "（HTTP：" + why + "）" : ""));
        // share_fid_token 与 stoken 绑定：换了新 stoken 后必须用同一 stoken 重新列一次目录拿新鲜的 share_fid_token，
        // 否则 file/download 会 41020「转存文件token校验异常」（UI 带回来的是上一个 stoken 签发的旧 token）。
        var freshTok = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var freshEntries = await QuarkListFallbackAsync(share, parentFid, null, ct, stoken).ConfigureAwait(false);
            foreach (var e in freshEntries)
                if (!string.IsNullOrEmpty(e.Fid) && !string.IsNullOrEmpty(e.Token)) freshTok[e.Fid] = e.Token;
        }
        catch (Exception ex) { LogStore.I("[解析] 夸克浏览器通道刷新分享文件 token 失败(用旧 token 继续): " + ex.Message); }
        var tokens = new List<string>();
        foreach (var f in files)
        {
            string t;
            if (!string.IsNullOrEmpty(f.Fid) && freshTok.TryGetValue(f.Fid, out t) && !string.IsNullOrEmpty(t)) tokens.Add(t);
            else tokens.Add(f.Token ?? "");
        }
        var body = "{\"fids\":[" + string.Join(",", files.Select(f => "\"" + f.Fid + "\""))
            + "],\"fids_token\":[" + string.Join(",", tokens.Select(t => "\"" + t + "\""))
            + "],\"pwd_id\":\"" + (share.ShareId ?? "") + "\",\"stoken\":\"" + stoken + "\"}";
        LogStore.I("[解析] 夸克直链请求 fids=" + files.Count + " tokens空=" + tokens.Count(t => string.IsNullOrEmpty(t)) + " pwd_id=" + share.ShareId);
        // 与上游一致的三组查询参数依次尝试（entry=ft → uc_param_str → fr=android），都带完整身份档案 pr/fr/sys/ve
        var dlinkBases = new[]
        {
            "https://drive-pc.quark.cn/1/clouddrive/file/download?pr=ucpro&fr=pc&sys=win32&ve=3.14.2&entry=ft",
            "https://drive-pc.quark.cn/1/clouddrive/file/download?pr=ucpro&fr=pc&sys=win32&ve=3.14.2&uc_param_str=",
            "https://drive-pc.quark.cn/1/clouddrive/file/download?pr=ucpro&fr=android&sys=win32&ve=3.14.2&uc_param_str=",
        };
        string r = null;
        string lastRaw = "";
        foreach (var du in dlinkBases)
        {
            var rr = await QuarkWv.FetchAsync("POST", du, body, 20000).ConfigureAwait(false);
            if (string.IsNullOrEmpty(rr) || rr.StartsWith("ERR:")) { lastRaw = rr; continue; }
            bool hasData;
            try
            {
                using var probe = System.Text.Json.JsonDocument.Parse(rr);
                var pd = probe.RootElement.TryGetProperty("data", out var pdd) ? pdd : probe.RootElement;
                hasData = pd.ValueKind == System.Text.Json.JsonValueKind.Array && pd.GetArrayLength() > 0;
            }
            catch { hasData = false; }
            if (hasData) { r = rr; break; }
            lastRaw = rr;
        }
        if (string.IsNullOrEmpty(r))
            throw new Exception("夸克浏览器通道直链失败(三组参数均无数据)：" + lastRaw.Substring(0, Math.Min(240, lastRaw.Length)) + (why.Length > 0 ? "（HTTP：" + why + "）" : ""));
        using var d = System.Text.Json.JsonDocument.Parse(r);
        var data = d.RootElement.TryGetProperty("data", out var dd) ? dd : d.RootElement;
        var links = new List<DownloadLink>();
        if (data.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var it in data.EnumerateArray())
            {
                var fid = JStr(it, "fid");
                var dl = JStr(it, "download_url");
                if (dl.Length > 0 && fid.Length > 0) links.Add(new DownloadLink { Fid = fid, DownloadUrl = dl });
            }
        }
        if (links.Count == 0)
            throw new Exception("夸克浏览器通道直链为空 raw=" + r.Substring(0, Math.Min(240, r.Length)));
        LogStore.I("[解析] 夸克浏览器通道直链 " + links.Count + " 条");
        return links;
    }
#endif

    public static string DisplayName(PanKind kind) => kind == ExtraPan.Baidu ? "百度网盘" : PanUrlParser.DisplayNameOf(kind);
}
