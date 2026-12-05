using System.Collections.Concurrent;

namespace GeZi.Mobile.Backend;

public static class LogStore
{
    static readonly ConcurrentQueue<string> _lines = new();
    const int Max = 400;

    public static void I(string msg) => Push("I", msg);
    public static void E(string msg) => Push("E", msg);

    static void Push(string level, string msg)
    {
        var line = $"{DateTime.Now:HH:mm:ss} [{level}] {msg}";
        _lines.Enqueue(line);
        while (_lines.Count > Max && _lines.TryDequeue(out _)) { }
#if ANDROID
        Android.Util.Log.Info("GeZi", msg);
#endif
        Console.WriteLine(line);
    }

    public static List<string> Tail(int n = 120) =>
        _lines.Reverse().Take(n).Reverse().ToList();
}
