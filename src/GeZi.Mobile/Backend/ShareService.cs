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
        if (probe.Status != ShareProbeStatus.Alive)
            return (probe, new List<PanFileEntry>());
        var list = await p.ListShareAsync(share, null, ct).ConfigureAwait(false);
        return (probe, list?.ToList() ?? new List<PanFileEntry>());
    }

    public static async Task<List<PanFileEntry>> ListAsync(PanShareRef share, string parentFid, CancellationToken ct)
    {
        var p = GetProvider(share.Kind);
        var list = await p.ListShareAsync(share, parentFid, ct).ConfigureAwait(false);
        return list?.ToList() ?? new List<PanFileEntry>();
    }

    public static async Task<List<DownloadLink>> LinksAsync(PanShareRef share, List<PanFileEntry> files, string parentFid, CancellationToken ct)
    {
        // 夸克/UC：与桌面版一致 —— 同一个 stoken 既列目录又取直链，避免「新 stoken + 旧 file token」错配 401
        if (share.Kind == PanKind.Quark || share.Kind == PanKind.Uc)
            return await LinksQuarkUcAsync(share, files, parentFid, ct).ConfigureAwait(false);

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

    public static string DisplayName(PanKind kind) => kind == ExtraPan.Baidu ? "百度网盘" : PanUrlParser.DisplayNameOf(kind);
}
