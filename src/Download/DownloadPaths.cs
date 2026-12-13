using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>P3-6：下载路径与断点工具（从 DownloadEngine 拆分）。</summary>
    internal static class DownloadPaths
    {
        public static bool CanTrustResume(string savePath, string normalizedUrl)
        {
            try
            {
                string part = savePath + ".part";
                string ghdl = savePath + ".ghdl";
                if (!File.Exists(part) || !File.Exists(ghdl)) return false;

                Sidecar sc = SidecarStore.Load(ghdl);
                if (sc == null || string.IsNullOrEmpty(sc.url)) return false;
                return string.Equals(sc.url, normalizedUrl, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static string ResumeOrUnique(string path, string normalizedUrl)
        {
            try
            {
                if (CanTrustResume(path, normalizedUrl))
                {
                    Util.Log("复用已有断点续传：" + path);
                    return path;
                }

                // 有 .part 但断点不可信（没有 .ghdl，或 URL 对不上）：
                // 绝对不能原地续传，必须换一个新名字，让脏残片留在原地由用户自己处理。
                string part = path + ".part";
                if (File.Exists(part))
                {
                    string altDirty = UniquePath(path);
                    Util.Log("发现无主的 .part 残片（" + Path.GetFileName(part) +
                             "），改用新文件名：" + Path.GetFileName(altDirty));
                    return altDirty;
                }
            }
            catch { }

            // 目标文件被别的程序占着（杀软扫描、资源管理器预览、另一个下载器）时，
            // 硬上会抛"对路径的访问被拒绝"。这里先探一下能不能写，
            // 不能写就直接换名，任务继续跑而不是整单失败。
            if (CanWrite(path))
                return path;

            string alt = UniquePath(path);
            Util.Log("目标文件被占用，改用：" + Path.GetFileName(alt));
            return alt;
        }

        public static bool CanWrite(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open,
                                                          FileAccess.Write, FileShare.ReadWrite))
                    {
                        return true;
                    }
                }
                string dir = Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
                string probe = Path.Combine(dir, ".ghb_probe_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                using (FileStream fs = new FileStream(probe, FileMode.CreateNew,
                                                      FileAccess.Write, FileShare.None)) { }
                try { File.Delete(probe); } catch { }
                return true;
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
            catch { return true; }
        }

        public static string ComputeSha256(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20))
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string DeletePartFiles(DownloadJob job)
        {
            List<string> done = new List<string>();
            if (string.IsNullOrEmpty(job.SavePath)) return "";

            string part = job.SavePath + ".part";
            string ghdl = job.SavePath + ".ghdl";
                foreach (string p in new string[] { part, ghdl })
                {
                    bool existed = File.Exists(p);
                    string delErr;
                    if (!Util.DeleteWithRetry(p, out delErr))
                    {
                        if (!string.IsNullOrEmpty(delErr)) Util.Log("删除文件失败: " + p + " — " + delErr);
                        continue;
                    }
                    if (existed) { done.Add(Path.GetFileName(p)); Util.Log("已删除临时文件：" + p); }
                }
            return string.Join(" / ", done.ToArray());
        }

        public static string UniquePath(string path)
        {
            if (!File.Exists(path) && !File.Exists(path + ".part")) return path;
            string dir = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            for (int i = 2; i < 9999; i++)
            {
                string p = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!File.Exists(p) && !File.Exists(p + ".part")) return p;
            }
            return path;
        }

        public static HttpRequestMessage BuildGetRequest(string url, long rangeStart, long rangeEnd)
        {
            HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
            if (rangeStart >= 0)
                req.Headers.Range = rangeEnd >= 0
                    ? new RangeHeaderValue(rangeStart, rangeEnd)
                    : new RangeHeaderValue(rangeStart, null);
            return req;
        }
        /// <summary>
        /// 带响应头超时的 SendAsync：直连 IP 半死时 TLS/头阶段可能一直不返回，
        /// HttpClient.Timeout 默认 60s，界面会长时间 0 B/s；这里 12s 先放弃，交给引擎换线重试。
        /// </summary>
        public static async Task<HttpResponseMessage> SendWithTimeoutAsync(
            HttpRequestMessage req, CancellationToken ct, int timeoutSeconds)
        {
            using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(timeoutSeconds * 1000);
                try
                {
                    return await HttpTransport.Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead,
                        timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested) throw;
                    throw new TimeoutException("连接 " + timeoutSeconds + " 秒未返回响应");
                }
            }
        }

        public static void EnsureSuccess(HttpResponseMessage resp, string source)
        {
            if (resp.IsSuccessStatusCode) return;
            int code = (int)resp.StatusCode;
            string hint = DownloadFeedback.HttpHint(code);
            Util.Log("下载：" + source + " 返回 HTTP " + code + " " + resp.ReasonPhrase);
            throw new HttpRequestException("HTTP " + code + (string.IsNullOrEmpty(hint) ? "" : "：" + hint));
        }
        public static long PickChunkSize(long total)
        {
            if (total < 8L * 1024 * 1024) return 256 * 1024;
            if (total < 64L * 1024 * 1024) return 512 * 1024;
            if (total < 512L * 1024 * 1024) return 1024 * 1024;
            return 2L * 1024 * 1024;
        }
    }
}
