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

        /// <summary>【P0-2】运行轮次：每次 RunJob 自增；旧轮次的收尾不允许再写状态。</summary>
        [ScriptIgnore] public int RunSeq;

        /// <summary>【P2-8】非致命警告（如保存目录回退），要一直显示，不能被进度消息覆盖。</summary>
        public string Warning = "";

        /// <summary>【P3】正在收尾（SHA256 + 落盘），退出等待用；不要靠消息文案判断。</summary>
        [ScriptIgnore] public bool Finalizing;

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
            job.Mode = mode;   // 【P1-3】行内「线路」显示的就是这个字段
            int mySeq = job.RunSeq;   // 本轮轮次：旧引擎的收尾不允许再改状态
            try
            {
                DownloadJobState.Probing(job, "探测线路…");
                Report(job);

                // 按用户选的策略挑候选：
                //   IpOnly     只走直连（配合 hosts 优选 IP）
                //   MirrorOnly 只走镜像（带宽通常更好）
                //   Auto       全给，探测后按实测快慢挑（默认）
                List<Candidate> cands = DownloadPipeline.BuildCandidates(resolved, mode);
                if (cands.Count == 0)
                {
                    // 【严格模式】手动选的路就是唯一允许的路；没候选就明确失败，
                    // 不能把「仅镜像」偷偷降级成直连，也不能把「IP 加速」换成镜像。
                    if (mode == DownloadMode.MirrorOnly)
                    {
                        if (resolved.Kind == UrlKind.Objects)
                        {
                            if (Resolver.IsSignedUrlExpired(resolved.Normalized))
                                Fail(job, "镜像加速没有可用候选：这是 release-assets 签名直链，签名失效（已过期）；镜像无法代理，请改用 IP 加速/直连，或回 GitHub 重新复制原始链接");
                            else
                                Fail(job, "镜像加速没有可用候选：这是 release-assets 签名直链，签名仍有效，但镜像无法代理，只能直连。请改用自动/IP 加速，或粘贴原始 releases/download 链接");
                        }
                        else
                            Fail(job, "镜像加速没有可用候选：当前链接没有可用的镜像（镜像可能已全部禁用）。请检查镜像设置，或改用自动/直连");
                    }
                    else if (mode == DownloadMode.IpOnly)
                        Fail(job, "IP 加速没有可用直连候选：请改用自动/镜像，或检查链接");
                    else
                        Fail(job, "没有可用地址");
                    return;
                }

                ProbeResult[] probes = await ProbeService.ProbeAllBounded(cands, 9000, 22000, ct).ConfigureAwait(false);

                List<Endpoint> eps = new List<Endpoint>();
                long total = -1;
                string dispName = null;
                string probeNote;
                DownloadPipeline.BuildEndpointsEx(cands, probes, eps, out total, out dispName, out probeNote);

                DownloadPipeline.PrepareSavePath(job, resolved, dispName, ref saveDir);

                // 【吞吐】排序 + Auto 模式两段式测速（在 BuildEndpointsEx 之后，不碰探测早退）
                if (eps.Count > 0) DownloadPipeline.RankEndpoints(eps, probes);

                if (eps.Count == 0 && !string.IsNullOrEmpty(probeNote))
                {
                    // 普通链接探明是网页错误页/异常小：盲试只会把错误页存成文件，直接失败。
                    // 签名直链例外：IP 直连的完整 GET 可能成功，不能仅凭探测结果判死。
                    if (resolved.Kind != UrlKind.Objects)
                    {
                        string hint = mode == DownloadMode.MirrorOnly
                            ? "。请改用自动/IP 加速，或换一个可用镜像"
                            : "";
                        Fail(job, probeNote + hint);
                        return;
                    }
                    Util.Log("签名直链探测异常，改走 IP 直连盲试：" + probeNote);
                }

                if (eps.Count == 0)
                {
                    // 探测用的是 HEAD/Range 请求，很多镜像对这类请求不友好（直接 403 或不响应），
                    // 但完整 GET 是能下的。所以探测全失败不等于下不了——
                    // 这里退化成"盲试"：不挑线路、不限速，用第一条候选直接拉。
                    // 签名直链也走这条：IP 直连可能成功；真过期时 HTTP 618 会给出准确提示。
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
                    await SingleStreamAsync(job, eps, ct, mySeq).ConfigureAwait(false);
                    return;
                }

                if (mode == DownloadMode.Auto)
                {
                    try { await SpeedSampler.SampleTopAsync(eps, total, ct).ConfigureAwait(false); } catch { }
                }

                DownloadPipeline.ConfigureConcurrency(job, eps, probes, mode, connections, total);



                DownloadJobState.Downloading(job, string.IsNullOrEmpty(job.Warning) ? "连接 " + eps.Count + " 条线路" : job.Warning);
                Report(job);

                // 【P2-5】只看最终进入 eps 的端点：被淘汰的旧版本/错误页支持 Range 会误导引擎选分片
                bool rangeOk = false;
                foreach (Endpoint e in eps)
                {
                    int ci = cands.IndexOf(e.Cand);
                    if (ci >= 0 && probes[ci] != null && probes[ci].Ok && probes[ci].AcceptRanges) { rangeOk = true; break; }
                }
                if (!rangeOk || total <= 2 * 1024 * 1024)
                {
                    await SingleStreamAsync(job, eps, ct, mySeq).ConfigureAwait(false);
                    return;
                }

                long chunk = PickChunkSize(total);
                await ChunkedAsync(job, eps, total, chunk, connections, ct, mySeq).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (job.RunSeq != mySeq) { Util.Log("旧一轮引擎的取消收尾已忽略：" + job.FileName); return; }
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
                if (job.RunSeq != mySeq) { Util.Log("旧一轮引擎的失败收尾已忽略：" + job.FileName); return; }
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





        internal void Fail(DownloadJob job, string msg)
        {
                DownloadJobState.Failed(job, null);
            job.Error = msg;
            job.Message = msg;
            Report(job);
        }


        // ---------- 线路探测：尽量在 9 秒内收齐，没返回的先不用 ----------



        // ---------- 单流下载 ----------
        /// <summary>构造下载用的 GET 请求（统一 Accept-Encoding；rangeStart>=0 时带 Range）。</summary>

        /// <summary>单流下载的状态码校验：非 2xx 抛出带中文原因的异常（404/403/429/401）。</summary>


        public static bool CanTrustResume(string savePath, string normalizedUrl) { return DownloadPaths.CanTrustResume(savePath, normalizedUrl); }
        public static string ResumeOrUnique(string path, string normalizedUrl) { return DownloadPaths.ResumeOrUnique(path, normalizedUrl); }
        public static string ComputeSha256(string path) { return DownloadPaths.ComputeSha256(path); }
        public static string UniquePath(string path) { return DownloadPaths.UniquePath(path); }
        static bool CanWrite(string path) { return DownloadPaths.CanWrite(path); }
        static string DeletePartFiles(DownloadJob job) { return DownloadPaths.DeletePartFiles(job); }


        internal static HttpRequestMessage BuildGetRequest(string url, long rangeStart, long rangeEnd) { return DownloadPaths.BuildGetRequest(url, rangeStart, rangeEnd); }
        internal static void EnsureSuccess(HttpResponseMessage resp, string source) { DownloadPaths.EnsureSuccess(resp, source); }
        static long PickChunkSize(long total) { return DownloadPaths.PickChunkSize(total); }

        async Task ChunkedAsync(DownloadJob job, List<Endpoint> eps, long total, long chunk, int conns, CancellationToken ct, int mySeq)
        {
            await _chunked.RunAsync(job, eps, total, chunk, conns, ct, mySeq).ConfigureAwait(false);
        }

        async Task SingleStreamAsync(DownloadJob job, List<Endpoint> eps, CancellationToken ct, int mySeq)
        {
            await _stream.RunAsync(job, eps, ct, mySeq).ConfigureAwait(false);
        }

        internal bool FinalizeFile(DownloadJob job, string partPath, int mySeq)
        {
            try
            {
                // 【P1-10】用户已经把这个任务删掉了（× 按钮），不要再落盘。
                if (job.Cancelled)
                {
                    Util.Log("任务已被用户删除，跳过落盘：" + job.FileName);
                    try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                    return false;
                }
                // 【P0-2】旧一轮引擎的收尾（新引擎已接手）不允许落盘/改状态
                if (job.RunSeq != mySeq)
                {
                    Util.Log("旧一轮引擎的收尾已忽略（任务已被新一轮接手）：" + job.FileName);
                    return false;
                }

                string sha;
                bool wasCancelled;
                job.Finalizing = true;
                try
                {
                    // 【P1-6】SHA256 计算耗时期间用户可能点了删除：落盘前再查一次
                    string err = FileFinalizerService.Finalize(partPath, job.SavePath, job.TotalBytes,
                        job.ExpectedSha256,
                        delegate (string msg) { job.Message = msg; Report(job); },
                        out sha, out wasCancelled,
                        delegate { return job.Cancelled || job.RunSeq != mySeq; });
                    if (!string.IsNullOrEmpty(err))
                    {
                        // 【P2-6】收尾被取消（新一轮接手/用户删除）不是失败，别写 Failed 状态
                        if (wasCancelled)
                        {
                            Util.Log("收尾已取消，不写失败状态：" + job.FileName);
                            return false;
                        }
                        Fail(job, err);
                        return false;
                    }
                }
                finally { job.Finalizing = false; }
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
                return true;
            }
            catch (Exception ex)
            {
                Fail(job, "保存失败：" + ex.Message);
                return false;
            }
        }

        /// <summary>流式计算文件 SHA256（不把整个文件读进内存）</summary>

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


        /// <summary>试探目标路径是否可写（不改动已有文件，只在目录里建一个探针）</summary>


        internal void Report(DownloadJob job)
        {
            Action<DownloadJob> h = OnUpdate;
            if (h != null) { try { h(job); } catch { } }
        }
    }
}
