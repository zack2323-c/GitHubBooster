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
                "20.205.243.168", "20.200.245.245", "140.82.112.6", "140.82.113.6", "20.27.177.114" } },
            { "codeload.github.com", new[] { "20.205.243.165" } },
            { "gist.github.com", new[] { "20.205.243.166" } },
            { "github.githubassets.com", new[] { "185.199.108.215", "185.199.109.215", "185.199.110.215", "185.199.111.215" } },
            { "avatars.githubusercontent.com", new[] { "185.199.108.133", "185.199.109.133", "185.199.110.133", "185.199.111.133" } },
            { "raw.githubusercontent.com", new[] { "185.199.108.133", "185.199.109.133", "185.199.110.133", "185.199.111.133" } }
        };

        static readonly Dictionary<string, CacheEntry> Cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        static readonly object Lock = new object();

        // 冷启动预热：上次验证过的 IP 落盘，重启后 5 分钟内直接可用，不必再等全量测速
        static readonly string CacheFile = System.IO.Path.Combine(Util.DataDir, "ip_cache.txt");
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
                    if (!DateTime.TryParse(p[2], out exp) || exp <= DateTime.Now) continue;
                    if (string.IsNullOrEmpty(p[1])) continue;
                    CacheEntry ce = new CacheEntry();
                    ce.Verified = true;
                    ce.BestIp = p[1].Split(',')[0];
                    ce.GoodIps = new List<string>(p[1].Split(','));
                    ce.Expire = exp;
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
                        if (ce.Expire <= DateTime.Now) continue;
                        lines.Add(kv.Key + "\t" + string.Join(",", ce.GoodIps.ToArray()) + "\t" + ce.Expire.ToString("o"));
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
            public DateTime Expire = DateTime.MinValue;
            public int FailCount;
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

        /// <summary>对主机名优选一个最快 IP（缓存 10 分钟后过期）</summary>
        /// <summary>T-7：TCP 连通性测试（用于 IPv6 探测）</summary>
        static Task<bool> IsTcpReachableAsync(string ip, int port, int timeoutMs, CancellationToken ct)
        {
            return IpProbe.ConnectAsync(ip, port, timeoutMs, ct)
                          .ContinueWith(t => t.Result != null, TaskContinuationOptions.ExecuteSynchronously);
        }

        public static async Task<string> PickAsync(string host, int port, CancellationToken ct, bool allowFallback = false)
        {
            CacheEntry ce;
            lock (Lock)
            {
                if (Cache.TryGetValue(host, out ce) && ce.Expire > DateTime.Now && !string.IsNullOrEmpty(ce.BestIp))
                    return ce.BestIp;
            }

            List<string> ips = new List<string>();
            if (KnownIps.ContainsKey(host)) ips.AddRange(KnownIps[host]);
            try
            {
                List<string> dohIps = await DohAsync(host, ct).ConfigureAwait(false);
                foreach (string ip in dohIps) if (!ips.Contains(ip)) ips.Add(ip);
            }
            catch { }

            // 系统 DNS 解析结果**总是**加入候选，不只是兜底。
            //
            // 之前是「只在 KnownIps 和 DoH 都拿不到时才用系统 DNS」，
            // 结果运营商 DNS 返回的好 IP（例如 20.6.7.17，104ms、证书匹配）
            // 永远进不了候选池，软件一直用硬编码列表里的老 IP，
            // 哪怕那个老 IP 已经 1100ms 甚至不可用。
            // 现在三路来源合并：硬编码 + DoH + 系统 DNS，一起参与测速排序。
            try
            {
                IPAddress[] addrs = await Dns.GetHostAddressesAsync(host).ConfigureAwait(false);
                foreach (IPAddress a in addrs)
                {
                    if (a.AddressFamily != AddressFamily.InterNetwork) continue;
                    string s = a.ToString();
                    if (!ips.Contains(s)) ips.Add(s);
                }
            }
            catch { }

            // ④ 历史高分 IP（记忆库）。
            //
            // 场景：13:17 时 DNS 给过 20.6.7.17（A 级 96 分、延迟 116ms、抖动 6ms），
            // 13:21 之后 DNS 就只返回 140.82.116.3（C 级、3 轮只有 1 轮通）。
            // 如果只依赖"当前 DNS 返回什么"，就会把曾经验证过的好节点彻底丢掉。
            // 这里把该域名历史上测出过高分的 IP 也放进候选，一起重新测速——
            // 还能用就继续用，不能用了自然会被测速淘汰。
            try
            {
                foreach (string ip in IpHealthTracker.Recall(host))
                    if (!ips.Contains(ip)) ips.Add(ip);
            }
            catch { }

            // T-7：IPv6 探测后再择优。
            // 策略是"测通才用"，不是"有就上"：
            //   - 解析 AAAA 记录
            //   - 对每个 IPv6 地址做一次 443 TCP 连通测试（3 秒超时）
            //   - 只有真正连通的才加入候选
            //
            // 这样既不会浪费 IPv6 能力（部分地区 IPv6 反而更快），
            // 又不会重蹈"AAAA 有记录但完全不通导致长时间卡住"的坑。
            try
            {
                IPAddress[] v6 = await Dns.GetHostAddressesAsync(host).ConfigureAwait(false);
                int v6Checked = 0;
                foreach (IPAddress a in v6)
                {
                    if (a.AddressFamily != AddressFamily.InterNetworkV6) continue;
                    if (v6Checked >= 2) break;          // 最多测 2 个，避免拖慢
                    v6Checked++;
                    if (await IsTcpReachableAsync(a.ToString(), port, 3000, ct).ConfigureAwait(false))
                    {
                        // 注意：不能加方括号。后续 TcpClient.ConnectAsync(ip, port) 只认纯地址
                        string s = a.ToString();
                        if (!ips.Contains(s)) ips.Add(s);
                        Util.Log("IPv6 {0} 实测可用，已加入候选", s);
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
            int bestMs = int.MaxValue;
            string best = null;
            if (ips.Count > 0)
            {
                List<Task<KeyValuePair<string, int>>> probes = new List<Task<KeyValuePair<string, int>>>();
                // 首屏提速：只并行测前 8 个，拿到 2 个可用就返回，不等全部测完
                foreach (string ip in ips.Take(8))
                    probes.Add(HttpProbeAsync(ip, host, 5000));

                List<KeyValuePair<string, int>> alive = new List<KeyValuePair<string, int>>();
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
                alive.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b)
                { return a.Value.CompareTo(b.Value); });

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
                    // 成功缓存 5 分钟（原来 10 分钟，坏 IP 会在前排停留太久）
                    Expire = DateTime.Now.AddMinutes(best != null ? 5 : 1)
                };
            }
            SaveCache();
            return good.Count > 0 ? good[0] : null;
        }

        /// <summary>测试用：拿到该域名的全部候选 IP（不做事先筛选）</summary>
        public static List<string> GetCandidatesForTest(string host)
        {
            List<string> ips = new List<string>();
            try
            {
                if (KnownIps.ContainsKey(host)) ips.AddRange(KnownIps[host]);
                try
                {
                    List<string> doh = DohAsync(host, CancellationToken.None).GetAwaiter().GetResult();
                    foreach (string ip in doh) if (!ips.Contains(ip)) ips.Add(ip);
                }
                catch { }
                if (ips.Count == 0)
                {
                    try
                    {
                        System.Net.IPAddress[] addrs = Dns.GetHostAddresses(host);
                        foreach (System.Net.IPAddress a in addrs)
                            if (a.AddressFamily == AddressFamily.InterNetwork) ips.Add(a.ToString());
                    }
                    catch { }
                }
            }
            catch { }
            return ips;
        }

        /// <summary>返回该域名所有"TLS 握手成功"的 IP，按握手快慢排序</summary>
        public static async Task<List<string>> PickAllAsync(string host, int port, CancellationToken ct, bool allowFallback = false)
        {
            CacheEntry ce;
            lock (Lock)
            {
                if (Cache.TryGetValue(host, out ce) && ce.Expire > DateTime.Now && ce.GoodIps != null && ce.GoodIps.Count > 0
                    && (ce.Verified || allowFallback))
                    return new List<string>(ce.GoodIps);
            }
            await PickAsync(host, port, ct, allowFallback).ConfigureAwait(false);
            lock (Lock)
            {
                if (Cache.TryGetValue(host, out ce) && ce.GoodIps != null && ce.GoodIps.Count > 0
                    && (ce.Verified || allowFallback))
                    return new List<string>(ce.GoodIps);
            }
            return new List<string>();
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

                using (System.Net.Security.SslStream ssl = new System.Net.Security.SslStream(
                    c.GetStream(), false, delegate (object sender, System.Security.Cryptography.X509Certificates.X509Certificate cert,
                                                    System.Security.Cryptography.X509Certificates.X509Chain chain,
                                                    System.Net.Security.SslPolicyErrors errors)
                    {
                        return errors == System.Net.Security.SslPolicyErrors.None;
                    }))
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
                    Task readTask = Task.Run(async delegate
                    {
                        while (got < 65536)
                        {
                            int n = await ssl.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false);
                            if (n <= 0) break;
                            got += n;
                        }
                    });

                    Task rdone = await Task.WhenAny(readTask, Task.Delay(timeoutMs)).ConfigureAwait(false);
                    sw.Stop();

                    // 一个字节都没下来 -> 不可用；只下来很少（<8KB）说明带宽极差，也判失败
                    if (got <= 0) return new KeyValuePair<string, int>(ip, -1);
                    if (rdone != readTask && got < 8192) return new KeyValuePair<string, int>(ip, -1);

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
