using GeZi.Mobile.Backend;

// GeZi headless host(Docker / NAS):同一套 Backend + WebView UI,浏览器访问 http://<host>:49527/
Console.WriteLine("[GeZi] headless starting ...");

var port = 49527;
if (int.TryParse(Environment.GetEnvironmentVariable("GEZI_PORT"), out var p) && p > 0) port = p;

Console.WriteLine($"[GeZi] data dir : {Platform.DataDir}");
Console.WriteLine($"[GeZi] out dir : {DownloadService.EffectiveOutDir()}");

ApiServer.Start(port);
Console.WriteLine($"[GeZi] UI      : http://0.0.0.0:{ApiServer.Port}/");

var quit = new ManualResetEventSlim(false);
Console.CancelKeyPress += (_, e) => { e.Cancel = true; quit.Set(); };
AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { DownloadService.Shutdown(); } catch { } };

quit.Wait();
Console.WriteLine("[GeZi] shutting down ...");
DownloadService.Shutdown();
