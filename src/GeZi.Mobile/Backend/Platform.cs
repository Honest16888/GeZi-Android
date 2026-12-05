namespace GeZi.Mobile.Backend;

/// <summary>宿主环境差异( Android / Docker headless )的统一出口。</summary>
public static class Platform
{
    /// <summary>数据目录(账号 / 设置 / 任务 JSON)。Docker 下用 GEZI_DATA 卷,默认 ./data。</summary>
    public static string DataDir
    {
        get
        {
#if ANDROID
            return Android.App.Application.Context.FilesDir.AbsolutePath;
#else
            var d = Environment.GetEnvironmentVariable("GEZI_DATA") ?? "data";
            System.IO.Directory.CreateDirectory(d);
            return d;
#endif
        }
    }

    /// <summary>默认下载目录。Docker 下用 GEZI_OUT 卷,默认 ./downloads。</summary>
    public static string DefaultOutDir
    {
        get
        {
            var d = Environment.GetEnvironmentVariable("GEZI_OUT") ?? "downloads";
            System.IO.Directory.CreateDirectory(d);
            return d;
        }
    }
}
