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
    /// <summary>429 限流专用异常（分片下载用来降速/冷却）。</summary>
    internal sealed class RateLimitException : Exception { }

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
        public DownloadMode Mode = DownloadMode.Auto;   // 本次任务选的线路策略（下载页显示"下载路线"）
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

    }

    public sealed class Sidecar
    {
        public string url { get; set; }
        public long total { get; set; }
        public long chunk { get; set; }
        public List<int> done { get; set; }
        public Sidecar() { done = new List<int>(); }
    }


    public sealed class DownloadEngine
    {
        readonly StreamDownloader _stream;
        readonly ChunkedDownloader _chunked;

        public DownloadEngine() { _stream = new StreamDownloader(this); _chunked = new ChunkedDownloader(this); }

        public Action<DownloadJob> OnUpdate;

        // ---------- 对外入口 ----------
        public async Task RunAsync(DownloadJob job, ResolvedUrl resolved, string saveDir, int connections,
                                   DownloadMode mode, CancellationToken ct)
        {
            job.Watch.Restart();
            job.NormalizedUrl = resolved.Normalized;
            try
            {
                DownloadJobState.Probing(job, "探测线路…");
                Report(job);

                // 按用户选的策略挑候选：
                //   IpOnly     只走直连（配合 hosts 优选 IP）
                //   MirrorOnly 只走镜像（带宽通常更好）
                //   Auto       全给，探测后按实测快慢挑（默认）
                List<Candidate> cands = BuildCandidates(resolved, mode);
                if (cands.Count == 0) { Fail(job, "没有可用地址"); return; }

                ProbeResult[] probes = await ProbeService.ProbeAllBounded(cands, 9000, 22000, ct).ConfigureAwait(false);

                List<Endpoint> eps = new List<Endpoint>();
                long total = -1;
                string dispName = null;
                BuildEndpoints(cands, probes, eps, out total, out dispName);

                PrepareSavePath(job, resolved, dispName, ref saveDir);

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

                ConfigureConcurrency(job, eps, probes, mode, connections, total);



                DownloadJobState.Downloading(job, "连接 " + eps.Count + " 条线路");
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
                    DownloadJobState.Paused(job, "已暂停，点继续从断点恢复");
                }
                else
                {
                    DownloadJobState.Canceled(job, null);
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
                DownloadJobState.Failed(job, null);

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

        static List<Candidate> BuildCandidates(ResolvedUrl resolved, DownloadMode mode)
        {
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
            return cands;
        }

        static void BuildEndpoints(List<Candidate> cands, ProbeResult[] probes, List<Endpoint> eps, out long total, out string dispName)
        {
            total = -1;
            dispName = null;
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
        }

        void PrepareSavePath(DownloadJob job, ResolvedUrl resolved, string dispName, ref string saveDir)
        {
            // 先把文件名和保存路径定下来 —— 盲试分支也要用它
            string name = !string.IsNullOrEmpty(dispName) ? dispName
                        : (!string.IsNullOrEmpty(resolved.FileName) ? resolved.FileName : "download");
            name = Util.SafeFileName(name);
            job.FileName = name;
            if (string.IsNullOrEmpty(saveDir) || !Directory.Exists(saveDir))
            {
                // 不要静默丢到 C 盘：用户配了 F 盘目录但盘没挂载时，明确回退并提示
                string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                Util.Log("保存目录不可用（{0}），回退到 {1}", saveDir, fallback);
                job.Message = "保存目录不可用，已改存到 " + fallback;
                saveDir = fallback;
            }
            if (!Directory.Exists(saveDir)) Directory.CreateDirectory(saveDir);
            job.SavePath = ResumeOrUnique(Path.Combine(saveDir, name), resolved.Normalized);

            // 记录"直连到底连的是哪个 IP"（盲试分支也要用）
            try
            {
                Candidate firstCand = null;
                if (resolved != null && resolved.Candidates != null && resolved.Candidates.Count > 0)
                    firstCand = resolved.Candidates[0];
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
        }

        void ConfigureConcurrency(DownloadJob job, List<Endpoint> eps, ProbeResult[] probes, DownloadMode mode,
                                  int connections, long total)
        {
            // 最快的排在前面（就地排序，调用方看得到新顺序）
            List<Endpoint> sorted = eps.OrderBy(
                e => DownloadFeedback.EndpointScore(e.Cand.Source, probes.First(p => p.Url == e.Cand.Url).ElapsedMs)).ToList();
            eps.Clear();
            eps.AddRange(sorted);

            if (mode == DownloadMode.Auto)
            {
                // 自动：只选最快的那一条，其余置 0（调度器会跳过，仅在故障时兜底）
                for (int i = 0; i < eps.Count; i++)
                {
                    eps[i].MaxConcurrency = i == 0 ? Math.Max(2, connections) : 0;
                    eps[i].InitialMax = eps[i].MaxConcurrency;
                }
                long bestMs = probes.First(p => p.Url == eps[0].Cand.Url).ElapsedMs;
                Util.Log("自动选择最快线路：{0}（{1}ms），独占 {2} 并发；其余 {3} 条仅故障备用",
                    eps[0].Cand.Source, bestMs, eps[0].MaxConcurrency, eps.Count - 1);
            }
            else
            {
                int perEp = Math.Max(2, connections / Math.Max(1, eps.Count));
                if (perEp > 8) perEp = 8;   // 单个镜像并发太高会被 429 限速
                foreach (Endpoint e in eps)
                {
                    e.MaxConcurrency = Math.Min(perEp + 2, Math.Max(2, connections));
                    e.InitialMax = e.MaxConcurrency;
                }
                Util.Log("线路策略：{0} 条候选并发分摊，每条 {1} 并发", eps.Count, eps[0].MaxConcurrency);
            }

            job.EndpointCount = eps.Count;
            job.PrimarySource = eps[0].Cand.Source;
            job.TotalBytes = total;

            // T-5：降级日志（直连不可用时明确记录，避免让人误以为在直连）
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
        }

        internal void Fail(DownloadJob job, string msg)
        {
                DownloadJobState.Failed(job, null);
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



        // ---------- 单流下载 ----------
        /// <summary>构造下载用的 GET 请求（统一 Accept-Encoding；rangeStart>=0 时带 Range）。</summary>
        internal static HttpRequestMessage BuildGetRequest(string url, long rangeStart, long rangeEnd)
        {
            HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
            if (rangeStart >= 0)
                req.Headers.Range = rangeEnd >= 0
                    ? new RangeHeaderValue(rangeStart, rangeEnd)
                    : new RangeHeaderValue(rangeStart, null);
            return req;
        }

        /// <summary>单流下载的状态码校验：非 2xx 抛出带中文原因的异常（404/403/429/401）。</summary>
        internal static void EnsureSuccess(HttpResponseMessage resp, string source)
        {
            if (resp.IsSuccessStatusCode) return;
            int code = (int)resp.StatusCode;
            string hint = DownloadFeedback.HttpHint(code);
            Util.Log("下载：" + source + " 返回 HTTP " + code + " " + resp.ReasonPhrase);
            throw new HttpRequestException("HTTP " + code + (string.IsNullOrEmpty(hint) ? "" : "：" + hint));
        }

        async Task ChunkedAsync(DownloadJob job, List<Endpoint> eps, long total, long chunk, int conns, CancellationToken ct)
        {
            await _chunked.RunAsync(job, eps, total, chunk, conns, ct).ConfigureAwait(false);
        }

        async Task SingleStreamAsync(DownloadJob job, List<Endpoint> eps, CancellationToken ct)
        {
            await _stream.RunAsync(job, eps, ct).ConfigureAwait(false);
        }

        internal void FinalizeFile(DownloadJob job, string partPath)
        {
            try
            {
                // 【P1-10】用户已经把这个任务删掉了（× 按钮），不要再落盘。
                if (job.Cancelled)
                {
                    Util.Log("任务已被用户删除，跳过落盘：" + job.FileName);
                    try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                    return;
                }

                string sha;
                string err = FileFinalizerService.Finalize(partPath, job.SavePath, job.TotalBytes,
                    job.ExpectedSha256,
                    delegate (string msg) { job.Message = msg; Report(job); },
                    out sha);
                if (!string.IsNullOrEmpty(err))
                {
                    Fail(job, err);
                    return;
                }
                job.Sha256 = sha;

                try { File.Delete(job.SavePath + ".ghdl"); } catch { }
                DownloadJobState.Completed(job, null);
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



    



        /// <summary>sidecar 写入锁（P1-06）：多 worker 并发时不能互相覆盖</summary>
        static readonly object SidecarLock = new object();

        /// <summary>全体 worker 共享的进度快照，避免 SaveSidecar 只写自己那一份</summary>
        /// <summary>统一的 .ghdl 原子写：加锁 + 唯一临时名，写坏不会污染正式文件。</summary>



        /// <summary>
        /// 单流下载的 sidecar 写入（P1-04）。
        ///
        /// 之前只有分片路径写 .ghdl，单流不写，后果是：
        ///   - 单流任务暂停/继续时，CanTrustResume 找不到 .ghdl → 判定不可信
        ///   - ResumeOrUnique 于是给一个全新的 (2).part，重复文件越堆越多
        ///
        /// 单流用 chunk = -1 和空的 done 列表标记，与分片记录区分开。
        /// </summary>
        internal static void SaveStreamSidecar(string path, string url, long total, long doneBytes)
        {
            try
            {
                Sidecar sc = new Sidecar();
                sc.url = url;
                sc.total = total;
                sc.chunk = -1;          // -1 = 单流
                SidecarStore.Save(path, sc);  // 与分片共用同一份原子写（加锁 + 唯一 tmp）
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
                    bool existed = File.Exists(p);
                    string delErr;
                    if (!Util.DeleteWithRetry(p, out delErr))
                    {
                        if (!string.IsNullOrEmpty(delErr)) Util.Log("删除文件失败: " + p + " — " + delErr);
                        continue;
                    }
                    if (existed) { done.Add(Path.GetFileName(p)); Util.Log("已删除临时文件：" + p); }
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

                Sidecar sc = SidecarStore.Load(ghdl);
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

        internal void Report(DownloadJob job)
        {
            Action<DownloadJob> h = OnUpdate;
            if (h != null) { try { h(job); } catch { } }
        }
    }
}
