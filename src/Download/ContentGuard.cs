using System;
using System.IO;
using System.Text;

namespace GhBooster
{
    /// <summary>
    /// 下载内容兜底校验：镜像限流/防盗链时经常返回 HTTP 200 + 一个 HTML/JS 跳转页，
    /// 只看状态码和 Content-Length 会把它当成 exe/zip 存下来。这里按文件头做最后一道拦截。
    /// </summary>
    internal static class ContentGuard
    {
        /// <summary>缓冲区前 count 字节是否像网页（HTML/JS 跳转页）。</summary>
        public static bool LooksLikeHtml(byte[] buffer, int count)
        {
            if (buffer == null || count <= 0) return false;
            int n = Math.Min(count, 2048);
            string s = Encoding.UTF8.GetString(buffer, 0, n).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            if (s.Length == 0) return false;
            string lower = s.ToLowerInvariant();
            if (lower.StartsWith("<!doctype html") || lower.StartsWith("<html") ||
                lower.StartsWith("<head") || lower.StartsWith("<body") ||
                lower.StartsWith("<script")) return true;
            // 有些挑战页前面有注释/空白；前 2KB 里出现这些标记也按网页处理。
            return lower.IndexOf("<html", StringComparison.Ordinal) >= 0 ||
                   lower.IndexOf("<!doctype html", StringComparison.Ordinal) >= 0 ||
                   lower.IndexOf("window.location.replace", StringComparison.Ordinal) >= 0;
        }

        /// <summary>目标路径是否本来就是文本/网页文件（这类允许内容是 HTML）。</summary>
        public static bool IsTextTarget(string path)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".html": case ".htm": case ".txt": case ".md": case ".json":
                case ".xml": case ".csv": case ".log": case ".yml": case ".yaml":
                case ".ini": case ".cfg": case ".sh": case ".ps1": case ".bat":
                case ".cmd": case ".py": case ".js": case ".css":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// 落盘前检查 .part 是否是网页错误页。返回 null 表示通过；
        /// 否则返回给用户看的原因（调用方应删除 .part，避免下次续传继续用错误页）。
        /// </summary>
        public static string CheckDownloadedFile(string partPath, string savePath, long totalBytes)
        {
            if (!File.Exists(partPath)) return null;
            long len = new FileInfo(partPath).Length;
            if (len <= 0)
                return totalBytes <= 0 ? "下载内容为空（0 字节），疑似镜像错误页，已停止保存" : null;
            if (IsTextTarget(savePath)) return null;

            byte[] head = new byte[2048];
            int got = 0;
            using (FileStream fs = new FileStream(partPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                got = fs.Read(head, 0, head.Length);
            }
            if (LooksLikeHtml(head, got))
            {
                string name = Path.GetFileName(savePath);
                return "下载内容看起来是网页错误页（HTML/JS 跳转页），不是目标文件「" + name +
                       "」，已停止保存。镜像可能限流或需要登录，请换线路或改用原始资产页链接。";
            }
            return null;
        }
    }
}
