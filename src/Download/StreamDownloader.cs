using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>P3-6：单流下载（从 DownloadEngine 拆分，行为不变）。</summary>
    internal sealed class StreamDownloader
    {
        readonly DownloadEngine _engine;
        public StreamDownloader(DownloadEngine engine) { _engine = engine; }

        public async Task RunAsync(DownloadJob job, List<Endpoint> eps, CancellationToken ct, int mySeq)
        {
            string partPath = job.SavePath + ".part";
            List<string> errs = new List<string>();
            foreach (Endpoint e in eps)
            {
                long resumeFrom = 0;
                try
                {
                    // 续传前必须确认断点可信（.ghdl 存在、URL 一致，且必须是「单流」断点）。
                    //
                    // 分片下载会把 .part 预分配成总长度（EnsureFileSize），所以分片残留的
                    // .part 长度 = 文件总长。若单流把它当续传起点，就会从 EOF 开始请求，
                    // 轻则白跑一趟，重则拼出一个「长度正确、内容全空」的假成品。
                    // 分片断点只允许分片自己（按 done 列表）续传，单流必须从头来。
                    if (File.Exists(partPath))
                    {
                        Sidecar sc = SidecarStore.Load(job.SavePath + ".ghdl");
                        bool trusted = sc != null && sc.chunk == -1 &&
                                       string.Equals(sc.url, job.NormalizedUrl, StringComparison.OrdinalIgnoreCase);
                        if (trusted) resumeFrom = new FileInfo(partPath).Length;
                        else Util.Log("单流：.part 残片不可信（不是单流断点或 URL 不符），从头下载");
                    }

                    using (HttpRequestMessage req = DownloadEngine.BuildGetRequest(e.Cand.Url, resumeFrom > 0 ? resumeFrom : -1, -1))
                    {
                        using (HttpResponseMessage resp = await HttpTransport.Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            DownloadEngine.EnsureSuccess(resp, e.Cand.Source);

                            // 【P4 修复】单流也要校验 Content-Range 起点：
                            // 有些镜像返回 206 但起点不对，写入会得到"长度对、内容错"的文件。
                            System.Net.Http.Headers.ContentRangeHeaderValue cr = resp.Content.Headers.ContentRange;
                            if (resp.StatusCode == HttpStatusCode.PartialContent)
                            {
                                if (cr != null && cr.HasRange &&
                                    (!cr.From.HasValue || cr.From.Value != resumeFrom))
                                {
                                    throw new Exception("Content-Range 起点不符（期望 " + resumeFrom +
                                        "，实际 " + (cr.From.HasValue ? cr.From.Value.ToString() : "无") + "）");
                                }
                            }
                            if (job.TotalBytes <= 0)
                            {
                                // 【P2-7】206 的 Content-Length 是「总长 − 已下」，不是总长；
                                // 只有 Content-Range.Length 才是文件总长。用错会导致大小校验永远失败。
                                if (resp.StatusCode == HttpStatusCode.PartialContent && cr != null && cr.Length.HasValue)
                                    job.TotalBytes = cr.Length.Value;
                                else if (resp.Content.Headers.ContentLength.HasValue)
                                    job.TotalBytes = resp.Content.Headers.ContentLength.Value;
                            }
                            job.PrimarySource = e.Cand.Source;
                            job.Message = string.IsNullOrEmpty(job.Warning) ? "单线下载（" + e.Cand.Source + "）" : job.Warning;
                            FileMode mode = resumeFrom > 0 && resp.StatusCode == HttpStatusCode.PartialContent
                                ? FileMode.Append : FileMode.Create;
                            if (mode == FileMode.Create) { resumeFrom = 0; job.DoneBytes = 0; }
                            else { job.DoneBytes = resumeFrom; }
                            if (job.TotalBytes > 0) job.Progress = Math.Min(1.0, (double)job.DoneBytes / job.TotalBytes);
                            DownloadJobState.Downloading(job, null);

                            // 【P1-04】单流也写 .ghdl，否则暂停/继续时断点不可信，
                            // ResumeOrUnique 会另起一个 (2).part，文件越堆越多。
                            string sidecarPath = job.SavePath + ".ghdl";

                            using (Stream s = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            // FileShare 必须是 ReadWrite：如果同一个文件还有别的任务/句柄在用，
                            // 用 FileShare.Read 会直接抛"对路径的访问被拒绝"。
                            using (FileStream fs = new FileStream(partPath, mode, FileAccess.Write, FileShare.ReadWrite, 1 << 20))
                            {
                                // 【P2-7】先打开/截断成功再写 sidecar：否则 sidecar 会指向一个
                                // 没截断的满尺寸 .part，下次从 EOF 续传得到全零文件。
                                DownloadEngine.SaveStreamSidecar(sidecarPath, job.NormalizedUrl, job.TotalBytes, job.DoneBytes);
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
                                        // 被抛下的读任务稍后会以异常收尾，这里观察掉
                                        readTask.ContinueWith(delegate (Task t) { Exception ignored = t.Exception; },
                                            TaskContinuationOptions.OnlyOnFaulted);
                                        // 暂停优先：网络流不响应 token 时，取消会让这里先醒过来，
                                        // 别把它当成坏线路再换一条（白丢线路，还报个误导性的超时）
                                        if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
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
                                        DownloadEngine.SaveStreamSidecar(sidecarPath, job.NormalizedUrl, job.TotalBytes, job.DoneBytes);
                                        _engine.Report(job);
                                    }
                                }
                                fs.Flush();
                            }
                        }
                    }
                    bool finalized = _engine.FinalizeFile(job, partPath, mySeq);
                    // 【中等-2】收尾失败（大小/SHA/保存）不能把镜像记成健康
                    DownloadFeedback.MarkMirror(e.Cand.Source, finalized);
                    if (!finalized) return;
                    return;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    errs.Add(e.Cand.Source + " → " + ex.Message);
                    Util.Log("单流下载失败 {0}: {1}", e.Cand.Source, ex.Message);
                    DownloadFeedback.MarkMirror(e.Cand.Source, false);
                }
            }
            _engine.Fail(job, "下载失败：" + DownloadFeedback.SummarizeFailures(errs));
        }
    }
}
