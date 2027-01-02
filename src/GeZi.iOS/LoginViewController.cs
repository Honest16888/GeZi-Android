using System.Text.RegularExpressions;
using CoreGraphics;
using Foundation;
using GeZi.Core.Api;
using GeZi.Mobile.Backend;
using UIKit;
using WebKit;

namespace GeZi.Mobile;

/// <summary>
/// iOS 内嵌 WKWebView 登录页：支持全六网盘（夸克 / UC / 阿里云盘 / 迅雷 / 百度 / 115）。
/// 共享 WKWebsiteDataStore.DefaultDataStore，登录后 Cookie 自动同步到隐藏浏览器通道 QuarkWv / PanWv。
/// </summary>
public sealed class LoginViewController : UIViewController
{
    readonly PanKind _kind;
    readonly Action _onDismissed;
    WKWebView _web;
    UILabel _hint;
    NSTimer _autoTimer;
    int _openTries;
    int _pickTries;
    bool _picked;
    bool _baiduProbePending;
    bool _disposed;

    const string DesktopUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";

    public LoginViewController(PanKind kind, Action onDismissed)
    {
        _kind = kind;
        _onDismissed = onDismissed;
    }

    static string LoginUrl(PanKind k) => k switch
    {
        PanKind.Uc => "https://drive.uc.cn/",
        PanKind.Aliyun => "https://www.alipan.com/drive",
        PanKind.Xunlei => "https://pan.xunlei.com/",
        PanKind.Pan115 => "https://115.com/",
        ExtraPan.Baidu => "https://pan.baidu.com/",
        _ => "https://pan.quark.cn/",
    };

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View.BackgroundColor = UIColor.SystemBackground;

        Title = "登录 " + ShareService.DisplayName(_kind);
        NavigationItem.LeftBarButtonItem = new UIBarButtonItem("返回", UIBarButtonItemStyle.Plain, (_, _) => OnBackTap());
        NavigationItem.RightBarButtonItem = new UIBarButtonItem("完成登录", UIBarButtonItemStyle.Done, (_, _) => _ = FinishLoginAsync());

        // 顶部状态提示条（点击可重试夸克/UC 自动定位登录框）
        var hintWrap = new UIView
        {
            BackgroundColor = UIColor.SecondarySystemBackground,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        _hint = new UILabel
        {
            Text = ShareService.DisplayName(_kind) + " 登录中…",
            Font = UIFont.SystemFontOfSize(13),
            TextColor = UIColor.SecondaryLabel,
            Lines = 2,
            LineBreakMode = UILineBreakMode.TailTruncation,
            UserInteractionEnabled = true,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        hintWrap.AddSubview(_hint);
        hintWrap.AddGestureRecognizer(new UITapGestureRecognizer(() => RestartAutoLogin()));

        var cfg = new WKWebViewConfiguration
        {
            WebsiteDataStore = WKWebsiteDataStore.DefaultDataStore,
            AllowsInlineMediaPlayback = true,
        };
        bool useDesktop = _kind == PanKind.Quark || _kind == PanKind.Uc || _kind == PanKind.Pan115;
        if (useDesktop)
            cfg.DefaultWebpagePreferences.PreferredContentMode = WKContentMode.Desktop;

        _web = new WKWebView(CGRect.Empty, cfg)
        {
            TranslatesAutoresizingMaskIntoConstraints = false,
            NavigationDelegate = new LoginNavDelegate(this),
            UIDelegate = new LoginUiDelegate(this),
        };
        if (useDesktop)
            _web.CustomUserAgent = DesktopUa;

        View.AddSubview(hintWrap);
        View.AddSubview(_web);

        var safe = View.SafeAreaLayoutGuide;
        NSLayoutConstraint.ActivateConstraints(new[]
        {
            hintWrap.TopAnchor.ConstraintEqualTo(safe.TopAnchor),
            hintWrap.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            hintWrap.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),

            _hint.TopAnchor.ConstraintEqualTo(hintWrap.TopAnchor, 8),
            _hint.BottomAnchor.ConstraintEqualTo(hintWrap.BottomAnchor, -8),
            _hint.LeadingAnchor.ConstraintEqualTo(hintWrap.LeadingAnchor, 14),
            _hint.TrailingAnchor.ConstraintEqualTo(hintWrap.TrailingAnchor, -14),

            _web.TopAnchor.ConstraintEqualTo(hintWrap.BottomAnchor),
            _web.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            _web.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            _web.BottomAnchor.ConstraintEqualTo(View.BottomAnchor),
        });

        _web.LoadRequest(new NSUrlRequest(new NSUrl(LoginUrl(_kind))));
        StartAutoLogin();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        if (IsBeingDismissed || (NavigationController != null && NavigationController.IsBeingDismissed))
        {
            StopAutoTimer();
            _onDismissed?.Invoke();
        }
    }

    void OnBackTap()
    {
        if (_web != null && _web.CanGoBack) _web.GoBack();
        else CloseModal();
    }

    void CloseModal()
    {
        StopAutoTimer();
        DismissViewController(true, () => _onDismissed?.Invoke());
    }

    void SetHint(string text)
    {
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            if (_hint != null) _hint.Text = text ?? "";
        });
    }

    void ShowToastAndMaybeClose(string msg, bool closeAfter)
    {
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            SetHint(msg);
            var ac = UIAlertController.Create(ShareService.DisplayName(_kind), msg, UIAlertControllerStyle.Alert);
            ac.AddAction(UIAlertAction.Create("好", UIAlertActionStyle.Default, _ =>
            {
                if (closeAfter) CloseModal();
            }));
            PresentViewController(ac, true, null);
        });
    }

    void StopAutoTimer()
    {
        _autoTimer?.Invalidate();
        _autoTimer?.Dispose();
        _autoTimer = null;
    }

    void ScheduleOnce(double seconds, Action action)
    {
        StopAutoTimer();
        if (_disposed) return;
        _autoTimer = NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(seconds), _ =>
        {
            if (!_disposed) action();
        });
    }

    void OnPageLanded(string url)
    {
        LogStore.I("PAGE: " + url);
        if (_baiduProbePending && url != null && url.StartsWith("https://pan.baidu.com/disk/", StringComparison.Ordinal))
        {
            _baiduProbePending = false;
            _ = RunBaiduProbeAsync();
            return;
        }
        if (url != null && (url.Contains("/list") || url.Contains("#/list")))
        {
            SetHint("已登录，点右上角「完成登录」");
            StopAutoTimer();
            return;
        }
        if (!_picked) SetHint(ShareService.DisplayName(_kind) + " 已加载，登录后点右上角「完成登录」");
        if (_kind == PanKind.Quark || _kind == PanKind.Uc) RestartAutoLogin();
    }

    void StartAutoLogin()
    {
        if (_kind != PanKind.Quark && _kind != PanKind.Uc) return;
        _openTries = 0;
        _pickTries = 0;
        ScheduleOnce(1.5, TryOpenLogin);
    }

    void RestartAutoLogin()
    {
        if (_kind != PanKind.Quark && _kind != PanKind.Uc) return;
        if (_picked) return;
        StartAutoLogin();
    }

    void TryOpenLogin()
    {
        if (_web == null) return;
        var u = _web.Url?.AbsoluteString ?? "";
        if (u.Contains("/list") || u.Contains("#/list"))
        {
            SetHint("已登录，点右上角「完成登录」");
            return;
        }
        EvalAsync(JsOpenLogin).ContinueWith(t =>
        {
            var r = t.IsCompletedSuccessfully ? t.Result : "";
            NSRunLoop.Main.BeginInvokeOnMainThread(() =>
            {
                LogStore.I("DIAG open: " + r);
                if (r.StartsWith("ok", StringComparison.Ordinal))
                {
                    SetHint("登录框打开中…");
                    ScheduleOnce(1.8, TryPickPhone);
                }
                else if (++_openTries < 20)
                {
                    SetHint("查找登录入口…(" + _openTries + ")");
                    ScheduleOnce(1.4, TryOpenLogin);
                }
                else
                {
                    SetHint("未找到登录按钮：手动点页面「登录」，再点这里重试");
                    ScheduleOnce(0.6, TryPickPhone);
                }
            });
        });
    }

    void TryPickPhone()
    {
        if (_web == null) return;
        EvalAsync(JsPickPhone).ContinueWith(t =>
        {
            var r = t.IsCompletedSuccessfully ? t.Result : "";
            NSRunLoop.Main.BeginInvokeOnMainThread(() =>
            {
                LogStore.I("DIAG pick: " + r);
                if (r.StartsWith("ok", StringComparison.Ordinal))
                {
                    _picked = true;
                    SetHint("已切换到手机号+验证码登录，请输入手机号");
                }
                else if (r.StartsWith("more", StringComparison.Ordinal))
                {
                    SetHint("已展开更多方式，继续找手机登录…");
                    ScheduleOnce(1.4, TryPickPhone);
                }
                else if (++_pickTries < 6)
                {
                    ScheduleOnce(1.3, TryPickPhone);
                }
                else
                {
                    SetHint("登录框已开：请手动点「手机登录」标签");
                }
            });
        });
    }

    Task<string> EvalAsync(string js)
    {
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            if (_web == null) { tcs.TrySetResult(""); return; }
            _web.EvaluateJavaScript(js, (res, err) =>
            {
                if (err != null) { tcs.TrySetResult(""); return; }
                tcs.TrySetResult(QuarkWv.JsObjToString(res));
            });
        });
        return tcs.Task;
    }

    static async Task<string> GetCookiesForHostsAsync(params string[] hosts)
    {
        var tcs = new TaskCompletionSource<NSHttpCookie[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            WKWebsiteDataStore.DefaultDataStore.HttpCookieStore.GetAllCookies(cookies =>
            {
                tcs.TrySetResult(cookies ?? Array.Empty<NSHttpCookie>());
            });
        });
        var all = await tcs.Task.ConfigureAwait(false);
        var byName = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in all)
        {
            var dom = (c.Domain ?? "").Trim().TrimStart('.').ToLowerInvariant();
            if (dom.Length == 0) continue;
            bool match = false;
            foreach (var h in hosts)
            {
                if (string.IsNullOrEmpty(h)) continue;
                var hl = h.ToLowerInvariant();
                if (hl == dom || hl.EndsWith("." + dom, StringComparison.Ordinal)) { match = true; break; }
            }
            if (!match) continue;
            var name = c.Name ?? "";
            if (name.Length > 0) byName[name] = c.Value ?? "";
        }
        return string.Join("; ", byName.Select(kv => kv.Key + "=" + kv.Value));
    }

    async Task FinishLoginAsync()
    {
        try
        {
            var curUrl = _web?.Url?.AbsoluteString ?? "";
            var curHost = _web?.Url?.Host ?? "";
            switch (_kind)
            {
                case PanKind.Quark:
                case PanKind.Uc:
                {
                    var mainHost = _kind == PanKind.Quark ? "pan.quark.cn" : "drive.uc.cn";
                    var ck = await GetCookiesForHostsAsync(curHost, mainHost);
                    if (!ck.Contains("__pus=") || !ck.Contains("__puus="))
                    {
                        SetHint("未读到 __pus/__puus，请确认已在页面完成登录");
                        return;
                    }
                    var rec = AccountStore.Get(_kind) ?? new AccountRecord();
                    if (_kind == PanKind.Quark) rec.QuarkCookie = ck; else rec.UcCookie = ck;
                    rec.Name = "";
                    AccountStore.Save(_kind, rec);
                    ValidateAndFinish("Cookie 已保存，校验中…", curUrl);
                    return;
                }
                case ExtraPan.Baidu:
                {
                    if (!curUrl.StartsWith("https://pan.baidu.com/disk/", StringComparison.Ordinal))
                    {
                        _baiduProbePending = true;
                        SetHint("正在进入网盘首页…");
                        _web?.LoadRequest(new NSUrlRequest(new NSUrl("https://pan.baidu.com/disk/main")));
                        return;
                    }
                    await RunBaiduProbeAsync();
                    return;
                }
                case PanKind.Pan115:
                {
                    var ck115 = await GetCookiesForHostsAsync(curHost, "115.com", "webapi.115.com");
                    if (ck115.IndexOf("UID=", StringComparison.Ordinal) < 0)
                    {
                        SetHint("未检测到登录态（Cookie 缺 UID），请完成登录后重试");
                        return;
                    }
                    var rec115 = AccountStore.Get(PanKind.Pan115) ?? new AccountRecord();
                    rec115.Pan115Cookie = ck115;
                    AccountStore.Save(PanKind.Pan115, rec115);
                    ValidateAndFinish("Cookie 已保存，校验中…", curUrl);
                    return;
                }
                case PanKind.Aliyun:
                {
                    var token = await EvalAsync(AliyunScript);
                    if (string.IsNullOrEmpty(token))
                    {
                        SetHint("未读到令牌，请确认已登录");
                        return;
                    }
                    var rec = AccountStore.Get(PanKind.Aliyun) ?? new AccountRecord();
                    if (token.StartsWith("rt:", StringComparison.Ordinal)) rec.RefreshToken = token[3..];
                    else if (token.StartsWith("at:", StringComparison.Ordinal)) rec.AccessToken = token[3..];
                    else rec.RefreshToken = token;
                    rec.Name = "";
                    AccountStore.Save(PanKind.Aliyun, rec);
                    ValidateAndFinish("令牌已保存，校验中…", curUrl);
                    return;
                }
                case PanKind.Xunlei:
                {
                    var token = await EvalAsync(XunleiScript);
                    if (string.IsNullOrEmpty(token))
                    {
                        SetHint("未读到 pan_token，请确认已登录");
                        return;
                    }
                    var parts = token.Split(new[] { "|||" }, StringSplitOptions.None);
                    var pt = (parts[0] ?? "").Trim();
                    var dev = parts.Length > 1 ? (parts[1] ?? "").Trim() : "";
                    var cap = parts.Length > 2 ? (parts[2] ?? "").Trim() : "";
                    LogStore.I("Xunlei capture: token=" + (pt.Length > 0 ? pt.Length.ToString() : "none")
                        + " dev=" + (dev.Length > 0 ? dev.Length.ToString() : "none")
                        + " cap=" + (cap.Length > 0 ? cap.Length.ToString() : "none"));
                    if (pt.Length == 0)
                    {
                        SetHint("未读到 pan_token，请确认已登录");
                        return;
                    }
                    var rec = AccountStore.Get(PanKind.Xunlei) ?? new AccountRecord();
                    rec.PanToken = pt;
                    if (dev.Length > 0) rec.DeviceId = dev;
                    if (cap.Length > 0) rec.CaptchaToken = cap;
                    rec.Name = "";
                    AccountStore.Save(PanKind.Xunlei, rec);
                    ValidateAndFinish("pan_token + 设备号" + (cap.Length > 0 ? " + 验证令牌" : "") + "已保存，校验中…", curUrl);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            SetHint("保存失败: " + ex.Message);
        }
    }

    async Task RunBaiduProbeAsync()
    {
        var curHost = _web?.Url?.Host ?? "";
        var ck = await GetCookiesForHostsAsync(curHost, "pan.baidu.com", "baidu.com");
        var bi = ck.IndexOf("BDUSS=", StringComparison.Ordinal);
        var bv = bi >= 0 ? ck.Substring(bi + 6) : "";
        var bj = bv.IndexOf(';');
        if (bj >= 0) bv = bv.Substring(0, bj);
        if (bv.Trim().Length < 10)
        {
            SetHint("未读到有效 BDUSS，请先在页面完成登录");
            return;
        }
        var ua = await EvalAsync("navigator.userAgent");
        SetHint("页面内校验中…");
        await EvalAsync(BaiduProbePhase1Js);
        string raw = "PENDING";
        for (int tries = 0; tries < 8; tries++)
        {
            raw = await EvalAsync(BaiduProbePhase2Js);
            if (raw != "PENDING") break;
            await Task.Delay(1500);
        }
        try
        {
            var token = "";
            var errno = -999;
            var s = raw ?? "";
            if (s.Length == 0 || s == "null" || s == "undefined" || s == "PENDING")
            {
                errno = -998;
            }
            else if (s.Contains("||"))
            {
                var parts = s.Split(new[] { "||" }, StringSplitOptions.None);
                token = parts[0];
                for (int i = 1; i < parts.Length; i++)
                {
                    var em = Regex.Match(parts[i], @"""errno""\s*:\s*(-?\d+)");
                    if (em.Success) { errno = int.Parse(em.Groups[1].Value); break; }
                }
                if (errno == -999 && parts.Length > 1 && parts[1].TrimStart().StartsWith("<")) errno = -996;
            }
            else
            {
                var bar = s.IndexOf('|');
                if (bar >= 0)
                {
                    if (bar > 0) token = s.Substring(0, bar);
                    s = s.Substring(bar + 1);
                }
                if (s.StartsWith("REJECT:", StringComparison.Ordinal)) errno = -997;
                else if (s.Length == 0 || s.StartsWith("<")) errno = -996;
                else
                {
                    var em = Regex.Match(s, @"""errno""\s*:\s*(-?\d+)");
                    if (em.Success) errno = int.Parse(em.Groups[1].Value);
                }
            }
            var rawHead = (raw ?? "null").Replace("\r", " ").Replace("\n", " ");
            if (rawHead.Length > 300) rawHead = rawHead.Substring(0, 300);
            LogStore.I("百度页面内校验 errno=" + errno + " tok=" + token.Length + " raw=" + rawHead);
            var rec = AccountStore.Get(ExtraPan.Baidu) ?? new AccountRecord();
            rec.BaiduCookie = ck;
            rec.BaiduUa = ua ?? "";
            if (token.Length > 0) rec.BaiduToken = token;
            rec.Name = "";
            AccountStore.Save(ExtraPan.Baidu, rec);
            if (errno == 0)
            {
                AccountStore.MarkAlive(ExtraPan.Baidu);
                ShowToastAndMaybeClose("登录成功", true);
            }
            else
            {
                string why = errno switch
                {
                    -998 => "页面无响应",
                    -997 => "接口被拒绝(会话未生效)",
                    -996 => "返回了登录页(会话未生效)",
                    -6 => "会话未登录(Cookie无效或过期)",
                    _ => "errno " + errno,
                };
                ShowToastAndMaybeClose("页面内校验失败：" + why + "，已保存 Cookie；请重新登录，或稍后到设置→运行日志查看详情", true);
            }
        }
        catch (Exception ex)
        {
            SetHint("校验异常：" + ex.Message);
        }
    }

    void ValidateAndFinish(string hint, string pageUrl)
    {
        SetHint(hint);
        Task.Run(async () =>
        {
            string msg = "";
            try
            {
                bool ok = false;
                string nick = "";
                if (_kind == PanKind.Quark)
                {
                    var bnick = await ShareService.QuarkBrowserValidateAsync(8000).ConfigureAwait(false);
                    if (!string.IsNullOrEmpty(bnick)) { ok = true; nick = bnick; }
                    else if (pageUrl.Contains("/list") || pageUrl.Contains("/drive"))
                    {
                        LogStore.I("校验结果[夸克网盘]: 浏览器通道未返回，但页面已在网盘内(" + pageUrl + ")，按登录成功处理");
                        ok = true; nick = "已登录用户";
                    }
                    else
                    {
                        msg = "校验失败：夸克浏览器通道未确认登录态（页面未进入网盘），请确认页面已进入网盘后重试";
                    }
                }
                else
                {
                    try { ShareService.InvalidateProvider(_kind); } catch { }
                    var p = ShareService.GetProvider(_kind);
                    using var cts = new CancellationTokenSource(20000);
                    var (ok0, nick0) = await p.ValidateAsync(cts.Token).ConfigureAwait(false);
                    ok = ok0; nick = nick0;
                    if (!ok)
                    {
                        try
                        {
                            await Task.Delay(800).ConfigureAwait(false);
                            var retry = await p.ValidateAsync(cts.Token).ConfigureAwait(false);
                            ok = retry.ok; nick = retry.nick;
                        }
                        catch { }
                    }
                    if (!ok)
                    {
                        var pageOk = (_kind == PanKind.Quark || _kind == PanKind.Uc)
                                && (pageUrl.Contains("/list") || pageUrl.Contains("/drive"))
                            || (_kind == PanKind.Xunlei) && pageUrl.Contains("pan.xunlei.com") && !pageUrl.Contains("login");
                        if (pageOk)
                        {
                            LogStore.I("校验结果[" + ShareService.DisplayName(_kind) + "]: 接口校验未通过，但页面已在网盘内(" + pageUrl + ")，按登录成功处理");
                            ok = true;
                            nick = "已登录用户";
                        }
                        else
                        {
                            var why = ShareService.ValidateFailReason(p);
                            msg = "校验失败：" + (string.IsNullOrEmpty(why) ? "账号接口未通过（Cookie 可能不全或被风控），请退出后重新登录" : why);
                        }
                    }
                }
                if (ok)
                {
                    var rec = AccountStore.Get(_kind);
                    if (rec != null && !string.IsNullOrEmpty(nick) && nick != "已登录用户") { rec.Name = nick; AccountStore.Save(_kind, rec); }
                    AccountStore.MarkAlive(_kind);
                    msg = "登录成功：" + nick;
                }
                else if (msg.Length == 0) msg = "校验失败：未确认登录态，请重新登录";
            }
            catch (Exception ex) { msg = "校验异常：" + ex.Message; }
            LogStore.I("校验结果[" + ShareService.DisplayName(_kind) + "]: " + msg);
            if (msg.StartsWith("登录成功", StringComparison.Ordinal))
                ShowToastAndMaybeClose(msg, true);
            else
                SetHint(msg);
        });
    }

    /// <summary>退出某网盘账号时，仅清理对应域名的 WebView Cookie 与存储，不动本机 127.0.0.1 的界面设置。</summary>
    public static void ClearWebDataForKind(PanKind kind)
    {
        string[] keywords = kind switch
        {
            PanKind.Quark => new[] { "quark.cn" },
            PanKind.Uc => new[] { "uc.cn" },
            PanKind.Aliyun => new[] { "alipan.com", "aliyundrive.com", "aliyun.com" },
            PanKind.Xunlei => new[] { "xunlei.com" },
            ExtraPan.Baidu => new[] { "baidu.com" },
            PanKind.Pan115 => new[] { "115.com" },
            _ => Array.Empty<string>(),
        };
        if (keywords.Length == 0) return;
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            try
            {
                var ds = WKWebsiteDataStore.DefaultDataStore;
                var types = WKWebsiteDataStore.AllWebsiteDataTypes;
                ds.FetchDataRecordsOfTypes(types, records =>
                {
                    if (records == null || records.Count == 0) return;
                    var arr = NSArray.FromArray<WKWebsiteDataRecord>(records);
                    if (arr == null || arr.Length == 0) return;
                    var hits = arr.Where(r =>
                    {
                        var dn = (r.DisplayName ?? "").ToLowerInvariant();
                        return keywords.Any(k => dn.Contains(k, StringComparison.Ordinal));
                    }).ToArray();
                    if (hits.Length > 0) ds.RemoveDataOfTypes(types, hits, () => { });
                });
            }
            catch { }
        });
    }

    protected override void Dispose(bool disposing)
    {
        _disposed = true;
        if (disposing) StopAutoTimer();
        base.Dispose(disposing);
    }

    sealed class LoginNavDelegate : WKNavigationDelegate
    {
        readonly LoginViewController _vc;
        public LoginNavDelegate(LoginViewController vc) => _vc = vc;

        public override void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, Action<WKNavigationActionPolicy> decisionHandler)
        {
            var url = navigationAction?.Request?.Url;
            var u = url?.AbsoluteString ?? "";
            if (string.IsNullOrEmpty(u) || u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || u.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
            {
                decisionHandler(WKNavigationActionPolicy.Allow);
                return;
            }
            // App 深链（迅雷/夸克/支付宝等）交给系统尝试拉起，未安装时静默忽略继续页内登录
            if (u.StartsWith("xunleiapp:", StringComparison.OrdinalIgnoreCase)
                || u.StartsWith("thunder:", StringComparison.OrdinalIgnoreCase)
                || u.StartsWith("quark:", StringComparison.OrdinalIgnoreCase)
                || u.StartsWith("ucbrowser:", StringComparison.OrdinalIgnoreCase)
                || u.StartsWith("alipays:", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    UIApplication.SharedApplication.OpenUrl(url, new NSDictionary(), null);
                    LogStore.I("[登录] 尝试打开外部应用: " + u.Substring(0, Math.Min(60, u.Length)));
                }
                catch { }
            }
            decisionHandler(WKNavigationActionPolicy.Cancel);
        }

        public override void DidFinishNavigation(WKWebView webView, WKNavigation navigation)
        {
            _vc.OnPageLanded(webView?.Url?.AbsoluteString ?? "");
        }
    }

    sealed class LoginUiDelegate : WKUIDelegate
    {
        readonly UIViewController _host;
        public LoginUiDelegate(UIViewController host) => _host = host;

        // 处理登录页里 target="_blank" / window.open 弹窗，避免在 WKWebView 中点击无响应
        public override WKWebView CreateWebView(WKWebView webView, WKWebViewConfiguration configuration, WKNavigationAction navigationAction, WKWindowFeatures windowFeatures)
        {
            if (navigationAction?.TargetFrame == null && navigationAction?.Request != null)
                webView.LoadRequest(navigationAction.Request);
            return null;
        }

        public override void RunJavaScriptAlertPanel(WKWebView webView, string message, WKFrameInfo frame, Action completionHandler)
        {
            var ac = UIAlertController.Create(null, message ?? "", UIAlertControllerStyle.Alert);
            ac.AddAction(UIAlertAction.Create("好", UIAlertActionStyle.Default, _ => completionHandler()));
            _host.PresentViewController(ac, true, null);
        }

        public override void RunJavaScriptConfirmPanel(WKWebView webView, string message, WKFrameInfo frame, Action<bool> completionHandler)
        {
            var ac = UIAlertController.Create(null, message ?? "", UIAlertControllerStyle.Alert);
            ac.AddAction(UIAlertAction.Create("取消", UIAlertActionStyle.Cancel, _ => completionHandler(false)));
            ac.AddAction(UIAlertAction.Create("确定", UIAlertActionStyle.Default, _ => completionHandler(true)));
            _host.PresentViewController(ac, true, null);
        }
    }

    // —— 夸克/UC 自动点击登录与手机验证码入口（与 Android LoginActivity 一致） ——
    const string JsOpenLogin = @"
(function(){
  function ok(e){
    var r=e.getBoundingClientRect();
    if(r.width<8||r.height<8)return false;
    var s=window.getComputedStyle(e);
    if(s.display==='none'||s.visibility==='hidden'||parseFloat(s.opacity)<0.1)return false;
    return true;
  }
  function txt(e){return ((e&&e.innerText)||(e&&e.getAttribute&&e.getAttribute('aria-label'))||'').trim().replace(/\s+/g,'');}
  var exact=['登录','登入','登录/注册','立即登录','账号登录','密码登录'];
  var els=document.querySelectorAll('*');
  var i,e,t,r;
  for(i=0;i<els.length;i++){
    e=els[i];t=txt(e);
    if(!t||exact.indexOf(t)<0||!ok(e))continue;
    r=e.getBoundingClientRect();
    if(r.width>400||r.height>120)continue;
    try{e.click();}catch(x){}
    return 'ok:exact:'+t+'@'+Math.round(r.left)+','+Math.round(r.top);
  }
  for(i=0;i<els.length;i++){
    e=els[i];t=txt(e);
    if(!t||t.length>10||t.indexOf('登录')<0||!ok(e))continue;
    if(t.indexOf('下载')>=0||t.indexOf('客户端')>=0||t.indexOf('完成登录')>=0)continue;
    r=e.getBoundingClientRect();
    if(r.width>400||r.height>120)continue;
    try{e.click();}catch(x){}
    return 'ok:txt:'+t+'@'+Math.round(r.left)+','+Math.round(r.top);
  }
  var c1=[];
  try{c1=document.querySelectorAll(""a[href*='login'],a[href*='passport'],[aria-label*='登录']"");}catch(x){}
  for(i=0;i<c1.length;i++){
    e=c1[i];t=txt(e);
    if(t.indexOf('下载')>=0||t.indexOf('客户端')>=0||!ok(e))continue;
    r=e.getBoundingClientRect();
    if(r.width>400||r.height>120)continue;
    try{e.click();}catch(x){}
    return 'ok:el:'+e.tagName+':'+t+'@'+Math.round(r.left)+','+Math.round(r.top);
  }
  return 'no:cands='+els.length;
})()";

    const string JsPickPhone = @"
(function(){
  function ok(e){
    var r=e.getBoundingClientRect();
    if(r.width<8||r.height<8)return false;
    var s=window.getComputedStyle(e);
    if(s.display==='none'||s.visibility==='hidden'||parseFloat(s.opacity)<0.1)return false;
    return true;
  }
  var wl=['手机登录','手机验证码','短信登录','手机号','手机号登录','验证码登录','短信验证码','手机动态码','手机验证','短信验证','使用手机号','手机账号登录','手机注册'];
  var els=document.querySelectorAll('*');
  var i,e,t,r;
  for(i=0;i<els.length;i++){
    e=els[i];
    t=(e.innerText||'').trim().replace(/\s+/g,'');
    if(!t||wl.indexOf(t)<0||!ok(e))continue;
    r=e.getBoundingClientRect();
    if(r.width>420||r.height>160)continue;
    try{e.click();}catch(x){}
    return 'ok:exact:'+t;
  }
  var phone=null,phoneT='',more=null,moreT='';
  for(i=0;i<els.length;i++){
    e=els[i];
    t=(e.innerText||'').trim().replace(/\s+/g,'');
    if(!t||t.length>14||!ok(e))continue;
    r=e.getBoundingClientRect();
    if(r.width>420||r.height>160)continue;
    if((t.split('登录').length-1)>1)continue;
    var isPhone=((t.indexOf('登录')>=0||t.indexOf('验证')>=0||t.indexOf('短信')>=0)&&t.indexOf('手机')>=0&&t.indexOf('下载')<0&&t.indexOf('客户端')<0&&t.indexOf('APP')<0);
    if(isPhone&&!phone){phone=e;phoneT=t;}
    if(!more&&(t==='其他登录方式'||t==='更多登录方式'||t==='其他方式'||t==='更多方式')){more=e;moreT=t;}
  }
  if(phone){try{phone.click();}catch(x){}return 'ok:loose:'+phoneT;}
  if(more){try{more.click();}catch(x){}return 'more:'+moreT;}
  return 'no';
})()";

    const string BaiduProbePhase1Js = @"(function(){
  window.__gezi_probe='P';
  var t='';
  try{ t=(window.locals&&window.locals.bdstoken)||(window.yunData&&window.yunData.bdstoken)||''; }catch(e){}
  if(!t){ try{ for(var k in window){ if(k.toLowerCase().indexOf('bdstoken')>=0&&typeof window[k]==='string'&&window[k].length>8){t=window[k];break;} } }catch(e){} }
  var keys='';
  try{ keys=Object.keys(window).filter(function(k){return /bdstoken|csrf|token/i.test(k)}).slice(0,15).join(','); }catch(e){}
  var q='https://pan.baidu.com/api/quota?app_id=250528&channel=chunlei&clienttype=0&web=1';
  var l='/api/list?dir=%2F&order=time&desc=1&start=0&limit=1&app_id=250528&channel=chunlei&clienttype=0&web=1'+(t?('&bdstoken='+encodeURIComponent(t)):'');
  function tx(u){ return fetch(u,{credentials:'include'}).then(function(r){return r.text();}).catch(function(e){return 'ERR:'+e.message;}); }
  Promise.all([tx(q),tx(l)]).then(function(a){
    window.__gezi_probe = t+'||'+String(a[0]==null?'':a[0]).slice(0,200)+'||'+String(a[1]==null?'':a[1]).slice(0,150)+'||'+keys;
  }).catch(function(e){ window.__gezi_probe = t+'||ERR:'+((e&&e.message)||e)+'||||'+keys; });
  return 'started';
})()";

    const string BaiduProbePhase2Js = @"(function(){ var v=window.__gezi_probe; return (typeof v==='string' && v!=='P') ? v : 'PENDING'; })()";

    const string AliyunScript = @"
(function(){
  try{
    function good(t,min){ if(!t||typeof t!=='string')return ''; t=t.trim();
      if(t.length<min)return ''; if(t==='null'||t==='undefined')return ''; return t; }
    function parse(v){ if(!v||typeof v!=='string')return null;
      try{ return JSON.parse(v); }catch(e){ return null; } }
    function fields(o,depth){
      if(!o||depth>4)return null;
      if(typeof o==='string'){ var p=parse(o); return p?fields(p,depth+1):null; }
      if(typeof o!=='object')return null;
      var r=o.refresh_token||o.refreshToken||'';
      var a=o.access_token||o.accessToken||o.token||'';
      if(r||a)return {r:r,a:a};
      for(var k in o){ var f=fields(o[k],depth+1); if(f&&(f.r||f.a))return f; }
      return null;
    }
    var STORES=['sessionStorage','localStorage'];
    var KEYS=['token','aliyundrive_token','aliyun_token','token_v2','openToken'];
    var bestAccess='';
    for(var si=0;si<STORES.length;si++){
      for(var ki=0;ki<KEYS.length;ki++){
        var raw=null;
        try{ raw=window[STORES[si]].getItem(KEYS[ki]); }catch(e){}
        var f=fields(parse(raw),0); if(!f)continue;
        var r=good(f.r,60); if(r)return 'rt:'+r;
        var a=good(f.a,60); if(a&&!bestAccess)bestAccess=a;
      }
    }
    for(var sj=0;sj<STORES.length;sj++){
      var st=null; try{ st=window[STORES[sj]]; }catch(e){ continue; }
      var ks=[]; try{ for(var i=0;i<st.length;i++)ks.push(st.key(i)); }catch(e){ continue; }
      for(var j=0;j<ks.length;j++){
        var k=ks[j]||''; if(k.toLowerCase().indexOf('token')<0)continue;
        var raw2=null; try{ raw2=st.getItem(k); }catch(e){ continue; }
        var f2=fields(parse(raw2),0); if(!f2)continue;
        var r2=good(f2.r,60); if(r2)return 'rt:'+r2;
        var a2=good(f2.a,60); if(a2&&!bestAccess)bestAccess=a2;
      }
    }
    return bestAccess?('at:'+bestAccess):'';
  }catch(e){ return ''; }
})()";

    const string XunleiScript = @"
(function(){
  try{
    var CID='Xqp0kJBXWhwaTpB6';
    var FOUND='';
    function good(t){ if(!t||typeof t!=='string')return ''; t=t.trim();
      if(t.length<40)return ''; if(t==='null'||t==='undefined')return ''; return t; }
    function parse(v){ if(!v||typeof v!=='string')return null;
      try{ return JSON.parse(v); }catch(e){ return null; } }
    function deep(o,d){
      if(!o||d>4)return null;
      if(typeof o==='string'){ var p=parse(o); return p?deep(p,d+1):null; }
      if(typeof o!=='object')return null;
      var pt=o.pan_token||o.panToken||'';
      if(pt)return {pt:pt};
      var tk=o.token||o.access_token||o.accessToken||'';
      if(tk)return {pt:tk};
      for(var k in o){ var f=deep(o[k],d+1); if(f)return f; }
      return null;
    }
    var cands=[];
    try{
      var sub=null;
      try{ sub=localStorage.getItem('current_sub'); }catch(e){}
      if(sub)cands.push('credentials_'+CID+'@'+sub);
    }catch(e){}
    cands.push('credentials_'+CID);
    for(var i=0;i<cands.length&&!FOUND;i++){
      var raw=null; try{ raw=localStorage.getItem(cands[i]); }catch(e){}
      if(!raw)continue;
      var f=deep(parse(raw),0);
      if(f&&f.pt){ var t=good(f.pt); if(t){FOUND=t;break;} }
    }
    var ks=[]; try{ for(var n=0;n<localStorage.length;n++)ks.push(localStorage.key(n)); }catch(e){}
    for(var m=0;m<ks.length&&!FOUND;m++){
      var k=ks[m]||''; if(k.toLowerCase().indexOf('credential')<0)continue;
      var raw2=null; try{ raw2=localStorage.getItem(k); }catch(e){}
      if(!raw2)continue;
      var f2=deep(parse(raw2),0);
      if(f2&&f2.pt){ var t2=good(f2.pt); if(t2){FOUND=t2;break;} }
    }
    var dev='';
    try{ var dv=localStorage.getItem('deviceid'); if(dv)dev=(''+dv).trim(); }catch(e){}
    if(!dev){ try{ var ds=(document.cookie||'').split(';'); for(var q=0;q<ds.length;q++){ var d=ds[q].trim(); if(d.indexOf('deviceid=')===0){ dev=d.substring(9).trim(); break; } } }catch(e){} }
    if(dev.length<10)dev='';
    var cap='';
    try{
      var ckeys=['captcha_'+CID];
      for(var n=0;n<localStorage.length;n++){ var k=localStorage.key(n); if(k&&k.indexOf('captcha_')===0)ckeys.push(k); }
      for(var r=0;r<ckeys.length&&!cap;r++){
        var cv=localStorage.getItem(ckeys[r]); if(!cv)continue;
        var co=parse(cv);
        if(co&&co.token){ var exp=co.expires_at?Date.parse(co.expires_at):0; if(!exp||exp>Date.now())cap=(''+co.token).trim(); }
        else if(cv.length>40)cap=cv.trim();
      }
    }catch(e){}
    return FOUND+'|||'+dev+'|||'+cap;
  }catch(e){ return ''; }
})()";
}
