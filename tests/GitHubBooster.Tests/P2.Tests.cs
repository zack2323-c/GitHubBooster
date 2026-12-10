using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster.Tests
{
    /// <summary>
    /// P2 接缝测试：IClock（FakeClock 推进时间）+ IHttpTransport（假传输返回预设响应）。
    /// 编译：csc /out:... /main:GhBooster.Tests.P2Tests <all src> P2.Tests.cs
    /// </summary>
    static class P2Tests
    {
        static int _fail;

        static void Check(string name, bool ok, string detail = "")
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || detail.Length == 0 ? "" : ("  [" + detail + "]")));
            if (!ok) _fail++;
        }

        // ---------- IClock ----------
        static void ClockTest(string dataDir)
        {
            FakeClock fc = new FakeClock(new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Local));
            Clock.Current = fc;
            Check("IClock: FakeClock.Now 生效", Clock.Now == fc.Now);
            fc.AdvanceMinutes(5);
            Check("IClock: Advance 推进", Math.Abs((Clock.Now - new DateTime(2026, 1, 1, 12, 5, 0)).TotalSeconds) < 1);
            Check("IClock: UtcNow 同步", Math.Abs((Clock.UtcNow - Clock.Now.ToUniversalTime()).TotalSeconds) < 1);

            // 健康档案：2 次失败拉黑，推进 3 分钟后解封（冷却走 FakeClock）
            IpHealthTracker.Clear();
            string ip = "127.0.0.1";
            IpHealthTracker.ReportFailure(ip, "t1");
            Check("健康: 1 次失败仍可用", IpHealthTracker.IsUsable(ip));
            IpHealthTracker.ReportFailure(ip, "t2");
            Check("健康: 2 次失败拉黑", !IpHealthTracker.IsUsable(ip));
            fc.Advance(TimeSpan.FromMinutes(3));
            Check("健康: 冷却后解封（FakeClock 推进）", IpHealthTracker.IsUsable(ip));

            // 池新鲜度：写入 24h 内可见，推进 25h 后过期（BestMapping 走 Clock.Now）
            Environment.SetEnvironmentVariable("GHB_DATA_DIR", dataDir);
            string now = fc.Now.ToString("yyyy-MM-dd HH:mm:ss");
            File.WriteAllText(Path.Combine(dataDir, "ip_pool.txt"),
                "github.com|127.0.0.1|100|" + now + "|" + now + "|pick|80.0" + Environment.NewLine);
            Dictionary<string, string> m1 = IpPool.BestMapping(72, false, true, 2500, 24);
            Check("池: 刚写入 24h 内可见", m1.ContainsKey("github.com"), "count=" + m1.Count);

            fc.Advance(TimeSpan.FromHours(25));
            Dictionary<string, string> m2 = IpPool.BestMapping(72, false, true, 2500, 24);
            Check("池: 推进 25h 后过期", !m2.ContainsKey("github.com"), "count=" + m2.Count);

            Clock.Reset();
            Check("IClock: Reset 恢复系统时钟", Math.Abs((Clock.Now - DateTime.Now).TotalSeconds) < 5);
        }

        // ---------- IHttpTransport ----------
        sealed class FakeHandler : HttpMessageHandler
        {
            readonly int _code;
            public FakeHandler(int code) { _code = code; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                HttpResponseMessage resp = new HttpResponseMessage((HttpStatusCode)_code);
                resp.RequestMessage = request;
                return Task.FromResult(resp);
            }
        }

        sealed class FakeTransport : IHttpTransport
        {
            readonly HttpClient _client;
            public int ResetCount;
            public FakeTransport(int code) { _client = new HttpClient(new FakeHandler(code)); }
            public HttpClient GetClient() { return _client; }
            public void Reset() { ResetCount++; }
        }

        static void HttpTransportTest()
        {
            FakeTransport ft = new FakeTransport(500);
            HttpTransport.Current = ft;
            Check("传输: 可替换为假实现", ReferenceEquals(HttpTransport.Current, ft));

            HttpResponseMessage resp = HttpTransport.Client.GetAsync("https://example.com/x").Result;
            Check("传输: 假响应 500（失败路径）", (int)resp.StatusCode == 500, "code=" + (int)resp.StatusCode);

            HttpTransport.Reset();
            Check("传输: Reset 委托到假实现", ft.ResetCount == 1);

            HttpTransport.ResetToDefault();
            Check("传输: 恢复默认实现", ReferenceEquals(HttpTransport.Current, DefaultHttpTransport.Instance));
            Check("传输: 默认 Client 可用", HttpTransport.Client != null);
        }

        // ---------- ISettingsStore ----------
        sealed class FakeSettingsStore : ISettingsStore
        {
            public AppSettings Data = AppSettings.Default();
            public int SaveCount;
            public AppSettings Load() { return Data; }
            public void Save(AppSettings s) { Data = s; SaveCount++; }
        }

        // ---------- IIpProbe ----------
        sealed class FakeIpProbe : IIpProbe
        {
            public bool TcpOk = true;
            public bool TlsOk;
            public int TcpCalls;
            public bool TcpAlive(string ip, int port, int timeoutMs) { TcpCalls++; return TcpOk; }
            public Task<System.Net.Security.SslStream> TlsHandshakeAsync(string ip, string host, int timeoutMs, CancellationToken ct = default(CancellationToken))
            {
                return Task.FromResult<System.Net.Security.SslStream>(null);   // 假实现：TLS 一律失败
            }
        }

        static void SettingsAndProbeTest()
        {
            // ISettingsStore：两份设置互不串扰
            FakeSettingsStore fs = new FakeSettingsStore();
            SettingsService.Current = fs;
            AppSettings a = SettingsService.Load();
            a.ProxyPort = 1111;
            SettingsService.Save(a);
            Check("设置: 可替换为内存实现", fs.SaveCount == 1 && SettingsService.Load().ProxyPort == 1111);

            fs.Data = AppSettings.Default();
            Check("设置: 重新加载不串扰", SettingsService.Load().ProxyPort != 1111);

            SettingsService.ResetToDefault();
            Check("设置: 恢复默认实现", ReferenceEquals(SettingsService.Current, DefaultSettingsStore.Instance));

            // IIpProbe：预设 TCP 结果 + TLS 失败路径
            FakeIpProbe fp = new FakeIpProbe();
            IpProbeService.Current = fp;
            Check("探测: 可替换为假实现", IpProbeService.TcpAlive("1.1.1.1", 443, 100) == true);
            fp.TcpOk = false;
            Check("探测: 假 TCP 失败路径", IpProbeService.TcpAlive("1.1.1.1", 443, 100) == false);
            Check("探测: 调用计数", fp.TcpCalls == 2);
            Check("探测: TLS 失败返回 null", IpProbeService.TlsHandshakeAsync("1.1.1.1", "github.com", 100).Result == null);
            IpProbeService.ResetToDefault();
            Check("探测: 恢复默认实现", ReferenceEquals(IpProbeService.Current, DefaultIpProbe.Instance));
        }

        // ---------- IHostsStore / IElevation / ISystemProxy / IEnvProxy ----------
        sealed class FakeHostsStore : IHostsStore
        {
            public bool Applied;
            public string Path { get { return "C:\\fake\\hosts"; } }
            public bool IsApplied() { return Applied; }
            public bool WriteAtomic(System.Collections.Generic.IList<string> lines, out string message)
            {
                message = ""; Applied = true; return true;
            }
        }

        sealed class FakeElevation : IElevation
        {
            public bool Admin;
            public int FlushCount;
            public bool IsAdmin() { return Admin; }
            public void FlushDns() { FlushCount++; }
        }

        sealed class FakeSystemProxy : ISystemProxy
        {
            public bool LastOn;
            public int LastPort;
            public int Calls;
            public readonly List<string> Errors = new List<string>();
            public void Set(bool on, int port) { Calls++; LastOn = on; LastPort = port; }
        }

        sealed class FakeEnvProxy : IEnvProxy
        {
            bool _enabled;
            public bool IsEnabled { get { return _enabled; } }
            public void Enable(int port) { _enabled = true; }
            public void Disable() { _enabled = false; }
        }

        static void HostsAndProxyTest()
        {
            // IHostsStore：内存 hosts
            FakeHostsStore fh = new FakeHostsStore();
            HostsService.Current = fh;
            Check("hosts: 可替换为假实现", ReferenceEquals(HostsService.Current, fh));
            Check("hosts: 假 Applied=false", !HostsService.IsApplied());
            string msg;
            Check("hosts: 假写入成功", HostsService.WriteAtomic(new List<string> { "1.1.1.1 github.com" }, out msg) && msg == "");
            Check("hosts: 写入后 Applied=true", HostsService.IsApplied());
            HostsService.ResetToDefault();
            Check("hosts: 恢复默认实现", ReferenceEquals(HostsService.Current, DefaultHostsStore.Instance));

            // IElevation：假管理员 + 刷 DNS 计数
            FakeElevation fe = new FakeElevation();
            ElevationService.Current = fe;
            Check("提权: 假 IsAdmin=false", !ElevationService.IsAdmin());
            ElevationService.FlushDns();
            Check("提权: FlushDns 被调用", fe.FlushCount == 1);
            fe.Admin = true;
            Check("提权: 假 IsAdmin=true", ElevationService.IsAdmin());
            ElevationService.ResetToDefault();
            Check("提权: 恢复默认实现", ReferenceEquals(ElevationService.Current, DefaultElevation.Instance));

            // ISystemProxy：记录参数
            FakeSystemProxy fp = new FakeSystemProxy();
            SystemProxyService.Current = fp;
            SystemProxyService.Set(true, 8899);
            Check("系统代理: 记录 on/port", fp.Calls == 1 && fp.LastOn && fp.LastPort == 8899);
            SystemProxyService.Set(false, 8899);
            Check("系统代理: 关闭记录", fp.Calls == 2 && !fp.LastOn);
            SystemProxyService.ResetToDefault();
            Check("系统代理: 恢复默认实现", ReferenceEquals(SystemProxyService.Current, DefaultSystemProxy.Instance));

            // IEnvProxy：启用/禁用
            FakeEnvProxy fenv = new FakeEnvProxy();
            EnvProxyService.Current = fenv;
            EnvProxyService.Enable(8899);
            Check("环境变量: 启用", EnvProxyService.IsEnabled);
            EnvProxyService.Disable();
            Check("环境变量: 禁用", !EnvProxyService.IsEnabled);
            EnvProxyService.ResetToDefault();
            Check("环境变量: 恢复默认实现", ReferenceEquals(EnvProxyService.Current, DefaultEnvProxy.Instance));
        }

        // ---------- IIpResolver ----------
        sealed class FakeIpResolver : IIpResolver
        {
            public List<string> Ips = new List<string> { "1.1.1.1", "2.2.2.2" };
            public int Calls;
            public Task<List<string>> ResolveAsync(string host, CancellationToken ct)
            {
                Calls++;
                return Task.FromResult(Ips);
            }
        }

        static void IpResolverTest()
        {
            FakeIpResolver fr = new FakeIpResolver();
            IpResolverService.Current = fr;
            List<string> ips = IpResolverService.ResolveAsync("github.com", CancellationToken.None).Result;
            Check("解析: 可替换 + 预设序列", fr.Calls == 1 && ips.Count == 2 && ips[0] == "1.1.1.1");
            fr.Ips = new List<string>();
            Check("解析: 空结果路径", IpResolverService.ResolveAsync("x", CancellationToken.None).Result.Count == 0);
            IpResolverService.ResetToDefault();
            Check("解析: 恢复默认实现", ReferenceEquals(IpResolverService.Current, DefaultIpResolver.Instance));
        }

        static int Main()
        {
            Environment.SetEnvironmentVariable("GHB_TEST_MODE", "1");
            string dataDir = Path.Combine(Path.GetTempPath(), "ghb_p2_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dataDir);
            Environment.SetEnvironmentVariable("GHB_DATA_DIR", dataDir);
            try
            {
                ClockTest(dataDir);
                HttpTransportTest();
                SettingsAndProbeTest();
                HostsAndProxyTest();
                IpResolverTest();
                Console.WriteLine(_fail == 0 ? "ALL PASS" : (_fail + " FAILED"));
                return _fail == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine("EXCEPTION: " + ex.GetType().Name + ": " + ex.Message);
                return 2;
            }
            finally
            {
                try { Directory.Delete(dataDir, true); } catch { }
                // P2 复核修复：断言抛异常也要复位全局服务，避免污染后续用例
                try { Clock.Reset(); } catch { }
                try { HttpTransport.ResetToDefault(); } catch { }
                try { SettingsService.ResetToDefault(); } catch { }
                try { IpProbeService.ResetToDefault(); } catch { }
                try { IpResolverService.ResetToDefault(); } catch { }
                try { HostsService.ResetToDefault(); } catch { }
                try { ElevationService.ResetToDefault(); } catch { }
                try { SystemProxyService.ResetToDefault(); } catch { }
                try { EnvProxyService.ResetToDefault(); } catch { }
            }
        }
    }
}
