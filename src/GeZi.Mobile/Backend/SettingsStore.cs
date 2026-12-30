using System.Text.Json;

namespace GeZi.Mobile.Backend;

public class AppSettings
{
    public bool Agreed { get; set; }
    public string OutDir { get; set; } = "";
    public int ConcurrentTasks { get; set; } = 2;
    public bool StrictVerify { get; set; } = false;
    public int ThreadsQuark { get; set; } = 64;
    public int ThreadsUc { get; set; } = 64;
    public int ThreadsAliyun { get; set; } = 32;
    public int ThreadsXunlei { get; set; } = 16;
    public int ThreadsBaidu { get; set; } = 16;
    public int Threads115 { get; set; } = 32;
    public string UpdateMirror { get; set; } = "";
}

public static class SettingsStore
{
    static readonly object _lock = new();
    static AppSettings _cache;

    static string PathFile =>
        System.IO.Path.Combine(Platform.DataDir, "settings.json");

    public static AppSettings Load()
    {
        lock (_lock)
        {
            if (_cache != null) return _cache;
            try
            {
                if (System.IO.File.Exists(PathFile))
                    _cache = JsonSerializer.Deserialize<AppSettings>(System.IO.File.ReadAllText(PathFile)) ?? new AppSettings();
            }
            catch { _cache = null; }
            _cache ??= new AppSettings();
            return _cache;
        }
    }

    public static void Save(AppSettings s)
    {
        lock (_lock)
        {
            _cache = s;
            System.IO.File.WriteAllText(PathFile, JsonSerializer.Serialize(s));
        }
    }
}
