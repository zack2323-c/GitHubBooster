using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    public sealed class ProbeResult
    {
        public string Url;
        public bool Ok;
        public long Length = -1;
        public bool AcceptRanges;
        public string ContentType;
        public string DispositionName;
        public string FinalUrl;
        public string Error;
        public long ElapsedMs;
        /// <summary>响应体开头是否像 HTML/JS 跳转页（有些镜像不返回 Content-Type）。</summary>
        public bool LooksLikeHtml;
        /// <summary>【吞吐】探测时读 256KB 样本测出的字节/秒；0 表示没测出来（读超时/空响应）。</summary>
        public double SpeedBps;
    }

    public static class HttpEngine
    {
        static HttpClient _client;
        /// <summary>探测专用 client：按 timeoutSec 分档缓存（复用连接池，避免每条线路都新建 TLS 握手）。</summary>
        static readonly Dictionary<int, HttpClient> _probeClients = new Dictionary<int, HttpClient>();
        static readonly object _probeLock = new object();
        /// <summary>全局下载用 HttpClient（T-6：可通过 Reset() 重建以清空连接池）</summary>
        public static HttpClient Client { get { return _client; } }
        /// <summary>
        /// 重建 HttpClient（丢弃连接池）。
        ///
        /// 【P1-11】不能直接 Dispose 旧 client —— 下载引擎可能正在用它，
        /// 直接 Dispose 会把正在进行的下载打断。
        /// 正确做法：先把静态引用指向新 client，旧 client 延迟 60 秒再 Dispose，
        /// 给正在进行的请求留出完成时间。
        /// </summary>
        public static void Reset()
        {
            try
            {
                HttpClient old = _client;
                _client = CreateClient(60);
                HttpClient[] oldProbes;
                lock (_probeLock)
                {
                    oldProbes = new List<HttpClient>(_probeClients.Values).ToArray();
                    _probeClients.Clear();
                }
                Util.Log("已重建 HTTP 客户端（连接池已清空）");
                foreach (HttpClient op in oldProbes)
                {
                    Task.Delay(TimeSpan.FromSeconds(60)).ContinueWith(delegate
                    {
                        try { op.Dispose(); } catch { }
                    });
                }

                if (old != null)
                {
                    // 延迟释放：正在跑的下载还能继续用完手中的请求
                    Task.Delay(TimeSpan.FromSeconds(60)).ContinueWith(delegate
                    {
                        try { old.Dispose(); } catch { }
                    });
                }
            }
            catch (Exception ex) { Util.Log("重建 HTTP 客户端失败: " + ex.Message); }
        }

        static HttpClient CreateClient(int timeoutSeconds)
        {
            HttpClientHandler h = new HttpClientHandler();
            h.AllowAutoRedirect = true;
            h.MaxAutomaticRedirections = 10;
            h.AutomaticDecompression = DecompressionMethods.None;
            h.UseProxy = false;   // 直连，避免受系统代理影响
            h.UseCookies = false;
            h.MaxConnectionsPerServer = 64;

            HttpClient c = new HttpClient(h);
            c.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
            c.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
            c.DefaultRequestHeaders.Accept.ParseAdd("*/*");
            return c;
        }

        static HttpEngine()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11;
            ServicePointManager.DefaultConnectionLimit = 256;
            ServicePointManager.Expect100Continue = false;

            // 不要在这里无脑关闭证书校验。
            //
            // 之前是 `ServerCertificateValidationCallback = delegate { return true; }`，
            // 等于整个下载通道（含第三方镜像）都不验证证书——
            // 镜像被劫持时下回来的文件直接就是攻击者给的内容。
            // 现在走 .NET 默认校验；如果某个镜像证书确实有问题，
            // 会在探测阶段被淘汰，而不是悄悄接受坏证书。

            // T-6：DNS 缓存 30 秒 + 连接池可重建，避免 hosts 换 IP 后还在用旧连接
            try { ServicePointManager.DnsRefreshTimeout = 30000; } catch { }

            _client = CreateClient(60);
        }

        /// <summary>按超时分档取探测 client（_probeClient ?? NewClient 的旧写法让 timeoutSec 永远不生效）。</summary>
        static HttpClient ProbeClient(int timeoutSec)
        {
            if (timeoutSec <= 0) timeoutSec = 10;
            lock (_probeLock)
            {
                HttpClient c;
                if (!_probeClients.TryGetValue(timeoutSec, out c) || c == null)
                {
                    c = CreateClient(timeoutSec);
                    _probeClients[timeoutSec] = c;
                }
                return c;
            }
        }

        public const string UserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36";

        public static HttpClient NewClient(int timeoutSeconds)
        {
            return CreateClient(timeoutSeconds);
        }

        public static async Task<ProbeResult> ProbeAsync(string url, CancellationToken ct, int timeoutSec)
        {
            ProbeResult pr = new ProbeResult();
            pr.Url = url;
            DateTime t0 = DateTime.UtcNow;
            try
            {
                // 【小优化】复用探测 client：一个任务 13 条线路，原来每条都 NewClient 一次
                HttpClient c = ProbeClient(timeoutSec);
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    // 【吞吐】探测不再只取 1 字节：拉 256KB 样本，既能拿总长也能测吞吐
                    req.Headers.Range = new RangeHeaderValue(0, 256 * 1024 - 1);
                    req.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
                    using (HttpResponseMessage resp = await c.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                    {
                        pr.Ok = resp.IsSuccessStatusCode;
                        pr.FinalUrl = resp.RequestMessage != null && resp.RequestMessage.RequestUri != null
                            ? resp.RequestMessage.RequestUri.ToString() : url;
                        pr.ContentType = resp.Content.Headers.ContentType == null ? "" : resp.Content.Headers.ContentType.MediaType;
                        if (!pr.Ok)
                        {
                            pr.Error = "HTTP " + (int)resp.StatusCode;
                            return pr;
                        }
                        if (resp.StatusCode == HttpStatusCode.PartialContent)
                        {
                            pr.AcceptRanges = true;
                            ContentRangeHeaderValue cr = resp.Content.Headers.ContentRange;
                            if (cr != null && cr.Length.HasValue) pr.Length = cr.Length.Value;
                        }
                        else
                        {
                            pr.AcceptRanges = resp.Headers.AcceptRanges.Contains("bytes");
                            if (resp.Content.Headers.ContentLength.HasValue)
                                pr.Length = resp.Content.Headers.ContentLength.Value;
                        }
                        ContentDispositionHeaderValue cd = resp.Content.Headers.ContentDisposition;
                        if (cd != null && !string.IsNullOrEmpty(cd.FileName))
                            pr.DispositionName = cd.FileName.Trim('"');

                        // 【吞吐】读 256KB 样本计时；读超时/出错不影响 Ok，只是没有速度数据
                        try
                        {
                            DateTime t1 = DateTime.UtcNow;
                            long got = 0;
                            byte[] head = new byte[2048];
                            int headLen = 0;
                            using (Stream s = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            {
                                byte[] buf = new byte[16384];
                                while (got < 256 * 1024)
                                {
                                    Task<int> readTask = s.ReadAsync(buf, 0, buf.Length, ct);
                                    Task done = await Task.WhenAny(readTask, Task.Delay(3000, ct)).ConfigureAwait(false);
                                    if (done != readTask) break;
                                    int n = readTask.Result;
                                    if (n <= 0) break;
                                    if (headLen < head.Length)
                                    {
                                        int copy = Math.Min(n, head.Length - headLen);
                                        Array.Copy(buf, 0, head, headLen, copy);
                                        headLen += copy;
                                    }
                                    got += n;
                                }
                            }
                            pr.LooksLikeHtml = ContentGuard.LooksLikeHtml(head, headLen);
                            double readMs = (DateTime.UtcNow - t1).TotalMilliseconds;
                            if (got > 0 && readMs > 0) pr.SpeedBps = got * 1000.0 / readMs;
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                pr.Ok = false;
                pr.Error = ex is TaskCanceledException ? "超时" : ex.Message;
            }
            finally
            {
                pr.ElapsedMs = (long)(DateTime.UtcNow - t0).TotalMilliseconds;
            }
            return pr;
        }

    }
}
