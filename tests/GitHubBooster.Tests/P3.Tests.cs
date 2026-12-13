using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster.Tests
{
    /// <summary>
    /// P3-1：WebAccelTransition 3 状态 × 6 输入全表测试 + 效果派发顺序。
    /// 编译：csc /out:... /main:GhBooster.Tests.P3Tests <all src> P3.Tests.cs
    /// </summary>
    static class P3Tests
    {
        static int _fail;

        static void Check(string name, bool ok, string detail = "")
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || detail.Length == 0 ? "" : ("  [" + detail + "]")));
            if (!ok) _fail++;
        }

        static WebAccelState States(WebAccelState s, WebAccelInput i) { return WebAccelTransition.Transition(s, i).State; }
        static WebAccelResult R(WebAccelState s, WebAccelInput i) { return WebAccelTransition.Transition(s, i); }

        static void TableTest()
        {
            // ---- 3×6 全表：新状态 ----
            Check("Off + SwitchOn -> HostsDirect", States(WebAccelState.Off, WebAccelInput.SwitchOn) == WebAccelState.HostsDirect);
            Check("Off + SwitchOff -> Off", States(WebAccelState.Off, WebAccelInput.SwitchOff) == WebAccelState.Off);
            Check("Off + SelectIpDirect -> Off", States(WebAccelState.Off, WebAccelInput.SelectIpDirect) == WebAccelState.Off);
            Check("Off + SelectSystemProxy -> Off", States(WebAccelState.Off, WebAccelInput.SelectSystemProxy) == WebAccelState.Off);
            Check("Off + ProxyConfirmed -> 拒绝", !R(WebAccelState.Off, WebAccelInput.ProxyConfirmed).Allowed);
            Check("Off + ProxyExited -> Off", States(WebAccelState.Off, WebAccelInput.ProxyExited) == WebAccelState.Off);
            Check("Off + ProxyExited -> 无效果", R(WebAccelState.Off, WebAccelInput.ProxyExited).Effects.Count == 0);

            Check("HostsDirect + SwitchOn -> HostsDirect", States(WebAccelState.HostsDirect, WebAccelInput.SwitchOn) == WebAccelState.HostsDirect);
            Check("HostsDirect + SwitchOff -> Off", States(WebAccelState.HostsDirect, WebAccelInput.SwitchOff) == WebAccelState.Off);
            Check("HostsDirect + SelectIpDirect -> HostsDirect", States(WebAccelState.HostsDirect, WebAccelInput.SelectIpDirect) == WebAccelState.HostsDirect);
            Check("HostsDirect + SelectSystemProxy -> SystemProxy", States(WebAccelState.HostsDirect, WebAccelInput.SelectSystemProxy) == WebAccelState.SystemProxy);
            Check("HostsDirect + ProxyConfirmed -> 拒绝", !R(WebAccelState.HostsDirect, WebAccelInput.ProxyConfirmed).Allowed);
            Check("HostsDirect + ProxyExited -> HostsDirect", States(WebAccelState.HostsDirect, WebAccelInput.ProxyExited) == WebAccelState.HostsDirect);
            Check("HostsDirect + ProxyExited -> 无效果", R(WebAccelState.HostsDirect, WebAccelInput.ProxyExited).Effects.Count == 0);

            Check("SystemProxy + SwitchOn -> SystemProxy", States(WebAccelState.SystemProxy, WebAccelInput.SwitchOn) == WebAccelState.SystemProxy);
            Check("SystemProxy + SwitchOff -> Off", States(WebAccelState.SystemProxy, WebAccelInput.SwitchOff) == WebAccelState.Off);
            Check("SystemProxy + SelectIpDirect -> HostsDirect", States(WebAccelState.SystemProxy, WebAccelInput.SelectIpDirect) == WebAccelState.HostsDirect);
            Check("SystemProxy + SelectSystemProxy -> SystemProxy", States(WebAccelState.SystemProxy, WebAccelInput.SelectSystemProxy) == WebAccelState.SystemProxy);
            Check("SystemProxy + ProxyConfirmed -> SystemProxy", States(WebAccelState.SystemProxy, WebAccelInput.ProxyConfirmed) == WebAccelState.SystemProxy);
            Check("SystemProxy + ProxyExited -> Off", States(WebAccelState.SystemProxy, WebAccelInput.ProxyExited) == WebAccelState.Off);

            // ---- 关键格的效果集 ----
            CheckEffect("Off+SwitchOn 效果", R(WebAccelState.Off, WebAccelInput.SwitchOn),
                new[] { WebAccelEffect.ApplyHosts, WebAccelEffect.SaveSettings });
            CheckEffect("HostsDirect+SwitchOff 效果", R(WebAccelState.HostsDirect, WebAccelInput.SwitchOff),
                new[] { WebAccelEffect.ClearHosts, WebAccelEffect.SaveSettings });
            CheckEffect("SystemProxy+SwitchOff 效果", R(WebAccelState.SystemProxy, WebAccelInput.SwitchOff),
                new[] { WebAccelEffect.StopProxy, WebAccelEffect.SetSystemProxyOff, WebAccelEffect.EnvOff, WebAccelEffect.SaveSettings });
            CheckEffect("HostsDirect+SelectSystemProxy 效果", R(WebAccelState.HostsDirect, WebAccelInput.SelectSystemProxy),
                new[] { WebAccelEffect.ClearHosts, WebAccelEffect.EnsureProxy, WebAccelEffect.SetSystemProxyOn, WebAccelEffect.EnvOn, WebAccelEffect.SaveSettings });
            CheckEffect("SystemProxy+SelectIpDirect 效果", R(WebAccelState.SystemProxy, WebAccelInput.SelectIpDirect),
                new[] { WebAccelEffect.StopProxy, WebAccelEffect.SetSystemProxyOff, WebAccelEffect.EnvOff, WebAccelEffect.ApplyHosts, WebAccelEffect.SaveSettings });
            CheckEffect("SystemProxy+ProxyExited 效果", R(WebAccelState.SystemProxy, WebAccelInput.ProxyExited),
                new[] { WebAccelEffect.SetSystemProxyOff, WebAccelEffect.EnvOff, WebAccelEffect.SaveSettings });

            // ---- 拒绝时 Dispatch 不执行任何效果 ----
            FakeEffects fake = new FakeEffects();
            WebAccelResult denied = R(WebAccelState.Off, WebAccelInput.ProxyConfirmed);
            WebAccelEngine.Dispatch(denied, fake);
            Check("拒绝时不执行效果", fake.Calls.Count == 0);

            // ---- Dispatch 顺序 ----
            WebAccelEngine.Dispatch(R(WebAccelState.SystemProxy, WebAccelInput.ProxyExited), fake);
            Check("Dispatch 顺序: SetSystemProxyOff,EnvOff,SaveSettings",
                Join(fake.Calls) == "SetSystemProxyOff,EnvOff,SaveSettings", Join(fake.Calls));
        }

        static void CheckEffect(string name, WebAccelResult r, WebAccelEffect[] expect)
        {
            string got = Join(r.Effects.ConvertAll(delegate (WebAccelEffect e) { return e.ToString(); }));
            string exp = string.Join(",", Array.ConvertAll(expect, delegate (WebAccelEffect e) { return e.ToString(); }));
            Check(name + " = " + exp, r.Allowed && got == exp, "got=" + got);
        }

        static string Join(List<string> list) { return string.Join(",", list.ToArray()); }

        sealed class FakeEffects : IWebAccelEffects
        {
            public readonly List<string> Calls = new List<string>();
            public void ClearHosts() { Calls.Add("ClearHosts"); }
            public void ApplyHosts() { Calls.Add("ApplyHosts"); }
            public void EnsureProxy() { Calls.Add("EnsureProxy"); }
            public void StopProxy() { Calls.Add("StopProxy"); }
            public void SetSystemProxyOn() { Calls.Add("SetSystemProxyOn"); }
            public void SetSystemProxyOff() { Calls.Add("SetSystemProxyOff"); }
            public void EnvOn() { Calls.Add("EnvOn"); }
            public void EnvOff() { Calls.Add("EnvOff"); }
            public void SaveSettings() { Calls.Add("SaveSettings"); }
        }

        // ---------- P3-2 DownloadJobState ----------
        static void JobStateTest()
        {
            DownloadJob j = new DownloadJob();
            Check("任务: 初始 Queued", j.Status == JobStatus.Queued && DownloadJobState.IsTerminal(j.Status) == false);

            DownloadJobState.Probing(j, "探测线路…");
            Check("任务: Probing + 消息", j.Status == JobStatus.Probing && j.Message == "探测线路…");

            DownloadJobState.Downloading(j, null);
            Check("任务: Downloading 不改消息", j.Status == JobStatus.Downloading && j.Message == "探测线路…");

            DownloadJobState.Paused(j, "已暂停");
            Check("任务: Paused", j.Status == JobStatus.Paused && j.Message == "已暂停");

            DownloadJobState.Canceled(j, null);
            Check("任务: Canceled 是终态", j.Status == JobStatus.Canceled && DownloadJobState.IsTerminal(j.Status));

            // 【12】Canceled 不再允许变 Failed：用独立 job 测 Failed，并断言 Canceled→Failed 被拒
            DownloadJob jcf = new DownloadJob();
            DownloadJobState.Probing(jcf, null);
            DownloadJobState.Downloading(jcf, null);
            DownloadJobState.Failed(jcf, "失败原因");
            Check("任务: Failed + 消息", jcf.Status == JobStatus.Failed && jcf.Message == "失败原因" && DownloadJobState.IsTerminal(jcf.Status));
            DownloadJobState.Failed(j, "失败原因");
            Check("状态机：Canceled→Failed 被拒绝", j.Status == JobStatus.Canceled);

            DownloadJob jc = new DownloadJob();
            DownloadJobState.Probing(jc, null); DownloadJobState.Downloading(jc, null); DownloadJobState.Completed(jc, null);
            Check("任务: Completed 是终态", jc.Status == JobStatus.Completed && DownloadJobState.IsTerminal(jc.Status));
            DownloadJobState.Set(null, JobStatus.Failed, "x");
            Check("任务: Set(null) 安全", true);

            DownloadJobState.Queued(j, null);
            Check("任务: 重试可回 Queued（无终态锁）", j.Status == JobStatus.Queued);
        }

        // ---------- P3-4 HostsPipeline ----------
        sealed class FakePipeline : IHostsPipeline
        {
            public bool Cancelled;
            public int ApplyCalls;
            public int RefreshCalls;
            public int HealthCalls;
            public bool IsCancelled { get { return Cancelled; } }
            public bool Apply(Dictionary<string, string> mapping, out string message)
            {
                ApplyCalls++; message = ""; return !Cancelled;
            }
            public void Refresh(Action<Dictionary<string, string>> onDone) { RefreshCalls++; if (!Cancelled && onDone != null) onDone(new Dictionary<string, string>()); }
            public void Cancel() { Cancelled = true; }
            public bool HealthCheck() { HealthCalls++; return !Cancelled; }
        }

        static void HostsPipelineTest()
        {
            // 可替换
            FakePipeline fp = new FakePipeline();
            HostsPipeline.Current = fp;
            string msg;
            Check("流水线: 可替换 + Apply 委托", HostsPipeline.Current.Apply(new Dictionary<string, string>(), out msg) && fp.ApplyCalls == 1);
            fp.Refresh(null);
            Check("流水线: Refresh 委托", fp.RefreshCalls == 1);
            Check("流水线: HealthCheck 委托", HostsPipeline.Current.HealthCheck() && fp.HealthCalls == 1);
            Check("流水线: 未取消前 IsCancelled=false", !HostsPipeline.Current.IsCancelled);

            // 取消语义：Cancel 后拒绝 Apply，且刷新回调不执行
            fp.Cancel();
            bool ok = HostsPipeline.Current.Apply(new Dictionary<string, string>(), out msg);
            Check("流水线: Cancel 后拒绝 Apply", !ok && msg == "" || !ok, "ok=" + ok);
            bool callbackFired = false;
            HostsPipeline.Current.Refresh(delegate { callbackFired = true; });
            Check("流水线: Cancel 后 Refresh 不回调", !callbackFired);
            Check("流水线: Cancel 后 IsCancelled=true", HostsPipeline.Current.IsCancelled);

            HostsPipeline.ResetToDefault();
            Check("流水线: 恢复默认实现", ReferenceEquals(HostsPipeline.Current, DefaultHostsPipeline.Instance));
        }

        // ---------- P3-4 取消 100ms 验收 ----------
        static void PipelineCancel100msTest()
        {
            DefaultHostsPipeline dp = new DefaultHostsPipeline();
            dp.Cancel();
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            bool fired = false;
            dp.Refresh(delegate { fired = true; });
            string msg;
            bool ok = dp.Apply(new Dictionary<string, string>(), out msg);
            sw.Stop();
            Check("流水线: Cancel 后 100ms 内无在飞写入", !ok && !fired && sw.ElapsedMilliseconds < 100,
                "elapsed=" + sw.ElapsedMilliseconds + "ms ok=" + ok + " fired=" + fired);
            Check("流水线: Cancel 后 HealthCheck=false", !dp.HealthCheck());
            dp.Reset();
            Check("流水线: Reset 后可再次使用", !dp.IsCancelled);
        }

        // ---------- P3-5 SidecarStore ----------
        static void SidecarStoreTest()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ghb_p3_sc_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                string path = System.IO.Path.Combine(dir, "a.zip.ghdl");
                Check("sidecar: 缺文件 Load=null", SidecarStore.Load(path) == null);

                Sidecar sc = new Sidecar();
                sc.url = "https://github.com/o/r/archive/main.zip";
                sc.total = 1000;
                sc.chunk = 256;
                sc.done.Add(0); sc.done.Add(2);
                SidecarStore.Save(path, sc);
                Check("sidecar: 写入后可读", System.IO.File.Exists(path));

                Sidecar back = SidecarStore.Load(path);
                Check("sidecar: 读回字段一致", back != null && back.url == sc.url && back.total == 1000
                    && back.chunk == 256 && back.done.Contains(0) && back.done.Contains(2));

                System.IO.File.WriteAllText(path, "{bad json");
                Check("sidecar: 坏 JSON Load=null", SidecarStore.Load(path) == null);

                SidecarStore.Save(path, sc);
                Check("sidecar: 覆盖写成功", SidecarStore.Load(path) != null);

                SidecarStore.Save(path, null);
                Check("sidecar: Save(null) 安全", true);
            }
            finally { try { System.IO.Directory.Delete(dir, true); } catch { } }
            SidecarStore.ResetToDefault();
            Check("sidecar: 恢复默认实现", ReferenceEquals(SidecarStore.Current, FileSidecarStore.Instance));
        }

        // ---------- P3-5 FileFinalizer ----------
        static void FileFinalizerTest()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ghb_p3_ff_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                byte[] data = System.Text.Encoding.UTF8.GetBytes("hello github booster");
                string sha = FileFinalizer.ComputeSha256(WriteTemp(dir, "data.bin", data));
                Check("收尾: ComputeSha256 64 位", sha.Length == 64);

                string part1 = System.IO.Path.Combine(dir, "a.zip.part");
                System.IO.File.WriteAllBytes(part1, data);
                string target1 = System.IO.Path.Combine(dir, "a.zip");
                string gotSha;
                bool wc;
                string err1 = FileFinalizerService.Finalize(part1, target1, data.Length, null, null, out gotSha, out wc);
                Check("收尾: 正常成功", err1 == "" && gotSha == sha && System.IO.File.Exists(target1) && !System.IO.File.Exists(part1), err1);

                string part2 = System.IO.Path.Combine(dir, "b.zip.part");
                System.IO.File.WriteAllBytes(part2, data);
                string err2 = FileFinalizerService.Finalize(part2, System.IO.Path.Combine(dir, "b.zip"), data.Length + 5, null, null, out gotSha, out wc);
                Check("收尾: 大小不匹配失败", err2.Contains("文件大小不完整"), err2);

                string part3 = System.IO.Path.Combine(dir, "c.zip.part");
                System.IO.File.WriteAllBytes(part3, data);
                string zeros = new string('0', 64);
                string err3 = FileFinalizerService.Finalize(part3, System.IO.Path.Combine(dir, "c.zip"), data.Length, zeros, null, out gotSha, out wc);
                Check("收尾: SHA 不匹配失败", err3.Contains("SHA256 不匹配"), err3);

                string part4 = System.IO.Path.Combine(dir, "d.zip.part");
                System.IO.File.WriteAllBytes(part4, data);
                string err4 = FileFinalizerService.Finalize(part4, System.IO.Path.Combine(dir, "d.zip"), data.Length, sha, null, out gotSha, out wc);
                Check("收尾: SHA 匹配成功", err4 == "" && gotSha == sha, err4);

                string part5 = System.IO.Path.Combine(dir, "e.zip.part");
                System.IO.File.WriteAllBytes(part5, data);
                bool progress = false;
                FileFinalizerService.Finalize(part5, System.IO.Path.Combine(dir, "e.zip"), data.Length, null,
                    delegate (string m) { progress = m.Contains("SHA256"); }, out gotSha, out wc);
                Check("收尾: 进度回调", progress);

                FileFinalizerService.ResetToDefault();
                Check("收尾: 恢复默认实现", ReferenceEquals(FileFinalizerService.Current, FileFinalizer.Instance));
            }
            finally { try { System.IO.Directory.Delete(dir, true); } catch { } }
        }

        static string WriteTemp(string dir, string name, byte[] data)
        {
            string p = System.IO.Path.Combine(dir, name);
            System.IO.File.WriteAllBytes(p, data);
            return p;
        }

        // ---------- P3-5 ChunkWriter ----------
        static void ChunkWriterTest()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ghb_p3_cw_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                string path = System.IO.Path.Combine(dir, "a.part");
                using (System.IO.FileStream fs = new System.IO.FileStream(path, System.IO.FileMode.Create, System.IO.FileAccess.Write))
                {
                    fs.SetLength(10);
                    ChunkWriterService.WriteAt(fs, 0, new byte[] { 1, 2, 3 }, 3);
                    ChunkWriterService.WriteAt(fs, 7, new byte[] { 9, 9, 9 }, 3);
                }
                byte[] back = System.IO.File.ReadAllBytes(path);
                Check("分块写: 偏移 0 写入", back[0] == 1 && back[1] == 2 && back[2] == 3);
                Check("分块写: 偏移 7 写入", back[7] == 9 && back[8] == 9 && back[9] == 9);
                Check("分块写: 中间保持 0", back[3] == 0 && back[6] == 0);
                Check("分块写: 文件长度不变", back.Length == 10);

                ChunkWriterService.ResetToDefault();
                Check("分块写: 恢复默认实现", ReferenceEquals(ChunkWriterService.Current, FileChunkWriter.Instance));
            }
            finally { try { System.IO.Directory.Delete(dir, true); } catch { } }
        }

        // ---------- P3-5 ProbeService ----------
        sealed class FakeProbeService : IProbeService
        {
            public readonly List<string> Probed = new List<string>();
            public bool OkAll = true;
            public Task<ProbeResult> ProbeAsync(string url, bool isMirror, CancellationToken ct)
            {
                Probed.Add(url);
                return Task.FromResult(new ProbeResult { Url = url, Ok = OkAll, Length = OkAll ? 100 : -1, Error = OkAll ? "" : "失败" });
            }
            public Task<ProbeResult[]> ProbeAllBounded(List<Candidate> cands, int firstWaitMs, int hardMs, CancellationToken ct)
            {
                ProbeResult[] res = new ProbeResult[cands.Count];
                for (int i = 0; i < cands.Count; i++)
                    res[i] = new ProbeResult { Url = cands[i].Url, Ok = OkAll, Length = OkAll ? 100 : -1 };
                return Task.FromResult(res);
            }
        }

        static void ProbeServiceTest()
        {
            List<Candidate> cands = new List<Candidate>
            {
                new Candidate("https://ghfast.top/a.zip", "ghfast", true),
                new Candidate("https://gh-proxy.com/a.zip", "gh-proxy", true)
            };

            FakeProbeService fp = new FakeProbeService();
            ProbeService.Current = fp;
            Check("探测: 可替换为假实现", ReferenceEquals(ProbeService.Current, fp));

            ProbeResult[] res = ProbeService.ProbeAllBounded(cands, 9000, 22000, CancellationToken.None).Result;
            Check("探测: 结果数量与顺序", res.Length == 2 && res[0].Url == cands[0].Url && res[1].Url == cands[1].Url);
            Check("探测: 成功结果透传", res[0].Ok && res[0].Length == 100);

            fp.OkAll = false;
            ProbeResult[] bad = ProbeService.ProbeAllBounded(cands, 9000, 22000, CancellationToken.None).Result;
            Check("探测: 失败结果透传", !bad[0].Ok && bad[0].Length == -1);

            ProbeService.ResetToDefault();
            Check("探测: 恢复默认实现", ReferenceEquals(ProbeService.Current, HttpProbeService.Instance));
        }

        // ---------- P3-5 EndpointScheduler ----------
        static void EndpointSchedulerTest()
        {
            List<Endpoint> eps = new List<Endpoint>
            {
                new Endpoint { Cand = new Candidate("https://a", "a", true), MaxConcurrency = 4, InitialMax = 4 },
                new Endpoint { Cand = new Candidate("https://b", "b", true), MaxConcurrency = 4, InitialMax = 4 }
            };
            EndpointScheduler sched = new EndpointScheduler(eps);
            Check("调度: 空列表 Pick=null", new EndpointScheduler(new List<Endpoint>()).Pick() == null);

            Endpoint p1 = sched.Pick();
            Check("调度: 返回可用端点", p1 != null && !p1.Bad);
            Check("调度: 轮询推进", sched.Pick() != null);

            // 两端都冷却且满并发 -> 仍然返回一个（兜底），不会 null
            foreach (Endpoint e in eps) { e.CooldownUntil = Environment.TickCount + 10000; e.Active = e.MaxConcurrency; }
            Endpoint fallback = sched.Pick();
            Check("调度: 全忙时兜底不返回 null", fallback != null);

            // Bad 端点被跳过
            eps[0].Bad = true; eps[0].CooldownUntil = 0; eps[0].Active = 0;
            eps[1].CooldownUntil = 0; eps[1].Active = 0;
            Check("调度: 跳过 Bad 端点", sched.Pick() == eps[1]);

            Check("调度: Count", sched.Count == 2);
        }


        // ---------- P3：状态机转移校验（问题 5 回归） ----------
        static void JobStateTransitionTest()
        {
            DownloadJob j = new DownloadJob();
            DownloadJobState.Probing(j, "探测");
            DownloadJobState.Downloading(j, "下载");
            DownloadJobState.Completed(j, "完成");
            DownloadJobState.Downloading(j, "非法");
            Check("状态机：Completed→Downloading 被拒绝", j.Status == JobStatus.Completed);
            DownloadJobState.Queued(j, "非法");
            Check("状态机：Completed→Queued 被拒绝", j.Status == JobStatus.Completed);
            Check("状态机：CanTransit(Queued→Probing)", DownloadJobState.CanTransit(JobStatus.Queued, JobStatus.Probing));
            Check("状态机：CanTransit(Completed→Failed) 拒绝", !DownloadJobState.CanTransit(JobStatus.Completed, JobStatus.Failed));

            DownloadJob j2 = new DownloadJob();
            DownloadJobState.Failed(j2, "失败");
            DownloadJobState.Queued(j2, "重试");
            Check("状态机：Failed→Queued 允许重试", j2.Status == JobStatus.Queued);

            DownloadJob j3 = new DownloadJob();
            DownloadJobState.Canceled(j3, "取消");
            DownloadJobState.Downloading(j3, "非法");
            Check("状态机：Canceled→Downloading 被拒绝", j3.Status == JobStatus.Canceled);
            // 【P1-3】终态成功是权威：Failed/Canceled/Queued 都应允许走到 Completed
            Check("状态机：Failed→Completed 允许", DownloadJobState.CanTransit(JobStatus.Failed, JobStatus.Completed));
            Check("状态机：Canceled→Completed 允许", DownloadJobState.CanTransit(JobStatus.Canceled, JobStatus.Completed));
            Check("状态机：Queued→Completed 允许", DownloadJobState.CanTransit(JobStatus.Queued, JobStatus.Completed));

            // 【P0-2】旧轮次引擎的收尾必须被忽略（RunSeq 校验）
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ghb_runseq_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                DownloadJob seqJob = new DownloadJob();
                seqJob.RunSeq = 5;
                seqJob.SavePath = System.IO.Path.Combine(dir, "x.bin");
                string seqPart = seqJob.SavePath + ".part";
                System.IO.File.WriteAllBytes(seqPart, new byte[] { 1, 2, 3 });
                DownloadEngine seqEng = new DownloadEngine();
                seqEng.FinalizeFile(seqJob, seqPart, 4);   // mySeq=4，旧轮次
                Check("P0-2 旧轮次收尾被忽略（不落盘）", System.IO.File.Exists(seqPart) && !System.IO.File.Exists(seqJob.SavePath));

                seqEng.FinalizeFile(seqJob, seqPart, 5);   // mySeq=5，本轮
                Check("P0-2 本轮收尾正常落盘", System.IO.File.Exists(seqJob.SavePath));
            }
            finally { try { System.IO.Directory.Delete(dir, true); } catch { } }
        }

        // ---------- P3：SwitchOn 同步（问题 1 回归，源码级） ----------
        static void WebEffectsSwitchOnTest()
        {
            string text = null;
            string srcDir = Environment.GetEnvironmentVariable("GHB_SRC_DIR");
            if (!string.IsNullOrEmpty(srcDir)) {
                // PageAccel 已拆成多个 partial 文件（P3-6），合并断言
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                string pagesDir = System.IO.Path.Combine(srcDir, "UI", "Pages");
                if (System.IO.Directory.Exists(pagesDir))
                    foreach (string fp in System.IO.Directory.GetFiles(pagesDir, "PageAccel*.cs"))
                        sb.AppendLine(System.IO.File.ReadAllText(fp));
                if (sb.Length > 0) text = sb.ToString();
            }
            string p = System.IO.Directory.GetCurrentDirectory();
            for (int i = 0; i < 6 && text == null; i++)
            {
                string cand = System.IO.Path.Combine(p, "src", "UI", "Pages", "PageAccel.cs");
                if (System.IO.File.Exists(cand)) { text = System.IO.File.ReadAllText(cand); break; }
                p = System.IO.Path.GetDirectoryName(p);
                if (string.IsNullOrEmpty(p)) break;
            }
            if (text == null)
            {
                Check("P3：PageAccel 源码可读（校验 SwitchOn 同步）", false, "找不到 PageAccel.cs");
                return;
            }
            Check("P3：SetWebExit 同步 _webEffects.SwitchOn", text.Contains("_webEffects.SwitchOn = switchOn;"));
            Check("P3：ToggleProxy 同步 _webEffects.SwitchOn", text.Contains("_webEffects.SwitchOn = on;"));
        }

        static int Main()

        {
            try
            {
                TableTest();
                JobStateTest();
                HostsPipelineTest();
                PipelineCancel100msTest();
                SidecarStoreTest();
                FileFinalizerTest();
                JobStateTransitionTest();
                WebEffectsSwitchOnTest();
                ChunkWriterTest();
                ProbeServiceTest();
                EndpointSchedulerTest();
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
