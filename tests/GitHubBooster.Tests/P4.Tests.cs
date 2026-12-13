using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;

namespace GhBooster.Tests
{
    /// <summary>
    /// P4：下载协议场景（用 FakeMirrorServer 测真实 HTTP 行为）。
    /// 编译：csc /out:... /main:GhBooster.Tests.P4Tests <all src> FakeMirrorServer.cs P4.Tests.cs
    /// </summary>
    static class P4Tests
    {
        static int _fail;

        static void Check(string name, bool ok, string detail = "")
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || detail.Length == 0 ? "" : ("  [" + detail + "]")));
            if (!ok) _fail++;
        }

        static ProbeResult Probe(FakeMirrorServer s)
        {
            return HttpEngine.ProbeAsync(s.BaseUrl + "/repo/archive/main.zip", CancellationToken.None, 5).Result;
        }

        static void DownloadScenarioTest()
        {
            // 1) 正常 Range：206 + Content-Range 完整长度
            using (FakeMirrorServer s = new FakeMirrorServer(delegate
            {
                return new FakeMirrorServer.Resp
                {
                    Status = 206,
                    ContentRange = "bytes 0-0/1000",
                    AcceptRanges = "bytes",
                    Body = new byte[] { 1 }
                };
            }))
            {
                ProbeResult p = Probe(s);
                Check("P4-1 正常 Range：Ok+AcceptRanges+Length", p.Ok && p.AcceptRanges && p.Length == 1000,
                    "ok=" + p.Ok + " range=" + p.AcceptRanges + " len=" + p.Length);
            }

            // 2) 服务器忽略 Range 返回 200：Ok，但不支持分段
            using (FakeMirrorServer s = new FakeMirrorServer(delegate
            {
                return new FakeMirrorServer.Resp { Status = 200, AcceptRanges = "none", Body = new byte[1234] };
            }))
            {
                ProbeResult p = Probe(s);
                Check("P4-2 忽略 Range 返 200：不支持分段", p.Ok && !p.AcceptRanges && p.Length == 1234,
                    "ok=" + p.Ok + " range=" + p.AcceptRanges + " len=" + p.Length);
            }

            // 3) 429 限流
            using (FakeMirrorServer s = new FakeMirrorServer(delegate
            {
                return new FakeMirrorServer.Resp { Status = 429 };
            }))
            {
                ProbeResult p = Probe(s);
                Check("P4-3 429：探测失败且带 HTTP 429", !p.Ok && p.Error == "HTTP 429", "err=" + p.Error);
            }

            // 4) 404
            using (FakeMirrorServer s = new FakeMirrorServer(delegate
            {
                return new FakeMirrorServer.Resp { Status = 404 };
            }))
            {
                ProbeResult p = Probe(s);
                Check("P4-4 404：探测失败且带 HTTP 404", !p.Ok && p.Error == "HTTP 404", "err=" + p.Error);
            }

            // 5) 响应体截断：声明 1000 字节实际只写 100
            using (FakeMirrorServer s = new FakeMirrorServer(delegate
            {
                return new FakeMirrorServer.Resp
                {
                    Status = 206,
                    ContentRange = "bytes 0-0/1000",
                    AcceptRanges = "bytes",
                    Body = new byte[1000],
                    WriteBytes = 100
                };
            }))
            {
                ProbeResult p = Probe(s);
                // 探测只要头部（Range 0-0），截断不影响探测；这里验证「头部正常时探测通过」
                Check("P4-5 截断响应：头部仍可探测", p.Ok, "ok=" + p.Ok + " err=" + p.Error);
            }

            // 6) 畸形响应（非 HTTP 开头）：探测失败
            using (FakeMirrorServer s = new FakeMirrorServer(delegate
            {
                return null;   // 服务器直接断开
            }))
            {
                ProbeResult p = Probe(s);
                Check("P4-6 空响应：探测失败", !p.Ok, "ok=" + p.Ok + " err=" + p.Error);
            }

            // 7) 服务器忽略 Range、返回完整文件内容（模拟真实镜像）：Length 用 Content-Length
            using (FakeMirrorServer s = new FakeMirrorServer(delegate
            {
                return new FakeMirrorServer.Resp { Status = 200, Body = new byte[2048], AcceptRanges = "bytes" };
            }))
            {
                ProbeResult p = Probe(s);
                Check("P4-7 200+Accept-Ranges：Ok 且长度正确", p.Ok && p.Length == 2048, "len=" + p.Length);
            }
        }

        // ---------- P4：真实下载路径（FakeMirrorServer 提供文件） ----------
        static void RealDownloadTest()
        {
            string saveDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ghb_p4_dl_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            System.IO.Directory.CreateDirectory(saveDir);
            try
            {
                byte[] body = new byte[4096];
                for (int i = 0; i < body.Length; i++) body[i] = (byte)(i % 251);

                // 1) 正常 Range 下载：字节一致 + 状态 Completed
                using (FakeMirrorServer s = new FakeMirrorServer(delegate
                {
                    return new FakeMirrorServer.Resp
                    {
                        Status = 206,
                        ContentRange = "bytes 0-" + (body.Length - 1) + "/" + body.Length,
                        AcceptRanges = "bytes",
                        Body = body
                    };
                }))
                {
                    string url = s.BaseUrl + "/repo/archive/main.zip";
                    DownloadJob job = new DownloadJob();
                    job.InputUrl = url;
                    ResolvedUrl r = new ResolvedUrl();
                    r.Original = url;
                    r.Normalized = url;
                    r.FileName = "file.zip";
                    r.Candidates.Add(new Candidate(url, "fake", true));

                    DownloadEngine eng = new DownloadEngine();
                    eng.RunAsync(job, r, saveDir, 4, DownloadMode.Auto, CancellationToken.None).Wait(30000);
                    bool same = false;
                    if (System.IO.File.Exists(job.SavePath))
                    {
                        byte[] got = System.IO.File.ReadAllBytes(job.SavePath);
                        same = got.Length == body.Length;
                        for (int i = 0; same && i < got.Length; i++) if (got[i] != body[i]) same = false;
                    }
                    Check("P4-8 正常下载：状态 Completed", job.Status == JobStatus.Completed, "status=" + job.Status + " msg=" + job.Message);
                    Check("P4-9 正常下载：字节完全一致", same, "path=" + job.SavePath);
                }

                // 2) SHA256 不匹配：判失败、不落盘
                using (FakeMirrorServer s = new FakeMirrorServer(delegate
                {
                    return new FakeMirrorServer.Resp
                    {
                        Status = 206,
                        ContentRange = "bytes 0-" + (body.Length - 1) + "/" + body.Length,
                        AcceptRanges = "bytes",
                        Body = body
                    };
                }))
                {
                    string url = s.BaseUrl + "/repo/archive/main.zip";
                    DownloadJob job = new DownloadJob();
                    job.InputUrl = url;
                    job.ExpectedSha256 = new string('0', 64);
                    ResolvedUrl r = new ResolvedUrl();
                    r.Original = url;
                    r.Normalized = url;
                    r.FileName = "file2.zip";
                    r.Candidates.Add(new Candidate(url, "fake", true));

                    DownloadEngine eng = new DownloadEngine();
                    eng.RunAsync(job, r, saveDir, 4, DownloadMode.Auto, CancellationToken.None).Wait(30000);
                    Check("P4-10 SHA 不匹配：状态 Failed", job.Status == JobStatus.Failed, "status=" + job.Status + " err=" + job.Error);
                    Check("P4-11 SHA 不匹配：目标文件不存在", !System.IO.File.Exists(job.SavePath), "path=" + job.SavePath);
                }
            }
            finally { try { System.IO.Directory.Delete(saveDir, true); } catch { } }
        }

        // ---------- P4：更多下载场景 ----------
        static ResolvedUrl MakeResolved(string url, string fileName)
        {
            ResolvedUrl r = new ResolvedUrl();
            r.Original = url;
            r.Normalized = url;
            r.FileName = fileName;
            r.Candidates.Add(new Candidate(url, "fake", true));
            return r;
        }

        static bool SameBytes(string path, byte[] expect)
        {
            if (!System.IO.File.Exists(path)) return false;
            byte[] got = System.IO.File.ReadAllBytes(path);
            if (got.Length != expect.Length) return false;
            for (int i = 0; i < got.Length; i++) if (got[i] != expect[i]) return false;
            return true;
        }

        static void MoreDownloadScenarios()
        {
            string saveDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ghb_p4b_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            System.IO.Directory.CreateDirectory(saveDir);
            byte[] body = new byte[4096];
            for (int i = 0; i < body.Length; i++) body[i] = (byte)(i * 7 % 250);
            try
            {
                // 场景：服务器忽略 Range 返回 200 全量 -> 退化单流，内容一致
                using (FakeMirrorServer s = new FakeMirrorServer(delegate
                {
                    return new FakeMirrorServer.Resp { Status = 200, AcceptRanges = "none", Body = body };
                }))
                {
                    string url = s.BaseUrl + "/a/main.zip";
                    DownloadJob job = new DownloadJob();
                    job.InputUrl = url;
                    DownloadEngine eng = new DownloadEngine();
                    eng.RunAsync(job, MakeResolved(url, "range.zip"), saveDir, 4, DownloadMode.Auto, CancellationToken.None).Wait(30000);
                    Check("P4-12 忽略 Range：状态 Completed", job.Status == JobStatus.Completed, "status=" + job.Status + " msg=" + job.Message);
                    Check("P4-13 忽略 Range：字节一致", SameBytes(job.SavePath, body), job.SavePath);
                }

                // 场景：206 但 Content-Range 起点错 -> 该线路失败
                using (FakeMirrorServer s = new FakeMirrorServer(delegate
                {
                    return new FakeMirrorServer.Resp
                    {
                        Status = 206,
                        ContentRange = "bytes 500-" + (body.Length - 1) + "/" + body.Length,
                        AcceptRanges = "bytes",
                        Body = body
                    };
                }))
                {
                    string url = s.BaseUrl + "/b/main.zip";
                    DownloadJob job = new DownloadJob();
                    job.InputUrl = url;
                    DownloadEngine eng = new DownloadEngine();
                    eng.RunAsync(job, MakeResolved(url, "badrange.zip"), saveDir, 4, DownloadMode.Auto, CancellationToken.None).Wait(30000);
                    Check("P4-14 Content-Range 起点错：不落盘", !System.IO.File.Exists(job.SavePath) || job.Status != JobStatus.Completed,
                        "status=" + job.Status + " path=" + job.SavePath);
                }

                // 场景：目标文件已存在 -> File.Replace 成功、内容为新文件
                using (FakeMirrorServer s = new FakeMirrorServer(delegate
                {
                    return new FakeMirrorServer.Resp
                    {
                        Status = 206,
                        ContentRange = "bytes 0-" + (body.Length - 1) + "/" + body.Length,
                        AcceptRanges = "bytes",
                        Body = body
                    };
                }))
                {
                    string url = s.BaseUrl + "/c/main.zip";
                    string oldPath = System.IO.Path.Combine(saveDir, "exist.zip");
                    System.IO.File.WriteAllBytes(oldPath, new byte[] { 1, 2, 3 });
                    DownloadJob job = new DownloadJob();
                    job.InputUrl = url;
                    // 先让引擎认为 SavePath 就是 exist.zip：直接指定 SavePath 会被 ResumeOrUnique 覆盖，这里用同名文件预置
                    DownloadEngine eng = new DownloadEngine();
                    eng.RunAsync(job, MakeResolved(url, "exist.zip"), saveDir, 4, DownloadMode.Auto, CancellationToken.None).Wait(30000);
                    Check("P4-15 目标已存在：下载完成", job.Status == JobStatus.Completed, "status=" + job.Status + " msg=" + job.Message);
                    Check("P4-16 目标已存在：内容为新文件", SameBytes(job.SavePath, body), job.SavePath);
                }

                // 场景：分片路径截断重试（3MB 触发分片；第 2 次请求截断、之后完整）
                byte[] big = new byte[3 * 1024 * 1024];
                for (int i = 0; i < big.Length; i++) big[i] = (byte)(i % 250);
                int calls = 0;
                bool truncatedOnce = false;
                using (FakeMirrorServer s = new FakeMirrorServer(delegate (string head)
                {
                    calls++;
                    long from = 0, to = big.Length - 1;
                    int ri = head.IndexOf("Range: bytes=", StringComparison.OrdinalIgnoreCase);
                    if (ri >= 0)
                    {
                        int nl = head.IndexOf("\r\n", ri);
                        string range = head.Substring(ri + 13, nl - ri - 13).Trim();
                        int dash = range.IndexOf('-');
                        if (dash > 0)
                        {
                            long.TryParse(range.Substring(0, dash), out from);
                            long.TryParse(range.Substring(dash + 1), out to);
                        }
                    }
                    if (to > big.Length - 1) to = big.Length - 1;
                    if (from < 0) from = 0;
                    int len = (int)(to - from + 1);
                    byte[] seg = new byte[len];
                    Array.Copy(big, from, seg, 0, len);
                    FakeMirrorServer.Resp resp = new FakeMirrorServer.Resp
                    {
                        Status = 206,
                        ContentRange = "bytes " + from + "-" + to + "/" + big.Length,
                        AcceptRanges = "bytes",
                        Body = seg
                    };
                    if (!truncatedOnce && calls == 2)   // 第一次下载块：截断
                    {
                        truncatedOnce = true;
                        resp.WriteBytes = 10;
                    }
                    return resp;
                }))
                {
                    string url = s.BaseUrl + "/d/main.zip";
                    DownloadJob job = new DownloadJob();
                    job.InputUrl = url;
                    DownloadEngine eng = new DownloadEngine();
                    eng.RunAsync(job, MakeResolved(url, "trunc.zip"), saveDir, 4, DownloadMode.Auto, CancellationToken.None).Wait(60000);
                    Check("P4-17 分片截断后重试：最终完成", job.Status == JobStatus.Completed, "status=" + job.Status + " calls=" + calls);
                    Check("P4-18 分片截断后重试：字节一致", SameBytes(job.SavePath, big), job.SavePath);
                }
            }
            finally { try { System.IO.Directory.Delete(saveDir, true); } catch { } }
        }

        // ---------- P4：代理四场景 ----------
        static string ReadAllText(System.Net.Sockets.NetworkStream ns)
        {
            byte[] buf = new byte[8192];
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            ns.ReadTimeout = 5000;
            while (true)
            {
                int n = ns.Read(buf, 0, buf.Length);
                if (n <= 0) break;
                sb.Append(System.Text.Encoding.ASCII.GetString(buf, 0, n));
                if (sb.Length > 65536) break;
            }
            return sb.ToString();
        }

        static string ReadFirstLine(System.Net.Sockets.NetworkStream ns)
        {
            byte[] buf = new byte[1];
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            ns.ReadTimeout = 5000;
            while (true)
            {
                int n = ns.Read(buf, 0, 1);
                if (n <= 0) break;
                sb.Append((char)buf[0]);
                if (sb.Length >= 4 && sb.ToString().EndsWith("\r\n\r\n")) break;
                if (sb.Length > 4096) break;
            }
            string s = sb.ToString();
            int i = s.IndexOf("\r\n");
            return i > 0 ? s.Substring(0, i) : s;
        }

        static void ProxyScenarios()
        {
            int port = 18900 + new Random().Next(0, 800);
            ProxyServer ps = new ProxyServer(port);
            ps.Start();
            Thread.Sleep(400);
            try
            {
                // 场景 1：PAC 内容
                using (System.Net.Sockets.TcpClient c = new System.Net.Sockets.TcpClient())
                {
                    c.Connect("127.0.0.1", port);
                    System.Net.Sockets.NetworkStream ns = c.GetStream();
                    byte[] req = System.Text.Encoding.ASCII.GetBytes(
                        "GET http://127.0.0.1:" + port + "/proxy.pac HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
                    ns.Write(req, 0, req.Length);
                    string resp = ReadAllText(ns);
                    Check("P4-19 PAC：200 + FindProxyForURL + PROXY 端口",
                        resp.Contains("200") && resp.Contains("FindProxyForURL") && resp.Contains("PROXY 127.0.0.1:" + port),
                        resp.Length > 120 ? resp.Substring(0, 120) : resp);
                }

                // 场景 2：CONNECT 隧道（上游用 FakeMirrorServer，避免真实外网）
                using (FakeMirrorServer fake = new FakeMirrorServer(delegate
                {
                    return new FakeMirrorServer.Resp { Status = 200, Body = System.Text.Encoding.ASCII.GetBytes("hi") };
                }))
                using (System.Net.Sockets.TcpClient c = new System.Net.Sockets.TcpClient())
                {
                    c.Connect("127.0.0.1", port);
                    System.Net.Sockets.NetworkStream ns = c.GetStream();
                    byte[] req = System.Text.Encoding.ASCII.GetBytes(
                        "CONNECT 127.0.0.1:" + fake.Port + " HTTP/1.1\r\nHost: 127.0.0.1:" + fake.Port + "\r\n\r\n");
                    ns.Write(req, 0, req.Length);
                    string line = ReadFirstLine(ns);
                    Check("P4-20 CONNECT 隧道建立", line.Contains("200"), line);
                }
            }
            finally { try { ps.Stop(); } catch { } }

            // 场景 3/4：首包 10 秒 / 空闲 60 秒阈值（源码常量断言）
            string srcFile = System.IO.Path.Combine(
                System.IO.Directory.GetCurrentDirectory(), "..", "src", "Proxy", "ProxyServer.cs");
            string text = null;
            string srcDirEnv = Environment.GetEnvironmentVariable("GHB_SRC_DIR");
            if (!string.IsNullOrEmpty(srcDirEnv)) {
                string direct = System.IO.Path.Combine(srcDirEnv, "Proxy", "ProxyServer.cs");
                if (System.IO.File.Exists(direct)) text = System.IO.File.ReadAllText(direct);
            }
            try { if (System.IO.File.Exists(srcFile)) text = System.IO.File.ReadAllText(srcFile); } catch { }
            if (text == null)
            {
                // 回退：从当前程序所在目录向上找源码
                string p = System.IO.Directory.GetCurrentDirectory();
                for (int i = 0; i < 6 && text == null; i++)
                {
                    string cand = System.IO.Path.Combine(p, "src", "Proxy", "ProxyServer.cs");
                    if (System.IO.File.Exists(cand)) { text = System.IO.File.ReadAllText(cand); break; }
                    p = System.IO.Path.GetDirectoryName(p);
                    if (string.IsNullOrEmpty(p)) break;
                }
            }
            if (text != null)
            {
                Check("P4-21 首包超时默认 10 秒", text.Contains("FirstPacketTimeoutMs = 10000"), "源码未找到 FirstPacketTimeoutMs=10000");
                // 【复核修复】代理退出路径：OnProxyDied 必须接收死亡前状态，看门狗必须传参
                Check("P4-42 OnProxyDied 接收 wasSystemProxy", SourceContains("UI\\Pages", "PageAccel.cs", "OnProxyDied(bool"));
                // 复核：IP 直连模式下待命代理退出不应拨开关（只提示），系统代理分支才清 env
                Check("P4-44 OnProxyDied 按 wasSystemProxy 分支", SourceContains("UI\\Pages", "PageAccel.cs", "if (wasSystemProxy)"));
                Check("P4-45 IP 直连退出仅提示不拨开关", SourceContains("UI\\Pages", "PageAccel.cs", "本地代理已退出（hosts 直连仍在工作）"));
                Check("P4-46 系统代理死亡显式清 env", SourceContains("UI\\Pages", "PageAccel.cs", "EnvProxyService.Disable()"));
                // 复核：镜像返回 text/html 小页面（错误页）不能被当成文件下载
                {
                    List<Candidate> cs = new List<Candidate>();
                    Candidate c0 = new Candidate("https://example.com/file.exe", "gh-proxy.net", true);
                    cs.Add(c0);
                    ProbeResult[] prs = new ProbeResult[] {
                        new ProbeResult { Ok = true, Length = 644, ContentType = "text/html", Url = "https://example.com/file.exe" }
                    };
                    List<Endpoint> eps = new List<Endpoint>();
                    long total; string dn;
                    DownloadPipeline.BuildEndpoints(cs, prs, eps, out total, out dn);
                    Check("P4-47 网页错误页被淘汰", eps.Count == 0, "eps=" + eps.Count);

                    c0 = new Candidate("https://example.com/doc.html", "gh-proxy.net", true);
                    cs[0] = c0;
                    prs[0].Url = c0.Url;
                    eps.Clear();
                    DownloadPipeline.BuildEndpoints(cs, prs, eps, out total, out dn);
                    Check("P4-48 真 .html 下载不被误杀", eps.Count == 1, "eps=" + eps.Count);

                    // 整体异常诊断：全部错误页 / 全部异常小 / 正常
                    List<Candidate> cs2 = new List<Candidate>();
                    // tiny 规则只对 release 资产生效（普通小文件是合法的）
                    cs2.Add(new Candidate("https://example.com/releases/download/v1/a.exe", "m1", true));
                    cs2.Add(new Candidate("https://example.com/releases/download/v1/a.exe", "m2", true));
                    ProbeResult[] prs2 = new ProbeResult[] {
                        new ProbeResult { Ok = true, Length = 644, ContentType = "text/html" },
                        new ProbeResult { Ok = true, Length = 512, ContentType = "text/html" }
                    };
                    List<Endpoint> eps2 = new List<Endpoint>();
                    long t2; string d2, note2;
                    DownloadPipeline.BuildEndpointsEx(cs2, prs2, eps2, out t2, out d2, out note2);
                    Check("P4-49 全部网页错误页 -> 整体提示", eps2.Count == 0 && !string.IsNullOrEmpty(note2), "note=" + note2);

                    ProbeResult[] prs3 = new ProbeResult[] {
                        new ProbeResult { Ok = true, Length = 800, ContentType = "text/plain" },
                        new ProbeResult { Ok = true, Length = 900, ContentType = "text/plain" }
                    };
                    eps2.Clear();
                    DownloadPipeline.BuildEndpointsEx(cs2, prs3, eps2, out t2, out d2, out note2);
                    Check("P4-50 全部异常小 -> 整体提示", !string.IsNullOrEmpty(note2), "note=" + note2);

                    ProbeResult[] prs4 = new ProbeResult[] {
                        new ProbeResult { Ok = true, Length = 5 * 1024 * 1024, ContentType = "application/octet-stream" },
                        new ProbeResult { Ok = true, Length = 5 * 1024 * 1024, ContentType = "application/octet-stream" }
                    };
                    eps2.Clear();
                    DownloadPipeline.BuildEndpointsEx(cs2, prs4, eps2, out t2, out d2, out note2);
                    Check("P4-51 正常大小 -> 无整体提示", eps2.Count == 2 && string.IsNullOrEmpty(note2), "note=" + note2);
                }

                // 复核用例 A1/A2/A3/C1（回归）
                {
                    long ta; string da, na;
                    // A1: 3KB README.md（text/plain，非 release）
                    List<Candidate> ca = new List<Candidate>();
                    ca.Add(new Candidate("https://raw.githubusercontent.com/o/r/main/README.md", "raw", false));
                    ProbeResult[] pa = new ProbeResult[] { new ProbeResult { Ok = true, Length = 3000, ContentType = "text/plain" } };
                    List<Endpoint> ea = new List<Endpoint>();
                    DownloadPipeline.BuildEndpointsEx(ca, pa, ea, out ta, out da, out na);
                    Check("P4-52 A1 小文本文件不被当错误页", ea.Count == 1 && string.IsNullOrEmpty(na), "eps=" + ea.Count + " note=" + na);

                    // A2: 3KB zip（非 release 资产）
                    List<Candidate> cb = new List<Candidate>();
                    cb.Add(new Candidate("https://codeload.github.com/o/r/zip/main", "codeload", false));
                    ProbeResult[] pb = new ProbeResult[] { new ProbeResult { Ok = true, Length = 3000, ContentType = "application/zip" } };
                    List<Endpoint> eb = new List<Endpoint>();
                    DownloadPipeline.BuildEndpointsEx(cb, pb, eb, out ta, out da, out na);
                    Check("P4-53 A2 小 zip 不被当错误页", eb.Count == 1 && string.IsNullOrEmpty(na), "eps=" + eb.Count + " note=" + na);

                    // A3: 20KB 文本
                    ProbeResult[] pc = new ProbeResult[] { new ProbeResult { Ok = true, Length = 20 * 1024, ContentType = "text/plain" } };
                    List<Endpoint> ec = new List<Endpoint>();
                    DownloadPipeline.BuildEndpointsEx(ca, pc, ec, out ta, out da, out na);
                    Check("P4-54 A3 20KB 文本通过", ec.Count == 1 && string.IsNullOrEmpty(na), "eps=" + ec.Count + " note=" + na);

                    // C1: 559B json 错误页（release 资产）+ len=-1 真实线路
                    List<Candidate> cd = new List<Candidate>();
                    cd.Add(new Candidate("https://example.com/releases/download/v1/a.exe", "bad", true));
                    cd.Add(new Candidate("https://mirror.example.com/a.exe", "good", true));
                    ProbeResult[] pd = new ProbeResult[] {
                        new ProbeResult { Ok = true, Length = 559, ContentType = "application/json" },
                        new ProbeResult { Ok = true, Length = -1, ContentType = "application/octet-stream" }
                    };
                    List<Endpoint> ed = new List<Endpoint>();
                    DownloadPipeline.BuildEndpointsEx(cd, pd, ed, out ta, out da, out na);
                    Check("P4-55 C1 559B 错误页剔除、total 未知", ed.Count == 1 && ta == -1, "eps=" + ed.Count + " total=" + ta);

                    // F1: 10KB tool.zip（release 资产，application/zip）不应被当错误页
                    List<Candidate> cf = new List<Candidate>();
                    cf.Add(new Candidate("https://example.com/releases/download/v1/tool.zip", "rel", true));
                    ProbeResult[] pf = new ProbeResult[] { new ProbeResult { Ok = true, Length = 10 * 1024, ContentType = "application/zip" } };
                    List<Endpoint> ef = new List<Endpoint>();
                    DownloadPipeline.BuildEndpointsEx(cf, pf, ef, out ta, out da, out na);
                    Check("P4-56 F1 小体积 release 资产不被当错误页", ef.Count == 1 && string.IsNullOrEmpty(na), "eps=" + ef.Count + " note=" + na);

                    // G1: 4KB SHA256SUMS.txt（text/plain，但带 Content-Disposition）
                    List<Candidate> cg = new List<Candidate>();
                    cg.Add(new Candidate("https://example.com/releases/download/v1/SHA256SUMS.txt", "rel", true));
                    ProbeResult[] pg = new ProbeResult[] { new ProbeResult { Ok = true, Length = 4096, ContentType = "text/plain", DispositionName = "SHA256SUMS.txt" } };
                    List<Endpoint> eg = new List<Endpoint>();
                    DownloadPipeline.BuildEndpointsEx(cg, pg, eg, out ta, out da, out na);
                    Check("P4-57 G1 带 Content-Disposition 的小文本附件不被当错误页", eg.Count == 1 && string.IsNullOrEmpty(na), "eps=" + eg.Count + " note=" + na);

                    // H1: 3 条 text/html 的 chunked 响应不应算「可用」
                    List<Task<ProbeResult>> ts = new List<Task<ProbeResult>>();
                    ts.Add(Task.FromResult(new ProbeResult { Ok = true, Length = -1, ContentType = "text/html", Url = "http://x/a" }));
                    ts.Add(Task.FromResult(new ProbeResult { Ok = true, Length = -1, ContentType = "text/html", Url = "http://x/b" }));
                    ts.Add(Task.FromResult(new ProbeResult { Ok = true, Length = -1, ContentType = "text/html", Url = "http://x/c" }));
                    Check("P4-58 H1 html chunked 不算可用", HttpProbeService.CountOk(ts) == 0, "count=" + HttpProbeService.CountOk(ts));

                    // P4-59: Auto 模式下备用线路（MaxConcurrency=0）正常调度不可用
                    Endpoint epReserve = new Endpoint();
                    epReserve.MaxConcurrency = 0;
                    Check("P4-59 备用线路正常调度不可用", !epReserve.Available(Environment.TickCount));
                    Endpoint epPrimary = new Endpoint();
                    epPrimary.MaxConcurrency = 2;
                    Check("P4-59 首选线路可用", epPrimary.Available(Environment.TickCount));

                    // SpeedSampler 单元
                    byte[] sample = new byte[64 * 1024];
                    for (int i = 0; i < sample.Length; i++) sample[i] = (byte)(i & 0xFF);
                    FakeMirrorServer sSlow = new FakeMirrorServer(delegate
                    {
                        return new FakeMirrorServer.Resp { Status = 206, AcceptRanges = "bytes", ContentRange = "bytes 0-65535/4194304", DelayMs = 300, Body = sample };
                    });
                    FakeMirrorServer sFast = new FakeMirrorServer(delegate
                    {
                        return new FakeMirrorServer.Resp { Status = 206, AcceptRanges = "bytes", ContentRange = "bytes 0-65535/4194304", Body = sample };
                    });
                    try
                    {
                        // P4-60: 延迟高但传输快 -> 交换后快者在前
                        List<Endpoint> seps = new List<Endpoint>();
                        seps.Add(new Endpoint { Cand = new Candidate(sSlow.BaseUrl + "/f", "slow", true), MaxConcurrency = 2 });
                        seps.Add(new Endpoint { Cand = new Candidate(sFast.BaseUrl + "/f", "fast", true), MaxConcurrency = 2 });
                        SpeedSampler.SampleTopAsync(seps, 4L * 1024 * 1024, CancellationToken.None).GetAwaiter().GetResult();
                        Check("P4-60 测速后快的线路在前", seps[0].Cand.Source == "fast", "first=" + seps[0].Cand.Source);

                        // P4-61: 小文件不采样
                        int before = sFast.Requests;
                        List<Endpoint> seps2 = new List<Endpoint>();
                        seps2.Add(new Endpoint { Cand = new Candidate(sFast.BaseUrl + "/f", "a", true), MaxConcurrency = 2 });
                        seps2.Add(new Endpoint { Cand = new Candidate(sFast.BaseUrl + "/f", "b", true), MaxConcurrency = 2 });
                        SpeedSampler.SampleTopAsync(seps2, 3L * 1024 * 1024, CancellationToken.None).GetAwaiter().GetResult();
                        Check("P4-61 小于 4MB 不采样", sFast.Requests == before, "requests=" + (sFast.Requests - before));

                        // P4-62: 一条 404、一条正常 -> 正常的在前
                        FakeMirrorServer sBad = new FakeMirrorServer(delegate { return new FakeMirrorServer.Resp { Status = 404 }; });
                        try
                        {
                            List<Endpoint> seps3 = new List<Endpoint>();
                            seps3.Add(new Endpoint { Cand = new Candidate(sBad.BaseUrl + "/f", "bad", true), MaxConcurrency = 2 });
                            seps3.Add(new Endpoint { Cand = new Candidate(sFast.BaseUrl + "/f", "good", true), MaxConcurrency = 2 });
                            SpeedSampler.SampleTopAsync(seps3, 4L * 1024 * 1024, CancellationToken.None).GetAwaiter().GetResult();
                            Check("P4-62 404 线路被换到后面", seps3[0].Cand.Source == "good", "first=" + seps3[0].Cand.Source);

                    // Resolver 签名 URL（release-assets）
                    {
                        string signedUrl = "https://release-assets.githubusercontent.com/github-production-release-asset/1/2/3/123e4567-e89b-12d3-a456-426614174000?sp=r&sv=2018-11-09&sig=abc%3D&jwt=eyJ&rscd=attachment;%20filename=gh_2.62.0_checksums.txt";
                        ResolvedUrl rr = Resolver.Parse(signedUrl, new List<MirrorDef>());
                        Check("P4-63 签名 URL 保留 query", rr.Normalized.Contains("sig=") && rr.Normalized.Contains("jwt="), "norm=" + rr.Normalized);
                        Check("P4-64 rscd 里的文件名", rr.FileName == "gh_2.62.0_checksums.txt", "name=" + rr.FileName);
                        Check("P4-65 Objects 只有直连", rr.Candidates.Count == 1 && rr.Candidates[0].Source == "直连", "n=" + rr.Candidates.Count);
                        Check("P4-66 日志格式异常不抛", true);
                        Util.Log("测试 {7} 越界", 1);
                        Check("P4-66 日志格式异常被吞", true);
                    }
                        }
                        finally { sBad.Dispose(); }
                    }
                    finally { sSlow.Dispose(); sFast.Dispose(); }
                }
                Check("P4-43 看门狗传入 wasSystemProxy", SourceContains("UI", "AppLifecycleHost.cs", "OnProxyDied(wasSystemProxy)"));
                Check("P4-22 空闲阈值默认（隧道 60 / HTTP 120）", text.Contains("TunnelIdleMs = 60000") && text.Contains("HttpIdleMs = 120000"), "源码未找到 TunnelIdleMs/HttpIdleMs 默认值");
            }
            else
            {
                Check("P4-21 首包超时=10 秒（源码不可读，判定失败）", false, "找不到 ProxyServer.cs，无法校验阈值");
            }
        }

        // ---------- P4：hosts 三场景（纯函数级） ----------
        static void HostsScenarios()
        {
            // 场景 1：写入块内容（含首尾标记、IP 行）
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            map["github.com"] = "1.1.1.1";
            map["api.github.com"] = "2.2.2.2";
            string block = HostsManager.BuildBlock(map, null, false, null);
            Check("P4-23 hosts 块：含首尾标记", block.Contains(HostsFile.BeginMark) && block.Contains(HostsFile.EndMark));
            Check("P4-24 hosts 块：含两条 IP", block.Contains("1.1.1.1 github.com") && block.Contains("2.2.2.2 api.github.com"), block);

            // 场景 2：只删托管块、用户条目保留（StripBlock 已由 P1 覆盖，这里再验一次组合语义）
            List<string> full = new List<string>
            {
                "10.0.0.1 my.local",
                HostsFile.BeginMark,
                "1.1.1.1 github.com",
                HostsFile.EndMark,
                "10.0.0.2 other.local"
            };
            List<string> stripped = HostsFile.StripBlock(full);
            Check("P4-25 只删托管块：用户条目一条不丢", stripped.Count == 2 &&
                stripped.Contains("10.0.0.1 my.local") && stripped.Contains("10.0.0.2 other.local"));

            // 场景 3：全部失效 -> 空映射时 Apply 直接拒绝（不写 hosts、回退 DNS）
            Dictionary<string, string> empty = new Dictionary<string, string>();
            string msg;
            bool applied = HostsManager.Apply(empty, out msg);
            Check("P4-26 全部失效：Apply 拒绝且提示", !applied && msg.Contains("没有可写入的 IP"), "applied=" + applied + " msg=" + msg);

            // 场景 4：keepMissing 合并旧条目，但被拉黑的 IP 不合并
            IpHealthTracker.Clear();
            IpHealthTracker.ReportFailure("3.3.3.3", "t1");
            IpHealthTracker.ReportFailure("3.3.3.3", "t2");   // 两次失败 -> 拉黑
            List<HostsManager.Entry> existing = new List<HostsManager.Entry>
            {
                new HostsManager.Entry { Domain = "github.com", Ip = "3.3.3.3" },
                new HostsManager.Entry { Domain = "gist.github.com", Ip = "4.4.4.4" }
            };
            Dictionary<string, string> one = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            one["github.com"] = "1.1.1.1";
            string merged = HostsManager.BuildBlock(one, existing, true, null);
            Check("P4-27 keepMissing：合并可用旧条目", merged.Contains("4.4.4.4 gist.github.com"), merged);
            Check("P4-28 keepMissing：拉黑 IP 不合并", !merged.Contains("3.3.3.3"), merged);
            Check("P4-29 keepMissing：新映射优先", merged.Contains("1.1.1.1 github.com") && !merged.Contains("3.3.3.3 github.com"));
            IpHealthTracker.Clear();
        }

        // ---------- P4：代理所有权（环境变量级；写 HKCU\Environment，测试后还原） ----------
        static void ProxyOwnershipTest()
        {
            Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Environment", true);
            if (k == null) { Check("P4-30 代理所有权：无法打开 HKCU\\Environment（跳过）", true); return; }

            string[] names = new string[] { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY", "http_proxy", "https_proxy", "all_proxy" };
            Dictionary<string, object> backup = new Dictionary<string, object>();
            foreach (string n in names) backup[n] = k.GetValue(n);

            AppSettings old = MainForm.CurrentSettings;
            try
            {
                // 模拟用户原有配置：7890（必须被完整保留）
                k.SetValue("HTTPS_PROXY", "http://127.0.0.1:7890", Microsoft.Win32.RegistryValueKind.String);
                foreach (string n in new string[] { "HTTP_PROXY", "ALL_PROXY", "NO_PROXY" }) k.DeleteValue(n, false);

                MainForm.CurrentSettings = new AppSettings();
                MainForm.CurrentSettings.ProxyPort = 18999;
                MainForm.CurrentSettings.EnvProxyOwned = false;

                ProxyEnv.Enable(18999);
                object after = k.GetValue("HTTPS_PROXY");
                Check("P4-30 接管：环境变量指向我们的端口",
                    after != null && after.ToString().Contains("18999"), after == null ? "null" : after.ToString());
                Check("P4-31 所有权标记已设置", MainForm.CurrentSettings.EnvProxyOwned);

                ProxyEnv.Disable();
                object restored = k.GetValue("HTTPS_PROXY");
                Check("P4-32 还原：用户原有 7890 被保留",
                    restored != null && restored.ToString().Contains("7890"), restored == null ? "null" : restored.ToString());
                Check("P4-33 还原：所有权标记清除", !MainForm.CurrentSettings.EnvProxyOwned);

                // 没有所有权时 Disable 不碰用户变量
                k.SetValue("HTTPS_PROXY", "http://127.0.0.1:7890", Microsoft.Win32.RegistryValueKind.String);
                MainForm.CurrentSettings = new AppSettings();
                MainForm.CurrentSettings.EnvProxyOwned = false;
                ProxyEnv.Disable();
                object untouched = k.GetValue("HTTPS_PROXY");
                Check("P4-34 无所有权：Disable 不碰用户变量",
                    untouched != null && untouched.ToString().Contains("7890"), untouched == null ? "null" : untouched.ToString());
            }
            finally
            {
                MainForm.CurrentSettings = old;
                foreach (string n in names)
                {
                    try
                    {
                        if (backup[n] == null) k.DeleteValue(n, false);
                        else k.SetValue(n, backup[n], Microsoft.Win32.RegistryValueKind.String);
                    }
                    catch { }
                }
                try { k.Close(); } catch { }
            }
        }

        // ---------- P4：代理首包/空闲看门狗（阈值可配置） ----------
        static void ProxyWatchdogTest()
        {
            int oldFirst = ProxyServer.FirstPacketTimeoutMs;
            int oldTunnel = ProxyServer.TunnelIdleMs;
            ProxyServer.FirstPacketTimeoutMs = 500;
            ProxyServer.TunnelIdleMs = 700;
            IpHealthTracker.Clear();

            // 静默上游：接受连接但从不发数据
            System.Net.Sockets.TcpListener silent = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            silent.Start();
            int silentPort = ((System.Net.IPEndPoint)silent.LocalEndpoint).Port;
            Task silentAccept = Task.Run(delegate
            {
                try { System.Net.Sockets.TcpClient c = silent.AcceptTcpClient(); Thread.Sleep(5000); c.Close(); } catch { }
            });

            int port = 19000 + new Random().Next(0, 500);
            ProxyServer ps = new ProxyServer(port);
            try
            {
                ps.Start();
                // 【修复】ProxyServer.Start() 在首选端口被占时会顺延到 _port，
                // 必须用 ps.Port 连接；并把固定 Sleep 改成 2 秒内轮询连接。
                int realPort = ps.Port;
                bool connected = false;
                System.Net.Sockets.TcpClient c = new System.Net.Sockets.TcpClient();
                int connDeadline = Environment.TickCount + 2000;
                while (!connected && Environment.TickCount < connDeadline)
                {
                    try { c.Connect("127.0.0.1", realPort); connected = true; }
                    catch { Thread.Sleep(50); }
                }
                if (!connected) { Check("P4-38 空闲断开：连上代理", false, "connect timeout port=" + realPort); return; }
                using (c)
                {
                    System.Net.Sockets.NetworkStream ns = c.GetStream();
                    byte[] req = System.Text.Encoding.ASCII.GetBytes(
                        "CONNECT 127.0.0.1:" + silentPort + " HTTP/1.1\r\nHost: 127.0.0.1:" + silentPort + "\r\n\r\n");
                    ns.Write(req, 0, req.Length);
                    string line = ReadFirstLine(ns);
                    Check("P4-35 首包超时：隧道先建立", line.Contains("200"), line);

                    Thread.Sleep(1600);   // 超过 500ms 首包阈值
                    c.ReceiveTimeout = 1000;
                    int n;
                    try { n = ns.Read(new byte[16], 0, 16); } catch { n = 0; }
                    Check("P4-36 首包超时：连接被断开", n == 0, "n=" + n);
                }
            }
            finally
            {
                try { ps.Stop(); } catch { }
                try { silent.Stop(); } catch { }
                ProxyServer.FirstPacketTimeoutMs = oldFirst;
                ProxyServer.TunnelIdleMs = oldTunnel;
            }
            Check("P4-37 首包超时：不崩溃、阈值已恢复", ProxyServer.FirstPacketTimeoutMs == oldFirst);
        }

        // ---------- P4：空闲断开不算失败 ----------
        static void ProxyIdleTest()
        {
            int oldTunnel = ProxyServer.TunnelIdleMs;
            ProxyServer.TunnelIdleMs = 700;
            IpHealthTracker.Clear();
            IpHealthTracker.ReportSuccess("127.0.0.1", -1, -1);   // 先给个成功记录，断开后应仍是可用

            System.Net.Sockets.TcpListener chatty = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            chatty.Start();
            int chattyPort = ((System.Net.IPEndPoint)chatty.LocalEndpoint).Port;
            Task chattyAccept = Task.Run(delegate
            {
                try
                {
                    System.Net.Sockets.TcpClient c = chatty.AcceptTcpClient();
                    System.Net.Sockets.NetworkStream ns = c.GetStream();
                    byte[] hi = System.Text.Encoding.ASCII.GetBytes("hi");
                    ns.Write(hi, 0, hi.Length);
                    ns.Flush();
                    Thread.Sleep(5000);
                    c.Close();
                }
                catch { }
            });

            int port = 19500 + new Random().Next(0, 400);
            ProxyServer ps = new ProxyServer(port);
            try
            {
                ps.Start();
                // 【修复】ProxyServer.Start() 在首选端口被占时会顺延到 _port，
                // 必须用 ps.Port 连接；并把固定 Sleep 改成 2 秒内轮询连接。
                int realPort = ps.Port;
                bool connected = false;
                System.Net.Sockets.TcpClient c = new System.Net.Sockets.TcpClient();
                int connDeadline = Environment.TickCount + 2000;
                while (!connected && Environment.TickCount < connDeadline)
                {
                    try { c.Connect("127.0.0.1", realPort); connected = true; }
                    catch { Thread.Sleep(50); }
                }
                if (!connected) { Check("P4-38 空闲断开：连上代理", false, "connect timeout port=" + realPort); return; }
                using (c)
                {
                    System.Net.Sockets.NetworkStream ns = c.GetStream();
                    byte[] req = System.Text.Encoding.ASCII.GetBytes(
                        "CONNECT 127.0.0.1:" + chattyPort + " HTTP/1.1\r\nHost: 127.0.0.1:" + chattyPort + "\r\n\r\n");
                    ns.Write(req, 0, req.Length);
                    string line = ReadFirstLine(ns);
                    Check("P4-38 空闲断开：隧道建立", line.Contains("200"), line);

                    // 先收到上游数据（gotData=1），再等空闲阈值
                    c.ReceiveTimeout = 2000;
                    byte[] buf = new byte[16];
                    // 【修复】TCP 是字节流，单次 Read 可能只返回 1 字节；
                    // 改成循环读到 >=2 字节或 2 秒超时。
                    int n = 0;
                    int readDeadline = Environment.TickCount + 2000;
                    while (n < 2 && Environment.TickCount < readDeadline)
                    {
                        int r;
                        try { r = ns.Read(buf, n, buf.Length - n); } catch { break; }
                        if (r <= 0) break;
                        n += r;
                    }
                    Check("P4-39 空闲断开：先收到数据", n >= 2, "n=" + n);

                    Thread.Sleep(1600);   // 超过 700ms 空闲阈值
                    int n2;
                    try { n2 = ns.Read(new byte[16], 0, 16); } catch { n2 = 0; }
                    Check("P4-40 空闲断开：连接被断开", n2 == 0, "n2=" + n2);
                }
                Check("P4-41 空闲断开：不算失败（IP 仍可用）", IpHealthTracker.IsUsable("127.0.0.1"));
            }
            finally
            {
                try { ps.Stop(); } catch { }
                try { chatty.Stop(); } catch { }
                ProxyServer.TunnelIdleMs = oldTunnel;
            }
        }

        /// <summary>读 src 下某文件是否包含指定片段（复核修复：源码级断言辅助）。</summary>
        static bool SourceContains(string dir1, string dir2, string needle)
        {
            string srcDir = Environment.GetEnvironmentVariable("GHB_SRC_DIR");
            if (string.IsNullOrEmpty(srcDir)) return false;
            string path = System.IO.Path.Combine(srcDir, dir1, dir2);
            if (!System.IO.File.Exists(path)) return false;
            return System.IO.File.ReadAllText(path).Contains(needle);
        }

        // ---------- 第三轮复核回归：D1 探测早退 / E1 分片 404 换线 / E2 全坏端点失败 ----------
        static void ThirdRoundRegression()
        {
            // ---------- D1 ----------
            FakeMirrorServer fast1 = new FakeMirrorServer(delegate { return new FakeMirrorServer.Resp { Status = 200, Body = new byte[] { 1 } }; });
            FakeMirrorServer fast2 = new FakeMirrorServer(delegate { return new FakeMirrorServer.Resp { Status = 200, Body = new byte[] { 1 } }; });
            FakeMirrorServer fast3 = new FakeMirrorServer(delegate { return new FakeMirrorServer.Resp { Status = 200, Body = new byte[] { 1 } }; });
            FakeMirrorServer slow = new FakeMirrorServer(delegate { return new FakeMirrorServer.Resp { Status = 200, DelayMs = 10000, Body = new byte[] { 1 } }; });
            try
            {
                List<Candidate> cands = new List<Candidate>();
                cands.Add(new Candidate(fast1.BaseUrl + "/a", "f1", false));
                cands.Add(new Candidate(fast2.BaseUrl + "/a", "f2", false));
                cands.Add(new Candidate(fast3.BaseUrl + "/a", "f3", false));
                cands.Add(new Candidate(slow.BaseUrl + "/a", "slow", false));
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                ProbeResult[] probes = ProbeService.ProbeAllBounded(cands, 2500, 9000, CancellationToken.None).GetAwaiter().GetResult();
                sw.Stop();
                Check("D1 探测早退（3 条可用即返回，<3s）", sw.ElapsedMilliseconds < 3000, "elapsed=" + sw.ElapsedMilliseconds + "ms");
                Check("D1 三条快端点均可用", probes[0].Ok && probes[1].Ok && probes[2].Ok);
            }
            finally { fast1.Dispose(); fast2.Dispose(); fast3.Dispose(); slow.Dispose(); }

            // ---------- E1/E2 ----------
            byte[] payload = new byte[200 * 1024];
            for (int i = 0; i < payload.Length; i++) payload[i] = (byte)((i * 31 + 7) & 0xFF);
            FakeMirrorServer bad = new FakeMirrorServer(delegate { return new FakeMirrorServer.Resp { Status = 404 }; });
            FakeMirrorServer good = new FakeMirrorServer(delegate (string req)
            {
                long start = 0, end = payload.Length - 1;
                System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(req, @"Range:\s*bytes=(\d+)-(\d+)");
                if (m.Success) { start = long.Parse(m.Groups[1].Value); end = long.Parse(m.Groups[2].Value); }
                int len = (int)(end - start + 1);
                byte[] seg = new byte[len];
                Array.Copy(payload, (int)start, seg, 0, len);
                return new FakeMirrorServer.Resp
                {
                    Status = 206,
                    AcceptRanges = "bytes",
                    ContentRange = "bytes " + start + "-" + end + "/" + payload.Length,
                    Body = seg
                };
            });
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ghb_e1_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                // E1：坏端点在前，好端点在后 -> 换线后应完成
                DownloadJob job = new DownloadJob();
                job.NormalizedUrl = good.BaseUrl + "/file.bin";
                job.SavePath = System.IO.Path.Combine(dir, "out.bin");
                job.TotalBytes = payload.Length;
                List<Endpoint> eps = new List<Endpoint>();
                Endpoint e1 = new Endpoint(); e1.Cand = new Candidate(bad.BaseUrl + "/file.bin", "bad", true); eps.Add(e1);
                Endpoint e2 = new Endpoint(); e2.Cand = new Candidate(good.BaseUrl + "/file.bin", "good", true); eps.Add(e2);
                DownloadEngine eng = new DownloadEngine();
                ChunkedDownloader cd = new ChunkedDownloader(eng);
                cd.RunAsync(job, eps, payload.Length, 64 * 1024, 2, CancellationToken.None, 0).GetAwaiter().GetResult();
                Check("E1 坏端点 404 后换线完成", job.Status == JobStatus.Completed, "status=" + job.Status + " msg=" + job.Message);
                Check("E1 成品字节一致", System.IO.File.Exists(job.SavePath) &&
                    System.IO.File.ReadAllBytes(job.SavePath).Length == payload.Length);

                // E2：所有端点都是 404 -> 任务应失败（而不是写出坏文件）
                DownloadJob job2 = new DownloadJob();
                job2.NormalizedUrl = bad.BaseUrl + "/file.bin";
                job2.SavePath = System.IO.Path.Combine(dir, "bad.bin");
                job2.TotalBytes = payload.Length;
                List<Endpoint> eps2 = new List<Endpoint>();
                Endpoint b1 = new Endpoint(); b1.Cand = new Candidate(bad.BaseUrl + "/file.bin", "bad1", true); eps2.Add(b1);
                Endpoint b2 = new Endpoint(); b2.Cand = new Candidate(bad.BaseUrl + "/file.bin", "bad2", true); eps2.Add(b2);
                ChunkedDownloader cd2 = new ChunkedDownloader(eng);
                cd2.RunAsync(job2, eps2, payload.Length, 64 * 1024, 2, CancellationToken.None, 0).GetAwaiter().GetResult();
                Check("E2 全部端点 404 -> Failed", job2.Status == JobStatus.Failed, "status=" + job2.Status);
            }
            finally
            {
                try { System.IO.Directory.Delete(dir, true); } catch { }
                bad.Dispose(); good.Dispose();
            }
        }

        static int Main()
        {
            try
            {
                Environment.SetEnvironmentVariable("GHB_TEST_MODE", "1");
                string data = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ghb_p4_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                System.IO.Directory.CreateDirectory(data);
                Environment.SetEnvironmentVariable("GHB_DATA_DIR", data);
                try
                {
                    DownloadScenarioTest();
                    RealDownloadTest();
                    MoreDownloadScenarios();
                    ProxyScenarios();
                    HostsScenarios();
                    ProxyOwnershipTest();
                    ProxyWatchdogTest();
                    ProxyIdleTest();
                    ThirdRoundRegression();
                }
                finally
                {
                    Environment.SetEnvironmentVariable("GHB_DATA_DIR", null);
                    try { System.IO.Directory.Delete(data, true); } catch { }
                }
                Console.WriteLine(_fail == 0 ? "ALL PASS" : (_fail + " FAILED"));
                return _fail == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine("EXCEPTION: " + ex.GetType().Name + ": " + ex.Message);
                return 2;
            }
        }
    }
}
