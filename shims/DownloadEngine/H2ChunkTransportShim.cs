// GeZiMobile 移植垫片：原 H2ChunkTransport 依赖 Windows 专用的 WinHttpHandler。
// Linux/Android 上排除原实现，由本垫片回退到托管 HttpClientChunkTransport。
using System;
using System.Threading;
using System.Threading.Tasks;

namespace GeZi.DownloadEngine.Transport
{
    public sealed class H2ChunkTransport : IChunkTransport
    {
        public static readonly H2ChunkTransport Instance = new H2ChunkTransport();

        public static Action<string> Log;

        private H2ChunkTransport() { }

        public static void EnableAimd(bool enabled) { }

        public static void SetTargetStreams(int targetStreams) { }

        // v2.5.0 起上游在暂停/建连路径调用此计数；回退传输无连接退役概念，空实现
        public static void AddSuppressRetire(bool on) { }

        public string Name => "h2-shim";

        public Task<ChunkResponse> OpenAsync(ChunkRequest request, CancellationToken cancel)
            => HttpClientChunkTransport.Instance.OpenAsync(request, cancel);
    }
}
