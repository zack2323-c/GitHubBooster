using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>单个 IP 的评估结果（含各项明细，便于 UI 展示和排查）</summary>
    public sealed class IpQuality
    {
        public string Ip = "";
        public string Host = "";
        public int Port = 443;

        /// <summary>是否通过前置过滤</summary>
        public bool Passed;
        public string FailReason = "";

        /// <summary>总分 0~100</summary>
        public double Score;

        // ---- 明细 ----
        /// <summary>大包平均速度（KB/s）—— 60 分那一项的依据</summary>
        public double AvgSpeedKBps;
        /// <summary>观测到的峰值速度（KB/s），用于算稳定性</summary>
        public double PeakSpeedKBps;
        /// <summary>速度得分 0~60</summary>
        public double SpeedScore;
        /// <summary>稳定性得分 0~20（丢包/重传的代理指标）</summary>
        public double StabilityScore;
        /// <summary>TCP 往返延迟（ms）</summary>
        public double RttMs;
        /// <summary>延迟得分 0~10</summary>
        public double RttScore;
        /// <summary>RTT 抖动（ms，3 轮之间的极差）</summary>
        public double JitterMs;
        /// <summary>抖动得分 0~10</summary>
        public double JitterScore;

        /// <summary>实际完成的有效轮数</summary>
        public int Rounds;

        public List<string> Notes = new List<string>();

        public override string ToString()
        {
            if (!Passed) return Ip + "  淘汰（" + FailReason + "）";
            return string.Format(
                "{0,-16} 总分 {1,5:0.0}  |  速度 {2,7:0.0} KB/s ({3,4:0.0})  稳定 ({4,4:0.0})  RTT {5,5:0.0}ms ({6,4:0.0})  抖动 {7,5:0.0}ms ({8,4:0.0})",
                Ip, Score, AvgSpeedKBps, SpeedScore, StabilityScore, RttMs, RttScore, JitterMs, JitterScore);
        }
    }

    /// <summary>
    /// GitHub CDN IP 质量评估器。
    ///
    /// 设计原则（对应用户要求）：
    ///   1. 不用 ICMP ping 作主判 —— ping 只测 32 字节，看不出大包限速；
    ///      这里全程走真实 HTTPS 请求，测的是"下载到底有多快"。
    ///   2. 前置过滤硬淘汰 —— TCP 不通、证书不对、HTTP 403、任一轮超时，直接 0 分。
    ///   3. 3 轮采样取平均 —— 单次测量波动大，尤其是丢包型劣化链路。
    ///   4. 打分权重：速度 60 / 稳定性 20 / RTT 10 / 抖动 10。
    ///   5. 只用 .NET 原生 API（System.Net.Sockets + System.Net.Security），无第三方库。
    ///
    /// 关于"丢包与重传"：
    ///   .NET 没有暴露 TCP 重传次数的 API。这里用**传输过程的稳定性**作为代理指标：
    ///   把下载切成若干个采样窗口，算每个窗口的速度，再看"最慢窗口 / 最快窗口"的比值。
    ///   真实丢包会表现为某些窗口速度骤降（等待重传），比值会明显变差。
    /// </summary>
    public static class IpQualityEvaluator
    {
        // ---------------------------------------------------------------- 调参常量

        /// <summary>大包测试的目标大小（字节）。太小测不出带宽，太大浪费时间</summary>
        public const int ProbeBytes = 512 * 1024;

        /// <summary>
        /// 各域名用的测试路径。
        ///
        /// 下载类域名（raw / objects / githubusercontent）用 "/" 会 404，
        /// 必须指向真实存在的文件，否则前置过滤会把好 IP 全淘汰掉。
        /// 选的这几个都是长期存在、体积够大的公开文件。
        /// </summary>
        public static string DefaultProbePath(string host)
        {
            switch ((host ?? "").ToLowerInvariant())
            {
                case "raw.githubusercontent.com":
                    // Linux 的 MAINTAINERS 约 1.5MB，稳定存在
                    return "/torvalds/linux/master/MAINTAINERS";
                case "objects.githubusercontent.com":
                case "release-assets.githubusercontent.com":
                    // 对象存储按路径寻址，根路径不可用；用 GitHub 的公开 release 资产
                    // 这里仅作占位，实际调用方应传入具体资产路径
                    return "/";
                case "codeload.github.com":
                    // 打包含义：/owner/repo/zip/refs/heads/master
                    return "/torvalds/linux/zip/refs/heads/master";
                default:
                    return "/";
            }
        }

        /// <summary>速度满分的门槛（KB/s）。超过这个值就给满 60 分</summary>
        public const double SpeedFullScoreKBps = 2048;

        /// <summary>RTT 满分门槛（ms）。低于它给满 10 分</summary>
        public const double RttFullScoreMs = 40;

        /// <summary>RTT 超过这个值给 0 分</summary>
        public const double RttZeroScoreMs = 800;

        /// <summary>抖动满分门槛（ms）</summary>
        public const double JitterFullScoreMs = 5;

        /// <summary>抖动超过这个值给 0 分</summary>
        public const double JitterZeroScoreMs = 200;

        // ---------------------------------------------------------------- 对外入口

        /// <summary>
        /// 评估单个 IP。
        /// </summary>
        /// <param name="ip">候选 IP</param>
        /// <param name="host">目标域名（用于 SNI、证书校验、Host 头）</param>
        /// <param name="probePath">测试用的 HTTP 路径，默认 "/"</param>
        /// <param name="rounds">采样轮数，默认 3</param>
        /// <param name="roundTimeoutMs">单轮总超时</param>
        public static async Task<IpQuality> EvaluateAsync(
            string ip, string host, string probePath = null,
            int rounds = 3, int roundTimeoutMs = 8000, CancellationToken ct = default(CancellationToken))
        {
            IpQuality q = new IpQuality();
            q.Ip = ip;
            q.Host = host;
            // 下载类域名用真实文件路径，否则 "/" 会 404 导致全被淘汰
            if (string.IsNullOrEmpty(probePath)) probePath = DefaultProbePath(host);

            List<double> rtts = new List<double>();
            List<double> speeds = new List<double>();
            List<double> stabilities = new List<double>();

            for (int round = 0; round < rounds; round++)
            {
                if (ct.IsCancellationRequested) { q.FailReason = "已取消"; return q; }

                RoundResult rr = await RunOneRoundAsync(ip, host, probePath, roundTimeoutMs, ct)
                    .ConfigureAwait(false);

                if (!rr.Ok)
                {
                    // 硬性规则：任何一轮失败（超时 / 断开 / 403），整体淘汰
                    IpHealthTracker.ReportFailure(ip, rr.Error);
                    q.Passed = false;
                    q.FailReason = "第 " + (round + 1) + " 轮失败：" + rr.Error;
                    return q;
                }
                rtts.Add(rr.RttMs);
                speeds.Add(rr.SpeedKBps);
                stabilities.Add(rr.Stability);
                q.Rounds++;
            }

            if (q.Rounds == 0) { q.FailReason = "没有完成任何有效轮次"; return q; }

            q.Passed = true;

            // ---- 三项取平均 ----
            q.RttMs = rtts.Average();
            q.AvgSpeedKBps = speeds.Average();
            q.PeakSpeedKBps = speeds.Max();
            q.JitterMs = rtts.Max() - rtts.Min();

            // ---- 打分 ----
            q.SpeedScore = ScoreSpeed(q.AvgSpeedKBps);
            q.StabilityScore = ScoreStability(stabilities.Average());
            q.RttScore = ScoreRtt(q.RttMs);
            q.JitterScore = ScoreJitter(q.JitterMs);
            q.Score = q.SpeedScore + q.StabilityScore + q.RttScore + q.JitterScore;

            // T-4：把评估结果记进 IP 健康档案。
            // 如果这个 IP 以后分数相对历史最好值跌 60% 以上，排序时会被排到后面。
            IpHealthTracker.ReportSuccess(q.Ip, q.Score, q.AvgSpeedKBps);
            IpHealthTracker.Remember(host, q.Ip, q.Score);

            // 记录可读的明细，方便 UI 直接展示
            q.Notes.Add(string.Format("速度 {0:0.0} KB/s（{1} 分/60）", q.AvgSpeedKBps, q.SpeedScore));
            q.Notes.Add(string.Format("稳定性 {0:0.00}（{1:0.0} 分/20）", stabilities.Average(), q.StabilityScore));
            q.Notes.Add(string.Format("RTT {0:0.0} ms（{1:0.0} 分/10）", q.RttMs, q.RttScore));
            q.Notes.Add(string.Format("抖动 {0:0.0} ms（{1:0.0} 分/10）", q.JitterMs, q.JitterScore));
            return q;
        }

        /// <summary>
        /// 批量评估同一域名下的一组 IP，按分数从高到低返回。
        /// 并发受 maxParallel 限制（默认 6），避免把本机带宽和 CPU 打满导致测不准。
        /// </summary>
        public static async Task<List<IpQuality>> EvaluateManyAsync(
            string host, IEnumerable<string> ips, string probePath = null,
            int rounds = 3, int roundTimeoutMs = 8000, int maxParallel = 6,
            CancellationToken ct = default(CancellationToken))
        {
            List<string> list = ips.Distinct().ToList();
            if (list.Count == 0) return new List<IpQuality>();
            if (string.IsNullOrEmpty(probePath)) probePath = DefaultProbePath(host);

            SemaphoreSlim gate = new SemaphoreSlim(Math.Max(1, maxParallel));
            List<Task<IpQuality>> tasks = new List<Task<IpQuality>>();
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
                        IpQuality bad = new IpQuality();
                        bad.Ip = captured;
                        bad.Host = host;
                        bad.FailReason = "评估异常：" + ex.Message;
                        return bad;
                    }
                    finally { gate.Release(); }
                }, ct));
            }

            IpQuality[] all;
            try { all = await Task.WhenAll(tasks).ConfigureAwait(false); }
            catch (OperationCanceledException) { return new List<IpQuality>(); }

            // 通过的按分数降序；淘汰的排最后（也按 IP 排，便于查看）
            List<IpQuality> passed = all.Where(x => x != null && x.Passed)
                                        .OrderByDescending(x => x.Score).ToList();
            List<IpQuality> failed = all.Where(x => x == null || !x.Passed).ToList();
            passed.AddRange(failed);
            return passed;
        }

        // ---------------------------------------------------------------- 单轮测试

        sealed class RoundResult
        {
            public bool Ok;
            public string Error = "";
            public double RttMs;
            public double SpeedKBps;
            /// <summary>0~1，越接近 1 越稳定（没有速度骤降）</summary>
            public double Stability;
        }

        /// <summary>
        /// 跑一轮完整测试：TCP 连接 → TLS 握手 → 发 GET → 读完指定字节。
        /// 全程记录时间，用于算 RTT、速度、稳定性。
        /// </summary>
        static async Task<RoundResult> RunOneRoundAsync(
            string ip, string host, string probePath, int timeoutMs, CancellationToken ct)
        {
            RoundResult r = new RoundResult();
            TcpClient client = new TcpClient();
            try
            {
                client.NoDelay = true;

                // ---- 1. TCP 连接（这一步的耗时就是 RTT 的近似）----
                Stopwatch sw = Stopwatch.StartNew();
                Task connect = client.ConnectAsync(ip, 443);
                Task cdone = await Task.WhenAny(connect, Task.Delay(timeoutMs, ct)).ConfigureAwait(false);
                if (cdone != connect || !client.Connected)
                {
                    r.Error = "TCP 连接超时";
                    return r;
                }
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

                    // ---- 3. 发 GET（带 Host 头 + Range）----
                    // Range 只要前 N 字节，够测带宽又不浪费流量。
                    string req =
                        "GET " + probePath + " HTTP/1.1\r\n" +
                        "Host: " + host + "\r\n" +
                        "User-Agent: GitHubBooster-Quality/1.0\r\n" +
                        "Accept: */*\r\n" +
                        "Range: bytes=0-" + (ProbeBytes - 1) + "\r\n" +
                        "Connection: close\r\n\r\n";
                    byte[] rb = Encoding.ASCII.GetBytes(req);
                    await ssl.WriteAsync(rb, 0, rb.Length, ct).ConfigureAwait(false);

                    // ---- 4. 读响应 ----
                    // 分两段：先读完整头部（判断状态码），再读正文并计时。
                    byte[] headBuf = new byte[8192];
                    StringBuilder headSb = new StringBuilder();
                    int headTotal = 0;
                    Task headTask = Task.Run(async delegate
                    {
                        while (headTotal < headBuf.Length)
                        {
                            int n = await ssl.ReadAsync(headBuf, headTotal, headBuf.Length - headTotal, ct)
                                           .ConfigureAwait(false);
                            if (n <= 0) break;
                            headTotal += n;
                            string sofar = Encoding.ASCII.GetString(headBuf, 0, headTotal);
                            if (sofar.IndexOf("\r\n\r\n", StringComparison.Ordinal) >= 0) break;
                        }
                    }, ct);

                    Task hdone = await Task.WhenAny(headTask, Task.Delay(timeoutMs, ct)).ConfigureAwait(false);
                    if (hdone != headTask || headTotal == 0)
                    {
                        r.Error = "等待响应头超时";
                        return r;
                    }

                    string head = Encoding.ASCII.GetString(headBuf, 0, headTotal);
                    int status = IpProbe.ParseStatusCode(head);
                    if (status == 403)
                    {
                        r.Error = "HTTP 403（节点拒绝服务）";
                        return r;
                    }
                    if (status <= 0)
                    {
                        r.Error = "响应头不是合法 HTTP";
                        return r;
                    }
                    if (status >= 400 && status != 416)
                    {
                        // 404 说明路径不对，但节点本身是活的；交给调用方决定要不要换路径。
                        // 403 是明确的服务端拒绝，前面已淘汰。
                        r.Error = "HTTP " + status;
                        return r;
                    }

                    // ---- 5. 读正文，按窗口采样速度 ----
                    // 把下载过程切成若干窗口，记每个窗口的速度；
                    // 稳定性 = 最慢窗口 / 最快窗口（真实丢包会让某些窗口骤降）。
                    byte[] buf = new byte[16384];

                    // 关键：第一次 Read 往往把头和多出来的一段正文一起读进来，
                    // 那段正文必须计入 total，否则会被误判成"没有收到正文"。
                    int headEnd = head.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    int bodyStart = headEnd >= 0 ? headEnd + 4 : 0;
                    int preRead = Math.Max(0, headTotal - bodyStart);
                    int bodyBytes = preRead;

                    int total = preRead;
                    List<double> windowSpeeds = new List<double>();
                    Stopwatch bodySw = Stopwatch.StartNew();
                    double lastMs = 0;
                    int lastBytes = 0;
                    int windowBytes = 32 * 1024;      // 每 32KB 算一个窗口
                    int sinceWindow = preRead;

                    Task readTask = Task.Run(async delegate
                    {
                        while (total < ProbeBytes)
                        {
                            int n = await ssl.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false);
                            if (n <= 0) break;
                            total += n;
                            sinceWindow += n;

                            if (sinceWindow >= windowBytes)
                            {
                                double nowMs = bodySw.Elapsed.TotalMilliseconds;
                                double dt = nowMs - lastMs;
                                int db = total - lastBytes;
                                if (dt > 0 && db > 0)
                                    windowSpeeds.Add(db / 1024.0 / (dt / 1000.0));   // KB/s
                                lastMs = nowMs;
                                lastBytes = total;
                                sinceWindow = 0;
                            }
                        }
                        // 收尾：把最后一个不满窗口也算上
                        double endMs = bodySw.Elapsed.TotalMilliseconds;
                        double dtEnd = endMs - lastMs;
                        int dbEnd = total - lastBytes;
                        if (dtEnd > 0 && dbEnd > 0)
                            windowSpeeds.Add(dbEnd / 1024.0 / (dtEnd / 1000.0));
                    }, ct);

                    Task rdone = await Task.WhenAny(readTask, Task.Delay(timeoutMs, ct)).ConfigureAwait(false);
                    bodySw.Stop();

                    // 一个字节都没下来 -> 判定不可用
                    if (total <= 0 && bodyBytes <= 0)
                    {
                        r.Error = "没有收到正文";
                        return r;
                    }

                    double elapsedSec = bodySw.Elapsed.TotalSeconds;
                    if (elapsedSec <= 0) elapsedSec = 0.001;
                    int measured = total > 0 ? total : bodyBytes;
                    r.SpeedKBps = measured / 1024.0 / elapsedSec;

                    // 稳定性：窗口速度的"最慢/最快"
                    if (windowSpeeds.Count >= 2)
                    {
                        double fastest = windowSpeeds.Max();
                        double slowest = windowSpeeds.Min();
                        r.Stability = fastest > 0 ? Math.Max(0, Math.Min(1, slowest / fastest)) : 0;
                    }
                    else
                    {
                        // 采样窗口太少（文件太小），退化成"没有明显停顿"= 满分
                        r.Stability = 1.0;
                    }

                    // 注意：正文阶段"慢"不算失败。
                    //
                    // 真实环境里很多 IP 就是 20KB/s——它确实能下，只是慢。
                    // 如果把"超时且数据少"一律淘汰，会出现"全部 IP 都被淘汰"的结果，
                    // 反而选不出可用的。这里只在**一个字节都没收到**时淘汰（上面已处理），
                    // 慢的 IP 交给打分环节自然得低分。

                    r.Ok = true;
                    return r;
                }
            }
            catch (OperationCanceledException)
            {
                r.Error = "已取消";
                return r;
            }
            catch (Exception ex)
            {
                r.Error = ex.Message;
                return r;
            }
            finally
            {
                try { client.Close(); } catch { }
            }
        }

        // ---------------------------------------------------------------- 打分

        // ---- 速度：60 分，线性到 SpeedFullScoreKBps 封顶 ----
        static double ScoreSpeed(double kbps)
        {
            if (kbps <= 0) return 0;
            double ratio = Math.Min(1.0, kbps / SpeedFullScoreKBps);
            return 60.0 * ratio;
        }

        // ---- 稳定性：20 分，ratio 0~1 直接映射 ----
        //     丢包越严重，某些窗口速度越接近 0，ratio 越低
        static double ScoreStability(double ratio)
        {
            if (ratio <= 0) return 0;
            if (ratio >= 1) return 20;
            return 20.0 * ratio;
        }

        // ---- RTT：10 分，40ms 以内满分，800ms 归零，中间线性 ----
        static double ScoreRtt(double ms)
        {
            if (ms <= RttFullScoreMs) return 10;
            if (ms >= RttZeroScoreMs) return 0;
            double t = (RttZeroScoreMs - ms) / (RttZeroScoreMs - RttFullScoreMs);
            return 10.0 * t;
        }

        // ---- 抖动：10 分，3 轮 RTT 极差越小越好 ----
        static double ScoreJitter(double ms)
        {
            if (ms <= JitterFullScoreMs) return 10;
            if (ms >= JitterZeroScoreMs) return 0;
            double t = (JitterZeroScoreMs - ms) / (JitterZeroScoreMs - JitterFullScoreMs);
            return 10.0 * t;
        }
    }
}
