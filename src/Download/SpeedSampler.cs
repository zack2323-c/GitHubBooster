using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>
    /// 两段式轻量测速：探测只测延迟（1 字节 Range），这里对排名前 2 的线路各拉 64/128KB
    /// 样本测真实吞吐，再决定主线路。
    ///
    /// 约束：
    ///   - 只有 DownloadMode.Auto 才调用（分摊模式所有线路都在用）；
    ///   - eps.Count >= 2 且（total >= 4MB 或 total < 0）才采样；
    ///   - 800ms 总预算，采样失败/超时都不影响下载；
    ///   - 采样字节不计入 job.DoneBytes。
    /// </summary>
    internal static class SpeedSampler
    {
        const int TopN = 2;
        const int BudgetMs = 800;
        const long MinTotal = 4L * 1024 * 1024;
        const int MinValid = 16 * 1024;

        /// <summary>采样前 2 条线路并（必要时）交换主/副顺序。</summary>
        public static async Task SampleTopAsync(List<Endpoint> eps, long total, CancellationToken ct)
        {
            if (eps == null || eps.Count < 2) return;
            if (total == 0 || (total > 0 && total < MinTotal)) return;
            if (ct.IsCancellationRequested) return;

            int bytes = total >= 8L * 1024 * 1024 ? 128 * 1024 : 64 * 1024;
            int n = Math.Min(TopN, eps.Count);

            try
            {
                using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cts.CancelAfter(BudgetMs);
                    Task[] tasks = new Task[n];
                    for (int i = 0; i < n; i++) tasks[i] = SampleOneAsync(eps[i], bytes, cts.Token);
                    await Task.WhenAll(tasks).ConfigureAwait(false);
                }
            }
            catch { }

            if (ct.IsCancellationRequested) return;

            Endpoint a = eps[0], b = eps[1];
            bool swap = false;
            if (a.Cand.IsMirror != b.Cand.IsMirror)
            {
                // Auto 已经按镜像优先排序；测速只用于同一条线路类别内部比较。
                // 即使直连样本更快，也不能把镜像主线路换掉——直连保留为兜底。
                swap = !a.Cand.IsMirror && b.Cand.IsMirror;
                if (!swap)
                    Util.Log("测速结果：保持镜像优先（{0}）；直连 {1} 仅作兜底",
                        a.Cand.Source, b.Cand.Source);
            }
            else
            {
                if (b.SampleBps > 0 && a.SampleBps <= 0) swap = true;
                else if (a.SampleBps > 0 && b.SampleBps > 0) swap = b.SampleBps > a.SampleBps;
            }

            if (swap) { eps[0] = b; eps[1] = a; }

            Util.Log("测速结果：{0}（{1:0.0} MB/s）优先；{2}（{3:0.0} MB/s）",
                eps[0].Cand.Source, eps[0].SampleBps / 1048576.0,
                eps[1].Cand.Source, eps[1].SampleBps / 1048576.0);
        }

        static async Task SampleOneAsync(Endpoint e, int bytes, CancellationToken ct)
        {
            int read = 0;
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, e.Cand.Url))
                {
                    req.Headers.Range = new RangeHeaderValue(0, bytes - 1);
                    req.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
                    using (HttpResponseMessage resp = await HttpTransport.Client.SendAsync(
                        req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                    {
                        if (!resp.IsSuccessStatusCode) return;
                        using (Stream s = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        {
                            byte[] buf = new byte[16 * 1024];
                            while (read < bytes)
                            {
                                int want = Math.Min(buf.Length, bytes - read);
                                int got = await s.ReadAsync(buf, 0, want, ct).ConfigureAwait(false);
                                if (got <= 0) break;
                                read += got;
                            }
                        }
                    }
                }
            }
            catch { }
            finally
            {
                sw.Stop();
                e.SampleBytes = read;
                if (read >= MinValid)
                    e.SampleBps = read * 1000.0 / Math.Max(1, sw.ElapsedMilliseconds);
                Util.Log("测速 {0}：{1}KB/{2}ms → {3:0.0} MB/s",
                    e.Cand.Source, read / 1024.0, sw.ElapsedMilliseconds, e.SampleBps / 1048576.0);
            }
        }
    }
}
