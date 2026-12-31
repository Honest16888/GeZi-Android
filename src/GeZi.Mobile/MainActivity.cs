using System.Text;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics;
using Android.OS;
using Android.Webkit;
using Android.Widget;
using AndroidX.Core.View;
using GeZi.Mobile.Backend;

namespace GeZi.Mobile;

[Activity(Label = "鸽子下载", MainLauncher = true, Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.UiMode)]
public class MainActivity : Activity
{
    WebView _web;
    static readonly int ReqPerms = 1001;
    const int ReqPickImage = 1002;

    protected override void OnCreate(Bundle savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // 1) 本地 API 服务
        ApiServer.Start();

        // 2) 存储 / 通知权限
        RequestNeededPermissions();

        // 3) 前台下载服务（保活 + 进度通知）
        try
        {
            var svc = new Intent(this, typeof(DownloadForegroundService));
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O) StartForegroundService(svc);
            else StartService(svc);
        }
        catch (Exception ex) { LogStore.E("启动前台服务失败: " + ex.Message); }

        // 4) WebView 承载 UI
        var root = new FrameLayout(this);
        _web = new WebView(this);
        var ws = _web.Settings;
        ws.JavaScriptEnabled = true;
        ws.DomStorageEnabled = true;
        ws.MediaPlaybackRequiresUserGesture = false;
        _web.LongClickable = true;   // 长按弹出系统选择/粘贴菜单的底座
        WebView.SetWebContentsDebuggingEnabled(true);
        // 主题桥：页面首屏脚本即可问宿主「系统是否深色」。Android WebView 的 prefers-color-scheme 会跟随
        // 应用主题(Theme.Material 为深色)恒报 dark，不能作为系统的真实深浅色来源。
        _web.AddJavascriptInterface(new ThemeBridge(this), "GeZiTheme");
        _web.SetWebViewClient(new UiClient(this));
        root.AddView(_web);
        SetContentView(root);

        _web.LoadUrl("http://127.0.0.1:" + ApiServer.Port + "/?v=" + UpdateService.Version);
        try { PanWv.Init(this); } catch (Exception ex) { LogStore.E("隐藏 WebView 初始化失败: " + ex.Message); }
        try { QuarkWv.Init(this); } catch (Exception ex) { LogStore.E("夸克 WebView 初始化失败: " + ex.Message); }
        ApiServer.StartValidators();
        // 5) 主题：系统栏颜色跟随应用主题（WebView 里切主题后通过 /api/ui/theme 回调到这里）
        ApiServer.UiThemeChanged = dark => RunOnUiThread(() => ApplySystemBars(dark));
        try { ApplySystemBars(IsSystemDark()); } catch { }
        LogStore.I("MainActivity 已启动");
    }

    /// <summary>给 WebView 页面用的主题桥（window.GeZiTheme.systemDark() → "1"/"0"）。</summary>
    sealed class ThemeBridge : Java.Lang.Object
    {
        readonly MainActivity _a;
        public ThemeBridge(MainActivity a) => _a = a;

        [Android.Webkit.JavascriptInterface]
        [Java.Interop.Export("systemDark")]
        public string SystemDark() => _a.IsSystemDark() ? "1" : "0";

        // ---- 莫奈取色：壁纸种子（Android 12+）/ 系统版本 / 原生图片选择 ----
        // JS 桥方法运行在 WebView 的 JavaBridge 线程，不是 UI 线程；壁纸取色走 IPC，也不该放 UI 线程。
        [Android.Webkit.JavascriptInterface]
        [Java.Interop.Export("apiLevel")]
        public string ApiLevel() => ((int)Build.VERSION.SdkInt).ToString();

        [Android.Webkit.JavascriptInterface]
        [Java.Interop.Export("wallpaperSeed")]
        public string WallpaperSeed()
        {
            try
            {
                if (!OperatingSystem.IsAndroidVersionAtLeast(31)) return "";
                var wm = WallpaperManager.GetInstance(_a);
                var colors = wm?.GetWallpaperColors((int)WallpaperManagerFlags.System);
                if (colors == null) return "";
                int argb = colors.PrimaryColor.ToArgb();
                if ((argb & 0x00FFFFFF) == 0) return "";
                return unchecked((uint)argb).ToString();
            }
            catch (Exception ex) { LogStore.E("读取壁纸颜色失败: " + ex.Message); return ""; }
        }

        [Android.Webkit.JavascriptInterface]
        [Java.Interop.Export("pickImage")]
        public void PickImage()
        {
            try { _a.RunOnUiThread(_a.StartPickImage); } catch { }
        }
    }

    sealed class UiClient : WebViewClient
    {
        readonly MainActivity _a;
        public UiClient(MainActivity a) => _a = a;

        public override void OnPageFinished(WebView view, string url)
        {
            base.OnPageFinished(view, url);
            // 页面加载完再推一次真实系统深浅色（换页/刷新后纠正跟随系统模式下的旧值）
            if (url != null && url.StartsWith("http://127.0.0.1")) _a.PushSystemThemeToPage();
        }
        public override bool ShouldOverrideUrlLoading(WebView view, IWebResourceRequest request)
        {
            var url = request?.Url?.ToString() ?? "";
            if (url.StartsWith("http://127.0.0.1")) return false;
            // 外链交给系统浏览器
            try
            {
                var i = new Intent(Intent.ActionView, Android.Net.Uri.Parse(url));
                i.AddFlags(ActivityFlags.NewTask);
                _a.StartActivity(i);
            }
            catch { }
            return true;
        }
    }

    internal void StartPickImage()
    {
        try
        {
            var intent = new Intent(Intent.ActionGetContent);
            intent.SetType("image/*");
            intent.AddCategory(Intent.CategoryOpenable);
            StartActivityForResult(Intent.CreateChooser(intent, "选择图片"), ReqPickImage);
        }
        catch (Exception ex)
        {
            LogStore.E("打开图片选择器失败: " + ex.Message);
            PushJs("window.__onMonetPickCancel && window.__onMonetPickCancel()");
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != ReqPickImage) return;
        if (resultCode != Result.Ok || data == null || data.Data == null)
        {
            PushJs("window.__onMonetPickCancel && window.__onMonetPickCancel()");
            return;
        }
        var uri = data.Data;
        _ = Task.Run(() => DecodeMonetImage(uri));
    }

    /// <summary>图片取色：按需降采样解码 → 缩到 ≤96px → 把 ARGB 像素数组交给页面里的莫奈算法量化取种子色。</summary>
    void DecodeMonetImage(Android.Net.Uri uri)
    {
        Bitmap bmp = null, small = null;
        try
        {
            var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            using (var s0 = ContentResolver.OpenInputStream(uri))
            {
                if (s0 == null) throw new Exception("无法读取图片");
                BitmapFactory.DecodeStream(s0, null, bounds);
            }
            int sample = 1;
            const int maxSide = 96;
            while (bounds.OutWidth / (sample * 2) >= maxSide || bounds.OutHeight / (sample * 2) >= maxSide) sample *= 2;
            var opts = new BitmapFactory.Options { InSampleSize = sample };
            using (var s1 = ContentResolver.OpenInputStream(uri))
            {
                if (s1 == null) throw new Exception("无法读取图片");
                bmp = BitmapFactory.DecodeStream(s1, null, opts) ?? throw new Exception("图片解码失败");
            }
            int w = bmp.Width, h = bmp.Height;
            float sc = Math.Min(1f, (float)maxSide / Math.Max(w, h));
            int tw = Math.Max(1, (int)Math.Round(w * sc)), th = Math.Max(1, (int)Math.Round(h * sc));
            small = (tw == w && th == h) ? bmp : Bitmap.CreateScaledBitmap(bmp, tw, th, true);
            int sw = small.Width, sh = small.Height;
            var px = new int[sw * sh];
            small.GetPixels(px, 0, sw, 0, 0, sw, sh);
            var sb = new StringBuilder(px.Length * 11 + 64);
            sb.Append("window.__onMonetPixels && window.__onMonetPixels([");
            for (int i = 0; i < px.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(unchecked((uint)px[i]));
            }
            sb.Append("])");
            PushJs(sb.ToString());
        }
        catch (Exception ex)
        {
            LogStore.E("图片取色解码失败: " + ex.Message);
            PushJs("window.__onMonetPickCancel && window.__onMonetPickCancel()");
        }
        finally
        {
            try { if (small != null && !ReferenceEquals(small, bmp)) small.Dispose(); } catch { }
            try { bmp?.Dispose(); } catch { }
        }
    }

    void PushJs(string js)
    {
        try { RunOnUiThread(() => { try { _web?.EvaluateJavascript(js, null); } catch { } }); } catch { }
    }

    void RequestNeededPermissions()
    {
        var need = new System.Collections.Generic.List<string>();
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu)
        {
            if (CheckSelfPermission(Android.Manifest.Permission.PostNotifications) != Permission.Granted)
                need.Add(Android.Manifest.Permission.PostNotifications);
        }
        if (Build.VERSION.SdkInt <= BuildVersionCodes.P)
        {
            if (CheckSelfPermission(Android.Manifest.Permission.WriteExternalStorage) != Permission.Granted)
                need.Add(Android.Manifest.Permission.WriteExternalStorage);
        }
        if (need.Count > 0)
            RequestPermissions(need.ToArray(), ReqPerms);

        // Android 11+：写公共下载目录需要「所有文件访问」权限，首次启动引导一次
        if (Build.VERSION.SdkInt >= BuildVersionCodes.R && !Android.OS.Environment.IsExternalStorageManager)
        {
            try
            {
                var sp = GetSharedPreferences("gezi_prefs", FileCreationMode.Private);
                if (!sp.GetBoolean("asked_storage", false))
                {
                    sp.Edit().PutBoolean("asked_storage", true).Commit();
                    // 优先「此应用的所有文件访问」页；部分 ROM 无该入口则退回应用详情页（可手动开权限）
                    Intent intent = null;
                    try
                    {
                        intent = new Intent("android.settings.MANAGE_APP_ALL_FILES_ACCESS_PERMISSION");
                        intent.SetData(Android.Net.Uri.Parse("package:" + PackageName));
                        if (PackageManager.ResolveActivity(intent, 0) == null) intent = null;
                    }
                    catch { intent = null; }
                    if (intent == null)
                    {
                        intent = new Intent("android.settings.APPLICATION_DETAILS_SETTINGS");
                        intent.SetData(Android.Net.Uri.Parse("package:" + PackageName));
                    }
                    StartActivity(intent);
                }
            }
            catch (Exception ex) { LogStore.E("打开存储权限页失败: " + ex.Message); }
        }
    }

    bool IsSystemDark()
    {
        try { return (Resources?.Configuration?.UiMode & UiMode.NightMask) == UiMode.NightYes; }
        catch { return true; }
    }

    /// <summary>按当前应用主题设置状态栏/导航栏颜色与图标明暗（深色底白图标，浅色底黑图标）。</summary>
    void ApplySystemBars(bool dark)
    {
        try
        {
            var w = Window;
            if (w == null) return;
            var bar = dark ? Android.Graphics.Color.Black : Android.Graphics.Color.White;
#pragma warning disable CS0618
            w.SetStatusBarColor(bar);
            w.SetNavigationBarColor(bar);
#pragma warning restore CS0618
            var c = WindowCompat.GetInsetsController(w, w.DecorView);
            if (c != null)
            {
                c.AppearanceLightStatusBars = !dark;
                c.AppearanceLightNavigationBars = !dark;
            }
        }
        catch (Exception ex) { LogStore.E("设置系统栏颜色失败: " + ex.Message); }
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        // 跟随系统模式下系统切深浅色：Activity 不重建（ConfigChanges.UiMode），通知页面按新系统外观重新取色
        try
        {
            bool dark = (newConfig.UiMode & UiMode.NightMask) == UiMode.NightYes;
            _web?.EvaluateJavascript("window.__setSystemDark && window.__setSystemDark(" + (dark ? "true" : "false") + ")", null);
        }
        catch { }
    }

    protected override void OnResume()
    {
        base.OnResume();
        // 账号页在登录页返回后需要刷新状态
        try { _web?.EvaluateJavascript("window.__refreshState && window.__refreshState()", null); } catch { }
        PushSystemThemeToPage();
        // 壁纸可能被换过：通知页面刷新莫奈取色（仅「壁纸取色」模式会真正重读）
        try { _web?.EvaluateJavascript("window.__refreshMonet && window.__refreshMonet()", null); } catch { }
    }

    void PushSystemThemeToPage()
    {
        try
        {
            bool dark = IsSystemDark();
            _web?.EvaluateJavascript("window.__setSystemDark && window.__setSystemDark(" + (dark ? "true" : "false") + ")", null);
        }
        catch { }
    }

    public override void OnBackPressed()
    {
        if (_web != null && _web.CanGoBack()) _web.GoBack();
        else base.OnBackPressed();
    }

    protected override void OnDestroy()
    {
        try { Backend.DownloadService.Shutdown(); } catch { }
        base.OnDestroy();
    }
}
