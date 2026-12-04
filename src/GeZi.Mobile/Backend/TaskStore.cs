using System.Text.Json;

namespace GeZi.Mobile.Backend;

/// <summary>任务持久化记录:重启后恢复任务列表与续传上下文。</summary>
public class SavedTask
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Dest { get; set; } = "";
    public string State { get; set; } = "";
    public string Error { get; set; } = "";
    public long Total { get; set; }
    public long Done { get; set; }
    public int PanKind { get; set; }

    // ---- 续传上下文(分享重取链所需) ----
    public int Kind { get; set; }
    public string ShareId { get; set; } = "";
    public string Passcode { get; set; } = "";
    public string RawUrl { get; set; } = "";
    public string StartFid { get; set; } = "";
    public string RelDir { get; set; } = "";
    public string ParentFid { get; set; } = "";
    public string Fid { get; set; } = "";
    public string Token { get; set; } = "";
    public long Size { get; set; }
    public string Md5 { get; set; }
    public string Sha1 { get; set; }
    public string Sha256 { get; set; }
    /// <summary>入队时的源文件指纹 —— 必须原样复用,否则 .geziresume 校验不过。</summary>
    public string SourceKey { get; set; } = "";
    /// <summary>最后一次的直链(重取链失败时兜底)。</summary>
    public string Url { get; set; } = "";
    public string AccountTag { get; set; } = "";
}

/// <summary>tasks.json 持久化(与 settings.json 同目录)。</summary>
public static class TaskStore
{
    static readonly object _lock = new();

    static string PathFile =>
        System.IO.Path.Combine(Android.App.Application.Context.FilesDir.AbsolutePath, "tasks.json");

    public static List<SavedTask> Load()
    {
        lock (_lock)
        {
            try
            {
                if (System.IO.File.Exists(PathFile))
                    return JsonSerializer.Deserialize<List<SavedTask>>(
                        System.IO.File.ReadAllText(PathFile)) ?? new List<SavedTask>();
            }
            catch (Exception ex) { LogStore.E("读 tasks.json 失败: " + ex.Message); }
            return new List<SavedTask>();
        }
    }

    public static void Save(List<SavedTask> list)
    {
        lock (_lock)
        {
            try { System.IO.File.WriteAllText(PathFile, JsonSerializer.Serialize(list)); }
            catch (Exception ex) { LogStore.E("写 tasks.json 失败: " + ex.Message); }
        }
    }
}
