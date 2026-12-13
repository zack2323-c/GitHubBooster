using System;
using System.Collections.Generic;

namespace GhBooster
{
    /// <summary>
    /// 下载「失败与反馈」集中处理（参考 release-downloader v1.7.2）：
    ///   - HTTP 状态码 → 中文原因
    ///   - 全线路失败汇总
    ///   - 线路健康度（成功/失败计数 + 自动推荐排序分）
    ///
    /// 从 DownloadEngine 拆出来，避免下载核心继续膨胀；下载流程只调用这里。
    /// </summary>
    internal static class DownloadFeedback
    {
        // ---- 线路健康度：source（镜像名）→ [ok, fail]，进程内有效 ----
        static readonly object HealthLock = new object();
        static readonly Dictionary<string, int[]> MirrorHealth = new Dictionary<string, int[]>();

        public static void MarkMirror(string source, bool ok)
        {
            if (string.IsNullOrEmpty(source)) return;
            lock (HealthLock)
            {
                int[] h;
                if (!MirrorHealth.TryGetValue(source, out h)) { h = new int[2]; MirrorHealth[source] = h; }
                if (ok) h[0]++; else h[1]++;
            }
        }

        /// <summary>自动推荐的排序分：延迟为主，失败过的线路往后排，稳定的线路小幅优先</summary>
        public static double EndpointScore(string source, long ms)
        {
            lock (HealthLock)
            {
                int[] h;
                if (!MirrorHealth.TryGetValue(source, out h)) return ms;
                double s = ms + h[1] * 800.0;
                if (h[0] > 0 && h[1] == 0) s -= 200;
                return s;
            }
        }

        /// <summary>HTTP 状态码 → 给用户看的中文原因（空字符串表示无需额外说明）</summary>
        public static string HttpHint(int code)
        {
            switch (code)
            {
                case 404: return "文件不存在（release 资产可能已删除或改名）";
                case 403: return "被拒绝（镜像不支持该文件或需要登录）";
                case 429: return "镜像限流";
                case 401: return "需要登录";
                case 410: return "文件已删除（镜像返回 410）";
                case 618: return "签名失效（链接已过期，GitHub 返回 618），请回 GitHub 下载页重新复制原始资产链接";
                case 504: return "镜像网关超时（源站或镜像响应过慢）";
                default:
                    if (code >= 500) return "镜像服务器错误（" + code + "），稍后重试或换线路";
                    return "";
            }
        }

        /// <summary>全部线路失败时的汇总，例如「3 条线路均失败（2 条 404、1 条超时）；最后一条：…」</summary>
        public static string SummarizeFailures(List<string> errs)
        {
            if (errs == null || errs.Count == 0) return "未知错误";
            int notFound = 0, timeout = 0, html = 0;
            foreach (string s in errs)
            {
                if (s.IndexOf("HTTP 404", StringComparison.Ordinal) >= 0) notFound++;
                else if (s.IndexOf("网页错误页", StringComparison.Ordinal) >= 0) html++;
                else if (s.IndexOf("超时", StringComparison.Ordinal) >= 0) timeout++;
            }
            int other = errs.Count - notFound - timeout - html;
            List<string> parts = new List<string>();
            if (notFound > 0) parts.Add(notFound + " 条 404");
            if (timeout > 0) parts.Add(timeout + " 条超时");
            if (html > 0) parts.Add(html + " 条网页错误页");
            if (other > 0) parts.Add(other + " 条其它错误");
            return errs.Count + " 条线路均失败"
                + (parts.Count > 0 ? "（" + string.Join("、", parts.ToArray()) + "）" : "")
                + "；最后一条：" + errs[errs.Count - 1];
        }
    }
}
