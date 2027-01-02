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
#if ANDROID || IOS
        // Android 上 .NET HttpClient 直连夸克被 TLS 指纹风控（接口 30s 超时/被拒），只有隐藏 WebView 浏览器通道
        // （QuarkWv：真实 Chrome 上下文 + 页面 Cookie）能通 —— 夸克分享探测与列目录直接优先走浏览器通道，
        // 不再先干等 HTTP 30 秒超时（旧逻辑超时后 URL 里的 "token" 还会被误判成「登录态或账号权限问题」且不触发兜底）。
        if (share.Kind == PanKind.Quark)
            return await QuarkProbeBrowserFirstAsync(share, p, ct).ConfigureAwait(false);
#endif
        ShareProbeResult probe;
        try { probe = await p.ProbeShareAsync(share, ct).ConfigureAwait(false); }
        catch (Exception ex)
        {
            // 网络抖动重试一次：死连接会被连接池丢弃，第二次走新连接（修「网页能开但解析说网络没通」）
            LogStore.I("[解析] 首次探测失败，1秒后重试：" + ex.Message);
            await System.Threading.Tasks.Task.Delay(1000, ct);
            probe = await p.ProbeShareAsync(share, ct).ConfigureAwait(false);
        }
        if (probe.Status != ShareProbeStatus.Alive)
            return (probe, new List<PanFileEntry>());
        var list = await p.ListShareAsync(share, null, ct).ConfigureAwait(false);
        return (probe, list?.ToList() ?? new List<PanFileEntry>());
    }

    public static async Task<List<PanFileEntry>> ListAsync(PanShareRef share, string parentFid, CancellationToken ct)
    {
        var p = GetProvider(share.Kind);
#if ANDROID || IOS
        if (share.Kind == PanKind.Quark)
        {
            // 浏览器通道优先（同 ProbeAsync：Android .NET 直连夸克被 TLS 指纹风控）
            try
            {
                var st = await QuarkTokenAsync(share, ct).ConfigureAwait(false);
                if (st.Length > 0)
                    return await QuarkListFallbackAsync(share, parentFid, null, ct, st).ConfigureAwait(false);
            }
            catch (Exception ex) { LogStore.I("[解析] 夸克浏览器通道列目录失败，回退 HTTP: " + ex.Message); }
        }
#endif
        try
        {
            var list = await p.ListShareAsync(share, parentFid, ct).ConfigureAwait(false);
            return list?.ToList() ?? new List<PanFileEntry>();
        }
        catch (Exception ex) when (share.Kind == PanKind.Quark)
        {
#if ANDROID || IOS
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
#if ANDROID || IOS
                // Android：.NET 直连夸克被 TLS 指纹风控 → 直链优先走浏览器通道（QuarkWv），失败再回退 HTTP
                Exception wvErr = null;
                try { return await QuarkDlinkFallbackAsync(share, files, parentFid, null, ct).ConfigureAwait(false); }
                catch (QuarkBusinessException) { throw; }   // 业务性拒绝（如超出下载大小上限）不再回退 HTTP 干等超时
                catch (Exception exw)
                {
                    wvErr = exw;
                    LogStore.I("[解析] 夸克浏览器通道取直链失败，回退 HTTP 通道: " + exw.Message);
                }
                try { return await LinksQuarkUcAsync(share, files, parentFid, ct).ConfigureAwait(false); }
                catch (Exception ex)
                {
                    var m = ex.Message ?? "";
                    if (m.IndexOf("size limit", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("23018") >= 0)
                        throw new QuarkBusinessException("夸克网盘拒绝下载：文件超出下载大小上限（" + m + "），请到夸克 App/客户端下载或开通会员后再试");
                    throw new Exception((wvErr != null ? wvErr.Message + "；" : "") + ex.Message);
                }
#else
                try { return await LinksQuarkUcAsync(share, files, parentFid, ct).ConfigureAwait(false); }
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

#if ANDROID || IOS
    const string QuarkTokenUrl = "https://drive-pc.quark.cn/1/clouddrive/share/sharepage/token?pr=ucpro&fr=pc";
    const string QuarkDetailUrl = "https://drive-pc.quark.cn/1/clouddrive/share/sharepage/detail?pr=ucpro&fr=pc";
    // 完整身份档案参数（PanClientProfile Quark：pr/fr/sys/ve）——缺 sys/ve 会被判受限客户端，回 quark23018「download file size limit」
    const string QuarkDlinkUrl = "https://drive-pc.quark.cn/1/clouddrive/file/download?pr=ucpro&fr=pc&sys=win32&ve=3.14.2&entry=ft";

    // 夸克客户端 UA（与引擎 PanClientProfile Quark 的 ApiUserAgent 同款，quark-cloud-drive/3.14.2 与 ve=3.14.2 对齐）：
    // 浏览器通道 fetch 用普通 Chrome UA 时，file/download 大文件会被判「受限客户端」回 23018 download file size limit；
    // 请求时临时带上该客户端 UA 即放行（实测 398MB 分享文件由 23018 变为 200 + download_url）。
    static readonly string QuarkDlinkUa = GeZi.Core.Support.PanClientProfile.For(PanKind.Quark).ApiUserAgent;

    /// <summary>夸克业务性拒绝（如文件超出下载大小上限 23018）：不是通道故障，调用方不应再回退 HTTP 重试。</summary>
    sealed class QuarkBusinessException : Exception
    {
        public QuarkBusinessException(string message) : base(message) { }
    }

    /// <summary>浏览器通道取夸克分享凭证（stoken）；失败返回空串。</summary>
    static async Task<string> QuarkTokenAsync(PanShareRef share, CancellationToken ct)
    {
        var tk = await QuarkTokenInfoAsync(share, ct).ConfigureAwait(false);
        if (tk.Stoken.Length == 0) LogStore.I("[解析] 夸克浏览器通道取凭证失败: " + tk.Describe());
        return tk.Stoken;
    }

    enum QuarkTokenFail { None, Passcode, Invalid, Other }

    sealed class QuarkTokenResult
    {
        public string Stoken = "";
        public long Code;
        public string Message = "";
        public string Error = "";
        public QuarkTokenFail Fail = QuarkTokenFail.None;
        public string Describe()
        {
            if (Stoken.Length > 0) return "stoken " + Stoken.Length + " 字";
            if (Message.Length > 0) return "code=" + Code + " " + Message;
            if (Error.Length > 0) return Error;
            return "code=" + Code;
        }
    }

    /// <summary>浏览器通道取夸克分享凭证；带回业务码/文案，用于区分「需要提取码 / 链接失效 / 暂时判断不了」。</summary>
    static async Task<QuarkTokenResult> QuarkTokenInfoAsync(PanShareRef share, CancellationToken ct)
    {
        var res = new QuarkTokenResult();
        string raw;
        try
        {
            var body = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["pwd_id"] = share.ShareId ?? "",
                ["passcode"] = share.Passcode ?? "",
            });
            raw = await QuarkWv.FetchAsync("POST", QuarkTokenUrl, body, 12000).ConfigureAwait(false);
        }
        catch (Exception ex) { res.Error = ex.Message; res.Fail = QuarkTokenFail.Other; return res; }

        if (string.IsNullOrEmpty(raw) || raw.StartsWith("ERR:") || raw == "PENDING" || raw == "\"PENDING\"")
        {
            res.Error = string.IsNullOrEmpty(raw) ? "无响应" : raw;
            res.Fail = QuarkTokenFail.Other;
            return res;
        }
        try
        {
            using var d = System.Text.Json.JsonDocument.Parse(raw);
            var root = d.RootElement;
            res.Code = JLong(root, "code");
            res.Message = JStr(root, "message");
            var data = root.TryGetProperty("data", out var dd) ? dd : default;
            var st = JStr(data, "stoken");
            if (st.Length > 0 && JLong(root, "status") == 200 && res.Code == 0)
            {
                res.Stoken = st;
                return res;
            }
            var msg = res.Message ?? "";
            if (res.Code == 41008
                || msg.IndexOf("提取码", StringComparison.Ordinal) >= 0
                || msg.IndexOf("密码", StringComparison.Ordinal) >= 0
                || msg.IndexOf("passcode", StringComparison.OrdinalIgnoreCase) >= 0)
                res.Fail = QuarkTokenFail.Passcode;
            else if (msg.IndexOf("不存在", StringComparison.Ordinal) >= 0
                || msg.IndexOf("失效", StringComparison.Ordinal) >= 0
                || msg.IndexOf("已删除", StringComparison.Ordinal) >= 0
                || msg.IndexOf("取消", StringComparison.Ordinal) >= 0
                || msg.IndexOf("invalid", StringComparison.OrdinalIgnoreCase) >= 0)
                res.Fail = QuarkTokenFail.Invalid;
            else
                res.Fail = QuarkTokenFail.Other;
            if (msg.Length == 0)
                res.Error = "code=" + res.Code + " raw=" + raw.Substring(0, Math.Min(160, raw.Length));
            return res;
        }
        catch (Exception ex)
        {
            res.Error = "响应解析失败: " + ex.Message;
            res.Fail = QuarkTokenFail.Other;
            return res;
        }
    }

    static ShareProbeResult QuarkTokenFailProbe(QuarkTokenResult tk)
    {
        if (tk.Fail == QuarkTokenFail.Passcode)
            return new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = "夸克云盘需要提取码或提取码不正确，暂时判断不了" };
        if (tk.Fail == QuarkTokenFail.Invalid)
            return new ShareProbeResult { Status = ShareProbeStatus.Invalid, Reason = "链接已失效" };
        var why = tk.Message.Length > 0 ? tk.Message : (tk.Error.Length > 0 ? tk.Error : "未知错误");
        return new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = "夸克云盘暂时判断不了（" + why + "），过会儿再试" };
    }

    /// <summary>夸克浏览器通道校验：在 QuarkWv 的 pan.quark.cn 页面上下文 fetch account/info。
    /// 返回昵称（至少「已登录用户」）表示有效；返回空串表示拿不到正面证据。</summary>
    public static async Task<string> QuarkBrowserValidateAsync(int timeoutMs = 8000)
    {
        try
        {
            var r = await QuarkWv.FetchAsync("GET", "https://pan.quark.cn/account/info?fr=pc&platform=pc", null, timeoutMs).ConfigureAwait(false);
            if (string.IsNullOrEmpty(r) || r.StartsWith("ERR:")) return "";
            using var d = System.Text.Json.JsonDocument.Parse(r);
            var root = d.RootElement;
            if (root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("data", out var data)
                && data.ValueKind == System.Text.Json.JsonValueKind.Object && data.EnumerateObject().Any())
            {
                string nick = "";
                if (data.TryGetProperty("nickname", out var nn) && nn.ValueKind == System.Text.Json.JsonValueKind.String) nick = nn.GetString() ?? "";
                return string.IsNullOrEmpty(nick) ? "已登录用户" : nick;
            }
            return "";
        }
        catch (Exception ex) { LogStore.I("[夸克] 浏览器通道校验异常: " + ex.Message); return ""; }
    }

    /// <summary>Android 夸克：浏览器通道优先探测（取凭证 → 列目录）。只有浏览器通道不可用才回退 HTTP（限时 8 秒）。</summary>
    static async Task<(ShareProbeResult probe, List<PanFileEntry> entries)> QuarkProbeBrowserFirstAsync(
        PanShareRef share, IPanProvider p, CancellationToken ct)
    {
        var tk = await QuarkTokenInfoAsync(share, ct).ConfigureAwait(false);
        if (tk.Stoken.Length > 0)
        {
            try
            {
                var entries = await QuarkListFallbackAsync(share, null, null, ct, tk.Stoken).ConfigureAwait(false);
                LogStore.I("[解析] 夸克浏览器通道探测成功：凭证 " + tk.Stoken.Length + " 字，根目录 " + entries.Count + " 项");
                return (new ShareProbeResult { Status = ShareProbeStatus.Alive }, entries);
            }
            catch (Exception ex)
            {
                LogStore.E("[解析] 夸克浏览器通道列目录失败: " + ex.Message);
                return (new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = "夸克云盘（浏览器通道列目录失败）：" + ex.Message }, new List<PanFileEntry>());
            }
        }
        if (tk.Fail != QuarkTokenFail.Other)
        {
            var pr = QuarkTokenFailProbe(tk);
            LogStore.I("[解析] 夸克浏览器通道取凭证失败: " + tk.Describe() + " → " + pr.Status + " " + pr.Reason);
            return (pr, new List<PanFileEntry>());
        }
        // 浏览器通道不可用（隐藏 WebView 未就绪/超时）→ 回退 HTTP 探测，但限时 8 秒，避免干等 30 秒超时
        LogStore.I("[解析] 夸克浏览器通道不可用(" + tk.Describe() + ")，回退 HTTP 探测(限时 8 秒)");
        try
        {
            var probe = await AwaitBounded(p.ProbeShareAsync(share, ct), 8000, null).ConfigureAwait(false);
            if (probe == null)
                return (new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = "夸克云盘暂时判断不了（浏览器通道未就绪，接口也超时），过会儿再试" }, new List<PanFileEntry>());
            if (probe.Status != ShareProbeStatus.Alive)
                return (probe, new List<PanFileEntry>());
            var list = await AwaitBounded(p.ListShareAsync(share, null, ct), 8000, null).ConfigureAwait(false);
            if (list != null)
                return (probe, list.ToList());
            var wvList = await QuarkListFallbackAsync(share, null, null, ct).ConfigureAwait(false);
            return (probe, wvList);
        }
        catch (Exception ex)
        {
            LogStore.E("[解析] 夸克 HTTP 回退探测失败: " + ex.Message);
            return (new ShareProbeResult { Status = ShareProbeStatus.Unknown, Reason = "夸克云盘暂时判断不了（" + ex.Message + "），过会儿再试" }, new List<PanFileEntry>());
        }
    }

    /// <summary>给不响应 CancellationToken 的旧接口加等待上限：超时返回 onTimeout，后台任务自行收尾（不抛）。</summary>
    static async Task<T> AwaitBounded<T>(Task<T> task, int timeoutMs, T onTimeout)
    {
        var done = await System.Threading.Tasks.Task.WhenAny(task, System.Threading.Tasks.Task.Delay(timeoutMs)).ConfigureAwait(false);
        if (done != task)
        {
            _ = task.ContinueWith(t => { _ = t.Exception; }, System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
            return onTimeout;
        }
        return await task.ConfigureAwait(false);
    }

    /// <summary>浏览器通道分页拉夸克分享列表（HTTP 被 TLS 指纹风控时的兜底）。</summary>
    static async Task<List<PanFileEntry>> QuarkListFallbackAsync(PanShareRef share, string parentFid, Exception cause, CancellationToken ct, string stoken = null)
    {
        LogStore.I("[解析] 夸克列表走浏览器通道（" + (cause == null ? "浏览器通道优先" : cause.Message) + "）");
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
        LogStore.I("[解析] 夸克取直链走浏览器通道" + (why.Length > 0 ? "（HTTP 失败：" + why + "）" : ""));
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
        var errs = new List<string>();
        foreach (var du in dlinkBases)
        {
            // 用夸克客户端 UA 发（普通浏览器 UA 大文件会被判受限客户端回 23018；UA 在 QuarkWv 内临时切换，结束后恢复）
            var rr = await QuarkWv.FetchWithUaAsync("POST", du, body, QuarkDlinkUa, 20000).ConfigureAwait(false);
            if (string.IsNullOrEmpty(rr) || rr.StartsWith("ERR:"))
            {
                errs.Add("通道错误(" + (string.IsNullOrEmpty(rr) ? "无响应" : rr.Substring(0, Math.Min(80, rr.Length))) + ")");
                continue;
            }
            long code = 0;
            string msg = "";
            bool hasData;
            try
            {
                using var probe = System.Text.Json.JsonDocument.Parse(rr);
                var root = probe.RootElement;
                code = JLong(root, "code");
                msg = JStr(root, "message");
                var pd = root.TryGetProperty("data", out var pdd) ? pdd : default;
                hasData = pd.ValueKind == System.Text.Json.JsonValueKind.Array && pd.GetArrayLength() > 0;
            }
            catch
            {
                // 非 JSON：夸克风控/未授权时会返回 x-u-content-encoding: wg 的加密二进制（base64 文本），不能当错误原文展示
                errs.Add("响应非 JSON（疑似风控加密，长度 " + rr.Length + "）");
                continue;
            }
            if (hasData) { r = rr; break; }
            var desc = "code " + code + (msg.Length > 0 ? " " + msg : "");
            if (code == 23018 || msg.IndexOf("size limit", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new QuarkBusinessException("夸克网盘拒绝下载：文件超出下载大小上限（" + desc + "），请到夸克 App/客户端下载或开通会员后再试");
            errs.Add(desc);
        }
        if (string.IsNullOrEmpty(r))
            throw new Exception("夸克浏览器通道直链失败：" + string.Join("；", errs) + (why.Length > 0 ? "（HTTP：" + why + "）" : ""));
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
            throw new Exception("夸克浏览器通道直链为空（data 无 download_url）");
        LogStore.I("[解析] 夸克浏览器通道直链 " + links.Count + " 条（客户端 UA）");
        return links;
    }
#endif

    public static string DisplayName(PanKind kind) => kind == ExtraPan.Baidu ? "百度网盘" : PanUrlParser.DisplayNameOf(kind);
}
