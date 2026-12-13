using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Web.Script.Serialization;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>P3-6：分片下载（从 DownloadEngine 拆分，行为不变）。</summary>
    /// <summary>【P2-9】4xx（404/403/410）表示资源不可用，重试只会放大请求量。</summary>
    internal sealed class NonRetryableHttpException : Exception
    {
        public readonly int Code;
        public NonRetryableHttpException(int code, string message) : base(message) { Code = code; }
    }

    internal sealed class ChunkedDownloader
    {
        /// <summary>单笔读取的停顿上限：超过就判定这条线路卡死，换线重试。</summary>
        const int ReadStallMs = 20000;

        readonly DownloadEngine _engine;
        public ChunkedDownloader(DownloadEngine engine) { _engine = engine; }

        public async Task RunAsync(DownloadJob job, List<Endpoint> eps, long total, long chunk, int conns, CancellationToken ct, int mySeq)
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
            // 【P2-10】预分配后立刻写一次 sidecar：否则前 8 块内暂停会留下无 .ghdl 的满尺寸 .part，
            // 下次只能当成「无主残片」另起 (2)，断点白丢。
            SaveSidecar(sidecarPath, job, chunk, doneFlags, total);

            int cursor = 0;
            object qlock = new object();
            object eplock = new object();
            int finishedCount = 0;
            int workers = Math.Max(1, Math.Min(conns, blockCount));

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
                        _engine.Report(job);
                        if (finishedCount >= blockCount) break;
                    }
                }
                catch (OperationCanceledException) { }
            });

            EndpointScheduler sched = new EndpointScheduler(eps);
            // 【小优化】prefer 之前被完全忽略（死参数）：先试本块首选的端点，不可用再交给调度器
            Func<int, Endpoint> pick = delegate (int prefer)
            {
                if (prefer >= 0 && prefer < eps.Count)
                {
                    Endpoint pe = eps[prefer];
                    if (pe.Available(Environment.TickCount)) return pe;
                }
                return sched.Pick();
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
                                catch (NonRetryableHttpException nex)
                                {
                                    // 【P1-1】单个端点 404/403 只淘汰这个端点，不能拖垮整单；
                                    // 下一轮 pick 会换到别的端点。
                                    lastEx = nex;
                                    lock (eplock) { ep.Bad = true; ep.Fail++; }
                                    Util.Log("端点 {0} 返回 {1}，标记不可用，换端点", ep.Cand.Source, nex.Code);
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
                _engine.Report(job);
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
                                catch (NonRetryableHttpException nex)
                                {
                                    // 【P1-1】兜底阶段同样只淘汰这个端点，换下一条
                                    Util.Log("兜底阶段端点 {0} 返回 {1}，换端点", e.Cand.Source, nex.Code);
                                    break;
                                }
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
                _engine.Fail(job, "有 " + stillMissing + " 个分块下载失败，已保留断点，可重新开始续传");
                return;
            }
            job.DoneBytes = total;
            _engine.FinalizeFile(job, partPath, mySeq);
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
            using (HttpRequestMessage req = DownloadEngine.BuildGetRequest(c.Url, start, start + len - 1))
            {
                req.Headers.Range = new RangeHeaderValue(start, start + len - 1);
                req.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
                using (HttpResponseMessage resp = await HttpTransport.Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    if (resp.StatusCode == (HttpStatusCode)429)
                        throw new RateLimitException();
                    if (resp.StatusCode == HttpStatusCode.OK && start > 0)
                        throw new Exception("该线路不支持分段");
                    if (resp.StatusCode == HttpStatusCode.NotFound || resp.StatusCode == HttpStatusCode.Forbidden ||
                        resp.StatusCode == HttpStatusCode.Gone)
                        throw new NonRetryableHttpException((int)resp.StatusCode,
                            "HTTP " + (int)resp.StatusCode + "（资源不可用，不再重试）");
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
                                if (ct.IsCancellationRequested) ct.ThrowIfCancellationRequested();

                                int want = (int)Math.Min(buf.Length, len - written);
                                Task<int> readTask = s.ReadAsync(buf, 0, want, ct);

                                // .NET Framework 的网络流不保证响应 CancellationToken：
                                // 连接半死时这笔读会一直挂着，外面 Cancel() 也叫不醒它——
                                // 用户看到的就是「点暂停没反应」，任务永远停在 Downloading。
                                // 所以让读和「停顿看门狗」赛跑：真暂停立刻抛 OCE，
                                // 线路卡住就抛出去换线（响应释放时会把挂着的读一并断掉）。
                                Task doneTask = await Task.WhenAny(readTask, Task.Delay(ReadStallMs, ct)).ConfigureAwait(false);
                                if (doneTask != readTask)
                                {
                                    // 被抛下的读任务稍后会以异常收尾，这里观察掉，别留 UnobservedTaskException
                                    readTask.ContinueWith(delegate (Task t) { Exception ignored = t.Exception; },
                                        TaskContinuationOptions.OnlyOnFaulted);
                                    ct.ThrowIfCancellationRequested();
                                    throw new Exception("线路停顿超过 " + (ReadStallMs / 1000) + " 秒，换线重试");
                                }

                                int n = readTask.Result;
                                if (n <= 0) break;
                                // P3：分块写入统一走 ChunkWriter（偏移 + 写入）
                                ChunkWriterService.WriteAt(fs, start + written, buf, n);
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

        static void SaveSidecar(string path, DownloadJob job, long chunk, bool[] doneFlags, long total)
        {
            try
            {
                Sidecar sc = new Sidecar();
                sc.url = job.NormalizedUrl;
                sc.total = total;
                sc.chunk = chunk;
                for (int i = 0; i < doneFlags.Length; i++) if (doneFlags[i]) sc.done.Add(i);
                SidecarStore.Save(path, sc);
            }
            catch { }
        }

    }
}
