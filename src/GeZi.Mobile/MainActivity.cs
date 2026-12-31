using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Webkit;
using Android.Widget;
using GeZi.Mobile.Backend;

namespace GeZi.Mobile;

[Activity(Label = "鸽子下载", MainLauncher = true, Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
public class MainActivity : Activity
{
    WebView _web;
    static readonly int ReqPerms = 1001;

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
        _web.SetWebViewClient(new UiClient(this));
        root.AddView(_web);
        SetContentView(root);

        _web.LoadUrl("http://127.0.0.1:" + ApiServer.Port + "/");
        try { PanWv.Init(this); } catch (Exception ex) { LogStore.E("隐藏 WebView 初始化失败: " + ex.Message); }
        try { QuarkWv.Init(this); } catch (Exception ex) { LogStore.E("夸克 WebView 初始化失败: " + ex.Message); }
        ApiServer.StartValidators();
        LogStore.I("MainActivity 已启动");
    }

    sealed class UiClient : WebViewClient
    {
        readonly MainActivity _a;
        public UiClient(MainActivity a) => _a = a;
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

    protected override void OnResume()
    {
        base.OnResume();
        // 账号页在登录页返回后需要刷新状态
        try { _web?.EvaluateJavascript("window.__refreshState && window.__refreshState()", null); } catch { }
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
