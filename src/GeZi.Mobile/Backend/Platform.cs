namespace GeZi.Mobile.Backend;

/// <summary>宿主环境差异( Android / iOS / Docker headless )的统一出口。</summary>
public static class Platform
{
    /// <summary>数据目录(账号 / 设置 / 任务 JSON)。Docker 下用 GEZI_DATA 卷,默认 ./data。</summary>
    public static string DataDir
    {
        get
        {
#if ANDROID
            return Android.App.Application.Context.FilesDir.AbsolutePath;
#elif IOS
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var d = System.IO.Path.GetFullPath(System.IO.Path.Combine(docs, "..", "Library", "Application Support", "GeZi"));
            System.IO.Directory.CreateDirectory(d);
            return d;
#else
            var d = Environment.GetEnvironmentVariable("GEZI_DATA") ?? "data";
            System.IO.Directory.CreateDirectory(d);
            return d;
#endif
        }
    }

    /// <summary>默认下载目录。iOS 落在 Documents/GeZi（系统「文件」App 可见）；Docker 下用 GEZI_OUT 卷,默认 ./downloads。</summary>
    public static string DefaultOutDir
    {
        get
        {
#if IOS
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var d = System.IO.Path.Combine(docs, "GeZi");
            System.IO.Directory.CreateDirectory(d);
            return d;
#else
            var d = Environment.GetEnvironmentVariable("GEZI_OUT") ?? "downloads";
            System.IO.Directory.CreateDirectory(d);
            return d;
#endif
        }
    }
}
