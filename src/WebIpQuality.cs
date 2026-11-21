using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>网页/API 类 IP 的评估结果</summary>
    public sealed class WebIpQuality
    {
        public string Ip = "";
        public string Host = "";
        public int Port = 443;

        public bool Passed;
        public string FailReason = "";

        /// <summary>总分 0~100</summary>
        public double Score;

        // ---- 明细 ----
        /// <summary>TLS 握手完成 → 收到响应首字节的时间（ms）—— 55 分那一项</summary>
        public double TtfbMs;
        /// <summary>TTFB 得分 0~55</summary>
        public double TtfbScore;
        /// <summary>3 轮 TTFB 的极差（ms）—— 20 分那一项</summary>
        public double JitterMs;
        /// <summary>抖动得分 0~20</summary>
        public double JitterScore;
        /// <summary>TCP 建连耗时（ms）—— 15 分那一项</summary>
        public double RttMs;
        /// <summary>RTT 得分 0~15</summary>
        public double RttScore;
        /// <summary>稳定性 0~1（3 轮 TTFB 的最慢/最快）—— 10 分那一项</summary>
        public double Stability;
        /// <summary>丢包得分 0~10</summary>
        public double LossScore;

        public int Rounds;
        public List<string> Notes = new List<string>();

        public override string ToString()
        {
            if (!Passed) return Ip + "  淘汰（" + FailReason + "）";
            return string.Format(
                "{0,-16} 总分 {1,5:0.0}  |  TTFB {2,6:0.0}ms ({3,4:0.0}/55)  抖动 {4,6:0.0}ms ({5,4:0.0}/20)  RTT {6,6:0.0}ms ({7,4:0.0}/15)  丢包 ({8,4:0.0}/10)",
                Ip, Score, TtfbMs, TtfbScore, JitterMs, JitterScore, RttMs, RttScore, LossScore);
        }
    }

    /// <summary>
    /// GitHub **网页 / API 类**域名的 IP 评估器（github.com、api.github.com、gist 等）。
    ///
    /// 和 <see cref="IpQualityEvaluator"/> 的分工：
    ///   - 这套（网页）：关心"页面多久开始出现"——TLS 握手 + TTFB 是核心，
    ///     用轻量 HEAD 请求，不拉正文，流量极小，贴合"打开网页"的真实体验。
    ///   - 另一套（下载）：关心"实际能跑多快"——下载 512KB 测吞吐。
    ///
    /// 两套的权重完全不同，混用会选错：
    ///   一个 TTFB 极快但带宽 20KB/s 的节点，适合打开网页，不适合下大文件；
    ///   反之一个首包慢但带宽高的节点，适合下载，打开网页会顿。
    ///
    /// 打分权重（总分 100）：
    ///   TLS+TTFB  55   —— 网页"点开就知道有没有"的核心指标
    ///   抖动       20   —— 波动大 = 网页时快时慢
    ///   TCP RTT    15   —— 辅助参考
    ///   丢包       10   —— 卡顿 / 元素加载不全
    /// </summary>
    public static class WebIpQualityEvaluator
    {
        // ---------------------------------------------------------------- 调参常量

        /// <summary>TTFB 满分门槛（ms）：低于它给满 55 分</summary>
        public const double TtfbFullScoreMs = 300;

        /// <summary>TTFB 归零门槛（ms）：高于它给 0 分</summary>
        public const double TtfbZeroScoreMs = 3000;

        /// <summary>抖动满分门槛（ms）：3 轮 TTFB 极差小于它给满 20 分</summary>
        public const double JitterFullScoreMs = 30;

        /// <summary>抖动归零门槛（ms）</summary>
        public const double JitterZeroScoreMs = 800;

        /// <summary>RTT 满分门槛（ms）</summary>
        public const double RttFullScoreMs = 40;

        /// <summary>RTT 归零门槛（ms）</summary>
        public const double RttZeroScoreMs = 800;

        // ---------------------------------------------------------------- 对外入口

        /// <summary>
        /// 评估单个 IP（网页/API 场景）。
        /// </summary>
        /// <param name="ip">候选 IP</param>
        /// <param name="host">目标域名（SNI、证书校验、Host 头）</param>
        /// <param name="probePath">HEAD 请求路径，默认 "/"</param>
        /// <param name="rounds">采样轮数，默认 3</param>
        /// <param name="roundTimeoutMs">单轮超时</param>
        public static async Task<WebIpQuality> EvaluateAsync(
            string ip, string host, string probePath = "/",
            int rounds = 3, int roundTimeoutMs = 8000, CancellationToken ct = default(CancellationToken))
        {
            WebIpQuality q = new WebIpQuality();
            q.Ip = ip;
            q.Host = host;

            List<double> ttfb = new List<double>();
            List<double> rtt = new List<double>();

            for (int round = 0; round < rounds; round++)
            {
                if (ct.IsCancellationRequested) { q.FailReason = "已取消"; return q; }

                RoundResult rr = await RunOneRoundAsync(ip, host, probePath, roundTimeoutMs, ct)
                    .ConfigureAwait(false);

                if (!rr.Ok)
                {
                    // 硬性规则：3 轮里任何一轮失败（超时 / 403 / 证书错误）整体淘汰
                    IpHealthTracker.ReportFailure(ip, rr.Error);
                    q.Passed = false;
                    q.FailReason = "第 " + (round + 1) + " 轮失败：" + rr.Error;
                    return q;
                }
                ttfb.Add(rr.TtfbMs);
                rtt.Add(rr.RttMs);
                q.Rounds++;
            }

            if (q.Rounds == 0) { q.FailReason = "没有完成任何有效轮次"; return q; }

            q.Passed = true;
            q.TtfbMs = ttfb.Average();
            q.RttMs = rtt.Average();
            q.JitterMs = ttfb.Max() - ttfb.Min();

            // 稳定性：3 轮 TTFB 的"最慢 / 最快"。
            // 真实丢包会让某一轮 TTFB 突然翻几倍，比值立刻变差。
            double fastest = ttfb.Min();
            double slowest = ttfb.Max();
            q.Stability = fastest > 0 ? Math.Max(0, Math.Min(1, fastest / slowest)) : 0;

            q.TtfbScore = ScoreTtfb(q.TtfbMs);
            q.JitterScore = ScoreJitter(q.JitterMs);
            q.RttScore = ScoreRtt(q.RttMs);
            q.LossScore = ScoreLoss(q.Stability);
            q.Score = q.TtfbScore + q.JitterScore + q.RttScore + q.LossScore;

            // T-4：记录到健康档案（分数明显下滑的 IP 后续会被排到后面）
            IpHealthTracker.ReportSuccess(q.Ip, q.Score, -1);
            IpHealthTracker.Remember(host, q.Ip, q.Score);

            q.Notes.Add(string.Format("TLS+TTFB {0:0.0} ms（{1:0.0}/55）", q.TtfbMs, q.TtfbScore));
            q.Notes.Add(string.Format("抖动 {0:0.0} ms（{1:0.0}/20）", q.JitterMs, q.JitterScore));
            q.Notes.Add(string.Format("TCP RTT {0:0.0} ms（{1:0.0}/15）", q.RttMs, q.RttScore));
            q.Notes.Add(string.Format("稳定性 {0:0.00}（丢包 {1:0.0}/10）", q.Stability, q.LossScore));
            return q;
        }

        /// <summary>批量评估，按总分降序；淘汰的排最后。</summary>
        public static async Task<List<WebIpQuality>> EvaluateManyAsync(
            string host, IEnumerable<string> ips, string probePath = "/",
            int rounds = 3, int roundTimeoutMs = 8000, int maxParallel = 6,
            CancellationToken ct = default(CancellationToken))
        {
            List<string> list = ips.Distinct().ToList();
            if (list.Count == 0) return new List<WebIpQuality>();

            SemaphoreSlim gate = new SemaphoreSlim(Math.Max(1, maxParallel));
            List<Task<WebIpQuality>> tasks = new List<Task<WebIpQuality>>();
            foreach (string ip in list)
            {
                string captured = ip;
                tasks.Add(Task.Run(async delegate
                {
                    await gate.WaitAsync(ct).ConfigureAwait(false);
                    try
                    {
                        return await EvaluateAsync(captured, host, probePath, rounds, roundTimeoutMs, ct)
                                     .ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        WebIpQuality bad = new WebIpQuality();
                        bad.Ip = captured;
                        bad.Host = host;
                        bad.FailReason = "评估异常：" + ex.Message;
                        return bad;
                    }
                    finally { gate.Release(); }
                }, ct));
            }

            WebIpQuality[] all;
            try { all = await Task.WhenAll(tasks).ConfigureAwait(false); }
            catch (OperationCanceledException) { return new List<WebIpQuality>(); }

            List<WebIpQuality> passed = all.Where(x => x != null && x.Passed)
                                           .OrderByDescending(x => x.Score).ToList();
            passed.AddRange(all.Where(x => x == null || !x.Passed));
            return passed;
        }

        // ---------------------------------------------------------------- 单轮

        sealed class RoundResult
        {
            public bool Ok;
            public string Error = "";
            public double RttMs;
            public double TtfbMs;
        }

        /// <summary>
        /// 跑一轮：TCP 建连 → TLS 握手 → HEAD 请求 → 等响应首字节。
        ///
        /// 为什么用 HEAD：
        ///   网页访问真正影响体感的是"多久开始有东西"，正文再多也是浏览器并行去拉。
        ///   HEAD 只走完 HTTP 请求链路，不传正文，流量几十字节，测 3 轮也几乎无感。
        /// </summary>
        static async Task<RoundResult> RunOneRoundAsync(
            string ip, string host, string probePath, int timeoutMs, CancellationToken ct)
        {
            RoundResult r = new RoundResult();
            TcpClient client = new TcpClient();
            try
            {
                client.NoDelay = true;

                // ---- 1. TCP 建连（记录 RTT）----
                Stopwatch sw = Stopwatch.StartNew();
                Task connect = client.ConnectAsync(ip, 443);
                Task cdone = await Task.WhenAny(connect, Task.Delay(timeoutMs, ct)).ConfigureAwait(false);
                if (cdone != connect || !client.Connected) { r.Error = "TCP 连接超时"; return r; }
                r.RttMs = sw.Elapsed.TotalMilliseconds;

                // ---- 2. TLS 握手（证书必须完全有效，逻辑见 IpProbe.CreateVerifiedSsl）----
                using (SslStream ssl = IpProbe.CreateVerifiedSsl(client.GetStream()))
                {
                    Task auth = ssl.AuthenticateAsClientAsync(host, null, SslProtocols.Tls12 | (SslProtocols)12288, false);
                    Task adone = await Task.WhenAny(auth, Task.Delay(timeoutMs, ct)).ConfigureAwait(false);
                    if (adone != auth) { r.Error = "TLS 握手超时"; return r; }
                    try { await auth.ConfigureAwait(false); }
                    catch (Exception ex) { r.Error = "TLS 握手失败：" + ex.Message; return r; }
                    if (!ssl.IsAuthenticated) { r.Error = "TLS 未认证"; return r; }

                    // ---- 3. HEAD 请求 ----
                    // 从"握手完成"开始计时，到"收到响应第一个字节"为止，这就是 TTFB。
                    Stopwatch ttfbSw = Stopwatch.StartNew();
                    string req =
                        "HEAD " + probePath + " HTTP/1.1\r\n" +
                        "Host: " + host + "\r\n" +
                        "User-Agent: GitHubBooster-Web/1.0\r\n" +
                        "Accept: text/html,application/json;q=0.9,*/*;q=0.8\r\n" +
                        "Accept-Encoding: identity\r\n" +
                        "Connection: close\r\n\r\n";
                    byte[] rb = Encoding.ASCII.GetBytes(req);
                    await ssl.WriteAsync(rb, 0, rb.Length, ct).ConfigureAwait(false);

                    byte[] buf = new byte[1024];
                    Task<int> read = ssl.ReadAsync(buf, 0, buf.Length, ct);
                    Task rdone = await Task.WhenAny(read, Task.Delay(timeoutMs, ct)).ConfigureAwait(false);
                    if (rdone != read) { r.Error = "等待响应首字节超时"; return r; }
                    int n = read.Result;
                    ttfbSw.Stop();
                    if (n <= 0) { r.Error = "连接被关闭（无响应）"; return r; }

                    int status = IpProbe.ParseStatusCode(Encoding.ASCII.GetString(buf, 0, n));

                    // 【P1-12】404 不能判死。
                    //
                    // hosts 优选时我们并不知道每个域名的真实资源路径，
                    // 拿 "/" 去探 raw.githubusercontent.com / githubassets 这类域名
                    // 必然 404 —— 但节点本身是好的（TCP 通、TLS 通、证书匹配）。
                    //
                    // 之前把 404 当失败，导致这些域名所有 IP 分数都是 0，
                    // "沿用现有 IP" 永远不成立，于是每 5 分钟就全量重测一遍。
                    //
                    // 现在：只有 403（明确拒绝服务）和 5xx（服务端错误）判失败；
                    // 4xx 里的 404 视为"节点可用、路径不存在"，正常给分。
                    if (status == 403) { r.Error = "HTTP 403（节点拒绝）"; return r; }
                    if (status >= 500) { r.Error = "HTTP " + status; return r; }
                    if (status <= 0) { r.Error = "响应不是合法 HTTP"; return r; }

                    r.TtfbMs = ttfbSw.Elapsed.TotalMilliseconds;
                    r.Ok = true;
                    return r;
                }
            }
            catch (OperationCanceledException) { r.Error = "已取消"; return r; }
            catch (Exception ex) { r.Error = ex.Message; return r; }
            finally { try { client.Close(); } catch { } }
        }

        // ---------------------------------------------------------------- 打分

        /// <summary>TTFB：55 分。300ms 内满分，3000ms 归零，中间线性。</summary>
        static double ScoreTtfb(double ms)
        {
            if (ms <= TtfbFullScoreMs) return 55;
            if (ms >= TtfbZeroScoreMs) return 0;
            double t = (TtfbZeroScoreMs - ms) / (TtfbZeroScoreMs - TtfbFullScoreMs);
            return 55.0 * t;
        }

        /// <summary>抖动：20 分。3 轮 TTFB 极差 30ms 内满分，800ms 归零。</summary>
        static double ScoreJitter(double ms)
        {
            if (ms <= JitterFullScoreMs) return 20;
            if (ms >= JitterZeroScoreMs) return 0;
            double t = (JitterZeroScoreMs - ms) / (JitterZeroScoreMs - JitterFullScoreMs);
            return 20.0 * t;
        }

        /// <summary>RTT：15 分。40ms 内满分，800ms 归零。</summary>
        static double ScoreRtt(double ms)
        {
            if (ms <= RttFullScoreMs) return 15;
            if (ms >= RttZeroScoreMs) return 0;
            double t = (RttZeroScoreMs - ms) / (RttZeroScoreMs - RttFullScoreMs);
            return 15.0 * t;
        }

        /// <summary>丢包：10 分。用 3 轮 TTFB 的稳定性近似——某轮突然翻倍说明丢了包在重传。</summary>
        static double ScoreLoss(double stability)
        {
            if (stability <= 0) return 0;
            return 10.0 * Math.Min(1.0, stability);
        }
    }
}
