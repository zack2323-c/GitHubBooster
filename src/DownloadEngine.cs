using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace GhBooster
{
    /// <summary>下载线路策略</summary>
    public enum DownloadMode
    {
        Auto = 0,        // 自动：直连 + 镜像一起探测，谁快用谁（默认）
        IpOnly = 1,      // 只用直连（配合 hosts 优选 IP）
        MirrorOnly = 2   // 只用镜像
    }

    public enum JobStatus
    {
        Queued = 0,
        Probing = 1,
        Downloading = 2,
        Completed = 3,
        Failed = 4,
        Canceled = 5,
        Paused = 6
    }

    public sealed class DownloadJob
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string InputUrl;
        public string NormalizedUrl;
        /// <summary>【P1-02】创建任务时解析好的结果，重试/继续都直接复用，不重新解析</summary>
        [ScriptIgnore] public ResolvedUrl Resolved;
        public string SavePath;
        public string FileName;
        public long TotalBytes;
        public long DoneBytes;
        public JobStatus Status = JobStatus.Queued;
        public string Message = "";
        public string Error = "";
        public DateTime Created = DateTime.Now;
        public double SpeedBps;
        public long ElapsedMs;
        public int EndpointCount;
        public string PrimarySource = "";
        /// <summary>直连时实际用的 IP（hosts 优选或系统 DNS 解析出来的那个）</summary>
        public string ResolvedIp = "";
        /// <summary>下载完成后的实际 SHA256（总是计算）</summary>
        public string Sha256 = "";
        /// <summary>期望的 SHA256（可选；有值时完成前会比对，不一致判失败）</summary>
        public string ExpectedSha256 = "";
        /// <summary>直连目标主机名（github.com 等）</summary>
        public string DirectHost = "";
        public double Progress;

        [ScriptIgnore] public CancellationTokenSource Cts;
        [ScriptIgnore] public Stopwatch Watch = new Stopwatch();
        [ScriptIgnore] public bool PauseRequested;
        [ScriptIgnore] public bool CancelAndDelete;   // 取消时顺手删掉没下完的 .part/.ghdl
        /// <summary>【P1-10】用户已删除该任务：引擎看到这个标记就不再落盘</summary>
        [ScriptIgnore] public bool Cancelled;

        public bool IsActive
        {
            get { return Status == JobStatus.Queued || Status == JobStatus.Probing || Status == JobStatus.Downloading; }
        }

        public string StatusText
        {
            get
            {
                switch (Status)
                {
                    case JobStatus.Queued: return "排队中";
                    case JobStatus.Probing: return "探测线路…";
                    case JobStatus.Downloading: return "下载中";
                    case JobStatus.Completed: return "已完成";
                    case JobStatus.Failed: return "失败";
                    case JobStatus.Canceled: return "已取消";
                    case JobStatus.Paused: return "已暂停";
                }
                return "";
            }
        }
    }

    public sealed class Sidecar
    {
        public string url { get; set; }
        public long total { get; set; }
        public long chunk { get; set; }
        public List<int> done { get; set; }
        public Sidecar() { done = new List<int>(); }
    }

    sealed class Endpoint
    {
        public Candidate Cand;
        public int CooldownUntil;      // Environment.TickCount
        public int Active;
        public int MaxConcurrency;
        public int InitialMax;
        public long Bytes;
        public int Ok;
        public int Fail;
        public bool Bad;

        public bool Available(int now)
        {
            return !Bad && now >= CooldownUntil && Active < MaxConcurrency;
        }
    }

    public sealed class DownloadEngine
    {

        public Action<DownloadJob> OnUpdate;

        // ---------- 对外入口 ----------
        public async Task RunAsync(DownloadJob job, ResolvedUrl resolved, string saveDir, int connections,
                                   DownloadMode mode, CancellationToken ct)
        {
            job.Watch.Restart();
            job.NormalizedUrl = resolved.Normalized;
            try
            {
                job.Status = JobStatus.Probing;
                job.Message = "探测线路…";
                Report(job);

                // 按用户选的策略挑候选：
                //   IpOnly     只走直连（配合 hosts 优选 IP）
                //   MirrorOnly 只走镜像（带宽通常更好）
                //   Auto       全给，探测后按实测快慢挑（默认）
                List<Candidate> cands;
                switch (mode)
                {
                    case DownloadMode.IpOnly:
                        cands = resolved.Candidates.Where(c => !c.IsMirror).ToList();
                        Util.Log("线路策略：仅直连 IP（" + cands.Count + " 个候选）");
                        break;
                    case DownloadMode.MirrorOnly:
                        cands = resolved.Candidates.Where(c => c.IsMirror).ToList();
                        Util.Log("线路策略：仅镜像（" + cands.Count + " 个候选）");
                        break;
                    default:
                        cands = new List<Candidate>(resolved.Candidates);
                        break;
                }

                // 选了单一模式但一个候选都没有 -> 回退到全部，别让任务直接死
                if (cands.Count == 0)
                {
                    Util.Log("选定模式下没有候选，回退到全部线路");
                    cands = new List<Candidate>(resolved.Candidates);
                }
                if (cands.Count == 0) cands = new List<Candidate>(resolved.Candidates);
                if (cands.Count == 0) { Fail(job, "没有可用地址"); return; }

                ProbeResult[] probes = await ProbeAllBounded(cands, 9000, 22000, ct).ConfigureAwait(false);

                List<Endpoint> eps = new List<Endpoint>();
                long total = -1;
                string dispName = null;
                for (int i = 0; i < probes.Length; i++)
                {
                    ProbeResult p = probes[i];
                    if (p == null) continue;
                    Util.Log("探测 {0,-12} ok={1,-5} len={2,-12} range={3,-5} {4,5}ms {5}",
                        cands[i].Source, p.Ok, p.Length, p.AcceptRanges, p.ElapsedMs, p.Error);
                    if (!p.Ok || p.Length < 0) continue;
                    if (total < 0) total = p.Length;
                    if (dispName == null && !string.IsNullOrEmpty(p.DispositionName)) dispName = p.DispositionName;
                    Endpoint e = new Endpoint();
                    e.Cand = cands[i];
                    eps.Add(e);
                }

                // 先把文件名和保存路径定下来 —— 盲试分支也要用它，
                // 放在下面（eps.Count==0 之后）会导致盲试时 SavePath 还是 null，
                // 保存阶段直接抛"文件名不能为 null"。
                string name = !string.IsNullOrEmpty(dispName) ? dispName
                            : (!string.IsNullOrEmpty(resolved.FileName) ? resolved.FileName : "download");
                name = Util.SafeFileName(name);
                job.FileName = name;
                if (string.IsNullOrEmpty(saveDir) || !Directory.Exists(saveDir))
                {
                    // 不要静默丢到 C 盘。用户配了 F 盘目录但盘没挂载时，
                    // 悄悄改成 Downloads 会让人以为"下到 F 盘了"，实际在 C 盘。
                    string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                    Util.Log("保存目录不可用（{0}），回退到 {1}", saveDir, fallback);
                    job.Message = "保存目录不可用，已改存到 " + fallback;
                    saveDir = fallback;
                }
                if (!Directory.Exists(saveDir)) Directory.CreateDirectory(saveDir);
                job.SavePath = ResumeOrUnique(Path.Combine(saveDir, name), resolved.Normalized);

                // 记录"直连到底连的是哪个 IP"（盲试分支也要用，所以放在这之前）。
                // 开了 hosts 优选时这里就是优选 IP，否则是系统 DNS 给的。
                try
                {
                    Candidate firstCand = eps.Count > 0 ? eps[0].Cand
                                        : (cands.Count > 0 ? cands[0] : null);
                    if (firstCand != null)
                    {
                        Uri u = new Uri(firstCand.Url);
                        job.DirectHost = u.Host;
                        IPAddress[] addrs = Dns.GetHostAddresses(u.Host);
                        for (int i = 0; i < addrs.Length; i++)
                        {
                            if (addrs[i].AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                            {
                                job.ResolvedIp = addrs[i].ToString();
                                break;
                            }
                        }
                        if (!string.IsNullOrEmpty(job.ResolvedIp))
                            Util.Log("直连解析 {0} -> {1}（{2}）", u.Host, job.ResolvedIp, firstCand.Source);
                    }
                }
                catch { }

                if (eps.Count == 0)
                {
                    // 探测用的是 HEAD/Range 请求，很多镜像对这类请求不友好（直接 403 或不响应），
                    // 但完整 GET 是能下的。所以探测全失败不等于下不了——
                    // 这里退化成"盲试"：不挑线路、不限速，用第一条候选直接拉。
                    Util.Log("所有探测都失败，改为直接尝试下载");
                    job.Message = "探测失败，直接尝试下载…";
                    Report(job);

                    List<Candidate> blind = new List<Candidate>(cands);
                    if (blind.Count == 0) { Fail(job, "没有可用地址"); return; }

                    Endpoint blindEp = new Endpoint();
                    blindEp.Cand = blind[0];
                    eps.Add(blindEp);
                    // 其他候选也放进来，单流失败时还有换线机会
                    for (int i = 1; i < blind.Count && i < 4; i++)
                    {
                        Endpoint e2 = new Endpoint();
                        e2.Cand = blind[i];
                        eps.Add(e2);
                    }
                    await SingleStreamAsync(job, eps, ct).ConfigureAwait(false);
                    return;
                }

                // 最快的排在前面
                eps = eps.OrderBy(e => probes.First(p => p.Url == e.Cand.Url).ElapsedMs).ToList();

                if (mode == DownloadMode.Auto)
                {
                    // 自动：**只选最快的那一条**。
                    // 主力给全部并发，其余置 0——调度器的 Available() 会因为
                    // Active(0) < MaxConcurrency(0) 不成立而跳过它们；
                    // 只有主线路 Bad / 冷却时，兜底逻辑才会把块交给备用线路。
                    for (int i = 0; i < eps.Count; i++)
                    {
                        eps[i].MaxConcurrency = i == 0 ? Math.Max(2, connections) : 0;
                        eps[i].InitialMax = eps[i].MaxConcurrency;
                    }
                    long bestMs = probes.First(p => p.Url == eps[0].Cand.Url).ElapsedMs;
                    Util.Log("自动选择最快线路：{0}（{1}ms），独占 {2} 并发；其余 {3} 条仅故障备用",
                        eps[0].Cand.Source, bestMs, eps[0].MaxConcurrency, eps.Count - 1);
                    job.Message = "自动：使用 " + eps[0].Cand.Source + "（" + bestMs + "ms）";
                }
                else
                {
                    // 单模式：只有一类线路，内部按数量平分并发
                    int perEp = Math.Max(2, connections / Math.Max(1, eps.Count));
                    if (perEp > 8) perEp = 8;   // 单个镜像并发太高会被 429 限速
                    foreach (Endpoint e in eps)
                    {
                        e.MaxConcurrency = Math.Min(perEp + 2, Math.Max(2, connections));
                        e.InitialMax = e.MaxConcurrency;
                    }
                    Util.Log("线路策略：{0} 条候选并发分摊，每条 {1} 并发",
                        eps.Count, eps[0].MaxConcurrency);
                }

                job.EndpointCount = eps.Count;
                job.PrimarySource = eps[0].Cand.Source;
                job.TotalBytes = total;

                // T-5：降级日志。
                // 如果直连在探测阶段就没过（不在 eps 里），而主线路是镜像，
                // 要明确记下"直连不可用 → 已自动降级"，而不是悄悄用镜像让人以为在直连。
                try
                {
                    if (eps[0].Cand.IsMirror)
                    {
                        bool directPresent = eps.Any(x => !x.Cand.IsMirror);
                        if (!directPresent)
                            Util.Log("降级：直连不可用，已自动切换到镜像「{0}」", eps[0].Cand.Source);
                        else
                            Util.Log("线路选择：镜像「{0}」比直连更快，已优先使用", eps[0].Cand.Source);
                    }
                    else
                    {
                        Util.Log("线路选择：使用直连（{0} 条候选可用）", eps.Count);
                    }
                }
                catch { }



                job.Status = JobStatus.Downloading;
                job.Message = "连接 " + eps.Count + " 条线路";
                Report(job);

                bool rangeOk = probes.Any(p => p.Ok && p.AcceptRanges);
                if (!rangeOk || total <= 2 * 1024 * 1024)
                {
                    await SingleStreamAsync(job, eps, ct).ConfigureAwait(false);
                    return;
                }

                long chunk = PickChunkSize(total);
                await ChunkedAsync(job, eps, total, chunk, connections, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (job.PauseRequested)
                {
                    job.Status = JobStatus.Paused;
                    job.Message = "已暂停，点继续从断点恢复";
                }
                else
                {
                    job.Status = JobStatus.Canceled;
                    // 用户点的是"取消"而不是"暂停"：把没下完的残片一起清掉，
                    // 免得下载目录里堆一堆 .part / .ghdl
                    if (job.CancelAndDelete)
                    {
                        string removed = DeletePartFiles(job);
                        job.Message = removed.Length > 0 ? "已取消（已删除 " + removed + "）" : "已取消";
                    }
                    else
                    {
                        job.Message = "已取消";
                    }
                }
            }
            catch (Exception ex)
            {
                job.Status = JobStatus.Failed;

                // 把"访问被拒绝"翻译成人话，并指出是哪个目录
                string saveDirForMsg = "";
                try { saveDirForMsg = Path.GetDirectoryName(job.SavePath); } catch { }
                if (ex is UnauthorizedAccessException)
                {
                    job.Error = "没有写入权限：" + saveDirForMsg + "（换个保存目录，或检查该目录的权限/杀毒软件是否锁定了文件）";
                }
                else if (ex is IOException)
                {
                    job.Error = "文件被占用或磁盘异常：" + ex.Message;
                }
                else
                {
                    job.Error = ex.Message;
                }
                job.Message = job.Error;
                Util.Log("下载异常: " + ex);
            }
            finally
            {
                job.Watch.Stop();
                job.ElapsedMs = job.Watch.ElapsedMilliseconds;
                Report(job);
            }
        }

        void Fail(DownloadJob job, string msg)
        {
            job.Status = JobStatus.Failed;
            job.Error = msg;
            job.Message = msg;
            Report(job);
        }

        static long PickChunkSize(long total)
        {
            if (total < 8L * 1024 * 1024) return 256 * 1024;
            if (total < 64L * 1024 * 1024) return 512 * 1024;
            if (total < 512L * 1024 * 1024) return 1024 * 1024;
            return 2L * 1024 * 1024;
        }

        // ---------- 线路探测：尽量在 9 秒内收齐，没返回的先不用 ----------
        async Task<ProbeResult[]> ProbeAllBounded(List<Candidate> cands, int firstWaitMs, int hardMs, CancellationToken ct)
        {
            List<Task<ProbeResult>> tasks = new List<Task<ProbeResult>>();
            foreach (Candidate c in cands) tasks.Add(ProbeSafe(c.Url, c.IsMirror, ct));
            Task all = Task.WhenAll(tasks);

            await Task.WhenAny(all, Task.Delay(2500, ct)).ConfigureAwait(false);
            int okCount = CountOk(tasks);
            if (okCount >= 3)
                await Task.WhenAny(all, Task.Delay(500, ct)).ConfigureAwait(false);
            else if (okCount >= 1)
                await Task.WhenAny(all, Task.Delay(1200, ct)).ConfigureAwait(false);
            else
            {
                int remain = hardMs - 2500;
                if (remain > 0) await Task.WhenAny(all, Task.Delay(remain, ct)).ConfigureAwait(false);
            }

            ProbeResult[] res = new ProbeResult[cands.Count];
            for (int i = 0; i < tasks.Count; i++)
            {
                if (tasks[i].Status == TaskStatus.RanToCompletion && tasks[i].Result != null) res[i] = tasks[i].Result;
                else res[i] = new ProbeResult { Url = cands[i].Url, Ok = false, Error = "超时" };
            }
            return res;
        }

        static int CountOk(List<Task<ProbeResult>> tasks)
        {
            int n = 0;
            foreach (Task<ProbeResult> t in tasks)
                if (t.Status == TaskStatus.RanToCompletion && t.Result != null && t.Result.Ok && t.Result.Length > 0) n++;
            return n;
        }

        static async Task<ProbeResult> ProbeSafe(string url, bool isMirror, CancellationToken ct)
        {
            int timeoutSec = isMirror ? 10 : 4;
            try
            {
                using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cts.CancelAfter(timeoutSec * 1000);
                    return await HttpEngine.ProbeAsync(url, cts.Token, timeoutSec).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                return new ProbeResult { Url = url, Ok = false, Error = ex.Message };
            }
        }

        // ---------- 单流下载 ----------
        async Task SingleStreamAsync(DownloadJob job, List<Endpoint> eps, CancellationToken ct)
        {
            string partPath = job.SavePath + ".part";
            Exception last = null;
            foreach (Endpoint e in eps)
            {
                long resumeFrom = 0;
                try
                {
                    // 续传前必须确认断点可信（.ghdl 存在且 URL 一致）。
                    // 否则「来路不明的 .part」会被当作续传起点，拼出长度正确但内容错误的文件。
                    if (CanTrustResume(job.SavePath, job.NormalizedUrl) && File.Exists(partPath))
                        resumeFrom = new FileInfo(partPath).Length;
                    else if (File.Exists(partPath))
                        Util.Log("单流：.part 残片不可信（无 .ghdl 或 URL 不符），从头下载");

                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, e.Cand.Url))
                    {
                        req.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
                        if (resumeFrom > 0) req.Headers.Range = new RangeHeaderValue(resumeFrom, null);
                        using (HttpResponseMessage resp = await HttpEngine.Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            resp.EnsureSuccessStatusCode();
                            if (job.TotalBytes <= 0 && resp.Content.Headers.ContentLength.HasValue)
                                job.TotalBytes = resp.Content.Headers.ContentLength.Value;
                            job.PrimarySource = e.Cand.Source;
                            job.Message = "单线下载（" + e.Cand.Source + "）";
                            FileMode mode = resumeFrom > 0 && resp.StatusCode == HttpStatusCode.PartialContent
                                ? FileMode.Append : FileMode.Create;
                            if (mode == FileMode.Create) { resumeFrom = 0; job.DoneBytes = 0; }
                            job.Status = JobStatus.Downloading;

                            // 【P1-04】单流也写 .ghdl，否则暂停/继续时断点不可信，
                            // ResumeOrUnique 会另起一个 (2).part，文件越堆越多。
                            string sidecarPath = job.SavePath + ".ghdl";
                            SaveStreamSidecar(sidecarPath, job.NormalizedUrl, job.TotalBytes, job.DoneBytes);

                            using (Stream s = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            // FileShare 必须是 ReadWrite：如果同一个文件还有别的任务/句柄在用，
                            // 用 FileShare.Read 会直接抛"对路径的访问被拒绝"。
                            using (FileStream fs = new FileStream(partPath, mode, FileAccess.Write, FileShare.ReadWrite, 1 << 20))
                            {
                                byte[] buf = new byte[1 << 20];
                                Stopwatch sw = Stopwatch.StartNew();
                                long window = 0;
                                while (true)
                                {
                                    // 单流也要有"读取停顿超时"：
                                    // 坏链路会把连接挂住，ReadAsync 既不返回数据也不报错，
                                    // 用户看到的就是"0 字节卡好几分钟"。超时就抛出去换下一条线路。
                                    Task<int> readTask = s.ReadAsync(buf, 0, buf.Length, ct);
                                    Task doneTask = await Task.WhenAny(readTask, Task.Delay(25000, ct)).ConfigureAwait(false);
                                    if (doneTask != readTask)
                                    {
                                        // 超时：不等待这个已经挂住的读操作，直接放弃当前线路
                                        throw new TimeoutException("单流超过 25 秒没有收到数据");
                                    }
                                    int n = readTask.Result;
                                    if (n <= 0) break;
                                    await fs.WriteAsync(buf, 0, n, ct).ConfigureAwait(false);
                                    job.DoneBytes += n;
                                    window += n;
                                    if (sw.ElapsedMilliseconds >= 400)
                                    {
                                        job.SpeedBps = window * 1000.0 / sw.ElapsedMilliseconds;
                                        window = 0; sw.Restart();
                                        // 进度条要用：单流以前从不更新 Progress，UI 一直显示 0%
                                        if (job.TotalBytes > 0)
                                            job.Progress = Math.Max(0, Math.Min(1.0, (double)job.DoneBytes / job.TotalBytes));
                                        // 【P1-04】同时更新 sidecar 里的已完成字节，
                                        // 这样暂停/继续时能准确知道续传起点
                                        SaveStreamSidecar(sidecarPath, job.NormalizedUrl, job.TotalBytes, job.DoneBytes);
                                        Report(job);
                                    }
                                }
                                fs.Flush();
                            }
                        }
                    }
                    FinalizeFile(job, partPath);
                    return;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    last = ex;
                    Util.Log("单流下载失败 {0}: {1}", e.Cand.Source, ex.Message);
                }
            }
            Fail(job, "下载失败：" + (last != null ? last.Message : "未知错误"));
        }

        void FinalizeFile(DownloadJob job, string partPath)
        {
            try
            {
                // 【P1-10】用户已经把这个任务删掉了（× 按钮），不要再落盘。
                // 否则会出现"文件删了又被写回来"的诡异现象。
                if (job.Cancelled)
                {
                    Util.Log("任务已被用户删除，跳过落盘：" + job.FileName);
                    try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                    return;
                }

                if (job.TotalBytes > 0)
                {
                    long len = new FileInfo(partPath).Length;
                    if (len != job.TotalBytes)
                    {
                        Fail(job, "文件大小不完整（" + len + "/" + job.TotalBytes + "）");
                        return;
                    }
                }

                // 完整性校验：算出实际 SHA256。
                //
                // 长度对得上不代表内容对——镜像被篡改、传输位翻转都可能长度不变。
                // 这里总是计算哈希（大文件会多花 1~3 秒，但能保证结果可信）；
                // 如果调用方事先给了 ExpectedSha256（比如从 GitHub API 的 digest 取到），
                // 就直接比对，不一致则判失败、不把坏文件交给用户。
                try
                {
                    // 【P1-08】计算哈希期间要有可见状态。
                    // 大文件算 SHA256 要几秒到几十秒，之前进度条停在 100% 一动不动，
                    // 用户会以为卡死了。
                    job.Message = "正在校验 SHA256…";
                    Report(job);

                    job.Sha256 = ComputeSha256(partPath);
                    if (!string.IsNullOrEmpty(job.ExpectedSha256))
                    {
                        if (!string.Equals(job.Sha256, job.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                        {
                            Fail(job, "文件校验失败：SHA256 不匹配（可能是镜像篡改或传输损坏）\r\n" +
                                      "期望 " + job.ExpectedSha256 + "\r\n实际 " + job.Sha256);
                            return;
                        }
                        Util.Log("SHA256 校验通过：" + job.Sha256);
                    }
                    else
                    {
                        Util.Log("下载完成，SHA256 = " + job.Sha256 + "（未提供期望值，仅记录）");
                    }
                }
                catch (Exception hex) { Util.Log("计算 SHA256 失败（不影响完成状态）: " + hex.Message); }

                // 【P1-07】原子替换，不要"先删除旧文件再 move"。
                //
                // 之前的写法：
                //   if (File.Exists(SavePath)) File.Delete(SavePath);   ← 旧文件先没了
                //   File.Move(partPath, SavePath);                      ← 这一步失败就没救了
                // 如果 move 因为权限/被占用失败，用户手里既没有新文件、也没有旧文件。
                //
                // 现在：先把 .part 改到同目录的临时名，再用 File.Replace 原子替换；
                // 目标不存在时直接 Move。任一步失败，旧文件都还在。
                string stagedPath = job.SavePath + ".staged";
                try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                File.Move(partPath, stagedPath);

                if (File.Exists(job.SavePath))
                {
                    // File.Replace 要求目标和替换源在同一卷，这里满足（同目录）
                    File.Replace(stagedPath, job.SavePath, null);
                }
                else
                {
                    File.Move(stagedPath, job.SavePath);
                }

                try { File.Delete(job.SavePath + ".ghdl"); } catch { }
                job.Status = JobStatus.Completed;
                job.DoneBytes = job.TotalBytes > 0 ? job.TotalBytes : job.DoneBytes;
                job.Progress = 1;
                job.SpeedBps = 0;
                job.Message = string.IsNullOrEmpty(job.ExpectedSha256)
                    ? "下载完成"
                    : "下载完成（SHA256 已校验）";
                Report(job);
            }
            catch (Exception ex)
            {
                Fail(job, "保存失败：" + ex.Message);
            }
        }

        /// <summary>流式计算文件 SHA256（不把整个文件读进内存）</summary>
        public static string ComputeSha256(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20))
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        // ---------- 分片下载 ----------
        async Task ChunkedAsync(DownloadJob job, List<Endpoint> eps, long total, long chunk, int conns, CancellationToken ct)
        {
            string partPath = job.SavePath + ".part";
            string sidecarPath = job.SavePath + ".ghdl";
            int blockCount = (int)((total + chunk - 1) / chunk);
            bool[] doneFlags = new bool[blockCount];
            long already = 0;

            if (File.Exists(partPath) && File.Exists(sidecarPath))
            {
                try
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Sidecar sc = ser.Deserialize<Sidecar>(File.ReadAllText(sidecarPath, Encoding.UTF8));
                    if (sc != null && sc.url == job.NormalizedUrl && sc.total == total && sc.chunk == chunk)
                    {
                        foreach (int i in sc.done)
                            if (i >= 0 && i < blockCount && !doneFlags[i]) { doneFlags[i] = true; already += BlockLen(total, chunk, i); }
                        if (already > 0) job.Message = "已找回断点";
                    }
                }
                catch { }
            }
            if (already == 0)
            {
                try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
            }
            EnsureFileSize(partPath, total);
            job.DoneBytes = already;
            job.Progress = (double)already / total;

            int cursor = 0;
            object qlock = new object();
            object eplock = new object();
            int finishedCount = 0;
            int[] blockOwner = new int[0];
            int workers = Math.Max(1, Math.Min(conns, blockCount));
            Random rnd = new Random();

            // 采样线程
            CancellationTokenSource samplerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Task sampler = Task.Run(async delegate
            {
                long last = Interlocked.Read(ref job.DoneBytes);
                try
                {
                    while (true)
                    {
                        await Task.Delay(400, samplerCts.Token).ConfigureAwait(false);
                        long cur = Interlocked.Read(ref job.DoneBytes);
                        job.SpeedBps = (cur - last) * 1000.0 / 400.0;
                        job.Progress = total > 0 ? Math.Min(1.0, (double)cur / total) : 0;
                        last = cur;
                        Report(job);
                        if (finishedCount >= blockCount) break;
                    }
                }
                catch (OperationCanceledException) { }
            });

            int rr = 0;
            Func<int, Endpoint> pick = delegate (int prefer)
            {
                lock (eplock)
                {
                    if (eps.Count == 0) return null;
                    int now = Environment.TickCount;
                    int n = eps.Count;
                    for (int k = 0; k < n; k++)
                    {
                        int idx = (rr + k) % n;
                        Endpoint e = eps[idx];
                        if (e.Available(now)) { rr = (idx + 1) % n; return e; }
                    }
                    // 【P1-09】兜底也不能无视并发上限。
                    // 之前直接按 CooldownUntil 挑，可能把某个已经跑满并发的线路
                    // 又塞一个任务进去，被镜像限速（429）反而更慢。
                    Endpoint best = null;
                    foreach (Endpoint e in eps)
                    {
                        if (e.Bad) continue;
                        if (best == null) { best = e; continue; }

                        bool eFree = e.Active < Math.Max(1, e.MaxConcurrency);
                        bool bFree = best.Active < Math.Max(1, best.MaxConcurrency);

                        if (eFree && !bFree) best = e;
                        else if (eFree == bFree && e.CooldownUntil < best.CooldownUntil) best = e;
                    }
                    if (best == null) best = eps[0];
                    return best;
                }
            };

            Task[] tasks = new Task[workers];
            for (int w = 0; w < workers; w++)
            {
                int wi = w;
                tasks[w] = Task.Run(async delegate
                {
                    FileStream fs = null;
                    try
                    {
                        fs = new FileStream(partPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1 << 16);
                    }
                    catch (Exception ex) { Util.Log("打开文件失败: " + ex.Message); return; }

                    int prefer = wi % eps.Count;
                    int backoff = 100;
                    try
                    {
                        while (true)
                        {
                            int idx;
                            lock (qlock)
                            {
                                if (cursor >= blockCount) break;
                                idx = cursor++;
                            }
                            if (ct.IsCancellationRequested) break;

                            long start = (long)idx * chunk;
                            long len = BlockLen(total, chunk, idx);
                            bool ok = false;
                            Exception lastEx = null;

                            for (int attempt = 0; attempt < 12 && !ok; attempt++)
                            {
                                if (ct.IsCancellationRequested) break;
                                Endpoint ep;
                                lock (eplock) { ep = pick(prefer); ep.Active++; }
                                bool rateLimited = false;
                                try
                                {
                                    await DownloadBlockAsync(fs, ep.Cand, start, len, job, ct).ConfigureAwait(false);
                                    ok = true;
                                    lock (eplock)
                                    {
                                        ep.Ok++;
                                        ep.Bytes += len;
                                        // 连续成功就逐步恢复并发，避免整段下载越来越慢
                                        if (ep.MaxConcurrency < ep.InitialMax && ep.Ok % 12 == 0)
                                            ep.MaxConcurrency++;
                                    }
                                }
                                catch (RateLimitException)
                                {
                                    rateLimited = true;
                                    lastEx = new Exception("线路限速");
                                    lock (eplock)
                                    {
                                        ep.CooldownUntil = Environment.TickCount + 2000;
                                        ep.Fail++;
                                        if (ep.MaxConcurrency > 2) ep.MaxConcurrency--;
                                    }
                                    Util.Log("线路限速 {0}，冷却 5s（并发降至 {1}）", ep.Cand.Source, ep.MaxConcurrency);
                                }
                                catch (OperationCanceledException)
                                {
                                    // 【P1-09】不要在这里 Active--：finally 已经减过了。
                                    // 之前两处都减，取消一次就变成 -1，后续判断
                                    // "Active < MaxConcurrency" 恒为真，并发会失控。
                                    throw;
                                }
                                catch (Exception ex)
                                {
                                    lastEx = ex;
                                    lock (eplock)
                                    {
                                        ep.Fail++;
                                        ep.CooldownUntil = Environment.TickCount + 800;
                                        if (ep.Fail >= 6) ep.Bad = true;
                                    }
                                }
                                finally
                                {
                                    lock (eplock) { ep.Active--; }
                                }

                                if (!ok)
                                {
                                    prefer = (prefer + 1) % eps.Count;
                                    int wait = rateLimited ? 500 : backoff;
                                    await Task.Delay(wait).ConfigureAwait(false);
                                    backoff = Math.Min(3000, backoff * 2);
                                }
                                else
                                {
                                    // 【P1-09】成功后重置退避：否则一次抖动会把 backoff
                                    // 永久顶到 3000ms，后续所有重试都慢半拍。
                                    backoff = 100;
                                }
                            }

                            if (!ok)
                            {
                                job.Message = "块 " + (idx + 1) + "/" + blockCount + " 重试中…";
                                Util.Log("块 {0} 彻底失败: {1}", idx, lastEx == null ? "" : lastEx.Message);
                                continue; // 放到兜底阶段
                            }
                            doneFlags[idx] = true;
                            Interlocked.Increment(ref finishedCount);
                            if (finishedCount % 8 == 0) SaveSidecar(sidecarPath, job, chunk, doneFlags, total);
                        }
                    }
                    finally
                    {
                        try { if (fs != null) { fs.Flush(); fs.Close(); } } catch { }
                    }
                }, ct);
            }

            try
            {
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }

            // 兜底：补齐漏下的块（单线程，逐个重试）
            List<int> missing = new List<int>();
            for (int i = 0; i < blockCount; i++) if (!doneFlags[i]) missing.Add(i);
            if (missing.Count > 0 && !ct.IsCancellationRequested)
            {
                job.Message = "补下剩余 " + missing.Count + " 块";
                Report(job);
                using (FileStream fs = new FileStream(partPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1 << 16))
                {
                    foreach (int idx in missing)
                    {
                        if (ct.IsCancellationRequested) break;
                        long start = (long)idx * chunk;
                        long len = BlockLen(total, chunk, idx);
                        foreach (Endpoint e in eps)
                        {
                            bool ok = false;
                            for (int a = 0; a < 3 && !ok; a++)
                            {
                                bool retry = false;
                                try
                                {
                                    await DownloadBlockAsync(fs, e.Cand, start, len, job, ct).ConfigureAwait(false);
                                    ok = true;
                                }
                                catch (OperationCanceledException) { throw; }
                                catch { retry = true; }
                                if (retry) await Task.Delay(300).ConfigureAwait(false);
                            }
                            if (ok) { doneFlags[idx] = true; Interlocked.Increment(ref finishedCount); break; }
                        }
                    }
                    fs.Flush();
                }
            }

            samplerCts.Cancel();
            try { await sampler.ConfigureAwait(false); } catch { }

            int stillMissing = 0;
            for (int i = 0; i < blockCount; i++) if (!doneFlags[i]) stillMissing++;
            SaveSidecar(sidecarPath, job, chunk, doneFlags, total);

            if (ct.IsCancellationRequested)
            {
                // 断点已经存好了。这里直接抛出去，让 RunAsync 的 catch 统一决定
                // 是"暂停"（保留断点）还是"取消"（连临时文件一起删）——
                // 以前在这里写死成 Canceled，导致点暂停后按钮变成"重试"而不是"继续"。
                ct.ThrowIfCancellationRequested();
            }
            if (stillMissing > 0)
            {
                Fail(job, "有 " + stillMissing + " 个分块下载失败，已保留断点，可重新开始续传");
                return;
            }
            job.DoneBytes = total;
            FinalizeFile(job, partPath);
        }

        async Task DownloadBlockAsync(FileStream fs, Candidate c, long start, long len, DownloadJob job, CancellationToken ct)
        {
            using (CancellationTokenSource bc = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                int secs = (int)(len / (48 * 1024));
                if (secs < 20) secs = 20;
                if (secs > 90) secs = 90;
                bc.CancelAfter(secs * 1000);
                try
                {
                    await DownloadBlockCoreAsync(fs, c, start, len, job, bc.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested) throw;
                    throw new Exception("线路太慢，超时换线");
                }
            }
        }

        async Task DownloadBlockCoreAsync(FileStream fs, Candidate c, long start, long len, DownloadJob job, CancellationToken ct)
        {
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, c.Url))
            {
                req.Headers.Range = new RangeHeaderValue(start, start + len - 1);
                req.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
                using (HttpResponseMessage resp = await HttpEngine.Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    if (resp.StatusCode == (HttpStatusCode)429)
                        throw new RateLimitException();
                    if (resp.StatusCode == HttpStatusCode.OK && start > 0)
                        throw new Exception("该线路不支持分段");
                    if (resp.StatusCode != HttpStatusCode.PartialContent && resp.StatusCode != HttpStatusCode.OK)
                        throw new Exception("HTTP " + (int)resp.StatusCode);

                    // 【P1-05】校验 Content-Range 起点。
                    //
                    // 有些镜像/中间层会返回 206 但起点不对（比如固定返回整个文件的前 N 字节），
                    // 不校验的话这块数据会被写到错误的偏移上，最终文件字节错位、
                    // 长度却可能刚好对得上——比直接失败更难排查。
                    if (resp.StatusCode == HttpStatusCode.PartialContent)
                    {
                        System.Net.Http.Headers.ContentRangeHeaderValue cr = resp.Content.Headers.ContentRange;
                        if (cr == null || !cr.HasRange)
                            throw new Exception("206 响应缺少 Content-Range");
                        if (!cr.From.HasValue || cr.From.Value != start)
                            throw new Exception("Content-Range 起点不符（期望 " + start + "，实际 " +
                                                (cr.From.HasValue ? cr.From.Value.ToString() : "无") + "）");
                    }

                    using (Stream s = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        byte[] buf = new byte[65536];
                        long written = 0;
                        long added = 0;
                        try
                        {
                            while (written < len)
                            {
                                int want = (int)Math.Min(buf.Length, len - written);
                                int n = await s.ReadAsync(buf, 0, want, ct).ConfigureAwait(false);
                                if (n <= 0) break;
                                fs.Seek(start + written, SeekOrigin.Begin);
                                fs.Write(buf, 0, n);
                                written += n;
                                added += n;
                                Interlocked.Add(ref job.DoneBytes, n);
                            }
                        }
                        finally
                        {
                            // 这一块没下完：把已经计入的进度退回去，避免重试时重复累加
                            if (written != len && added > 0) Interlocked.Add(ref job.DoneBytes, -added);
                        }
                        if (written != len) throw new Exception("数据不完整 " + written + "/" + len);
                    }
                }
            }
        }

        sealed class RateLimitException : Exception { }

        static long BlockLen(long total, long chunk, int idx)
        {
            long start = (long)idx * chunk;
            long remain = total - start;
            return remain < chunk ? remain : chunk;
        }

        static void EnsureFileSize(string path, long total)
        {
            using (FileStream fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
            {
                if (fs.Length != total) fs.SetLength(total);
            }
        }

        /// <summary>sidecar 写入锁（P1-06）：多 worker 并发时不能互相覆盖</summary>
        static readonly object SidecarLock = new object();

        /// <summary>全体 worker 共享的进度快照，避免 SaveSidecar 只写自己那一份</summary>
        static void SaveSidecar(string path, DownloadJob job, long chunk, bool[] doneFlags, long total)
        {
            // 【P1-06】加锁 + 唯一临时文件名：之前多个 worker 同时写同一个 .tmp，
            // 后写的覆盖先写的，进程被强杀后 .ghdl 可能只剩一半甚至空文件。
            lock (SidecarLock)
            {
                try
                {
                    Sidecar sc = new Sidecar();
                    sc.url = job.NormalizedUrl;
                    sc.total = total;
                    sc.chunk = chunk;
                    for (int i = 0; i < doneFlags.Length; i++) if (doneFlags[i]) sc.done.Add(i);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                    File.WriteAllText(tmp, ser.Serialize(sc), new UTF8Encoding(false));
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                }
                catch { }
            }
        }


        /// <summary>
        /// 单流下载的 sidecar 写入（P1-04）。
        ///
        /// 之前只有分片路径写 .ghdl，单流不写，后果是：
        ///   - 单流任务暂停/继续时，CanTrustResume 找不到 .ghdl → 判定不可信
        ///   - ResumeOrUnique 于是给一个全新的 (2).part，重复文件越堆越多
        ///
        /// 单流用 chunk = -1 和空的 done 列表标记，与分片记录区分开。
        /// </summary>
        static void SaveStreamSidecar(string path, string url, long total, long doneBytes)
        {
            try
            {
                Sidecar sc = new Sidecar();
                sc.url = url;
                sc.total = total;
                sc.chunk = -1;          // -1 = 单流
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, ser.Serialize(sc), new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch { }
        }
        /// <summary>
        /// 决定保存路径。
        ///
        /// 关键：如果同名的 .part + .ghdl 已经存在、而且断点里记录的 URL 和这次一样，
        /// 就**复用原路径续传**，不要换名。
        /// 否则会出现"取消后重新下载 → 生成 file (2).exe，旧断点留在目录里"。
        /// </summary>
        /// <summary>删掉没下完的临时文件，返回删掉的文件名（用 / 连接）</summary>
        static string DeletePartFiles(DownloadJob job)
        {
            List<string> done = new List<string>();
            if (string.IsNullOrEmpty(job.SavePath)) return "";

            string part = job.SavePath + ".part";
            string ghdl = job.SavePath + ".ghdl";
            foreach (string p in new string[] { part, ghdl })
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        if (File.Exists(p))
                        {
                            File.Delete(p);
                            done.Add(Path.GetFileName(p));
                            Util.Log("已删除临时文件：" + p);
                        }
                        break;
                    }
                    catch (Exception ex)
                    {
                        // 句柄没完全释放时会失败，等一下再试
                        if (attempt == 2) Util.Log("删除临时文件失败: " + ex.Message);
                        else System.Threading.Thread.Sleep(150);
                    }
                }
            }
            return string.Join(" / ", done.ToArray());
        }

        /// <summary>
        /// 判断某个 .part 残片能不能接着用。
        ///
        /// 只有同时满足才可信：
        ///   1. .ghdl 断点文件存在
        ///   2. .ghdl 里记录的 URL 和本次要下的 URL 完全一致
        ///
        /// 为什么这么严：之前只看 .part 是否存在就直接续传，
        /// 一个来路不明的残片（别的任务留下的、上次下的别的文件）会被当作续传起点，
        /// 拼出来的文件长度刚好对得上，Finalize 只校验长度，于是"下载完成但内容是坏的"。
        /// </summary>
        public static bool CanTrustResume(string savePath, string normalizedUrl)
        {
            try
            {
                string part = savePath + ".part";
                string ghdl = savePath + ".ghdl";
                if (!File.Exists(part) || !File.Exists(ghdl)) return false;

                JavaScriptSerializer ser = new JavaScriptSerializer();
                Sidecar sc = ser.Deserialize<Sidecar>(File.ReadAllText(ghdl, Encoding.UTF8));
                if (sc == null || string.IsNullOrEmpty(sc.url)) return false;
                return string.Equals(sc.url, normalizedUrl, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static string ResumeOrUnique(string path, string normalizedUrl)
        {
            try
            {
                if (CanTrustResume(path, normalizedUrl))
                {
                    Util.Log("复用已有断点续传：" + path);
                    return path;
                }

                // 有 .part 但断点不可信（没有 .ghdl，或 URL 对不上）：
                // 绝对不能原地续传，必须换一个新名字，让脏残片留在原地由用户自己处理。
                string part = path + ".part";
                if (File.Exists(part))
                {
                    string altDirty = UniquePath(path);
                    Util.Log("发现无主的 .part 残片（" + Path.GetFileName(part) +
                             "），改用新文件名：" + Path.GetFileName(altDirty));
                    return altDirty;
                }
            }
            catch { }

            // 目标文件被别的程序占着（杀软扫描、资源管理器预览、另一个下载器）时，
            // 硬上会抛"对路径的访问被拒绝"。这里先探一下能不能写，
            // 不能写就直接换名，任务继续跑而不是整单失败。
            if (CanWrite(path))
                return path;

            string alt = UniquePath(path);
            Util.Log("目标文件被占用，改用：" + Path.GetFileName(alt));
            return alt;
        }

        /// <summary>试探目标路径是否可写（不改动已有文件，只在目录里建一个探针）</summary>
        static bool CanWrite(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open,
                                                          FileAccess.Write, FileShare.ReadWrite))
                    {
                        return true;
                    }
                }
                string dir = Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
                string probe = Path.Combine(dir, ".ghb_probe_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                using (FileStream fs = new FileStream(probe, FileMode.CreateNew,
                                                      FileAccess.Write, FileShare.None)) { }
                try { File.Delete(probe); } catch { }
                return true;
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
            catch { return true; }
        }

        public static string UniquePath(string path)
        {
            if (!File.Exists(path) && !File.Exists(path + ".part")) return path;
            string dir = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            for (int i = 2; i < 9999; i++)
            {
                string p = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!File.Exists(p) && !File.Exists(p + ".part")) return p;
            }
            return path;
        }

        void Report(DownloadJob job)
        {
            Action<DownloadJob> h = OnUpdate;
            if (h != null) { try { h(job); } catch { } }
        }
    }
}
