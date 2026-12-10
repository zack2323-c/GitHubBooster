using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>
    /// 本地 HTTP 代理：HTTPS 走 CONNECT 隧道，对 GitHub 域名使用优选 IP，
    /// 其余域名正常直连。相当于给浏览器加了一层"智能线路选择 + 自动重试"。
    /// </summary>
    public sealed class ProxyServer
    {
        readonly int _preferredPort;
        int _port;
        TcpListener _listener;
        CancellationTokenSource _cts;
        readonly List<TcpClient> _clients = new List<TcpClient>();
        readonly object _clientsLock = new object();
        public bool Running { get; private set; }

        // P4：首包/空闲断开阈值（毫秒）。默认 10s / 60s / 120s，测试可调小做行为验证。
        public static int FirstPacketTimeoutMs = 10000;
        public static int TunnelIdleMs = 60000;
        public static int HttpIdleMs = 120000;
        public int Port { get { return _port; } }
        public long TotalBytes;
        public int ActiveConnections;
        public string LastError = "";

        static readonly HashSet<string> SmartHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "github.com", "api.github.com", "codeload.github.com", "gist.github.com",
            "github.githubassets.com", "avatars.githubusercontent.com",
            "raw.githubusercontent.com", "objects.githubusercontent.com",
            "release-assets.githubusercontent.com", "github.io",
            "githubusercontent.com", "githubassets.com", "github-cloud.s3.amazonaws.com",
            "github.com.cnpmjs.org",
            // VSCode / GitHub 账号登录、Copilot、Codespaces 会用到
            "github.dev", "vscode.dev", "github.com", "uploads.github.com",
            "github-cloud.githubusercontent.com", "ghcr.io",
            "api.githubcopilot.com", "copilot-proxy.githubusercontent.com",
            "objects-origin.githubusercontent.com", "github-releases.githubusercontent.com",
            "collector.github.com", "alive.github.com", "githubapp.com"
        };

        public ProxyServer(int port) { _preferredPort = port; _port = port; }

        public static bool IsSmartHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            if (SmartHosts.Contains(host)) return true;
            foreach (string s in SmartHosts)
                if (host.EndsWith("." + s, StringComparison.OrdinalIgnoreCase)) return true;
            if (host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase)) return true;
            if (host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)) return true;
            if (host.EndsWith(".githubassets.com", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public void Start()
        {
            _cts = new CancellationTokenSource();
            SocketException lastEx = null;
            _listener = null;

            // 1) 首选端口如果被"自己"的残留进程占着，先清掉再试
            if (PortUtil.GetListenerPid(_preferredPort) > 0)
            {
                if (PortUtil.TryReleaseOwnPort(_preferredPort))
                    Util.Log("已释放本程序残留进程占用的端口 " + _preferredPort);
            }

            // 2) 从首选端口往后找一个能用的
            for (int p = _preferredPort; p <= _preferredPort + 30 && p <= 65535; p++)
            {
                try
                {
                    TcpListener l = new TcpListener(IPAddress.Loopback, p);
                    l.Start();
                    _listener = l;
                    _port = p;
                    break;
                }
                catch (SocketException ex)
                {
                    lastEx = ex;
                }
            }

            if (_listener == null)
            {
                string who = PortUtil.DescribeOwner(_preferredPort);
                throw new Exception("端口 " + _preferredPort + " ~ " + (_preferredPort + 30) +
                    " 全部被占用" + (who.Length > 0 ? "（" + _preferredPort + " 被 " + who + " 占用）" : "") +
                    "。请关闭占用这些端口的程序后重试。");
            }
            Running = true;
            Task.Run(delegate { AcceptLoop(_cts.Token); });
            Task.Run(delegate { WarmUp(); });
            Util.Log("代理已启动 127.0.0.1:" + _port + (_port != _preferredPort ? "（" + _preferredPort + " 被占用，已自动换端口）" : ""));
        }

        /// <summary>启动后预热常用域名的 IP，避免第一次访问 GitHub 时卡一两秒</summary>
        async Task WarmUp()
        {
            string[] hosts = { "github.com", "api.github.com", "github.githubassets.com", "avatars.githubusercontent.com" };
            foreach (string h in hosts)
            {
                if (!Running) return;
                try { await IpPicker.PickAsync(h, 443, _cts.Token).ConfigureAwait(false); }
                catch { }
            }
            Util.Log("代理域名预热完成");
        }

        public void Stop()
        {
            try
            {
                Running = false;
                if (_cts != null) _cts.Cancel();
                if (_listener != null) { _listener.Stop(); _listener = null; }

                // 主动关掉所有还在处理的连接，别让它们挂着占端口/线程
                List<TcpClient> snapshot;
                lock (_clientsLock) { snapshot = new List<TcpClient>(_clients); _clients.Clear(); }
                foreach (TcpClient c in snapshot)
                {
                    try { c.Close(); } catch { }
                }
                ActiveConnections = 0;
                Util.Log("代理已停止（关闭 " + snapshot.Count + " 条残留连接）");
            }
            catch { }
        }

        async Task AcceptLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && Running)
            {
                TcpClient client = null;
                try
                {
                    client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                }
                catch { if (ct.IsCancellationRequested) break; continue; }
                TcpClient c = client;
                Task.Run(delegate { HandleClient(c, ct); });
            }
        }

        /// <summary>
        /// 生成 PAC（Proxy Auto-Config）。
        ///
        /// 只有 GitHub 相关域名走代理，其余全部 DIRECT。
        /// 这样系统代理不再"接管所有应用"：
        ///   - 豆包 / Chrome / Electron 这些非 GitHub 流量完全直连，零影响
        ///   - 代理挂掉时最多 GitHub 打不开，其他应用照常
        /// </summary>
        string BuildPac()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("function FindProxyForURL(url, host) {");
            sb.AppendLine("    host = host.toLowerCase();");
            sb.AppendLine("    var gh = (");
            foreach (string d in SmartHosts)
            {
                sb.AppendLine("        host === \"" + d + "\" ||");
            }
            sb.AppendLine(@"        /\.github\.com$/.test(host) ||");
            sb.AppendLine(@"        /\.githubusercontent\.com$/.test(host) ||");
            sb.AppendLine(@"        /\.githubassets\.com$/.test(host) ||");
            sb.AppendLine(@"        /\.githubcopilot\.com$/.test(host) ||");
            sb.AppendLine(@"        /\.ghcr\.io$/.test(host)");
            sb.AppendLine("    );");
            sb.AppendLine("    if (gh) return \"PROXY 127.0.0.1:" + _port + "; DIRECT\";");
            sb.AppendLine("    return \"DIRECT\";");
            sb.AppendLine("}");
            return sb.ToString();
        }

        async Task HandleClient(TcpClient client, CancellationToken ct)
        {
            Interlocked.Increment(ref ActiveConnections);
            lock (_clientsLock) { _clients.Add(client); }
            try
            {
                client.NoDelay = true;
                using (client)
                using (NetworkStream ns = client.GetStream())
                {
                    string header = await ReadHeader(ns, ct).ConfigureAwait(false);
                    if (header == null) return;
                    string[] lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None);
                    if (lines.Length == 0) return;
                    string[] first = lines[0].Split(' ');
                    if (first.Length < 2) return;
                    string method = first[0];
                    string target = first[1];

                    // PAC 文件：系统代理用 AutoConfigURL 指向这里。
                    // 代理没在跑时拿不到 PAC，Windows 会退回直连——
                    // 也就是"代理挂了只有 GitHub 受影响，其他应用照常上网"。
                    if (method.Equals("GET", StringComparison.OrdinalIgnoreCase) &&
                        target.IndexOf("/proxy.pac", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        byte[] pac = Encoding.UTF8.GetBytes(BuildPac());
                        string head = "HTTP/1.1 200 OK\r\n" +
                                      "Content-Type: application/x-ns-proxy-autoconfig\r\n" +
                                      "Content-Length: " + pac.Length + "\r\n" +
                                      "Cache-Control: no-store\r\n" +
                                      "Connection: close\r\n\r\n";
                        byte[] hb = Encoding.ASCII.GetBytes(head);
                        await ns.WriteAsync(hb, 0, hb.Length).ConfigureAwait(false);
                        await ns.WriteAsync(pac, 0, pac.Length).ConfigureAwait(false);
                        return;
                    }

                    if (method.Equals("CONNECT", StringComparison.OrdinalIgnoreCase))
                    {
                        string host; int port;
                        if (!ParseHostPort(target, out host, out port)) return;
                        Upstream upstream = await ConnectUpstream(host, port, ct).ConfigureAwait(false);
                        if (upstream == null || upstream.Client == null)
                        {
                            byte[] fail = Encoding.ASCII.GetBytes("HTTP/1.1 502 Bad Gateway\r\n\r\n");
                            await ns.WriteAsync(fail, 0, fail.Length).ConfigureAwait(false);
                            return;
                        }
                        byte[] ok = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\nProxy-Agent: GitHubBooster\r\n\r\n");
                        await ns.WriteAsync(ok, 0, ok.Length).ConfigureAwait(false);
                        using (upstream.Client)
                        {
                            await Pump(ns, upstream.Client.GetStream(), ct, host, true, upstream.PickedIp).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        await HandlePlainHttp(ns, header, ct).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex)
            {
                Util.Log("代理连接异常: " + ex.Message);
            }
            finally
            {
                Interlocked.Decrement(ref ActiveConnections);
                lock (_clientsLock) { _clients.Remove(client); }
            }
        }

        async Task HandlePlainHttp(NetworkStream client, string header, CancellationToken ct)
        {
            string[] lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');
            if (first.Length < 3) return;
            string url = first[1];
            int idx = url.IndexOf("://", StringComparison.Ordinal);
            string scheme = idx > 0 ? url.Substring(0, idx) : "http";
            string rest = idx > 0 ? url.Substring(idx + 3) : url;
            int slash = rest.IndexOf('/');
            string hostPart = slash >= 0 ? rest.Substring(0, slash) : rest;
            string path = slash >= 0 ? rest.Substring(slash) : "/";
            string host; int port;
            // 【P2-01】明文 HTTP 默认 80，不是 443。
            //
            // ParseHostPort 的默认值是 443（给 CONNECT 用的），
            // 这里如果直接沿用它，`http://example.com/`（无端口）会被连到 443，
            // 服务器回 TLS 握手包，代理收到一堆乱码。
            int defaultPort = scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? 443 : 80;
            if (!ParseHostPort(hostPart, out host, out port) || hostPart.IndexOf(':') < 0)
                port = defaultPort;

            Upstream upstream = await ConnectUpstream(host, port, ct).ConfigureAwait(false);
            if (upstream == null || upstream.Client == null)
            {
                byte[] fail = Encoding.ASCII.GetBytes("HTTP/1.1 502 Bad Gateway\r\n\r\n");
                await client.WriteAsync(fail, 0, fail.Length).ConfigureAwait(false);
                return;
            }
            using (upstream.Client)
            {
                StringBuilder sb = new StringBuilder();
                sb.Append(first[0]).Append(' ').Append(path).Append(' ').Append(first[2]).Append("\r\n");
                for (int i = 1; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    if (ln.Length == 0) continue;
                    if (ln.StartsWith("Proxy-Connection", StringComparison.OrdinalIgnoreCase)) continue;
                    if (ln.StartsWith("Proxy-Authorization", StringComparison.OrdinalIgnoreCase)) continue;
                    sb.Append(ln).Append("\r\n");
                }
                sb.Append("\r\n");
                byte[] req = Encoding.UTF8.GetBytes(sb.ToString());
                NetworkStream us = upstream.Client.GetStream();
                await us.WriteAsync(req, 0, req.Length).ConfigureAwait(false);
                await Pump(client, us, ct, host, false, upstream.PickedIp).ConfigureAwait(false);
            }
        }

        async Task<Upstream> ConnectUpstream(string host, int port, CancellationToken ct)
        {
            bool smart = IsSmartHost(host);

            // 链路不稳时，单个"最优 IP"经常连得上却传不动（TCP 通、TLS 通、数据丢包），
            // 所以这里一次拿一整组 TLS 握手成功的 IP，按快慢依次试，全都失败才回落到系统 DNS。
            List<string> targets = new List<string>();
            if (smart)
            {
                try
                {
                    // 优先用 IP 池（与 hosts/下载共用同一批优选结果）；
                    // 池里没有该域名时才现选，池 IP 会和现选结果一起参与并行竞速。
                    string pooledIp = IpPool.TryGet(host);
                    if (!string.IsNullOrEmpty(pooledIp))
                    {
                        if (!targets.Contains(pooledIp)) targets.Add(pooledIp);
                        Util.Log("代理：使用 IP 池 " + host + " → " + pooledIp);
                    }
                    List<string> ips = await IpPicker.PickAllAsync(host, port, ct, true, PickMode.Full, true).ConfigureAwait(false);   // 代理 fallback：允许未知延迟候选
                    if (ips != null)
                    {
                        // T-2：先剔掉被拉黑的 IP（连续失败 3 次 / 分数严重退化），
                        // 否则每次都会先试同一个坏 IP，白白等 5 秒超时
                        ips = IpHealthTracker.Filter(ips);
                        for (int i = 0; i < ips.Count && i < 4; i++) if (!targets.Contains(ips[i])) targets.Add(ips[i]);
                    }
                }
                catch { }
            }
            targets.Add(host);

            // 并行竞速：前 3 个优选 IP 同时连，2.5 秒内先连上的胜出。
            // 原来是顺序试（每个最多 2×5 秒），弱网下光建连就能拖十几秒。
            int raceN = Math.Min(3, Math.Max(0, targets.Count - 1));
            if (raceN > 0)
            {
                List<Task<KeyValuePair<string, TcpClient>>> races = new List<Task<KeyValuePair<string, TcpClient>>>();
                for (int i = 0; i < raceN; i++)
                {
                    string ip = targets[i];
                    races.Add(Task.Run(async delegate
                    {
                        try
                        {
                            TcpClient c = new TcpClient();
                            c.NoDelay = true;
                            Task conn = c.ConnectAsync(ip, port);
                            Task done = await Task.WhenAny(conn, Task.Delay(2500)).ConfigureAwait(false);
                            if (done == conn && c.Connected)
                                return new KeyValuePair<string, TcpClient>(ip, c);
                            try { c.Close(); } catch { }
                        }
                        catch { }
                        return new KeyValuePair<string, TcpClient>(ip, null);
                    }));
                }
                while (races.Count > 0)
                {
                    Task<KeyValuePair<string, TcpClient>> done = await Task.WhenAny(races).ConfigureAwait(false);
                    races.Remove(done);
                    KeyValuePair<string, TcpClient> kv = default(KeyValuePair<string, TcpClient>);
                    try { kv = await done.ConfigureAwait(false); } catch { }
                    if (kv.Value != null)
                    {
                        Util.Log("代理连接 {0}:{1} -> {2} (并行竞速)", host, port, kv.Key);
                        return new Upstream { Client = kv.Value, PickedIp = kv.Key };

                    }
                    if (!string.IsNullOrEmpty(kv.Key)) IpHealthTracker.ReportFailure(kv.Key, "并行竞速连接失败");
                }
            }

            // 竞速都没连上：退回系统 DNS 直连
            try
            {
                TcpClient c = new TcpClient();
                c.NoDelay = true;
                Task conn = c.ConnectAsync(host, port);
                Task done = await Task.WhenAny(conn, Task.Delay(5000, ct)).ConfigureAwait(false);
                if (done == conn && c.Connected)
                {
                    Util.Log("代理连接 {0}:{1} -> 系统 DNS", host, port);
                    return new Upstream { Client = c, PickedIp = null };

                }
                try { c.Close(); } catch { }
            }
            catch (Exception ex) { LastError = ex.Message; }

            if (smart) IpPicker.Invalidate(host);
            return null;
        }



        // ---- 失败统计：给网页加速页的「当前线路」区块用 ----
        public static int StatSuccess;
        public static int StatFail;
        public static string StatLastFail = "";
        public static string StatLastIp = "";

        /// <summary>上游连接结果：客户端 + 本次实际使用的优选 IP（系统 DNS 为 null）</summary>
        sealed class Upstream
        {
            public TcpClient Client;
            public string PickedIp;
        }

        static void ReportStat(bool ok, string ip, string reason)
        {
            try
            {
                if (ok) System.Threading.Interlocked.Increment(ref StatSuccess);
                else
                {
                    System.Threading.Interlocked.Increment(ref StatFail);
                    StatLastFail = reason ?? "";
                }
                if (!string.IsNullOrEmpty(ip)) StatLastIp = ip;
            }
            catch { }
        }

        async Task<bool> Pump(NetworkStream a, NetworkStream b, CancellationToken ct, string host, bool tunnel, string pickedIp)
        {
            // 首包/空闲看门狗。
            //
            // 目的：链路被静默丢包时，连接会一直挂着不动，浏览器只能干等到超时。
            // 阈值必须分阶段——以前一律 15 秒就切，结果把正常的慢响应也误杀了。
            //
            //   首包阶段：10 秒内一个字都没收到 -> 判定死链路，断开 + 作废缓存（让下一次换 IP）
            //   已通阶段：隧道（HTTPS 页面）60 秒无数据才断（BUG-38：30 秒会误杀正常空闲连接）；
            //             普通 HTTP 保持 120 秒。已通后的空闲断开**不算失败、不清缓存**。
            long lastActivity = DateTime.UtcNow.Ticks;
            int gotData = 0;
            int watchdogFired = 0;
            int firstPacketTimeout = 0;
            Action touch = delegate
            {
                Interlocked.Exchange(ref lastActivity, DateTime.UtcNow.Ticks);
                Interlocked.Exchange(ref gotData, 1);
            };

            Task t1 = CopyAsync(a, b, ct, touch);
            Task t2 = CopyAsync(b, a, ct, touch);

            Task watchdog = Task.Run(async delegate
            {
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        await Task.Delay(200, ct).ConfigureAwait(false);
                        long idleMs = (DateTime.UtcNow.Ticks - Interlocked.Read(ref lastActivity)) / TimeSpan.TicksPerMillisecond;
                        bool hasData = Interlocked.CompareExchange(ref gotData, 0, 0) == 1;
                        int limit = hasData ? (tunnel ? TunnelIdleMs : HttpIdleMs) : FirstPacketTimeoutMs;
                        if (idleMs >= limit)
                        {
                            Interlocked.Exchange(ref watchdogFired, 1);
                            if (!hasData) Interlocked.Exchange(ref firstPacketTimeout, 1);
                            Util.Log("连接静默 {0}s（{1}），主动断开",
                                idleMs / 1000.0, hasData ? "已通后正常空闲，不算失败" : "首包始终没来，换 IP 重试");
                            try { a.Close(); } catch { }
                            try { b.Close(); } catch { }
                            return;
                        }
                    }
                }
                catch { }
            }, ct);

            await Task.WhenAny(t1, t2).ConfigureAwait(false);
            try { await Task.WhenAll(t1, t2).ConfigureAwait(false); } catch { }

            // 结果回写：只有「首包没来」算失败并作废缓存；
            // 已通之后的空闲断开视为正常结束（浏览器关页面/keep-alive 到期），不惩罚该 IP。
            bool fired = Interlocked.CompareExchange(ref watchdogFired, 0, 0) != 0;
            bool fpTimeout = Interlocked.CompareExchange(ref firstPacketTimeout, 0, 0) != 0;
            bool ok = !(fired && fpTimeout);
            string ip = pickedIp;
            ReportStat(ok, ip, ok ? null : "首包超时，已换 IP");
            if (ip != null)
            {
                if (ok) IpHealthTracker.ReportSuccess(ip, -1, -1);
                else
                {
                    IpHealthTracker.ReportFailure(ip, "首包超时");
                    try { IpPicker.Invalidate(host); } catch { }   // 下次请求重新选路
                    try { IpPool.Remove(host, ip); } catch { }     // 池里这条坏 IP 也删掉，避免下次还优先用它
                }
            }
            return ok;
        }

        async Task CopyAsync(NetworkStream from, NetworkStream to, CancellationToken ct, Action touch)
        {
            byte[] buf = new byte[32768];
            try
            {
                while (true)
                {
                    int n = await from.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false);
                    if (n <= 0) break;
                    await to.WriteAsync(buf, 0, n, ct).ConfigureAwait(false);
                    Interlocked.Add(ref TotalBytes, n);
                    if (touch != null) touch();
                }
            }
            catch { }
        }

        static async Task<string> ReadHeader(NetworkStream ns, CancellationToken ct)
        {
            MemoryStream ms = new MemoryStream();
            byte[] one = new byte[1];
            int matched = 0;
            DateTime deadline = DateTime.UtcNow.AddSeconds(20);
            while (DateTime.UtcNow < deadline)
            {
                int n = await ns.ReadAsync(one, 0, 1, ct).ConfigureAwait(false);
                if (n <= 0) break;
                ms.WriteByte(one[0]);
                if (one[0] == '\n') matched++; else if (one[0] != '\r') matched = 0;
                if (matched >= 2) break;
                if (ms.Length > 64 * 1024) break;
            }
            if (ms.Length == 0) return null;
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        static bool ParseHostPort(string s, out string host, out int port)
        {
            host = ""; port = 443;
            if (string.IsNullOrEmpty(s)) return false;
            int colon = s.LastIndexOf(':');
            if (colon > 0 && colon < s.Length - 1 && !s.Contains("]"))
            {
                host = s.Substring(0, colon);
                int.TryParse(s.Substring(colon + 1), out port);
            }
            else host = s.Trim('[', ']');
            return host.Length > 0;
        }
    }
}
