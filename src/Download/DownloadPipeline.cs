using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;

namespace GhBooster
{
    /// <summary>P3-6：下载编排（候选/端点/保存路径/并发配置），从 DownloadEngine 拆分。</summary>
    internal static class DownloadPipeline
    {
        public static List<Candidate> BuildCandidates(ResolvedUrl resolved, DownloadMode mode)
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

            // 【严格模式】手动选了「仅镜像」就只走镜像，选了「IP 加速」就只走直连；
            // 没有候选时由调用方明确失败，绝不偷偷回退到另一类线路。
            // 只有 Auto 才在直连/镜像之间按测速结果选择。
            if (cands.Count == 0)
                Util.Log("选定模式下没有候选：{0}（不回退到另一类线路）", mode);
            return cands;
        }

        /// <summary>兼容层（P4 测试还在用）；生产一律走 BuildEndpointsEx。</summary>
        public static void BuildEndpoints(List<Candidate> cands, ProbeResult[] probes, List<Endpoint> eps, out long total, out string dispName)
        {
            string note;
            BuildEndpointsEx(cands, probes, eps, out total, out dispName, out note);
        }

        /// <summary>
        /// 构建端点，并给出「整体异常」诊断：
        ///   - 所有成功响应都是网页错误页 → 提示镜像限流/需要登录；
        ///   - 所有成功响应都异常小（&lt; 16KB）→ 提示可能不是目标文件。
        /// note 非空表示探测阶段就该放弃，不要再盲试。
        /// </summary>
        /// <summary>「异常小」阈值：小于它且是文本/json 的 release 响应按错误页处理。</summary>
        const long TinyBytes = 16 * 1024;

        public static void BuildEndpointsEx(List<Candidate> cands, ProbeResult[] probes, List<Endpoint> eps,
                                            out long total, out string dispName, out string note)
        {
            total = -1;
            dispName = null;
            note = null;
            int okCount = 0, htmlCount = 0, tinyCount = 0, zeroCount = 0;
            bool hasUnknownLength = false;
            Dictionary<long, int> lengthCounts = new Dictionary<long, int>();
            int bestCount = 0;

            // 第一遍：统计（ok / 网页错误页 / 0 字节 / 异常小 / 最大长度）
            for (int i = 0; i < probes.Length; i++)
            {
                ProbeResult p = probes[i];
                if (p == null) continue;
                Util.Log("探测 {0,-12} ok={1,-5} len={2,-12} range={3,-5} {4,5}ms {5,6:0.0}KB/s {6}",
                    cands[i].Source, p.Ok, p.Length, p.AcceptRanges, p.ElapsedMs,
                    p.SpeedBps > 0 ? (p.SpeedBps / 1024.0) : 0.0, p.Error);
                if (!p.Ok) continue;
                okCount++;
                if (IsHtmlErrorPage(cands[i], p)) { htmlCount++; continue; }
                // 有些镜像返回 200 + Content-Length: 0，随后才吐 HTML/JS 挑战页；
                // 0 字节且没有 Content-Disposition 的 release 响应不能当文件。
                if (IsZeroLengthError(cands[i], p)) { zeroCount++; continue; }
                // 【修正】tiny 规则只对 release 资产生效：README.md（text/plain）、3KB 的 zip
                // 都是合法小文件，不能因为「小」就判定失败。
                if (p.Length < 0) hasUnknownLength = true;
                if (IsTinyErrorCandidate(cands[i], p)) tinyCount++;
                // 【C1】tiny 端点不参与 total：一个 559B 错误页不能代表文件总长
                if (p.Length >= 0 && !IsTinyErrorCandidate(cands[i], p))
                {
                    int cnt;
                    lengthCounts[p.Length] = lengthCounts.TryGetValue(p.Length, out cnt) ? cnt + 1 : 1;
                }
            }

            // 【P2-4】total 取「出现次数最多的长度」，平票取最大；不再被单个 559B 错误页带偏
            foreach (KeyValuePair<long, int> kv in lengthCounts)
            {
                if (total < 0 || kv.Value > bestCount || (kv.Value == bestCount && kv.Key > total))
                {
                    total = kv.Key;
                    bestCount = kv.Value;
                }
            }
            // 【C1】只有「未知长度」线路时不要把 559B 当总长：total 置 -1，单流会按响应头确定
            if (hasUnknownLength && lengthCounts.Count == 0) total = -1;
            if (okCount > 0 && htmlCount == okCount)
                note = "所有线路都返回网页错误页（镜像可能限流或需要登录），已停止下载";
            else if (okCount > 0 && zeroCount > 0 && htmlCount + zeroCount == okCount)
                note = "所有线路都返回 0 字节/空响应（镜像可能限流或需要登录），已停止下载";
            else if (okCount > 0 && tinyCount > 0 && htmlCount + zeroCount + tinyCount == okCount)
                note = "所有线路返回的内容都异常小（< " + (TinyBytes / 1024) + "KB），可能不是目标文件，已停止下载";

            // 第二遍：构建端点（整体异常时 eps 保持为空，让 RunAsync 直接失败）
            if (note != null) return;
            for (int i = 0; i < probes.Length; i++)
            {
                ProbeResult p = probes[i];
                if (p == null || !p.Ok) continue;
                if (IsHtmlErrorPage(cands[i], p))
                {
                    Util.Log("探测淘汰 {0}：返回网页错误页（Content-Type={1}, len={2}），不当成文件",
                        cands[i].Source, p.ContentType, p.Length);
                    continue;
                }
                if (IsZeroLengthError(cands[i], p))
                {
                    Util.Log("探测淘汰 {0}：返回 0 字节且无 Content-Disposition，疑似镜像错误页", cands[i].Source);
                    continue;
                }
                // 【C1】release 资产返回 <16KB 的文本/json：几乎一定是错误页，剔除；
                // len=-1 的线路保留（它可能才是真正的大文件）。
                if (IsTinyErrorCandidate(cands[i], p))
                {
                    Util.Log("探测淘汰 {0}：release 资产只有 {1} 字节，疑似错误页", cands[i].Source, p.Length);
                    continue;
                }
                // 【P0-2】长度与最大长度不一致的线路：多半是错误页/旧版本文件，不能拼进同一个 .part
                if (p.Length >= 0 && total > 0 && p.Length != total)
                {
                    Util.Log("探测淘汰 {0}：长度 {1} 与最大值 {2} 不一致", cands[i].Source, p.Length, total);
                    continue;
                }
                if (dispName == null && !string.IsNullOrEmpty(p.DispositionName)) dispName = p.DispositionName;
                Endpoint e = new Endpoint();
                e.Cand = cands[i];
                eps.Add(e);   // 【中等-1】len<0（无 Content-Length）也允许进入，只是不参与 total
            }
        }

        /// <summary>URL 是否是 release 资产（只有这类 URL 的「小响应」才当错误页）。</summary>
        static bool IsReleaseAssetUrl(Candidate cand)
        {
            string u = cand != null && cand.Url != null ? cand.Url : "";
            return u.IndexOf("/releases/download/", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// 是否是「极小错误页」候选：release 资产 + &lt;16KB + 文本/json。
        /// 【F1】不能只看 URL 和大小：release 里挂 10KB 的 tool.zip 是合法附件，必须放行。
        /// </summary>
        static bool IsTinyErrorCandidate(Candidate cand, ProbeResult p)
        {
            if (p == null || !p.Ok) return false;
            if (p.Length < 0 || p.Length >= TinyBytes) return false;
            if (!IsReleaseAssetUrl(cand)) return false;
            // 【G1】真实资产都带 Content-Disposition（attachment; filename=...），错误页没有；
            // 4KB 的 SHA256SUMS.txt 被镜像标成 text/plain 时，这一句能救回来。
            if (!string.IsNullOrEmpty(p.DispositionName)) return false;
            string ct = p.ContentType ?? "";
            return ct.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ||
                   ct.IndexOf("json", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>URL 是否以 .html/.htm 结尾（用户明确要下的网页文件，不是错误页）。</summary>
        static bool IsHtmlFileUrl(Candidate cand)
        {
            string u = cand != null && cand.Url != null ? cand.Url : "";
            int q = u.IndexOf('?');
            if (q >= 0) u = u.Substring(0, q);
            return u.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
                   u.EndsWith(".htm", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>响应是否是文本类（错误页通常 text/html 或 text/plain）。</summary>
        static bool IsTextLike(ProbeResult p)
        {
            if (p == null) return false;
            string ct = p.ContentType ?? "";
            return ct.StartsWith("text/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 探测结果是否是「网页错误页」：镜像限流/报错时返回 text/html 的小页面，
        /// 若当成文件下载会把 HTML 存成 exe。真正的 .html/.htm 下载放行。
        /// </summary>
        static bool IsHtmlErrorPage(Candidate cand, ProbeResult p)
        {
            if (p == null || !p.Ok) return false;
            string ct = p.ContentType ?? "";
            // 有些镜像不返回 Content-Type，只给一个 200 + Loading.../JS 跳转页；
            // 探测时读了 2KB 样本，这里用文件头兜底。
            bool html = p.LooksLikeHtml ||
                        ct.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!html) return false;
            if (IsHtmlFileUrl(cand)) return false;
            // 【中等-4】不再限制大小：CDN 的 403/登录页常见 50–300KB，同样是错误页。
            // 真正的 .html/.htm 下载已在上面放行。
            return true;
        }

        /// <summary>200 + 0 字节且没有 Content-Disposition：镜像的空响应/挑战页，不能当文件。</summary>
        static bool IsZeroLengthError(Candidate cand, ProbeResult p)
        {
            if (p == null || !p.Ok || p.Length != 0) return false;
            if (IsHtmlFileUrl(cand)) return false;   // 用户明确要一个空 html 时放行
            return string.IsNullOrEmpty(p.DispositionName);
        }

        public static void PrepareSavePath(DownloadJob job, ResolvedUrl resolved, string dispName, ref string saveDir)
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
                // 【P2-8】写 Warning 而不是 Message：Message 会被「连接 N 条线路」等进度文案覆盖
                job.Warning = "保存目录不可用，已改存到 " + fallback;
                saveDir = fallback;
            }
            if (!Directory.Exists(saveDir)) Directory.CreateDirectory(saveDir);
            job.SavePath = DownloadPaths.ResumeOrUnique(Path.Combine(saveDir, name), resolved.Normalized);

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

        /// <summary>
        /// 按「镜像优先」+ 延迟/线路健康度排序（就地）。
        /// Auto 模式下镜像永远排在直连前面，直连只作为镜像全部不可用时的兜底；
        /// 手动模式 BuildCandidates 已经只保留一类候选，这里的分层不会改变其语义。
        /// 采样测速由 SpeedSampler 在之后决定是否交换同一类中的前两条。
        /// </summary>
        public static void RankEndpoints(List<Endpoint> eps, ProbeResult[] probes)
        {
            List<Endpoint> sorted = eps
                .OrderBy(delegate (Endpoint e) { return e.Cand.IsMirror ? 0 : 1; })
                .ThenBy(delegate (Endpoint e)
                {
                    ProbeResult pr = probes.First(p => p.Url == e.Cand.Url);
                    return DownloadFeedback.EndpointScore(e.Cand.Source, pr.ElapsedMs);
                })
                .ToList();
            eps.Clear();
            eps.AddRange(sorted);
        }

        public static void ConfigureConcurrency(DownloadJob job, List<Endpoint> eps, ProbeResult[] probes, DownloadMode mode,
                                  int connections, long total)
        {
            // eps 必须已由 RankEndpoints（以及可能的 SpeedSampler）排好；这里不再重排

            if (mode == DownloadMode.Auto)
            {
                // 自动：镜像优先，只选排在最前的镜像；直连只作为兜底。
                // 其余端点置 0，正常调度会跳过，只有在首选故障/跑满时由 Pick() 的兜底分支各挂 1 路。
                for (int i = 0; i < eps.Count; i++)
                {
                    eps[i].MaxConcurrency = i == 0 ? Math.Max(2, connections) : 0;
                    eps[i].InitialMax = eps[i].MaxConcurrency;
                }
                long bestMs = probes.First(p => p.Url == eps[0].Cand.Url).ElapsedMs;
                Util.Log("自动选择线路（镜像优先）：{0}（{1}ms），独占 {2} 并发；其余 {3} 条仅在首选故障/跑满时各兜底 1 路",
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

            // T-5：线路日志。手动模式只报“所选线路”，不写“降级/自动切换”，
            // 避免把「仅镜像」误读成从直连降级过来的。
            try
            {
                if (mode == DownloadMode.MirrorOnly)
                {
                    Util.Log("线路选择：仅镜像，使用「{0}」（{1} 条镜像候选）", eps[0].Cand.Source, eps.Count);
                }
                else if (mode == DownloadMode.IpOnly)
                {
                    Util.Log("线路选择：仅直连，使用「{0}」（{1} 条直连候选）", eps[0].Cand.Source, eps.Count);
                }
                else if (eps[0].Cand.IsMirror)
                {
                    bool directPresent = eps.Any(x => !x.Cand.IsMirror);
                    if (!directPresent)
                        Util.Log("自动选择：只有镜像可用，使用镜像「{0}」", eps[0].Cand.Source);
                    else
                        Util.Log("自动选择：镜像优先，使用「{0}」；直连仅作兜底", eps[0].Cand.Source);
                }
                else
                {
                    Util.Log("自动选择：没有可用镜像，使用直连「{0}」", eps[0].Cand.Source);
                }
            }
            catch { }
        }

    }
}