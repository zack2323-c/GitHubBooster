using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>
    /// P3：线路探测服务——把「多线路并行探测 + 限时收齐」从 DownloadEngine 拆出。
    /// 默认实现用 HttpEngine.ProbeAsync；测试可注入预设结果。
    /// </summary>
    public interface IProbeService
    {
        /// <summary>探测单条线路（含超时与异常兜底）。</summary>
        Task<ProbeResult> ProbeAsync(string url, bool isMirror, CancellationToken ct);

        /// <summary>并行探测一组候选线路，限时收齐；未完成的按「超时」占位。</summary>
        Task<ProbeResult[]> ProbeAllBounded(List<Candidate> cands, int firstWaitMs, int hardMs, CancellationToken ct);
    }

    public sealed class HttpProbeService : IProbeService
    {
        public static readonly HttpProbeService Instance = new HttpProbeService();

        public async Task<ProbeResult> ProbeAsync(string url, bool isMirror, CancellationToken ct)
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

        public async Task<ProbeResult[]> ProbeAllBounded(List<Candidate> cands, int firstWaitMs, int hardMs, CancellationToken ct)
        {
            List<Task<ProbeResult>> tasks = new List<Task<ProbeResult>>();
            foreach (Candidate c in cands) tasks.Add(ProbeAsync(c.Url, c.IsMirror, ct));
            Task all = Task.WhenAll(tasks);

            // 【P2-3】每 150ms 轮询一次：有 3 条可用就立即继续，不用等满 firstWait。
            int firstWait = firstWaitMs > 0 ? firstWaitMs : 2500;
            int waited = 0;
            while (!all.IsCompleted && CountOk(tasks) < 3 && waited < firstWait)
            {
                await Task.Delay(150, ct).ConfigureAwait(false);
                waited += 150;
            }
            int okCount = CountOk(tasks);
            if (okCount >= 3)
                await Task.WhenAny(all, Task.Delay(500, ct)).ConfigureAwait(false);
            else if (okCount >= 1)
                await Task.WhenAny(all, Task.Delay(Math.Max(0, 1200 - waited), ct)).ConfigureAwait(false);
            else
            {
                int remain = hardMs - waited;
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

        public static int CountOk(List<Task<ProbeResult>> tasks)
        {
            int n = 0;
            foreach (Task<ProbeResult> t in tasks)
                // 【P3】只看 Ok：全是 chunked（len=-1）的镜像也要能凑够「3 条可用」提前继续，
                // 错误页由后面的 BuildEndpointsEx 把关。
                if (t.Status == TaskStatus.RanToCompletion && t.Result != null && t.Result.Ok) n++;
            return n;
        }
    }

    /// <summary>探测入口：默认 HTTP 实现，测试可替换。</summary>
    public static class ProbeService
    {
        static IProbeService _current = HttpProbeService.Instance;

        public static IProbeService Current
        {
            get { return _current; }
            set { _current = value ?? HttpProbeService.Instance; }
        }

        public static Task<ProbeResult> ProbeAsync(string url, bool isMirror, CancellationToken ct)
        {
            return _current.ProbeAsync(url, isMirror, ct);
        }

        public static Task<ProbeResult[]> ProbeAllBounded(List<Candidate> cands, int firstWaitMs, int hardMs, CancellationToken ct)
        {
            return _current.ProbeAllBounded(cands, firstWaitMs, hardMs, ct);
        }

        public static void ResetToDefault() { _current = HttpProbeService.Instance; }
    }
}
