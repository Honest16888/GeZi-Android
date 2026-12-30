using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GeZi.Core.Api;
using GeZi.Providers;

namespace GeZi.Mobile.Backend;

public class AccountRecord
{
    public int Kind { get; set; }
    public string QuarkCookie { get; set; } = "";
    public string UcCookie { get; set; } = "";
    public string RefreshToken { get; set; } = "";
    public string AccessToken { get; set; } = "";
    public string PanToken { get; set; } = "";
    public string CaptchaToken { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string BaiduCookie { get; set; } = "";
    public string Pan115Cookie { get; set; } = "";
    public string BaiduUa { get; set; } = "";
    public string BaiduToken { get; set; } = "";
    public string Name { get; set; } = "";
    public long UpdatedAt { get; set; }
}

public static class AccountStore
{
    static readonly object _lock = new();
    static Dictionary<int, AccountRecord> _cache;

    static string PathFile =>
        System.IO.Path.Combine(Platform.DataDir, "accounts.json");

    static Dictionary<int, AccountRecord> LoadAll()
    {
        lock (_lock)
        {
            if (_cache != null) return _cache;
            _cache = new Dictionary<int, AccountRecord>();
            try
            {
                if (System.IO.File.Exists(PathFile))
                {
                    var list = JsonSerializer.Deserialize<List<AccountRecord>>(System.IO.File.ReadAllText(PathFile));
                    foreach (var r in list ?? new List<AccountRecord>()) _cache[r.Kind] = r;
                }
            }
            catch { }
            return _cache;
        }
    }

    static void SaveAll(Dictionary<int, AccountRecord> map)
    {
        lock (_lock)
        {
            _cache = map;
            System.IO.File.WriteAllText(PathFile, JsonSerializer.Serialize(map.Values.ToList()));
        }
    }

    public static AccountRecord Get(PanKind kind) => LoadAll().GetValueOrDefault((int)kind);

    public static List<AccountRecord> All() => LoadAll().Values.OrderBy(r => r.Kind).ToList();

    public static void Save(PanKind kind, AccountRecord rec)
    {
        MarkAlive(kind); // 重新保存 = 重新登录，复活已标记失效的会话
        var map = LoadAll();
        rec.Kind = (int)kind;
        rec.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var old = map.GetValueOrDefault((int)kind);
        // 凭证没变就不重建 provider —— 重建会丢掉分享页的 stoken 状态，导致取链 401
        var unchanged = old != null
            && (old.QuarkCookie ?? "") == (rec.QuarkCookie ?? "")
            && (old.UcCookie ?? "") == (rec.UcCookie ?? "")
            && (old.RefreshToken ?? "") == (rec.RefreshToken ?? "")
            && (old.AccessToken ?? "") == (rec.AccessToken ?? "")
            && (old.PanToken ?? "") == (rec.PanToken ?? "")
            && (old.CaptchaToken ?? "") == (rec.CaptchaToken ?? "")
            && (old.DeviceId ?? "") == (rec.DeviceId ?? "");
        map[(int)kind] = rec;
        SaveAll(map);
        if (!unchanged) ShareService.InvalidateProvider(kind);
        else LogStore.I("凭证未变化，保留 " + kind + " 现有会话状态");
    }

    public static void Remove(PanKind kind)
    {
        var map = LoadAll();
        map.Remove((int)kind);
        SaveAll(map);
        ShareService.InvalidateProvider(kind);
    }

    /// <summary>启动后后台复核发现的「已过期会话」：存在但服务端已不认 → 账号页如实显示未登录。</summary>
    static readonly System.Collections.Concurrent.ConcurrentDictionary<PanKind, bool> _dead = new();
    public static void MarkDead(PanKind kind) => _dead[kind] = true;
    public static void MarkAlive(PanKind kind) => _dead.TryRemove(kind, out _);

    public static bool IsLoggedIn(PanKind kind)
    {
        var r = Get(kind);
        if (r == null) return false;
        if (_dead.TryGetValue(kind, out var dead) && dead) return false;
        return kind switch
        {
            PanKind.Quark => !string.IsNullOrWhiteSpace(r.QuarkCookie),
            PanKind.Uc => !string.IsNullOrWhiteSpace(r.UcCookie),
            PanKind.Aliyun => !string.IsNullOrWhiteSpace(r.RefreshToken) || !string.IsNullOrWhiteSpace(r.AccessToken),
            PanKind.Xunlei => !string.IsNullOrWhiteSpace(r.PanToken),
            ExtraPan.Baidu => HasBdu(r.BaiduCookie),
            PanKind.Pan115 => !string.IsNullOrWhiteSpace(r.Pan115Cookie) && r.Pan115Cookie.Contains("UID="),
            _ => false,
        };
    }

    /// <summary>BDUSS 必须有真实值（≥10字符），空值或过期占位不算登录。</summary>
    static bool HasBdu(string ck)
    {
        if (string.IsNullOrEmpty(ck)) return false;
        var i = ck.IndexOf("BDUSS=", StringComparison.Ordinal);
        if (i < 0) return false;
        var v = ck.Substring(i + 6);
        var j = v.IndexOf(';');
        if (j >= 0) v = v.Substring(0, j);
        return v.Trim().Length >= 10;
    }

    public static PanCredential ToCredential(PanKind kind)
    {
        var r = Get(kind) ?? new AccountRecord();
        return new PanCredential
        {
            QuarkCookie = r.QuarkCookie ?? "",
            UcCookie = r.UcCookie ?? "",
            RefreshToken = r.RefreshToken ?? "",
            AccessToken = r.AccessToken ?? "",
            PanToken = r.PanToken ?? "",
            CaptchaToken = r.CaptchaToken ?? "",
            Pan115Cookie = r.Pan115Cookie ?? "",
            DeviceId = r.DeviceId ?? "",
        };
    }

    /// <summary>稳定指纹（跨会话一致，仅用于 PendingInfo.AccountTag）。</summary>
    public static string Fingerprint(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(s));
        var sb = new StringBuilder();
        for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2"));
        return sb.ToString();
    }
}
