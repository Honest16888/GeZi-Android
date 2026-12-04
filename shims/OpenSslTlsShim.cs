// GeZiMobile 移植垫片：用托管 HttpClient 复刻 OpenSslTls 的公共 API。
// 原实现 P/Invoke Windows x64 的 libssl-3-x64.dll（TLS 指纹通道），Android 上不可用。
// 这里保留完全一致的调用面（IsAvailable/Get/Post/Send/OpenChunk/Response/OpenChunkStream），
// 底层改为 SocketsHttpHandler + HttpClient；是否能过 pan.quark.cn 的 ALB 指纹墙由真机实测决定。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GeZi.Core.Support
{
    public static class OpenSslTls
    {
        private static readonly Lazy<HttpClient> _client = new Lazy<HttpClient>(() =>
        {
            var handler = new SocketsHttpHandler
            {
                UseProxy = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                ConnectTimeout = TimeSpan.FromSeconds(15),
                AutomaticDecompression = DecompressionMethods.All,
            };
            var c = new HttpClient(handler, disposeHandler: false);
            c.DefaultRequestVersion = HttpVersion.Version11;
            return c;
        });

        public static bool IsAvailable { get { return true; } }
        public static string VersionString { get { return "gezi-mobile-httpclient"; } }
        public static string ProbeError { get { return ""; } }

        public sealed class Response
        {
            public int StatusCode = -1;
            public string RawHeaders = "";
            public string Body = "";
            public readonly List<KeyValuePair<string, string>> Cookies = new List<KeyValuePair<string, string>>();
            public bool Truncated;
            public bool Ok { get { return StatusCode >= 200 && StatusCode < 400; } }
        }

        private static readonly string[] HopByHop = { "connection", "keep-alive", "transfer-encoding", "te", "trailer", "proxy-authenticate", "proxy-authorization", "upgrade" };

        public static Response Get(string host, string pathAndQuery,
            IDictionary<string, string> headers = null, int timeoutMs = 20000)
        {
            return Send(host, "GET", pathAndQuery, headers, null, timeoutMs);
        }

        public static Response Post(string host, string pathAndQuery,
            IDictionary<string, string> headers = null, string jsonBody = null,
            int timeoutMs = 20000)
        {
            return Send(host, "POST", pathAndQuery, headers, jsonBody ?? "", timeoutMs);
        }

        public static Response Send(string host, string method, string pathAndQuery,
            IDictionary<string, string> headers, string body, int timeoutMs)
        {
            if (string.IsNullOrEmpty(host)) throw new ArgumentNullException("host");
            if (string.IsNullOrEmpty(method)) method = "GET";
            if (string.IsNullOrEmpty(pathAndQuery)) pathAndQuery = "/";
            if (!pathAndQuery.StartsWith("/")) pathAndQuery = "/" + pathAndQuery;

            var url = "https://" + host + pathAndQuery;
            using (var req = new HttpRequestMessage(new HttpMethod(method), url))
            {
                if (!string.IsNullOrEmpty(body))
                    req.Content = new StringContent(body, Encoding.UTF8);

                if (headers != null)
                {
                    foreach (var kv in headers)
                    {
                        if (string.IsNullOrEmpty(kv.Key)) continue;
                        if (string.Equals(kv.Key, "Host", StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.Equals(kv.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                        {
                            if (req.Content != null)
                                req.Content.Headers.TryAddWithoutValidation("Content-Type", kv.Value);
                            continue;
                        }
                        if (!req.Headers.TryAddWithoutValidation(kv.Key, kv.Value ?? ""))
                        {
                            if (req.Content != null)
                                req.Content.Headers.TryAddWithoutValidation(kv.Key, kv.Value ?? "");
                        }
                    }
                }

                using (var cts = new CancellationTokenSource(timeoutMs))
                using (var resp = _client.Value.Send(req, HttpCompletionOption.ResponseContentRead, cts.Token))
                {
                    var result = new Response();
                    result.StatusCode = (int)resp.StatusCode;

                    var raw = new StringBuilder();
                    raw.Append("HTTP/1.1 ").Append((int)resp.StatusCode).Append(' ').Append(resp.ReasonPhrase ?? "").Append("\r\n");
                    foreach (var h in resp.Headers)
                        foreach (var v in h.Value)
                            raw.Append(h.Key).Append(": ").Append(v).Append("\r\n");
                    if (resp.Content != null)
                        foreach (var h in resp.Content.Headers)
                            foreach (var v in h.Value)
                                raw.Append(h.Key).Append(": ").Append(v).Append("\r\n");
                    raw.Append("\r\n");
                    result.RawHeaders = raw.ToString();

                    foreach (var h in resp.Headers)
                    {
                        if (string.Equals(h.Key, "Set-Cookie", StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (var v in h.Value)
                            {
                                var semi = v.IndexOf(';');
                                var nv = semi >= 0 ? v.Substring(0, semi) : v;
                                var eq = nv.IndexOf('=');
                                if (eq > 0)
                                    result.Cookies.Add(new KeyValuePair<string, string>(nv.Substring(0, eq).Trim(), nv.Substring(eq + 1).Trim()));
                            }
                        }
                    }

                    byte[] bytes = resp.Content == null
                        ? new byte[0]
                        : resp.Content.ReadAsByteArrayAsync(cts.Token).GetAwaiter().GetResult();
                    if (bytes.Length >= 16 * 1024 * 1024) result.Truncated = true;
                    var charset = resp.Content?.Headers?.ContentType?.CharSet;
                    Encoding enc;
                    try { enc = string.IsNullOrEmpty(charset) ? Encoding.UTF8 : Encoding.GetEncoding(charset); }
                    catch { enc = Encoding.UTF8; }
                    result.Body = enc.GetString(bytes);
                    return result;
                }
            }
        }

        /// <summary>Range 取流（UC CDN 分片下载用）。headers 必须含 Range。</summary>
        public static OpenChunkStream OpenChunk(string host, string pathAndQuery,
            IDictionary<string, string> headers, int timeoutMs, int readTimeoutMs = 0,
            long expectedBytes = 0)
        {
            if (string.IsNullOrEmpty(host)) throw new ArgumentNullException("host");
            if (string.IsNullOrEmpty(pathAndQuery)) pathAndQuery = "/";
            if (!pathAndQuery.StartsWith("/")) pathAndQuery = "/" + pathAndQuery;

            var url = "https://" + host + pathAndQuery;
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (headers != null)
            {
                foreach (var kv in headers)
                {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    if (string.Equals(kv.Key, "Host", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!req.Headers.TryAddWithoutValidation(kv.Key, kv.Value ?? ""))
                        req.Headers.TryAddWithoutValidation(kv.Key, kv.Value ?? "");
                }
            }

            var cts = new CancellationTokenSource(timeoutMs);
            var resp = _client.Value.Send(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            var stream = resp.Content.ReadAsStream(cts.Token);

            var result = new OpenChunkStream(resp, stream, readTimeoutMs > 0 ? readTimeoutMs : timeoutMs);
            result.CaptureFromResponse(resp);

            // 解析 Content-Range: bytes start-end/total
            if (resp.Content.Headers.ContentRange != null)
            {
                var cr = resp.Content.Headers.ContentRange;
                if (cr.From.HasValue) result.SetContentRange(cr.From.Value, cr.To, cr.Length);
            }
            return result;
        }

        public static string VerifyErrorText(long verifyResult)
        {
            return "verify=" + verifyResult;
        }

        /// <summary>Range 流：持有底层 HttpResponseMessage，读完即弃。</summary>
        public sealed class OpenChunkStream : Stream
    {
        private readonly HttpResponseMessage _resp;
        private readonly Stream _inner;
        private readonly int _readTimeoutMs;
        private bool _disposed;

        internal OpenChunkStream(HttpResponseMessage resp, Stream inner, int readTimeoutMs)
        {
            _resp = resp;
            _inner = inner;
            _readTimeoutMs = readTimeoutMs;
        }

        public int StatusCode { get; private set; }
        public string RawHeaders { get; private set; }
        public long ContentRangeStart { get; private set; }
        public long ContentRangeTotal { get; private set; } = -1;
        public string ETag { get; private set; }
        public string LastModified { get; private set; }

        internal void SetContentRange(long start, long? end, long? total)
        {
            ContentRangeStart = start;
            if (total.HasValue) ContentRangeTotal = total.Value;
        }

        internal void CaptureFromResponse(HttpResponseMessage resp)
        {
            StatusCode = (int)resp.StatusCode;
            ETag = resp.Headers.ETag?.ToString();
            LastModified = resp.Content.Headers.LastModified?.ToString("R");
            var sb = new StringBuilder();
            foreach (var h in resp.Headers)
                foreach (var v in h.Value)
                    sb.Append(h.Key).Append(": ").Append(v).Append("\r\n");
            RawHeaders = sb.ToString();
        }

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return -1; } }
        public override long Position
        {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_disposed) throw new ObjectDisposedException("OpenChunkStream");
            // Stream.Read 无 CancellationToken 重载：同步读靠底层流自身的超时/关闭兜底
            return _inner.Read(buffer, offset, count);
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (_disposed) throw new ObjectDisposedException("OpenChunkStream");
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                linked.CancelAfter(_readTimeoutMs);
                try { return await _inner.ReadAsync(buffer, offset, count, linked.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new IOException("OpenChunkStream read timeout (" + _readTimeoutMs + " ms)");
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                try { _inner.Dispose(); } catch { }
                try { _resp.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
        }
    }
}
