using System.Collections.Concurrent;
using GeZi.Core.Api;
using GeZi.Core.Models;
using GeZi.Core.Support;
using GeZi.DownloadEngine;

namespace GeZi.Mobile.Backend;

public class TaskSnapshot
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public long Size { get; set; }
    public string Dest { get; set; } = "";
    public string State { get; set; } = "";
    public long Done { get; set; }
    public long Total { get; set; }
    public double Speed { get; set; }
    public string Phase { get; set; } = "";
    public string Error { get; set; } = "";
    public int PanKind { get; set; }
}

public static class DownloadService
{
    static readonly object _lock = new();
    static DownloadScheduler _scheduler;
    static readonly ConcurrentDictionary<string, TaskSnapshot> _tasks = new();
    static readonly ConcurrentDictionary<string, DownloadJob> _jobs = new();
    static readonly Queue<Batch> _pending = new();
    static bool _pumping;
    static CancellationTokenSource _cts = new();
    static int _seq;

    class Batch
    {
        public PanShareRef Share;
        public List<PanFileEntry> Files;
        public string RelDir;
        public List<DownloadJob> Jobs = new();
    }

    static DownloadScheduler Scheduler
    {
        get
        {
            lock (_lock)
            {
                _scheduler ??= new DownloadScheduler(
                    Math.Max(1, SettingsStore.Load().ConcurrentTasks));
                return _scheduler;
            }
        }
    }

    /// <summary>加入下载：先取直链（网络操作），成功后进入批次队列。</summary>
    public static async Task<int> EnqueueAsync(PanShareRef share, List<PanFileEntry> files, string relDir, string parentFid, CancellationToken ct)
    {
        if (files == null || files.Count == 0) throw new Exception("没有选中文件");
        files = files.Where(f => !f.IsDir).ToList();
        if (files.Count == 0) throw new Exception("选中的都是文件夹");

        var links = await ShareService.LinksAsync(share, files, parentFid, ct).ConfigureAwait(false);
        var byFid = links.Where(l => !string.IsNullOrEmpty(l.DownloadUrl))
                         .GroupBy(l => l.Fid).ToDictionary(g => g.Key, g => g.First());
        var ok = files.Where(f => byFid.ContainsKey(f.Fid)).ToList();
        if (ok.Count == 0)
            throw new Exception("一个直链都没取到：" + (links.Count > 0 ? "服务端未返回可用地址" : "无响应"));

        var jobs = BuildJobs(share, ok, byFid, relDir, parentFid);
        foreach (var j in jobs)
        {
            _jobs[j.Id] = j;
            _tasks[j.Id] = new TaskSnapshot
            {
                Id = j.Id, Name = j.Name, Dest = j.Dest, State = "Queued",
                Total = j.Pending?.Size ?? 0, PanKind = j.PanKind,
            };
        }

        lock (_lock) _pending.Enqueue(new Batch { Share = share, Files = ok, RelDir = relDir, Jobs = jobs });
        _ = PumpAsync();
        return ok.Count;
    }

    static async Task PumpAsync()
    {
        lock (_lock)
        {
            if (_pumping) return;
            _pumping = true;
        }
        try
        {
            while (true)
            {
                Batch batch;
                lock (_lock)
                {
                    if (_pending.Count == 0) break;
                    batch = _pending.Dequeue();
                }
                if (batch.Jobs.Count == 0) continue;
                try
                {
                    var progress = new InlineProgress(OnJobUpdate);
                    await Scheduler.RunAllAsync(batch.Jobs, progress, _cts.Token).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    LogStore.E("批次执行失败: " + ex.Message);
                }
            }
        }
        finally
        {
            lock (_lock) _pumping = false;
        }
    }

    sealed class InlineProgress : IProgress<JobUpdate>
    {
        readonly Action<JobUpdate> _a;
        public InlineProgress(Action<JobUpdate> a) => _a = a;
        public void Report(JobUpdate value) => _a(value);
    }

    static void OnJobUpdate(JobUpdate u)
    {
        if (u?.Job == null) return;
        var snap = _tasks.GetOrAdd(u.Job.Id, _ => new TaskSnapshot { Id = u.Job.Id, Name = u.Job.Name });
        snap.State = u.State.ToString();
        snap.Dest = u.Job.Dest;
        snap.Size = u.Job.Pending?.Size ?? snap.Size;
        snap.Total = u.Progress?.Total ?? snap.Total;
        snap.Done = u.Progress?.Done ?? snap.Done;
        snap.Speed = u.Progress?.DisplaySpeed > 0 ? u.Progress.DisplaySpeed : (u.Progress?.Speed ?? 0);
        snap.Phase = u.Progress?.Phase ?? "";
        snap.Error = u.Error ?? "";
        snap.PanKind = u.Job.PanKind;
        if (u.State == JobState.Completed || u.State == JobState.Failed || u.State == JobState.Cancelled)
            snap.Speed = 0;
    }

    static List<DownloadJob> BuildJobs(PanShareRef share, List<PanFileEntry> files,
        Dictionary<string, DownloadLink> byFid, string relDir, string parentFid)
    {
        var settings = SettingsStore.Load();
        var kind = share.Kind;
        var profile = PanClientProfile.For(kind);
        var outDir = EffectiveOutDir();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var jobs = new List<DownloadJob>();

        // 各家下载 Cookie：阿里/迅雷直链是 OSS 预签名，带 Cookie 反而可能被判非法请求
        string cookie = kind switch
        {
            PanKind.Aliyun => "",
            PanKind.Xunlei => "",
            PanKind.Uc => AccountStore.Get(PanKind.Uc)?.UcCookie ?? "",
            _ => AccountStore.Get(PanKind.Quark)?.QuarkCookie ?? "",
        };
        var extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        PanClientProfile.ApplyHeaders(kind, extra);
        extra.Remove("Cookie");

        int cap = kind switch
        {
            PanKind.Uc => Math.Max(8, settings.ThreadsUc),
            PanKind.Aliyun => Math.Max(4, settings.ThreadsAliyun),
            PanKind.Xunlei => Math.Max(4, settings.ThreadsXunlei),
            _ => Math.Max(8, settings.ThreadsQuark),
        };
        long floor = kind switch
        {
            PanKind.Uc => 8L * 1024,
            PanKind.Aliyun => 8L * 1024,
            PanKind.Xunlei => 16L * 1024,
            _ => 16L * 1024,
        };
        var alloc = ThreadAllocator.Allocate(
            files.Select(f => f.Size).ToList(),
            cap, cap, ThreadAllocator.MinPerFile,
            Math.Max(1, settings.ConcurrentTasks));

        var accountTag = kind switch
        {
            PanKind.Aliyun => EmptyToDev(AccountStore.Get(PanKind.Aliyun)?.DeviceId),
            PanKind.Xunlei => EmptyToDev(AccountStore.Get(PanKind.Xunlei)?.DeviceId),
            PanKind.Uc => AccountStore.Fingerprint(cookie),
            _ => AccountStore.Fingerprint(cookie),
        };

        for (int i = 0; i < files.Count; i++)
        {
            var f = files[i];
            if (!byFid.TryGetValue(f.Fid, out var link)) continue;
            var destDir = Path.Combine(outDir, relDir ?? "");
            try { Directory.CreateDirectory(destDir); }
            catch (Exception ex) { LogStore.E("创建目录失败 " + destDir + ": " + ex.Message); continue; }
            var dest = PathUtil.UniquePath(
                Path.Combine(destDir, PathUtil.SanitizeFileName(f.Name)), taken);

            var captured = f;
            var job = new DownloadJob
            {
                Name = f.Name,
                Url = link.DownloadUrl,
                Dest = dest,
                Cookie = cookie,
                Referer = profile.Referer,
                UserAgent = profile.DownloadUserAgent,
                Origin = profile.Origin,
                UseOpenSsl = kind == PanKind.Uc,
                MaxParallelCount = cap,
                SlowFloorBps = floor,
                PanKind = (int)kind,
                StrictVerify = settings.StrictVerify,
                ExtraHeaders = extra,
                Threads = i < alloc.Length ? Math.Max(1, alloc[i]) : Math.Max(4, cap / 4),
                Md5 = link.Md5 ?? f.Md5,
                Sha1 = link.Sha1 ?? f.Sha1,
                Sha256 = link.Sha256 ?? f.Sha256,
                PartsRoot = null,
                SourceKey = SourceKey.Build(link.Size > 0 ? link.Size : f.Size, (int)kind, f.Fid),
                LinkRefresher = ct => RefreshLinkAsync(share, captured, parentFid, ct),
                ResumeCannotRefresh = true,
                Pending = new PendingInfo
                {
                    PwdId = share.ShareId,
                    Stoken = "",
                    Passcode = share.Passcode,
                    Fid = f.Fid,
                    Token = f.Token ?? "",
                    FromShare = true,
                    PanKind = (int)kind,
                    AccountTag = accountTag,
                    RelDir = relDir ?? "",
                    StartFid = share.StartFid,
                    ShareRelDir = relDir ?? "",
                    Dest = dest,
                    Size = link.Size > 0 ? link.Size : f.Size,
                    Md5 = link.Md5 ?? f.Md5,
                    Sha1 = link.Sha1 ?? f.Sha1,
                    Sha256 = link.Sha256 ?? f.Sha256,
                    ShareUrl = share.RawUrl,
                    SavedFid = "",
                },
            };
            jobs.Add(job);
        }
        return jobs;
    }

    static string EmptyToDev(string id) => string.IsNullOrEmpty(id) ? "" : "dev:" + id;

    static async Task<string> RefreshLinkAsync(PanShareRef share, PanFileEntry item, string parentFid, CancellationToken ct)
    {
        try
        {
            var one = new List<PanFileEntry>
            {
                new PanFileEntry { Fid = item.Fid, Name = item.Name, Token = item.Token ?? "" },
            };
            var fresh = await ShareService.LinksAsync(share, one, parentFid, ct).ConfigureAwait(false);
            var hit = fresh?.FirstOrDefault(l => !string.IsNullOrEmpty(l.DownloadUrl));
            if (hit != null) return hit.DownloadUrl;
        }
        catch (Exception ex)
        {
            LogStore.E("刷新直链失败: " + ex.Message);
        }
        return null;
    }

    public static string EffectiveOutDir()
    {
        var dir = (SettingsStore.Load().OutDir ?? "").Trim();
        if (dir.Length > 0) return dir;
        // 默认：公共下载目录/GeZi（无权限则退到应用外部私有目录）
        try
        {
            var pub = Android.OS.Environment.GetExternalStoragePublicDirectory(
                Android.OS.Environment.DirectoryDownloads);
            var target = Path.Combine(pub.AbsolutePath, "GeZi");
            Directory.CreateDirectory(target);
            return target;
        }
        catch
        {
            var fallback = Path.Combine(
                Android.App.Application.Context.GetExternalFilesDir(null).AbsolutePath, "Download");
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    public static List<TaskSnapshot> Snapshot() =>
        _tasks.Values.OrderByDescending(t => t.State == "Downloading" ? 1 : 0)
                     .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public static void Pause(string id)
    {
        if (_jobs.TryGetValue(id, out var j)) { try { j.PauseJob(); } catch { } }
    }

    public static void Resume(string id)
    {
        if (_jobs.TryGetValue(id, out var j)) { try { j.ResumeJob(); } catch { } }
    }

    public static void Cancel(string id)
    {
        if (_jobs.TryGetValue(id, out var j)) { try { j.CancelJob(); } catch { } }
    }

    public static void Remove(string id)
    {
        var st = _tasks.TryGetValue(id, out var snap) ? snap.State : null;
        if (st == "Downloading" || st == "Queued" || st == "Paused")
            throw new Exception("任务进行中，请先取消");
        _jobs.TryRemove(id, out _);
        _tasks.TryRemove(id, out _);
    }

    public static void Shutdown()
    {
        try { _cts.Cancel(); } catch { }
        try { _scheduler?.Dispose(); } catch { }
    }
}
