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

            // 选了单一模式但一个候选都没有 -> 回退到全部，别让任务直接死
            if (cands.Count == 0)
            {
                Util.Log("选定模式下没有候选，回退到全部线路");
                cands = new List<Candidate>(resolved.Candidates);
            }
            return cands;
        }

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
        public static void BuildEndpointsEx(List<Candidate> cands, ProbeResult[] probes, List<Endpoint> eps,
                                            out long total, out string dispName, out string note)
        {
            total = -1;
            dispName = null;
            note = null;
            int okCount = 0, htmlCount = 0, tinyCount = 0;
            const long TinyBytes = 16 * 1024;

            for (int i = 0; i < probes.Length; i++)
            {
                ProbeResult p = probes[i];
                if (p == null) continue;
                Util.Log("探测 {0,-12} ok={1,-5} len={2,-12} range={3,-5} {4,5}ms {5}",
                    cands[i].Source, p.Ok, p.Length, p.AcceptRanges, p.ElapsedMs, p.Error);
                if (!p.Ok || p.Length < 0) continue;
                okCount++;
                // 【修复】镜像限流/报错时返回的是 text/html 小页面（如 644 字节错误页），
                // 被当成文件下载就会把 HTML 存成 exe。探测阶段直接淘汰这类线路。
                if (IsHtmlErrorPage(cands[i], p))
                {
                    htmlCount++;
                    Util.Log("探测淘汰 {0}：返回网页错误页（Content-Type={1}, len={2}），不当成文件",
                        cands[i].Source, p.ContentType, p.Length);
                    continue;
                }
                if (p.Length < TinyBytes) tinyCount++;
                if (total < 0) total = p.Length;
                if (dispName == null && !string.IsNullOrEmpty(p.DispositionName)) dispName = p.DispositionName;
                Endpoint e = new Endpoint();
                e.Cand = cands[i];
                eps.Add(e);
            }

            if (okCount > 0 && htmlCount == okCount)
                note = "所有线路都返回网页错误页（镜像可能限流或需要登录），已停止下载";
            else if (okCount > 0 && tinyCount == okCount && tinyCount > 0)
                note = "所有线路返回的内容都异常小（< 16KB），可能不是目标文件，已停止下载";
        }

        /// <summary>
        /// 探测结果是否是「网页错误页」：镜像限流/报错时返回 text/html 的小页面，
        /// 若当成文件下载会把 HTML 存成 exe。真正的 .html/.htm 下载放行。
        /// </summary>
        static bool IsHtmlErrorPage(Candidate cand, ProbeResult p)
        {
            if (p == null || !p.Ok) return false;
            string ct = p.ContentType ?? "";
            if (ct.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) < 0) return false;
            string u = cand != null && cand.Url != null ? cand.Url : (p.FinalUrl ?? "");
            string path = u;
            int q = path.IndexOf('?');
            if (q >= 0) path = path.Substring(0, q);
            if (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase)) return false;
            // 网页错误页通常很小；大文件不在这里拦（避免误伤正常网页内容）
            return p.Length >= 0 && p.Length < 16 * 1024;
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

        public static void ConfigureConcurrency(DownloadJob job, List<Endpoint> eps, ProbeResult[] probes, DownloadMode mode,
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

    }
}