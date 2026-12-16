using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace GhBooster
{
    /// <summary>DoH 解析 + IP 优选（解决 GitHub 域名被污染 / 连不上问题）</summary>
    public enum PickMode
    {
        /// <summary>首屏快速选路：只测前 8 个，拿到 2 个可用就返回</summary>
        Fast,
        /// <summary>池刷新 / 代理后台：测全部候选（上限 16），统一超时，收集所有可用</summary>
        Full
    }

    public static class IpPicker
    {
        static readonly string[] DohEndpoints = new string[]
        {
            "https://223.5.5.5/resolve?name={0}&type=A",
            "https://dns.alidns.com/resolve?name={0}&type=A",
            "https://1.12.12.12/resolve?name={0}&type=A",
            "https://120.53.53.53/resolve?name={0}&type=A"
        };

        // 已知 GitHub 常用 IP，作为 DoH 之外的补充。
        // 多地区冗余：不同运营商/热点网络能通的 IP 差别很大，
        // 候选越多，"优选"才越可能挑到一条能走的路。
        static readonly Dictionary<string, string[]> KnownIps = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "github.com", new[] {
                "20.205.243.166",   // 新加坡
                "20.27.177.113",    // 日本
                "20.200.245.247",   // 韩国
                "20.175.192.147",
                "20.201.28.151",
                "20.233.83.145",
                "4.237.22.38",
                "140.82.112.3",     // 美国
                "140.82.113.3",
                "140.82.114.3",
                "140.82.116.3" } },
            { "api.github.com", new[] {
                // 20.27.177.114 属于 codeload 层：api 的 SNI 打到它会返回 400（通配证书拦不住），已移除
                "20.205.243.168", "20.200.245.245", "140.82.112.6", "140.82.113.6" } },
            { "codeload.github.com", new[] { "20.205.243.165" } },
            { "gist.github.com", new[] { "20.205.243.166" } },
            { "github.githubassets.com", new[] { "185.199.108.215", "185.199.109.215", "185.199.110.215", "185.199.111.215" } },
            { "avatars.githubusercontent.com", new[] { "185.199.108.133", "185.199.109.133", "185.199.110.133", "185.199.111.133" } },
            { "raw.githubusercontent.com", new[] { "185.199.108.133", "185.199.109.133", "185.199.110.133", "185.199.111.133" } }
        };

        static readonly Dictionary<string, CacheEntry> Cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        static readonly object Lock = new object();

        // 冷启动预热：上次验证过的 IP 落盘，重启后 5 分钟内直接可用，不必再等全量测速
        // v2：探测开始校验 HTTP 状态码，旧缓存（可能含 400 误判的 IP）作废
        static readonly string CacheFile = System.IO.Path.Combine(Util.DataDir, "ip_cache_v2.txt");
        static IpPicker() { LoadCache(); }

        static void LoadCache()
        {
            try
            {
                if (!System.IO.File.Exists(CacheFile)) return;
                foreach (string line in System.IO.File.ReadAllLines(CacheFile, System.Text.Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 3) continue;
                    DateTime exp;
                    if (!DateTime.TryParse(p[2], out exp) || exp <= Clock.Now) continue;
                    if (string.IsNullOrEmpty(p[1])) continue;
                    CacheEntry ce = new CacheEntry();
                    // 旧 3 段缓存没有延迟字段：标记为未验证，hosts 路径会强制重新测速
                    ce.Verified = p.Length >= 5 && !string.IsNullOrEmpty(p[4]);
                    if (p.Length >= 5 && !string.IsNullOrEmpty(p[4]))
                    {
                        foreach (string pair in p[4].Split(','))
                        {
                            int eq = pair.LastIndexOf('=');
                            if (eq <= 0) continue;
                            int lms;
                            if (int.TryParse(pair.Substring(eq + 1), out lms)) ce.Latency[pair.Substring(0, eq)] = lms;
                        }
                    }
                    ce.BestIp = p[1].Split(',')[0];
                    ce.GoodIps = new List<string>(p[1].Split(','));
                    ce.Expire = exp;
                    // 旧格式没有 mode：按 Full 处理（更全的缓存对 Fast 也可用）
                    ce.Mode = (p.Length >= 4 && p[3] == "1") ? PickMode.Full : PickMode.Fast;
                    Cache[p[0]] = ce;
                }
                if (Cache.Count > 0) Util.Log("已加载 IP 缓存：" + Cache.Count + " 个域名（冷启动免测速）");
            }
            catch { }
        }

        static void SaveCache()
        {
            try
            {
                System.IO.Directory.CreateDirectory(Util.DataDir);
                List<string> lines = new List<string>();
                lock (Lock)
                {
                    foreach (KeyValuePair<string, CacheEntry> kv in Cache)
                    {
                        CacheEntry ce = kv.Value;
                        if (!ce.Verified || ce.GoodIps == null || ce.GoodIps.Count == 0) continue;
                        if (ce.Expire <= Clock.Now) continue;
                        List<string> latParts = new List<string>();
                        if (ce.Latency != null) foreach (string gi in ce.GoodIps) { int lm; if (ce.Latency.TryGetValue(gi, out lm)) latParts.Add(gi + "=" + lm); }
                        lines.Add(kv.Key + "\t" + string.Join(",", ce.GoodIps.ToArray()) + "\t" + ce.Expire.ToString("o")
                            + "\t" + (ce.Mode == PickMode.Full ? "1" : "0")
                            + "\t" + string.Join(",", latParts.ToArray()));
                    }
                }
                System.IO.File.WriteAllLines(CacheFile, lines.ToArray(), new System.Text.UTF8Encoding(false));
            }
            catch { }
        }

        sealed class CacheEntry
        {
            public string BestIp;
            public List<string> Ips = new List<string>();
            public List<string> GoodIps = new List<string>();   // TLS 握手成功的，按快慢排序
            /// <summary>true=经过 HTTPS 探测验证；false=回退得到的未验证候选（BUG-22）</summary>
            public bool Verified;
            /// <summary>本次探测的首字节延迟（ip → ms），池记录优先用它，保证与选路指标一致</summary>
            public Dictionary<string, int> Latency = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public DateTime Expire = DateTime.MinValue;
            public int FailCount;
            /// <summary>产生该缓存的模式：Full 结果不能被 Fast 命中，反之亦然</summary>
            public PickMode Mode;
        }

        public static async Task<List<string>> DohAsync(string host, CancellationToken ct)
        {
            List<string> result = new List<string>();
            HashSet<string> seen = new HashSet<string>();
            foreach (string ep in DohEndpoints)
            {
                try
                {
                    string url = string.Format(ep, host);
                    using (HttpClient c = HttpEngine.NewClient(6))
                    {
                        c.DefaultRequestHeaders.TryAddWithoutValidation("accept", "application/dns-json");
                        string json;
                        using (HttpResponseMessage resp = await c.GetAsync(url, ct).ConfigureAwait(false))
                        {
                            resp.EnsureSuccessStatusCode();
                            json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        }
                        Regex re = new Regex("\"data\"\\s*:\\s*\"([0-9a-fA-F\\.:]+)\"");
                        foreach (Match m in re.Matches(json))
                        {
                            string ip = m.Groups[1].Value;
                            if (ip.Contains(":") || ip.Contains("."))
                                if (seen.Add(ip)) result.Add(ip);
                        }
                    }
                    if (result.Count > 0) break;
                }
                catch { }
            }
            return result;
        }

        /// <summary>T-7：TCP 连通性测试（用于 IPv6 探测）</summary>
        static Task<bool> IsTcpReachableAsync(string ip, int port, int timeoutMs, CancellationToken ct)
        {
            return IpProbe.ConnectAsync(ip, port, timeoutMs, ct)
                          .ContinueWith(t => t.Result != null, TaskContinuationOptions.ExecuteSynchronously);
        }

        
        public static async Task<string> PickAsync(string host, int port, CancellationToken ct, bool allowFallback = false, PickMode mode = PickMode.Fast)
        {
            CacheEntry ce;
            lock (Lock)
            {
                if (Cache.TryGetValue(host, out ce) && ce.Expire > Clock.Now && ce.Verified && (ce.Mode == mode || (mode == PickMode.Fast && ce.Mode == PickMode.Full)) && !string.IsNullOrEmpty(ce.BestIp))
                    return ce.BestIp;
            }

            List<string> knownList = new List<string>();
            List<string> dohList = new List<string>();
            List<string> dnsList = new List<string>();
            List<string> recallList = new List<string>();
            if (KnownIps.ContainsKey(host))
            {
                // 硬编码列表 Fast 只取前 2 个、Full 取全部 KnownIps：把测速名额留给 DNS/DoH/Recall
                int kn = 0;
                foreach (string kip in KnownIps[host])
                {
                    if (kn >= (mode == PickMode.Full ? KnownIps[host].Length : 2)) break;
                    if (!knownList.Contains(kip)) { knownList.Add(kip); kn++; }
                }
            }
            try
            {
                List<string> dohIps = await IpResolverService.ResolveAsync(host, ct).ConfigureAwait(false);
                foreach (string ip in dohIps) if (!dohList.Contains(ip)) dohList.Add(ip);
            }
            catch { }
            try
            {
                IPAddress[] addrs = await Dns.GetHostAddressesAsync(host).ConfigureAwait(false);
                foreach (IPAddress a in addrs)
                {
                    if (a.AddressFamily != AddressFamily.InterNetwork) continue;
                    string ds = a.ToString();
                    if (!dnsList.Contains(ds)) dnsList.Add(ds);
                }
            }
            catch { }
            try
            {
                foreach (string ip in IpHealthTracker.Recall(host))
                    if (!recallList.Contains(ip)) recallList.Add(ip);
            }
            catch { }

            // 按来源轮询交错：Known → DNS → DoH → Recall，保证 DNS/DoH 至少有几个测速名额
            List<string> ips = new List<string>();
            int maxSrc = Math.Max(Math.Max(knownList.Count, dnsList.Count), Math.Max(dohList.Count, recallList.Count));
            for (int si = 0; si < maxSrc; si++)
            {
                if (si < knownList.Count && !ips.Contains(knownList[si])) ips.Add(knownList[si]);
                if (si < dnsList.Count && !ips.Contains(dnsList[si])) ips.Add(dnsList[si]);
                if (si < dohList.Count && !ips.Contains(dohList[si])) ips.Add(dohList[si]);
                if (si < recallList.Count && !ips.Contains(recallList[si])) ips.Add(recallList[si]);
            }

            // T-7：IPv6 探测后再择优（实测可用才加入，追加在末尾）
            try
            {
                IPAddress[] v6 = await Dns.GetHostAddressesAsync(host).ConfigureAwait(false);
                int v6Checked = 0;
                foreach (IPAddress a in v6)
                {
                    if (a.AddressFamily != AddressFamily.InterNetworkV6) continue;
                    if (v6Checked >= 2) break;
                    v6Checked++;
                    if (await IsTcpReachableAsync(a.ToString(), port, 3000, ct).ConfigureAwait(false))
                    {
                        string vs = a.ToString();
                        if (!ips.Contains(vs)) { ips.Add(vs); Util.Log("IPv6 {0} 实测可用，已加入候选", vs); }
                    }
                }
            }
            catch { }

            // 关键：只测 TCP 不够，只测 TLS 握手也不够。
            //   - TCP 通、TLS 被丢包 -> 假通
            //   - TLS 通、但服务器响应极慢 -> "握手 80ms，传数据 15 秒"
            // 所以对每个候选跑一次真实的 HTTPS HEAD 请求，测到首字节为止的总耗时，
            // 这样选出来的是"真正能用、而且是当前最快的"。
            List<string> good = new List<string>();
            List<KeyValuePair<string, int>> aliveAll = new List<KeyValuePair<string, int>>();
            int bestMs = int.MaxValue;
            string best = null;
            if (ips.Count > 0)
            {
                List<Task<KeyValuePair<string, int>>> probes = new List<Task<KeyValuePair<string, int>>>();
                List<KeyValuePair<string, int>> alive = new List<KeyValuePair<string, int>>();
                if (mode == PickMode.Full)
                {
                    // 池刷新 / 代理：测全部候选（上限 16），等全部完成或统一 12 秒，收集所有可用
                    foreach (string ip in ips.Take(16))
                        probes.Add(HttpProbeAsync(ip, host, 8000));
                    Task all = Task.WhenAll(probes);
                    await Task.WhenAny(all, Task.Delay(12000)).ConfigureAwait(false);
                    foreach (Task<KeyValuePair<string, int>> t2 in probes)
                    {
                        if (!t2.IsCompleted || t2.IsFaulted || t2.IsCanceled) continue;
                        try { KeyValuePair<string, int> kv2 = t2.Result; if (kv2.Value >= 0) alive.Add(kv2); } catch { }
                    }
                    foreach (Task<KeyValuePair<string, int>> rest2 in probes)
                        if (!rest2.IsCompleted) rest2.ContinueWith(delegate { }, TaskContinuationOptions.OnlyOnFaulted);
                }
                else
                {
                    // 首屏提速：只并行测前 8 个，拿到 2 个可用就返回，不等全部测完
                    foreach (string ip in ips.Take(8))
                        probes.Add(HttpProbeAsync(ip, host, 5000));
                    List<Task<KeyValuePair<string, int>>> pending = new List<Task<KeyValuePair<string, int>>>(probes);
                    while (pending.Count > 0 && alive.Count < 2)
                    {
                        Task<KeyValuePair<string, int>> done = await Task.WhenAny(pending).ConfigureAwait(false);
                        pending.Remove(done);
                        KeyValuePair<string, int> kv = default(KeyValuePair<string, int>);
                        bool got = false;
                        try { kv = await done.ConfigureAwait(false); got = true; } catch { }
                        if (got && kv.Value >= 0) alive.Add(kv);
                    }
                    foreach (Task<KeyValuePair<string, int>> rest in pending)
                        rest.ContinueWith(delegate { }, TaskContinuationOptions.OnlyOnFaulted);
                }
                alive.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b)
                { return a.Value.CompareTo(b.Value); });
                aliveAll.AddRange(alive);

                foreach (KeyValuePair<string, int> kv in alive) good.Add(kv.Key);
                if (good.Count > 0) { best = good[0]; bestMs = alive[0].Value; }
                Util.Log("质量优选 {0}：{1}/{2} 可用，最快首字节 {3}ms",
                    host, good.Count, Math.Min(12, ips.Count), bestMs == int.MaxValue ? -1 : bestMs);
            }

            // hosts 优选**不能**接受未验证的候选（会导致把错的 IP 写进 hosts）；
            // 代理则可以"兜底试一下"，所以按调用方传的 allowFallback 决定。
            bool verified = good.Count > 0;   // BUG-22：回退结果要标记为未验证
            if (allowFallback && good.Count == 0 && ips.Count > 0)
            {
                good.AddRange(ips);
                Util.Log("优选 {0}：{1} 个候选都没通过验证，按调用方要求回退到全部候选", host, ips.Count);
            }
            else if (good.Count == 0 && ips.Count > 0)
            {
                Util.Log("优选 {0}：{1} 个候选全部不可用，返回空（不写入 hosts）", host, ips.Count);
            }

            lock (Lock)
            {
                Cache[host] = new CacheEntry
                {
                    BestIp = best,
                    Ips = ips,
                    GoodIps = good,
                    Verified = verified,
                    Mode = mode,
                    Latency = ToLatencyMap(aliveAll),
                    // 成功缓存 5 分钟（原来 10 分钟，坏 IP 会在前排停留太久）
                    Expire = Clock.Now.AddMinutes(best != null ? 5 : 1)
                };
            }
            SaveCache();
            return good.Count > 0 ? good[0] : null;
        }

        /// <summary>返回该域名所有"TLS 握手成功"的 IP，按握手快慢排序</summary>
        public static async Task<List<string>> PickAllAsync(string host, int port, CancellationToken ct, bool allowFallback = false, PickMode mode = PickMode.Fast, bool allowUnknown = false)
        {
            CacheEntry ce;
            lock (Lock)
            {
                if (Cache.TryGetValue(host, out ce) && ce.Expire > Clock.Now && ce.GoodIps != null && ce.GoodIps.Count > 0
                    && ce.Verified && (ce.Mode == mode || (mode == PickMode.Fast && ce.Mode == PickMode.Full)))
                    return PickAllResult(host, ce, mode, allowUnknown);
            }
            await PickAsync(host, port, ct, allowFallback, mode).ConfigureAwait(false);
            lock (Lock)
            {
                if (Cache.TryGetValue(host, out ce) && ce.GoodIps != null && ce.GoodIps.Count > 0
                    && ce.Verified && (ce.Mode == mode || (mode == PickMode.Fast && ce.Mode == PickMode.Full)))
                    return PickAllResult(host, ce, mode, allowUnknown);
            }
            return new List<string>();
        }
        /// <summary>
        /// 【修复】Full 模式返回全部已验证可用 IP（不按 2500ms 过滤）；Fast 模式才只保留快的。
        /// 之前 Full 也走 FilterFast：hosts 优选在抖动时拿到 5574ms 的 github.com 可用线路，
        /// 被 2500ms 过滤成空 → 「hosts 优选 github.com 失败，跳过」→ hosts 缺 github.com。
        /// </summary>
        static List<string> PickAllResult(string host, CacheEntry ce, PickMode mode, bool allowUnknown)
        {
            List<string> list = new List<string>(ce.GoodIps);
            if (mode == PickMode.Full) return list;
            return FilterFast(host, list, allowUnknown);
        }

        /// <summary>只保留首字节 &lt;= 2500ms 的候选；未知延迟默认拒绝，仅 allowUnknown=true（代理 fallback）放行。</summary>
        static List<string> FilterFast(string host, List<string> ips, bool allowUnknown = false)
        {
            List<string> fast = new List<string>();
            if (ips == null) return fast;
            foreach (string ipf in ips)
            {
                int ms = LatencyOf(host, ipf);
                if (ms > 0 && ms > IpPool.SlowLatencyMs) continue;
                if (ms <= 0 && !allowUnknown) continue;   // 未知延迟：hosts 不允许放行，代理 fallback 才允许
                fast.Add(ipf);
            }
            return fast;
        }

        /// <summary>把探测结果转成 ip → 首字节延迟</summary>
        static Dictionary<string, int> ToLatencyMap(List<KeyValuePair<string, int>> alive)
        {
            Dictionary<string, int> m = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (alive == null) return m;
            foreach (KeyValuePair<string, int> kv in alive) if (kv.Value >= 0 && !m.ContainsKey(kv.Key)) m[kv.Key] = kv.Value;
            return m;
        }

        /// <summary>取某个 IP 最近一次探测的首字节延迟（没有返回 -1）。池记录优先用它。</summary>
        /// <summary>回填一次实测的首字节延迟（ProbeBest 沿用当前 IP 时用，避免池里记 -1）。</summary>
        public static void RememberLatency(string host, string ip, int ms)
        {
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(ip) || ms <= 0) return;
            lock (Lock)
            {
                CacheEntry ce;
                if (!Cache.TryGetValue(host, out ce) || ce.Latency == null) return;
                ce.Latency[ip] = ms;
            }
        }

        public static int LatencyOf(string host, string ip)
        {
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(ip)) return -1;
            lock (Lock)
            {
                CacheEntry ce;
                if (!Cache.TryGetValue(host, out ce) || ce.Latency == null) return -1;
                int ms;
                return ce.Latency.TryGetValue(ip, out ms) ? ms : -1;
            }
        }

        static async Task<KeyValuePair<string, int>> HttpProbeAsync(string ip, string host, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            TcpClient c = new TcpClient();
            try
            {
                Task conn = c.ConnectAsync(ip, 443);
                Task done = await Task.WhenAny(conn, Task.Delay(timeoutMs)).ConfigureAwait(false);
                if (done != conn || !c.Connected) return new KeyValuePair<string, int>(ip, -1);

                using (System.Net.Security.SslStream ssl = IpProbe.CreateVerifiedSsl(c.GetStream()))
                {
                    Task auth = ssl.AuthenticateAsClientAsync(host, null,
                        (System.Security.Authentication.SslProtocols)(3072 | 12288), false);
                    Task adone = await Task.WhenAny(auth, Task.Delay(timeoutMs)).ConfigureAwait(false);
                    if (adone != auth) return new KeyValuePair<string, int>(ip, -1);
                    try { await auth.ConfigureAwait(false); } catch { return new KeyValuePair<string, int>(ip, -1); }
                    if (!ssl.IsAuthenticated) return new KeyValuePair<string, int>(ip, -1);

                    // 发真实 GET（要 64KB 就够），测的是"下载 64KB 要多久"——
                    // 这比只测首字节更能反映带宽：HEAD 首字节快、但传数据要 15 秒的节点，
                    // 在这里会被直接淘汰。
                    string req = "GET / HTTP/1.1\r\nHost: " + host +
                                 "\r\nUser-Agent: GitHubBooster-Probe\r\nAccept: */*\r\n" +
                                 "Range: bytes=0-65535\r\nConnection: close\r\n\r\n";
                    byte[] rb = Encoding.ASCII.GetBytes(req);
                    await ssl.WriteAsync(rb, 0, rb.Length).ConfigureAwait(false);

                    // 读到 64KB 或超时；timeoutMs 是总预算
                    byte[] buf = new byte[16384];
                    int got = 0;
                    // 【修复】解析 HTTP 状态码：codeload 节点用 api 的 SNI 会返回 400，
                    // 但连接/TLS/字节数都正常，只统计字节数会把它误判为“可用且很快”。
                    int statusCode = 0;
                    bool headerParsed = false;
                    System.Text.StringBuilder headBuf = new System.Text.StringBuilder();
                    System.Threading.CancellationTokenSource rcts = new System.Threading.CancellationTokenSource();
                    Task readTask = Task.Run(async delegate
                    {
                        while (got < 65536)
                        {
                            int n = await ssl.ReadAsync(buf, 0, buf.Length, rcts.Token).ConfigureAwait(false);
                            if (n <= 0) break;
                            if (!headerParsed)
                            {
                                headBuf.Append(Encoding.ASCII.GetString(buf, 0, Math.Min(n, 1024)));
                                string hs = headBuf.ToString();
                                int hend = hs.IndexOf("\r\n\r\n");
                                if (hend > 0)
                                {
                                    headerParsed = true;
                                    int sp = hs.IndexOf(' ');
                                    if (sp > 0 && hs.Length >= sp + 4 && int.TryParse(hs.Substring(sp + 1, 3), out statusCode)) { }
                                }
                            }
                            got += n;
                        }
                    });

                    readTask.ContinueWith(delegate (Task tt) { var unused = tt.Exception; }, TaskContinuationOptions.OnlyOnFaulted);   // 观察异常，避免 UnobservedTaskException
                    Task rdone = await Task.WhenAny(readTask, Task.Delay(timeoutMs)).ConfigureAwait(false);
                    if (rdone != readTask) { try { rcts.Cancel(); } catch { } }   // 超时：取消后台读，避免继续读已关闭的 SslStream
                    sw.Stop();

                    // 一个字节都没下来 -> 不可用；只下来很少（<8KB）说明带宽极差，也判失败
                    if (got <= 0) return new KeyValuePair<string, int>(ip, -1);
                    if (rdone != readTask && got < 8192) return new KeyValuePair<string, int>(ip, -1);
                    // HTTP 层错误（400/403/404/5xx）：说明这个 IP 与域名的层级不匹配
                    if (statusCode >= 400)
                    {
                        Util.Log("探测淘汰 {0}（IP {1}）：HTTP {2}，层级不匹配", host, ip, statusCode);
                        return new KeyValuePair<string, int>(ip, -1);
                    }

                    return new KeyValuePair<string, int>(ip, (int)sw.ElapsedMilliseconds);
                }
            }
            catch
            {
                return new KeyValuePair<string, int>(ip, -1);
            }
            finally
            {
                try { c.Close(); } catch { }
            }
        }


        /// <summary>清空所有域名的优选缓存，下次连接会重新测速选 IP</summary>
        public static void ClearAll()
        {
            lock (Lock) { Cache.Clear(); }
            SaveCache();
            Util.Log("已清空 IP 优选缓存（下次连接重新选路）");
        }

        /// <summary>作废某个域名的缓存</summary>
        public static void Invalidate(string host)
        {
            lock (Lock) { Cache.Remove(host); }
            SaveCache();
        }
    }
}
