// GeZiMobile 移植垫片：原 DiskMedia 依赖 System.Management(WMI，仅 Windows)。
// Android/无头环境排除原实现（csproj Exclude），本垫片返回与原实现「探测失败兜底」一致的安全默认值。
namespace GeZi.DownloadEngine.Storage;

public enum DiskMediaKind
{
    Unknown = 0,
    Hdd = 1,
    Ssd = 2,
}

public static class DiskMedia
{
    public static DiskMediaKind? Forced { get; set; }

    public static DiskMediaKind DetectForPath(string path) => Forced ?? DiskMediaKind.Unknown;

    public static DiskMediaKind DetectAutoForPath(string path) => Forced ?? DiskMediaKind.Unknown;

    // 与原实现一致：非 SSD 一律按机械盘策略（Unknown ≠ Ssd → true）
    public static bool TreatsAsHdd(string path) => DetectForPath(path) != DiskMediaKind.Ssd;

    public static bool IsUsbAttached(string path) => false;

    // 与原实现恒定返回一致（顺序写下架后固定共写）
    public static StorageMode StorageModeForPath(string path) => StorageMode.Shared;

    public static string Describe(DiskMediaKind kind) =>
        kind == DiskMediaKind.Ssd ? "SSD" : kind == DiskMediaKind.Hdd ? "HDD" : "未知";

    public static bool TryConsumeFirstProbeForPath(string path, out char drive)
    {
        drive = '\0';
        return false;
    }
}
