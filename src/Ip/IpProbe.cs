using System;
using System.Diagnostics;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>
    /// IP 探测的公共底层。
    ///
    /// 重构前 TCP 连接 + 超时 + Close 这段逻辑散在 8 个地方各写一遍：
    ///   HostsManager / HostsUtil / IpPicker×3 / IpQuality / MainForm / ProxyServer
    /// 证书校验回调也重复了 4 次（IpPicker×2、IpQuality、WebIpQuality）。
    ///
    /// 现在统一到这里。最关键的是「证书必须完全有效」这条安全规则——
    /// 以前要改 4 个地方，漏一个就留个洞。
    /// </summary>
    public static class IpProbe
    {
        /// <summary>建一条到 ip:port 的连接（调用方负责关闭）；失败返回 null</summary>
        public static async Task<TcpClient> ConnectAsync(string ip, int port, int timeoutMs,
                                                         CancellationToken ct = default(CancellationToken))
        {
            TcpClient c = new TcpClient();
            try
            {
                c.NoDelay = true;
                Task conn = c.ConnectAsync(ip, port);
                Task done = await Task.WhenAny(conn, Task.Delay(timeoutMs, ct)).ConfigureAwait(false);
                if (done == conn && c.Connected) return c;
                c.Close();
                return null;
            }
            catch
            {
                try { c.Close(); } catch { }
                return null;
            }
        }

        /// <summary>同步 TCP 连通测试</summary>
        public static bool TcpAlive(string ip, int port, int timeoutMs)
        {
            int ms;
            return TcpProbe(ip, port, timeoutMs, out ms);
        }

        /// <summary>同步 TCP 探测，同时返回建连耗时（-1 = 失败）</summary>
        /// <summary>TCP 连通性（不带耗时）：包装 4 参版本，供只需布尔结果的调用方使用。</summary>
        public static bool TcpProbe(string ip, int port, int timeoutMs)
        {
            int ms;
            return TcpProbe(ip, port, timeoutMs, out ms);
        }

        public static bool TcpProbe(string ip, int port, int timeoutMs, out int elapsedMs)
        {
            elapsedMs = -1;
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    Stopwatch sw = Stopwatch.StartNew();
                    Task t = c.ConnectAsync(ip, port);
                    bool ok = t.Wait(timeoutMs) && c.Connected;
                    sw.Stop();
                    elapsedMs = (int)sw.ElapsedMilliseconds;
                    return ok;
                }
            }
            catch { return false; }
        }

        /// <summary>
        /// 创建**强制校验证书**的 SslStream。
        ///
        /// 唯一允许的通过条件是 SslPolicyErrors.None：
        /// 证书链、域名匹配、有效期任何一项不对都拒绝。
        /// 公共网络下"D NS 污染 + 随便一个能握手的 IP"就是靠这条挡住的。
        /// </summary>
        public static SslStream CreateVerifiedSsl(Stream inner)
        {
            return new SslStream(inner, false,
                delegate (object sender, System.Security.Cryptography.X509Certificates.X509Certificate cert,
                          System.Security.Cryptography.X509Certificates.X509Chain chain,
                          SslPolicyErrors errors)
                {
                    return errors == SslPolicyErrors.None;
                });
        }

        /// <summary>
        /// 完整 HTTPS 握手（带 SNI + 证书校验）。成功返回 SslStream，失败返回 null。
        ///
        /// 用途：写 hosts 之前的最后一道验证。
        /// 只看 TCP 通不通会漏掉"能连但握手不稳/证书不对"的节点——
        /// 用户实测遇到过 TCP 214ms 能连、TLS 却 FAIL 的 IP 被写进 hosts。
        /// </summary>
        public static async Task<SslStream> TlsHandshakeAsync(string ip, string host, int timeoutMs,
                                                              CancellationToken ct = default(CancellationToken))
        {
            TcpClient c = await ConnectAsync(ip, 443, timeoutMs, ct).ConfigureAwait(false);
            if (c == null) return null;

            SslStream ssl = null;
            try
            {
                ssl = CreateVerifiedSsl(c.GetStream());
                Task auth = ssl.AuthenticateAsClientAsync(host, null,
                    (System.Security.Authentication.SslProtocols)(3072 | 12288), false);
                Task done = await Task.WhenAny(auth, Task.Delay(timeoutMs, ct)).ConfigureAwait(false);
                if (done != auth) { ssl.Dispose(); c.Close(); return null; }

                try { await auth.ConfigureAwait(false); }
                catch { ssl.Dispose(); c.Close(); return null; }

                if (!ssl.IsAuthenticated) { ssl.Dispose(); c.Close(); return null; }
                return ssl;
            }
            catch
            {
                try { if (ssl != null) ssl.Dispose(); } catch { }
                try { c.Close(); } catch { }
                return null;
            }
        }

        /// <summary>解析 HTTP 状态行：`HTTP/1.1 200 OK` → 200；解析不出返回 -1</summary>
        public static int ParseStatusCode(string head)
        {
            try
            {
                if (string.IsNullOrEmpty(head)) return -1;
                int sp = head.IndexOf(' ');
                if (sp < 0 || sp + 4 > head.Length) return -1;
                int code;
                if (int.TryParse(head.Substring(sp + 1, 3), out code)) return code;
            }
            catch { }
            return -1;
        }
    }
}
