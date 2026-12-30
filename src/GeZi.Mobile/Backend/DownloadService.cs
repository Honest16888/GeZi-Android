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
    static CancellationTokenSource _cts = new();
    static int _seq;
    static readonly ConcurrentDictionary<string, SavedTask> _saved = new();
    static bool _restored;
    static long _lastSaveMs;

    static DownloadScheduler Scheduler
    {
        get
        {
            lock (_lock)
            {
                _scheduler ??= new DownloadScheduler(
                    Math.Max(1, SettingsStore.Load().ConcurrentTasks))
                {
                    Log = msg => LogStore.I(msg),
                };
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

        try
        {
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
                var p = j.Pending;
                _saved[j.Id] = new SavedTask
                {
                    Id = j.Id, Name = j.Name, Dest = j.Dest, State = "Queued",
                    Total = p?.Size ?? 0, Done = 0, PanKind = j.PanKind,
                    Kind = (int)share.Kind, ShareId = share.ShareId ?? "",
                    Passcode = share.Passcode ?? "", RawUrl = share.RawUrl ?? "",
                    StartFid = share.StartFid ?? "", RelDir = relDir ?? "",
                    ParentFid = parentFid ?? "",
                    Fid = p?.Fid ?? "", Token = p?.Token ?? "",
                    Size = p?.Size ?? 0, Md5 = p?.Md5, Sha1 = p?.Sha1, Sha256 = p?.Sha256,
                    SourceKey = j.SourceKey ?? "", Url = j.Url ?? "",
                    AccountTag = p?.AccountTag ?? "",
                };
            }
            Persist();

            _ = RunBatchAsync(jobs);
            return ok.Count;
        }
        catch (Exception ex)
        {
            RecordFailed(share, files, ex.Message);
            throw;
        }
    }

    /// <summary>取链失败也落一条 Failed 任务——让失败在任务表可见（#6）。
    /// 任务卡会显示红色错误行，可直接移除；仅内存快照，不进持久化恢复。</summary>
    static void RecordFailed(PanShareRef share, List<PanFileEntry> files, string error)
    {
        try
        {
            var id = "f" + Interlocked.Increment(ref _seq) + "-" + DateTime.UtcNow.Ticks;
            var name = files == null || files.Count == 0 ? "未知文件"
                     : files.Count == 1 ? files[0].Name
                     : files[0].Name + " 等" + files.Count + "个文件";
            _tasks[id] = new TaskSnapshot
            {
                Id = id, Name = name, State = "Failed", Error = error,
                PanKind = (int)share.Kind,
                Total = files == null ? 0 : files.Sum(f => f.Size),
            };
        }
        catch { }
    }

    static Task RunBatchAsync(List<DownloadJob> jobs) => Task.Run(async () =>
    {
        var active = jobs.Where(j => !j.Cancel.IsCancellationRequested).ToList();
        if (active.Count == 0) return;
        try
        {
            var progress = new InlineProgress(OnJobUpdate);
            await Scheduler.RunAllAsync(active, progress, _cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogStore.E("批次执行失败: " + ex.Message);
        }
    });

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
        if (snap.State == "Cancelled" && u.State != JobState.Cancelled) return;
        if (snap.State == "Cancelling" && u.State != JobState.Cancelled && u.State != JobState.Failed) return;
        // 已暂停：引擎暂停后不会再报状态帧，残留/在途的 Downloading 帧也不能把状态翻回去。
        if (snap.State == "Paused" && u.State == JobState.Downloading) return;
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

        // 同步进持久化记录:终态立即落盘,进行中 3 秒节流
        if (_saved.TryGetValue(u.Job.Id, out var sv))
        {
            sv.State = snap.State; sv.Done = snap.Done; sv.Total = snap.Total; sv.Error = snap.Error;
            bool terminal = u.State == JobState.Completed || u.State == JobState.Failed || u.State == JobState.Cancelled;
            if (terminal || Environment.TickCount64 - _lastSaveMs > 3000) Persist();
        }
    }

    static void Persist()
    {
        _lastSaveMs = Environment.TickCount64;
        try { TaskStore.Save(_saved.Values.ToList()); }
        catch (Exception ex) { LogStore.E("保存任务失败: " + ex.Message); }
    }

    static PanClientProfile.Profile BaiduProfile() => new PanClientProfile.Profile
    {
        Kind = ExtraPan.Baidu,
        ApiUserAgent = ExtraPan.Ua,
        DownloadUserAgent = ExtraPan.Ua,
        Referer = "https://pan.baidu.com/",
        Origin = "https://pan.baidu.com",
        Query = new Dictionary<string, string>(),
        CommonHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
        ForbiddenHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        UseOpenSsl = false,
    };

    static List<DownloadJob> BuildJobs(PanShareRef share, List<PanFileEntry> files,
        Dictionary<string, DownloadLink> byFid, string relDir, string parentFid)
    {
        var settings = SettingsStore.Load();
        var kind = share.Kind;
        var profile = kind == ExtraPan.Baidu ? BaiduProfile() : PanClientProfile.For(kind);
        var outDir = EffectiveOutDir();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var jobs = new List<DownloadJob>();

        // 各家下载 Cookie：阿里/迅雷直链是 OSS 预签名，带 Cookie 反而可能被判非法请求
        string cookie = kind switch
        {
            PanKind.Aliyun => "",
            PanKind.Xunlei => "",
            PanKind.Uc => AccountStore.Get(PanKind.Uc)?.UcCookie ?? "",
            ExtraPan.Baidu => AccountStore.Get(ExtraPan.Baidu)?.BaiduCookie ?? "",
            PanKind.Pan115 => AccountStore.Get(PanKind.Pan115)?.Pan115Cookie ?? "",
            _ => AccountStore.Get(PanKind.Quark)?.QuarkCookie ?? "",
        };
        var extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (kind != ExtraPan.Baidu) PanClientProfile.ApplyHeaders(kind, extra);
        extra.Remove("Cookie");

        int cap = kind switch
        {
            PanKind.Uc => Math.Max(8, settings.ThreadsUc),
            PanKind.Aliyun => Math.Max(4, settings.ThreadsAliyun),
            PanKind.Xunlei => Math.Max(4, settings.ThreadsXunlei),
            ExtraPan.Baidu => Math.Max(4, settings.ThreadsBaidu),
            PanKind.Pan115 => Math.Max(4, settings.Threads115),
            _ => Math.Max(8, settings.ThreadsQuark),
        };
        long floor = kind switch
        {
            PanKind.Uc => 8L * 1024,
            PanKind.Aliyun => 8L * 1024,
            PanKind.Xunlei => 16L * 1024,
            ExtraPan.Baidu => 16L * 1024,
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
                CookieProvider = () => LiveCookie(share.Kind),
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

    /// <summary>按存档上下文重建下载任务 —— Dest 必须原样复用(路径即续传键)。</summary>
    static DownloadJob BuildResumeJob(SavedTask r, DownloadLink link, PanShareRef share, PanFileEntry f)
    {
        var settings = SettingsStore.Load();
        var kind = (PanKind)r.Kind;
        var profile = kind == ExtraPan.Baidu ? BaiduProfile() : PanClientProfile.For(kind);
        string cookie = kind switch
        {
            PanKind.Aliyun => "",
            PanKind.Xunlei => "",
            PanKind.Uc => AccountStore.Get(PanKind.Uc)?.UcCookie ?? "",
            ExtraPan.Baidu => AccountStore.Get(ExtraPan.Baidu)?.BaiduCookie ?? "",
            PanKind.Pan115 => AccountStore.Get(PanKind.Pan115)?.Pan115Cookie ?? "",
            _ => AccountStore.Get(PanKind.Quark)?.QuarkCookie ?? "",
        };
        var extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (kind != ExtraPan.Baidu) PanClientProfile.ApplyHeaders(kind, extra);
        extra.Remove("Cookie");
        int cap = kind switch
        {
            PanKind.Uc => Math.Max(8, settings.ThreadsUc),
            PanKind.Aliyun => Math.Max(4, settings.ThreadsAliyun),
            PanKind.Xunlei => Math.Max(4, settings.ThreadsXunlei),
            ExtraPan.Baidu => Math.Max(4, settings.ThreadsBaidu),
            PanKind.Pan115 => Math.Max(4, settings.Threads115),
            _ => Math.Max(8, settings.ThreadsQuark),
        };
        long floor = kind switch
        {
            PanKind.Uc => 8L * 1024,
            PanKind.Aliyun => 8L * 1024,
            PanKind.Xunlei => 16L * 1024,
            ExtraPan.Baidu => 16L * 1024,
            _ => 16L * 1024,
        };
        var captured = f;
        var parentFid = r.ParentFid;
        return new DownloadJob
        {
            Id = r.Id,          // 保留原 id:进度回调按 Job.Id 回填快照,换了 id 会多出一条幽灵任务
            Name = r.Name,
            Url = link.DownloadUrl,
            Dest = r.Dest,
            Cookie = cookie,
            CookieProvider = () => LiveCookie(share.Kind),
            Referer = profile.Referer,
            UserAgent = profile.DownloadUserAgent,
            Origin = profile.Origin,
            UseOpenSsl = kind == PanKind.Uc,
            MaxParallelCount = cap,
            SlowFloorBps = floor,
            PanKind = (int)kind,
            StrictVerify = settings.StrictVerify,
            ExtraHeaders = extra,
            Threads = cap,
            Md5 = !string.IsNullOrEmpty(r.Md5) ? r.Md5 : link.Md5,
            Sha1 = !string.IsNullOrEmpty(r.Sha1) ? r.Sha1 : link.Sha1,
            Sha256 = !string.IsNullOrEmpty(r.Sha256) ? r.Sha256 : link.Sha256,
            PartsRoot = null,
            SourceKey = r.SourceKey,
            LinkRefresher = ct => RefreshLinkAsync(share, captured, parentFid, ct),
            ResumeCannotRefresh = true,
            Pending = new PendingInfo
            {
                PwdId = r.ShareId, Stoken = "", Passcode = r.Passcode,
                Fid = r.Fid, Token = r.Token,
                FromShare = true, PanKind = (int)kind, AccountTag = r.AccountTag,
                RelDir = r.RelDir, StartFid = r.StartFid, ShareRelDir = r.RelDir,
                Dest = r.Dest,
                Size = r.Size > 0 ? r.Size : (link.Size > 0 ? link.Size : f.Size),
                Md5 = r.Md5, Sha1 = r.Sha1, Sha256 = r.Sha256,
                ShareUrl = r.RawUrl, SavedFid = "",
            },
        };
    }

    static string EmptyToDev(string id) => string.IsNullOrEmpty(id) ? "" : "dev:" + id;

    /// <summary>引擎重试/内部刷新时实时取账号最新 Cookie（旋转后立即生效）。</summary>
    static string LiveCookie(PanKind k)
    {
        try
        {
            var r = AccountStore.Get(k);
            if (r == null) return null;
            if (k == PanKind.Quark) return r.QuarkCookie;
            if (k == PanKind.Uc) return r.UcCookie;
            return null;
        }
        catch { return null; }
    }

    static async Task<string> RefreshLinkAsync(PanShareRef share, PanFileEntry item, string parentFid, CancellationToken ct)
    {
        try
        {
            var one = new List<PanFileEntry>
            {
                new PanFileEntry { Fid = item.Fid, Name = item.Name, Token = item.Token ?? "" },
            };
            var fresh = await ShareService.LinksAsync(share, one, parentFid, ct).WaitAsync(ct).ConfigureAwait(false);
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
#if ANDROID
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
#else
        return Platform.DefaultOutDir;
#endif
    }

    public static List<TaskSnapshot> Snapshot() =>
        _tasks.Values.OrderByDescending(t => t.State == "Downloading" ? 1 : 0)
                     .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>启动时恢复:未完成任务重建成「已暂停」,等用户点继续(不自动跑)。</summary>
    public static void Restore()
    {
        if (_restored) return;
        _restored = true;
        var recs = TaskStore.Load();
        if (recs.Count == 0) return;
        int live = 0;
        foreach (var r in recs)
        {
            if (string.IsNullOrEmpty(r?.Id)) continue;
            _saved[r.Id] = r;
            bool unfinished = r.State == "Queued" || r.State == "Downloading" || r.State == "Paused";
            if (!unfinished) continue;
            _tasks[r.Id] = new TaskSnapshot
            {
                Id = r.Id, Name = r.Name, Dest = r.Dest, State = "Paused",
                Total = r.Total > 0 ? r.Total : r.Size, Done = r.Done,
                PanKind = r.PanKind, Error = "",
            };
            live++;
        }
        if (live > 0) LogStore.I("已恢复 " + live + " 个未完成任务(点「继续」断点续传)");
    }

    /// <summary>暂停：引擎 PauseToken 挂起分片读取（真正停止传输），并立刻把内存快照切到 Paused。
    /// 引擎暂停期间不再上报状态帧（只在恢复后继续报 Downloading），所以状态必须由这里落，
    /// 否则 /api/tasks 一直返回 Downloading，UI 表现为点了暂停没反应、按钮不变成「继续」。</summary>
    public static void Pause(string id)
    {
        if (_jobs.TryGetValue(id, out var j)) { try { j.PauseJob(); } catch { } }
        TaskSnapshot snap = null;
        _tasks.TryGetValue(id, out snap);
        if (snap != null && (snap.State == "Downloading" || snap.State == "Queued"))
        {
            snap.State = "Paused";
            snap.Speed = 0;
        }
        if (_saved.TryGetValue(id, out var sv) && (sv.State == "Downloading" || sv.State == "Queued" || sv.State == "Paused"))
        {
            sv.State = "Paused";
            if (snap != null) sv.Done = snap.Done;
            Persist();
        }
    }

    /// <summary>继续：先把快照切回 Downloading（不必等引擎下一帧），再唤醒 PauseToken。
    /// 没有存活 job 的(重启后恢复的)任务走 ResumeRestoredAsync 重建。</summary>
    public static void Resume(string id)
    {
        if (_jobs.TryGetValue(id, out var j))
        {
            if (_tasks.TryGetValue(id, out var snap) && snap.State == "Paused")
            {
                snap.State = "Downloading";
                snap.Error = "";
                if (_saved.TryGetValue(id, out var sv) && sv.State == "Paused")
                {
                    sv.State = "Downloading";
                    Persist();
                }
            }
            try { j.ResumeJob(); } catch { }
            return;
        }
        if (_saved.TryGetValue(id, out var rec) && rec != null)
            _ = ResumeRestoredAsync(id, rec);
    }

    /// <summary>续传恢复的任务:重取直链 → 用原 Dest 重建任务(同路径命中 .geziresume 接续)。</summary>
    static async Task ResumeRestoredAsync(string id, SavedTask r)
    {
        var snap = _tasks.GetOrAdd(id, _ => new TaskSnapshot { Id = id, Name = r.Name, Dest = r.Dest });
        snap.State = "Queued";
        snap.Error = "";
        try
        {
            var share = new PanShareRef
            {
                Kind = (PanKind)r.Kind,
                ShareId = r.ShareId,
                Passcode = r.Passcode,
                RawUrl = r.RawUrl,
                StartFid = r.StartFid,
            };
            var file = new PanFileEntry { Fid = r.Fid, Name = r.Name, Token = r.Token, Size = r.Size };
            DownloadLink link = null;
            try
            {
                var links = await ShareService.LinksAsync(
                    share, new List<PanFileEntry> { file }, r.ParentFid, default).ConfigureAwait(false);
                link = links == null ? null : links.FirstOrDefault(l => !string.IsNullOrEmpty(l.DownloadUrl));
            }
            catch (Exception ex)
            {
                // 重取链失败(分享失效/免转存游客链没有重取凭证)→ 兜底用存档直链,过期由引擎报错
                LogStore.I("续传重取链失败,尝试存档直链: " + ex.Message);
            }
            if (link == null && !string.IsNullOrEmpty(r.Url))
                link = new DownloadLink { Fid = r.Fid, DownloadUrl = r.Url, Size = r.Size, Md5 = r.Md5, Sha1 = r.Sha1, Sha256 = r.Sha256 };
            if (link == null || string.IsNullOrEmpty(link.DownloadUrl))
                throw new Exception("分享直链已失效,请重新解析后再下载");

            var job = BuildResumeJob(r, link, share, file);
            _jobs[id] = job;
            _tasks[id] = snap;
            Persist();
            _ = RunBatchAsync(new List<DownloadJob> { job });
        }
        catch (Exception ex)
        {
            LogStore.E("续传失败 " + r.Name + ": " + ex.Message);
            snap.State = "Failed";
            snap.Error = ex.Message;
            Persist();
        }
    }

    public static void Cancel(string id)
    {
        if (_tasks.TryGetValue(id, out var st))
        {
            st.Speed = 0;
            if (st.State == "Queued" || st.State == "Paused")
                st.State = "Cancelled";
            else if (st.State == "Downloading")
                st.State = "Cancelling";
        }
        if (_jobs.TryGetValue(id, out var j))
        {
            try { j.CancelJob(); } catch { }
            try { j.ResumeJob(); } catch { }
        }
        if (_saved.TryGetValue(id, out var sv)) { sv.State = "Cancelled"; Persist(); }
    }

    public static void Remove(string id)
    {
        var st = _tasks.TryGetValue(id, out var snap) ? snap.State : null;
        if (st == "Downloading" || st == "Queued" || st == "Paused")
            throw new Exception("任务进行中，请先取消");
        if (st != "Completed" && snap != null) CleanupTaskFiles(snap.Dest);
        _jobs.TryRemove(id, out _);
        _tasks.TryRemove(id, out _);
        if (_saved.TryRemove(id, out _)) Persist();
    }

    /// <summary>清理未完成任务残留：目标半成品、.geziresume/.qparts/.qmeta/.tmp/.downloading 等附属文件，
    /// 以及下载根下的空子目录（绝不删除下载根本身，不影响已完成任务的成品文件）。</summary>
    static void CleanupTaskFiles(string dest)
    {
        try
        {
            if (string.IsNullOrEmpty(dest)) return;
            var root = EffectiveOutDir();
            try
            {
                foreach (var p in PartsPaths.EnumeratePartialPaths(dest, new[] { root }))
                {
                    try { if (File.Exists(p)) File.Delete(p); } catch { }
                }
            }
            catch { }
            var dir = Path.GetDirectoryName(dest) ?? "";
            var baseName = Path.GetFileName(dest);
            if (dir.Length > 0 && baseName.Length > 0 && Directory.Exists(dir))
            {
                foreach (var f in Directory.GetFiles(dir, baseName + "*"))
                {
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    if (f == dest || ext == ".geziresume" || ext == ".qparts" || ext == ".qmeta"
                        || ext == ".tmp" || ext == ".downloading" || ext.Contains(".gezi-deleting"))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
            }
            var cur = dir;
            while (!string.IsNullOrEmpty(cur) && cur.Length > root.Length
                   && cur.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    if (Directory.Exists(cur) && Directory.GetFileSystemEntries(cur).Length == 0)
                    {
                        Directory.Delete(cur);
                        cur = Path.GetDirectoryName(cur);
                        continue;
                    }
                }
                catch { }
                break;
            }
        }
        catch (Exception ex) { LogStore.E("清理任务残留失败: " + ex.Message); }
    }

    /// <summary>供流媒体端点取目标路径(边下边播)。</summary>
    public static string GetDest(string id) =>
        _tasks.TryGetValue(id, out var s) ? s.Dest : null;

    /// <summary>任务总大小(流端点算 Content-Range 用)。</summary>
    public static long GetTotal(string id) =>
        _tasks.TryGetValue(id, out var s) ? (s.Total > 0 ? s.Total : s.Size) : 0;

    /// <summary>任务是否还在跑(流端点判断要不要等文件长出来)。</summary>
    public static bool IsActive(string id) =>
        _tasks.TryGetValue(id, out var s) && (s.State == "Downloading" || s.State == "Queued");

    /// <summary>播放优先窗:把播放位置附近的分片提前。off&lt;0 表示清除。</summary>
    public static bool SetPlaybackPriority(string id, long off)
    {
        if (!_tasks.TryGetValue(id, out var s) || string.IsNullOrEmpty(s.Dest)) return false;
        try
        {
            if (off < 0) { Scheduler.ClearPlaybackPriority(s.Dest); return true; }
            return Scheduler.SetPlaybackPriority(s.Dest, off, 16L * 1024 * 1024);
        }
        catch (Exception ex) { LogStore.E("设置播放优先窗失败: " + ex.Message); return false; }
    }

    public static void Shutdown()
    {
        Persist();
        try { _cts.Cancel(); } catch { }
        try { _scheduler?.Dispose(); } catch { }
    }
}
