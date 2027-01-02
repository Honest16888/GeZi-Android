using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using GeZi.Core.Api;
using GeZi.Mobile.Backend;

namespace GeZi.Mobile;

/// <summary>内嵌 WebView 登录页：夸克/UC 抓 Cookie，阿里/迅雷抓 localStorage 令牌。</summary>
[Activity(Label = "登录网盘", Exported = false)]
public class LoginActivity : Activity
{
    PanKind _kind;
    WebView _web;
    TextView _hint;
    Handler _autoHandler;
    int _openTries;
    int _pickTries;
    bool _picked;

    static string LoginUrl(PanKind k) => k switch
    {
        PanKind.Uc => "https://drive.uc.cn/",
        PanKind.Aliyun => "https://www.alipan.com/drive",
        PanKind.Xunlei => "https://pan.xunlei.com/",
        PanKind.Pan115 => "https://115.com/",
        ExtraPan.Baidu => "https://pan.baidu.com/",
        _ => "https://pan.quark.cn/",
    };

    protected override void OnCreate(Bundle savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _kind = (PanKind)(Intent?.GetIntExtra("kind", 0) ?? 0);

        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var back = new Button(this) { Text = "← 返回" };
        var done = new Button(this) { Text = "完成登录" };
        _hint = new TextView(this) { Text = ShareService.DisplayName(_kind) + " 登录中…", LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f) { Gravity = GravityFlags.CenterVertical } };
        bar.SetPadding(16, 8, 16, 8);
        bar.AddView(back);
        bar.AddView(_hint);
        bar.AddView(done);
        root.AddView(bar);

        _web = new WebView(this);
        root.AddView(_web, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        SetContentView(root);

        var ws = _web.Settings;
        ws.JavaScriptEnabled = true;
        ws.DomStorageEnabled = true;
        ws.DatabaseEnabled = true;
        // 夸克/UC/115：移动 UA 会拿到「下载 App」引导页，看不到登录入口 —— 与桌面版一致改用桌面 UA（115 移动版同样不给网页登录入口）
        if (_kind == PanKind.Quark || _kind == PanKind.Uc || _kind == PanKind.Pan115)
        {
            ws.UserAgentString =
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
                "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";
            // 宽视口(~980px)+概览缩放：完整呈现桌面页，右上角登录按钮不再被挤出屏幕
            ws.UseWideViewPort = true;
            ws.LoadWithOverviewMode = true;
        }
        else
            ws.UserAgentString = ws.UserAgentString + " GeZiMobile/1.0";
        ws.SetSupportZoom(true);
        ws.BuiltInZoomControls = true;
        ws.DisplayZoomControls = false;
        WebView.SetWebContentsDebuggingEnabled(true);

        var cm = CookieManager.Instance;
        cm.SetAcceptCookie(true);
        cm.SetAcceptThirdPartyCookies(_web, true);

        _web.SetWebViewClient(new MyClient(this));
        _web.SetWebChromeClient(new WebChromeClient());
        _web.LoadUrl(LoginUrl(_kind));
        _hint.Click += (_, __) => RestartAutoLogin();
        StartAutoLogin();

        back.Click += (_, __) =>
        {
            if (_web.CanGoBack()) _web.GoBack();
            else Finish();
        };
        done.Click += (_, __) => FinishLogin();
    }

    sealed class MyClient : WebViewClient
    {
        readonly LoginActivity _a;
        public MyClient(LoginActivity a) => _a = a;
        public override bool ShouldOverrideUrlLoading(WebView view, IWebResourceRequest request)
        {
            var u = request?.Url?.ToString() ?? "";
            if (u.StartsWith("http://") || u.StartsWith("https://")) return false;
            // App 深链（迅雷 intent://xunleiapp://thunder:// 等）交系统处理，不再让 WebView 报 ERR_UNKNOWN_URL_SCHEME
            if (u.StartsWith("intent:") || u.StartsWith("xunleiapp:") || u.StartsWith("thunder:")
                || u.StartsWith("quark:") || u.StartsWith("ucbrowser:") || u.StartsWith("alipays:"))
            {
                try
                {
                    // (IntentUriType)0 = Java URI_INTENT_SCHEME（绑定枚举无 Intended 成员，用数值等价）
                    var intent = Android.Content.Intent.ParseUri(u, (Android.Content.IntentUriType)0);
                    intent.AddFlags(Android.Content.ActivityFlags.NewTask);
                    _a.StartActivity(intent);
                    LogStore.I("[登录] 尝试打开外部应用: " + u.Substring(0, Math.Min(60, u.Length)));
                }
                catch (Android.Content.ActivityNotFoundException) { LogStore.I("[登录] 未安装对应 App，已忽略深链（登录可在页内继续）"); }
                catch (Exception ex) { LogStore.I("[登录] 深链跳转失败: " + ex.Message); }
                return true;
            }
            return true;
        }
        public override void OnPageFinished(WebView view, string url)
        {
            base.OnPageFinished(view, url);
            _a.OnPageLanded(url);
        }
    }

    // —— 夸克/UC 自动走到「手机号+验证码」登录 ——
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
  // 第一遍：精确匹配叶子元素（避免点中「手机登录微信登录」这类容器）
  for(i=0;i<els.length;i++){
    e=els[i];
    t=(e.innerText||'').trim().replace(/\s+/g,'');
    if(!t||wl.indexOf(t)<0||!ok(e))continue;
    r=e.getBoundingClientRect();
    if(r.width>420||r.height>160)continue;
    try{e.click();}catch(x){}
    return 'ok:exact:'+t;
  }
  // 第二遍：宽松匹配，但最多只允许出现一次「登录」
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

    void OnPageLanded(string url)
    {
        LogStore.I("PAGE: " + url);
        if (_baiduProbePending && url != null && url.StartsWith("https://pan.baidu.com/disk/"))
        {
            _baiduProbePending = false;
            RunBaiduProbe();
            return;
        }
        if (url != null && (url.Contains("/list") || url.Contains("#/list")))
        {
            // 已登录状态直接进了文件列表页：没有登录框，别再空转重试
            _hint.Text = "已登录，点右上角「完成登录」";
            _autoHandler?.RemoveCallbacksAndMessages(null);
            return;
        }
        if (!_picked) _hint.Text = ShareService.DisplayName(_kind) + " 已加载，登录后点「完成登录」";
        // 页面(重定向)加载完成是重试的最佳时机：重置计数重新走自动流程
        if (_kind == PanKind.Quark || _kind == PanKind.Uc) RestartAutoLogin();
    }

    void StartAutoLogin()
    {
        if (_kind != PanKind.Quark && _kind != PanKind.Uc) return;
        _autoHandler = new Handler(Looper.MainLooper);
        _openTries = 0; _pickTries = 0;
        _autoHandler.PostDelayed(new Later(TryOpenLogin), 1500);
    }

    void RestartAutoLogin()
    {
        if (_kind != PanKind.Quark && _kind != PanKind.Uc) return;
        if (_picked) return;
        _autoHandler?.RemoveCallbacksAndMessages(null);
        StartAutoLogin();
    }

    void TryOpenLogin()
    {
        if (_web == null) return;
        var u = _web.Url ?? "";
        if (u.Contains("/list") || u.Contains("#/list"))
        {
            _hint.Text = "已登录，点右上角「完成登录」";
            return;
        }
        _web.EvaluateJavascript(JsOpenLogin, new JsResult(r =>
        {
            LogStore.I("DIAG open: " + r);
            if (r != null && r.StartsWith("ok"))
            {
                _hint.Text = "登录框打开中…";
                _autoHandler.PostDelayed(new Later(TryPickPhone), 1800);
            }
            else if (++_openTries < 20)
            {
                _hint.Text = "查找登录入口…(" + _openTries + ")";
                _autoHandler.PostDelayed(new Later(TryOpenLogin), 1400);
            }
            else
            {
                _hint.Text = "未找到登录按钮：手动点页面「登录」，再点这里重试";
                _autoHandler.PostDelayed(new Later(TryPickPhone), 600);
            }
        }));
    }

    void TryPickPhone()
    {
        if (_web == null) return;
        _web.EvaluateJavascript(JsPickPhone, new JsResult(r =>
        {
            LogStore.I("DIAG pick: " + r);
            if (r != null && r.StartsWith("ok"))
            {
                _picked = true;
                _hint.Text = "已切换到手机号+验证码登录，请输入手机号";
            }
            else if (r != null && r.StartsWith("more"))
            {
                _hint.Text = "已展开更多方式，继续找手机登录…";
                _autoHandler.PostDelayed(new Later(TryPickPhone), 1400);
            }
            else if (++_pickTries < 6)
                _autoHandler.PostDelayed(new Later(TryPickPhone), 1300);
            else
                _hint.Text = "登录框已开：请手动点「手机登录」标签";
        }));
    }

    sealed class Later : Java.Lang.Object, Java.Lang.IRunnable
    {
        readonly Action _a;
        public Later(Action a) => _a = a;
        public void Run() => _a();
    }

    bool _baiduProbePending;

    /// <summary>在 disk/main 页面上下文里 fetch api/list（带运行时 bdstoken），成功/失败都保存 Cookie。</summary>
    void RunBaiduProbe()
    {
        var ck = "";
        try { if (!string.IsNullOrEmpty(_web.Url) && _web.Url.StartsWith("http")) ck = CookieManager.Instance.GetCookie(_web.Url) ?? ""; } catch { }
        if (ck.IndexOf("BDUSS=", StringComparison.Ordinal) < 0)
        {
            try { ck = CookieManager.Instance.GetCookie("https://pan.baidu.com") ?? ck; } catch { }
        }
        var bi = ck.IndexOf("BDUSS=", StringComparison.Ordinal);
        var bv = bi >= 0 ? ck.Substring(bi + 6) : "";
        var bj = bv.IndexOf(';');
        if (bj >= 0) bv = bv.Substring(0, bj);
        if (bv.Trim().Length < 10)
        {
            _hint.Text = "未读到有效 BDUSS，请先在页面完成登录";
            return;
        }
        var ua = "";
        try { ua = _web.Settings.UserAgentString ?? ""; } catch { }
        _hint.Text = "页面内校验中…";
        _web.EvaluateJavascript(BaiduProbePhase1Js, new JsResult(_ =>
        {
            var h = new Android.OS.Handler(Android.OS.Looper.MainLooper);
            var tries = 0;
            Action poll = null;
            poll = () => _web.EvaluateJavascript(BaiduProbePhase2Js, new JsResult(raw =>
            {
                if (raw == "PENDING" && tries < 8) { tries++; h.PostDelayed(new Later(() => poll()), 1500); return; }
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
                        var em = System.Text.RegularExpressions.Regex.Match(parts[i], @"""errno""\s*:\s*(-?\d+)");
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
                    if (s.StartsWith("REJECT:")) errno = -997;
                    else if (s.Length == 0 || s.StartsWith("<")) errno = -996;
                    else
                    {
                        var em = System.Text.RegularExpressions.Regex.Match(s, @"""errno""\s*:\s*(-?\d+)");
                        if (em.Success) errno = int.Parse(em.Groups[1].Value);
                    }
                }
                var rawHead = (raw ?? "null").Replace("\r", " ").Replace("\n", " ");
                if (rawHead.Length > 300) rawHead = rawHead.Substring(0, 300);
                LogStore.I("百度页面内校验 errno=" + errno + " tok=" + token.Length + " raw=" + rawHead);
                var rec = AccountStore.Get(ExtraPan.Baidu) ?? new AccountRecord();
                rec.BaiduCookie = ck;
                rec.BaiduUa = ua;
                if (token.Length > 0) rec.BaiduToken = token;
                rec.Name = "";
                AccountStore.Save(ExtraPan.Baidu, rec);
                if (errno == 0)
                {
                    Toast.MakeText(this, "登录成功", ToastLength.Long).Show();
                }
                else
                {
                    string why;
                    if (errno == -998) why = "页面无响应";
                    else if (errno == -997) why = "接口被拒绝(会话未生效)";
                    else if (errno == -996) why = "返回了登录页(会话未生效)";
                    else if (errno == -6) why = "会话未登录(Cookie无效或过期)";
                    else why = "errno " + errno;
                    Toast.MakeText(this, "页面内校验失败：" + why + "，已保存 Cookie；请重新登录，或稍后到设置→运行日志查看 raw 详情", ToastLength.Long).Show();
                }
                Finish();
            }
            catch (Exception ex) { _hint.Text = "校验异常：" + ex.Message; }
            }));
            poll();
        }));
    }

    void FinishLogin()
    {
        try
        {
            switch (_kind)
            {
                case PanKind.Quark:
                case PanKind.Uc:
                {
                    var domain = _kind == PanKind.Quark ? "https://pan.quark.cn" : "https://drive.uc.cn";
                    // 若发生重定向(如 UC 跳到夸克页)，按当前页面 URL 取 Cookie
                    var ck = "";
                    try { if (!string.IsNullOrEmpty(_web.Url) && _web.Url.StartsWith("http")) ck = CookieManager.Instance.GetCookie(_web.Url) ?? ""; } catch { }
                    if (ck.IndexOf("__puus") < 0) ck = CookieManager.Instance.GetCookie(domain) ?? ck;
                    if (!ck.Contains("__pus=") || !ck.Contains("__puus="))
                    {
                        _hint.Text = "未读到 __pus/__puus，请确认已登录";
                        return;
                    }
                    var rec = AccountStore.Get(_kind) ?? new AccountRecord();
                    if (_kind == PanKind.Quark) rec.QuarkCookie = ck; else rec.UcCookie = ck;
                    rec.Name = "";
                    AccountStore.Save(_kind, rec);
                    ValidateAndFinish("Cookie 已保存，校验中…");
                    return;
                }
                case ExtraPan.Baidu:
                {
                    // 先进 disk/main（页面运行时才有 locals/bdstoken），加载完成后再做页面内校验
                    var cur = _web.Url ?? "";
                    if (!cur.StartsWith("https://pan.baidu.com/disk/"))
                    {
                        _baiduProbePending = true;
                        _hint.Text = "正在进入网盘首页…";
                        _web.LoadUrl("https://pan.baidu.com/disk/main");
                        return;
                    }
                    RunBaiduProbe();
                    return;
                }
                case PanKind.Pan115:
                {
                    var ck115 = "";
                    try { if (!string.IsNullOrEmpty(_web.Url) && _web.Url.StartsWith("http")) ck115 = CookieManager.Instance.GetCookie(_web.Url) ?? ""; } catch { }
                    if (ck115.IndexOf("UID=") < 0)
                    {
                        _hint.Text = "未检测到登录态（Cookie 缺 UID），请完成登录后重试";
                        return;
                    }
                    var rec115 = AccountStore.Get(PanKind.Pan115) ?? new AccountRecord();
                    rec115.Pan115Cookie = ck115;
                    AccountStore.Save(PanKind.Pan115, rec115);
                    ValidateAndFinish("Cookie 已保存，校验中…");
                    return;
                }
                case PanKind.Aliyun:
                {
                    _web.EvaluateJavascript(AliyunScript, new JsResult(token =>
                    {
                        if (string.IsNullOrEmpty(token))
                        {
                            _hint.Text = "未读到令牌，请确认已登录";
                            return;
                        }
                        var rec = AccountStore.Get(PanKind.Aliyun) ?? new AccountRecord();
                        if (token.StartsWith("rt:")) rec.RefreshToken = token[3..];
                        else if (token.StartsWith("at:")) rec.AccessToken = token[3..];
                        else rec.RefreshToken = token;
                        rec.Name = "";
                        AccountStore.Save(PanKind.Aliyun, rec);
                        ValidateAndFinish("令牌已保存，校验中…");
                    }));
                    return;
                }
                case PanKind.Xunlei:
                {
                    _web.EvaluateJavascript(XunleiScript, new JsResult(token =>
                    {
                        if (string.IsNullOrEmpty(token))
                        {
                            _hint.Text = "未读到 pan_token，请确认已登录";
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
                            _hint.Text = "未读到 pan_token，请确认已登录";
                            return;
                        }
                        var rec = AccountStore.Get(PanKind.Xunlei) ?? new AccountRecord();
                        rec.PanToken = pt;
                        if (dev.Length > 0) rec.DeviceId = dev;
                        if (cap.Length > 0) rec.CaptchaToken = cap;
                        rec.Name = "";
                        AccountStore.Save(PanKind.Xunlei, rec);
                        ValidateAndFinish("pan_token + 设备号" + (cap.Length > 0 ? " + 验证令牌" : "") + "已保存，校验中…");
                    }));
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            _hint.Text = "保存失败: " + ex.Message;
        }
    }

    void ValidateAndFinish(string hint)
    {
        _hint.Text = hint;
        var pageUrl = "";
        try { pageUrl = _web?.Url ?? ""; } catch { }
        System.Threading.Tasks.Task.Run(async () =>
        {
            string msg = "";
            try
            {
                bool ok = false;
                string nick = "";
                if (_kind == PanKind.Quark)
                {
                    // 夸克：Android 上 .NET HttpClient 被 TLS 指纹风控，接口校验（account/info → ListDir）会 30s×N 超时，
                    // 界面一直停在「校验中…」。改走隐藏 WebView 浏览器通道（pan.quark.cn 同源 fetch account/info），
                    // 拿不到正面证据再看页面是否已进入网盘（页面已在网盘内 = 服务端认可会话）。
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
                    // 每次校验前强制换新 provider —— 不用启动时缓存的旧 Cookie 校验
                    try { ShareService.InvalidateProvider(_kind); } catch { }
                    var p = ShareService.GetProvider(_kind);
                    using var cts = new System.Threading.CancellationTokenSource(20000);
                    var (ok0, nick0) = p.ValidateAsync(cts.Token).GetAwaiter().GetResult();
                    ok = ok0; nick = nick0;
                    if (!ok)
                    {
                        // 网络抖动重试一次：首次失败会把死连接从池里丢掉，第二次走新连接（修「网页能开但接口 Connection failure」）
                        try
                        {
                            System.Threading.Tasks.Task.Delay(800).GetAwaiter().GetResult();
                            var retry = p.ValidateAsync(cts.Token).GetAwaiter().GetResult();
                            ok = retry.ok;
                            nick = retry.nick;
                        }
                        catch { }
                    }
                    if (!ok)
                    {
                        // UC / 迅雷：WebView 已实际进入网盘页 = 服务端认可会话；接口层被风控时按通过处理（#10）
                        var pageOk = (_kind == PanKind.Quark || _kind == PanKind.Uc)
                                && (pageUrl.Contains("/list") || pageUrl.Contains("/drive"))
                            || (_kind == PanKind.Xunlei) && pageUrl.Contains("pan.xunlei.com") && !pageUrl.Contains("login");
                        if (pageOk)
                        {
                            LogStore.I("校验结果[" + ShareService.DisplayName(_kind) + "]: 接口校验未通过，但页面已在网盘内(" + pageUrl + ")，按登录成功处理");
                            msg = "登录成功：页面已验证（接口被风控忽略）";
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
            RunOnUiThread(() =>
            {
                Toast.MakeText(this, msg, ToastLength.Long).Show();
                if (msg.StartsWith("登录成功")) Finish();
                else
                {
                    _hint.Text = msg;
                    if (_kind == ExtraPan.Baidu) { try { _web.Reload(); } catch { } }
                }
            });
        });
    }

    sealed class JsResult : Java.Lang.Object, Android.Webkit.IValueCallback
    {
        readonly Action<string> _cb;
        public JsResult(Action<string> cb) => _cb = cb;
        public void OnReceiveValue(Java.Lang.Object value)
        {
            var raw = value?.ToString() ?? "";
            string s;
            try { s = System.Text.Json.JsonSerializer.Deserialize<string>(raw) ?? raw; }
            catch { s = raw; }
            _cb(s);
        }
    }

    // —— 百度：在页面上下文内 fetch api/list（与网页同源同上下文），顺带读运行时 bdstoken ——
    // Phase1：同步返回 started，后台发起 quota+list 请求并把结果写进 window.__gezi_probe
    // —— 部分 WebView 的 evaluateJavascript 不等待 Promise（会把 Promise 序列化成 {}，正是 raw={} 的来源）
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

    // Phase2：同步返回字符串结果（任何 WebView 都能取到）
    const string BaiduProbePhase2Js = @"(function(){ var v=window.__gezi_probe; return (typeof v==='string' && v!=='P') ? v : 'PENDING'; })()";

    // —— 阿里：扫 sessionStorage/localStorage 已知键 + 所有含 token 的键，优先 refresh_token ——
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

    // —— 迅雷：localStorage['credentials_Xqp0kJBXWhwaTpB6'(@sub)] → pan_token ——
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

    public override void OnBackPressed()
    {
        if (_web != null && _web.CanGoBack()) _web.GoBack();
        else base.OnBackPressed();
    }
}
