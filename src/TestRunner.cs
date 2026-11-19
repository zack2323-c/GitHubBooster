#if TEST
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    public static class TestRunner
    {
        public static void Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            if (args.Length > 0 && args[0] == "--env-on")
            {
                ProxyEnv.Enable(8899);
                Console.WriteLine("HTTPS_PROXY = " + ProxyEnv.CurrentValue());
                return;
            }
            if (args.Length > 0 && args[0] == "--env-off")
            {
                ProxyEnv.Disable();
                Console.WriteLine("cleared, still enabled=" + ProxyEnv.IsEnabled);
                return;
            }
            if (args.Length > 0 && args[0] == "--hosts-remove")
            {
                string m;
                bool ok = HostsManager.Remove(out m);
                Console.WriteLine("移除: " + ok + "  " + m);
                Console.WriteLine("还剩条目: " + HostsManager.CurrentEntries().Count);
                return;
            }
            if (args.Length > 0 && args[0] == "--web-quality")
            {
                string host = args.Length > 1 ? args[1] : "github.com";
                Console.WriteLine("=== 网页类 IP 质量评估（TTFB 优先）：" + host + " ===");
                List<string> cands = IpPicker.GetCandidatesForTest(host);
                Console.WriteLine("候选 " + cands.Count + " 个：" + string.Join(", ", cands.ToArray()));
                Console.WriteLine("");
                var results = WebIpQualityEvaluator.EvaluateManyAsync(host, cands, "/", 3, 10000, 4)
                                                   .GetAwaiter().GetResult();
                Console.WriteLine("=== 评分结果（从优到劣）===");
                foreach (var q in results) Console.WriteLine(q.ToString());
                return;
            }
            if (args.Length > 0 && args[0] == "--measure-hosts")
            {
                var list = HostsManager.ReadEntries();
                Console.WriteLine("条目数: " + list.Count);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                HostsManager.MeasureEntries(list, 3000);
                sw.Stop();
                Console.WriteLine("耗时: " + sw.ElapsedMilliseconds + "ms");
                foreach (var e in list) Console.WriteLine("  " + e.Domain + " -> " + e.Ip + "  Alive=" + e.Alive + "  Latency=" + e.LatencyMs + "ms");
                // 单独测一次 TcpProbe 对照
                Console.WriteLine("--- 单独 TcpProbe ---");
                foreach (var e in list)
                {
                    int ms;
                    bool ok = IpProbe.TcpProbe(e.Ip, 443, 3000, out ms);
                    Console.WriteLine("  " + e.Ip + " -> ok=" + ok + " ms=" + ms);
                }
                return;
            }
            if (args.Length > 0 && args[0] == "--read-hosts")
            {
                var list = HostsManager.ReadEntries();
                Console.WriteLine("条目数: " + list.Count);
                foreach (var e in list) Console.WriteLine("  " + e.Domain + " -> " + e.Ip);
                Console.WriteLine("IsApplied: " + HostsManager.IsApplied());
                var dt = HostsManager.LastUpdated();
                Console.WriteLine("LastUpdated: " + (dt.HasValue ? dt.Value.ToString("yyyy-MM-dd HH:mm:ss") : "无"));
                return;
            }
            if (args.Length > 0 && args[0] == "--envcheck")
            {
                Console.WriteLine("=== 环境自检 ===");
                var list = EnvCheck.Run();
                Console.WriteLine("问题数: " + list.Count);
                foreach (var e in list) Console.WriteLine("  - " + e.Kind + " | " + e.Title + " | " + e.Detail);
                return;
            }
            if (args.Length > 0 && args[0] == "--ip-quality")
            {
                string host = args.Length > 1 ? args[1] : "github.com";
                Console.WriteLine("=== 下载类 IP 质量评估（吞吐优先）：" + host + " ===");
                List<string> cands = IpPicker.GetCandidatesForTest(host);
                Console.WriteLine("候选 " + cands.Count + " 个：" + string.Join(", ", cands.ToArray()));
                Console.WriteLine("");
                var results = IpQualityEvaluator.EvaluateManyAsync(host, cands, null, 3, 20000, 4)
                                                .GetAwaiter().GetResult();
                Console.WriteLine("=== 评分结果（从优到劣）===");
                foreach (var q in results) Console.WriteLine(q.ToString());
                return;
            }
            if (args.Length > 0 && args[0] == "--hosts-auto")
            {
                bool write = args.Length > 1 && args[1] == "write";
                Console.WriteLine("=== hosts 自动 IP 优选（" + (write ? "测速 + 写入" : "仅测速") + "）===");
                Console.WriteLine("当前 hosts 是否已有托管块: " + HostsManager.IsApplied());
                var best = HostsManager.ProbeBest();
                Console.WriteLine("测速结果: " + best.Count + " / " + HostsManager.Domains.Length);
                foreach (var kv in best) Console.WriteLine("  " + kv.Key + " -> " + kv.Value);
                if (write && best.Count > 0)
                {
                    string msg;
                    bool ok = HostsManager.Apply(best, out msg);
                    Console.WriteLine("写入: " + ok + "  " + msg);
                    Console.WriteLine("写入后条目:");
                    foreach (string e in HostsManager.CurrentEntries()) Console.WriteLine("  " + e);
                }
                return;
            }
            if (args.Length > 0 && args[0] == "--proxy-cycle")
            {
                // 验证"停止后端口是否真的释放"：连续 开→关 三轮
                for (int round = 1; round <= 3; round++)
                {
                    ProxyServer a = new ProxyServer(8899);
                    try
                    {
                        a.Start();
                        Console.WriteLine("第" + round + "轮 启动 OK  port=" + a.Port);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("第" + round + "轮 启动失败: " + ex.Message);
                        return;
                    }
                    System.Threading.Thread.Sleep(600);
                    a.Stop();
                    Console.WriteLine("第" + round + "轮 已停止");

                    // 立刻检查端口是否还能 bind
                    bool free = false;
                    try
                    {
                        System.Net.Sockets.TcpListener probe =
                            new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, a.Port);
                        probe.Start();
                        probe.Stop();
                        free = true;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("    端口未释放: " + ex.Message);
                    }
                    Console.WriteLine("    端口 " + a.Port + " 立即可用: " + free);
                    System.Threading.Thread.Sleep(300);
                }
                return;
            }
            if (args.Length > 0 && args[0] == "--resume-test")
            {
                string rsDir = Path.Combine(Path.GetTempPath(), "ghresume_test");
                if (Directory.Exists(rsDir)) Directory.Delete(rsDir, true);
                Directory.CreateDirectory(rsDir);
                string rsPath = Path.Combine(rsDir, "test.bin");
                string rsUrl = "https://github.com/a/b/releases/download/v1/x.bin";
                System.Web.Script.Serialization.JavaScriptSerializer ser =
                    new System.Web.Script.Serialization.JavaScriptSerializer();

                Console.WriteLine("1) 无任何文件        -> " + Path.GetFileName(DownloadEngine.ResumeOrUnique(rsPath, rsUrl)));

                File.WriteAllText(rsPath + ".part", "dummy");
                Sidecar sc = new Sidecar();
                sc.url = rsUrl; sc.total = 100; sc.chunk = 10;
                File.WriteAllText(rsPath + ".ghdl", ser.Serialize(sc), new System.Text.UTF8Encoding(false));
                Console.WriteLine("2) 断点 url 相同     -> " + Path.GetFileName(DownloadEngine.ResumeOrUnique(rsPath, rsUrl)) + "   (应等于 test.bin)");

                Sidecar sc2 = new Sidecar();
                sc2.url = "https://other.com/y.bin"; sc2.total = 100; sc2.chunk = 10;
                File.WriteAllText(rsPath + ".ghdl", ser.Serialize(sc2), new System.Text.UTF8Encoding(false));
                Console.WriteLine("3) 断点 url 不同     -> " + Path.GetFileName(DownloadEngine.ResumeOrUnique(rsPath, rsUrl)) + "   (应换名)");

                Directory.Delete(rsDir, true);
                return;
            }
            if (args.Length > 0 && args[0] == "--open-test")
            {
                Console.WriteLine("log file   : " + Util.LogFile + "  exists=" + System.IO.File.Exists(Util.LogFile));
                Console.WriteLine("data dir   : " + Util.DataDir + "  exists=" + System.IO.Directory.Exists(Util.DataDir));
                Console.WriteLine("OpenFolder : " + Util.OpenFolder(Util.DataDir));
                System.Threading.Thread.Sleep(1200);
                Console.WriteLine("OpenFile   : " + Util.OpenFile(Util.LogFile));
                return;
            }
            if (args.Length > 0 && args[0] == "--hosts")
            {
                HostsUtil.HostsReport hr = HostsUtil.Inspect();
                Console.WriteLine("GitHub 相关条目: " + hr.EntryCount);
                foreach (string l in hr.Lines) Console.WriteLine("  " + l);
                Console.WriteLine("不可达 IP: " + hr.DeadIps.Count);
                foreach (string ip in hr.DeadIps) Console.WriteLine("  " + ip);
                Console.WriteLine("healthy=" + hr.Healthy + "  hostspath=" + HostsUtil.HostsPath);
                return;
            }
            if (args.Length > 0 && args[0] == "--env-show")
            {
                Console.WriteLine("enabled=" + ProxyEnv.IsEnabled + "  value=" + ProxyEnv.CurrentValue());
                return;
            }
            if (args.Length > 0 && args[0] == "--mirror-test")
            {
                AppSettings st = AppSettings.Default();
                string prefix = args.Length > 1 ? args[1] : "https://ghfast.top";
                st.Mirrors.Add(new MirrorDef("自定义", prefix, "test"));
                ResolvedUrl rr = Resolver.Parse(
                    "https://github.com/desktop/desktop/releases/download/release-3.4.6/GitHubDesktopSetup-x64.exe", st.Mirrors);
                Console.WriteLine("候选线路 " + rr.Candidates.Count + " 条：");
                foreach (Candidate c in rr.Candidates)
                    Console.WriteLine("  [" + c.Source + "] " + c.Url);
                return;
            }
            if (args.Length > 0 && args[0] == "--proxy-test")
            {
                ProxyServer p = new ProxyServer(8899);
                p.Start();
                Console.WriteLine("实际监听端口: " + p.Port + "（首选 8899）");
                System.Net.Http.HttpClientHandler h = new System.Net.Http.HttpClientHandler();
                h.Proxy = new System.Net.WebProxy("http://127.0.0.1:" + p.Port);
                h.UseProxy = true;
                using (System.Net.Http.HttpClient c = new System.Net.Http.HttpClient(h))
                {
                    c.Timeout = TimeSpan.FromSeconds(60);
                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        string html = c.GetStringAsync("https://github.com/microsoft/vscode").Result;
                        Console.WriteLine("通过代理访问 github.com 成功: " + sw.ElapsedMilliseconds + "ms, " + html.Length + " 字节");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("失败: " + ex.Message);
                    }
                }
                p.Stop();
                return;
            }
            if (args.Length > 0 && args[0] == "--proxy")
            {
                int port = args.Length > 1 ? int.Parse(args[1]) : 8899;
                ProxyServer p = new ProxyServer(port);
                p.Start();
                Console.WriteLine("proxy on 127.0.0.1:" + p.Port);
                System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);
                return;
            }
            if (args.Length == 0) { Console.WriteLine("用法: test <url> [保存目录]"); return; }
            string url = args[0];
            string dir = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "ghb-test");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            AppSettings s = AppSettings.Default();
            ResolvedUrl r = Resolver.Parse(url, s.Mirrors);
            Console.WriteLine("Kind=" + r.Kind + "  Name=" + r.FileName + "  Hint=" + r.Hint);
            Console.WriteLine("Normalized=" + r.Normalized);
            foreach (Candidate c in r.Candidates) Console.WriteLine("  [" + c.Source + "] " + c.Url);

            DownloadJob job = new DownloadJob();
            job.InputUrl = url;
            DownloadEngine eng = new DownloadEngine();
            DateTime last = DateTime.MinValue;
            eng.OnUpdate = delegate (DownloadJob j)
            {
                if ((DateTime.Now - last).TotalMilliseconds < 500) return;
                last = DateTime.Now;
                Console.WriteLine(string.Format("[{0}] {1}/{2} {3:P1} {4} {5}",
                    j.Status, Util.HumanSize(j.DoneBytes), Util.HumanSize(j.TotalBytes),
                    j.Progress, Util.HumanSpeed(j.SpeedBps), j.Message));
            };

            CancellationTokenSource cts = new CancellationTokenSource();
            Task t = eng.RunAsync(job, r, dir, 16, DownloadMode.Auto, cts.Token);
            t.Wait();

            Console.WriteLine("===== 结束 =====");
            Console.WriteLine("状态: " + job.Status + "  错误: " + job.Error);
            Console.WriteLine("保存: " + job.SavePath);
            if (job.Status == JobStatus.Completed && File.Exists(job.SavePath))
                Console.WriteLine("大小: " + new FileInfo(job.SavePath).Length + "  用时: " + job.ElapsedMs + "ms");
        }
    }
}
#endif
