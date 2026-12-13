using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace GhBooster
{
    /// <summary>
    /// P3：下载收尾服务——大小校验、SHA256 校验、原子替换（.part → 目标文件）。
    /// 从 DownloadEngine 拆出，便于单测（不依赖 UI/网络）。
    /// </summary>
    public interface IFileFinalizer
    {
        /// <summary>
        /// 收尾。成功返回空字符串；失败返回给用户看的原因。
        /// onProgress 用于报告「正在校验 SHA256…」之类中间状态（可空）。
        /// </summary>
        string Finalize(string partPath, string savePath, long totalBytes, string expectedSha256,
                        Action<string> onProgress, out string sha256, out bool wasCancelled, Func<bool> cancelled = null);
    }

    public sealed class FileFinalizer : IFileFinalizer
    {
        public static readonly FileFinalizer Instance = new FileFinalizer();

        public string Finalize(string partPath, string savePath, long totalBytes, string expectedSha256,
                               Action<string> onProgress, out string sha256, out bool wasCancelled, Func<bool> cancelled = null)
        {
            sha256 = "";
            wasCancelled = false;
            try
            {
                if (!File.Exists(partPath)) return "临时文件不存在（可能已被删除）";

                // 0.5) 内容兜底：镜像返回 200 + HTML/JS 跳转页时，长度校验可能是“对的”，
                //      必须在落盘前按文件头拦掉，不能把 644B 的 Loading... 页存成 exe。
                string contentErr = ContentGuard.CheckDownloadedFile(partPath, savePath, totalBytes);
                if (!string.IsNullOrEmpty(contentErr))
                {
                    try { File.Delete(partPath); } catch { }
                    try { File.Delete(savePath + ".ghdl"); } catch { }
                    return contentErr;
                }

                // 1) 大小校验：长度对不上直接失败
                if (totalBytes > 0)
                {
                    long len = new FileInfo(partPath).Length;
                    if (len != totalBytes)
                        return "文件大小不完整（" + len + "/" + totalBytes + "）";
                }

                // 2) SHA256：长度对不代表内容对
                try
                {
                    if (onProgress != null) { try { onProgress("正在校验 SHA256…"); } catch { } }
                    sha256 = ComputeSha256(partPath);
                    if (!string.IsNullOrEmpty(expectedSha256) &&
                        !string.Equals(sha256, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        return "文件校验失败：SHA256 不匹配（可能是镜像篡改或传输损坏）\r\n" +
                               "期望 " + expectedSha256 + "\r\n实际 " + sha256;
                    }
                    Util.Log(string.IsNullOrEmpty(expectedSha256)
                        ? "下载完成，SHA256 = " + sha256 + "（未提供期望值，仅记录）"
                        : "SHA256 校验通过：" + sha256);
                }
                catch (Exception hex)
                {
                    // 算哈希失败不影响完成状态（与原实现一致）
                    Util.Log("计算 SHA256 失败（不影响完成状态）: " + hex.Message);
                    sha256 = "";
                }

                // 【P1-6】SHA256 期间用户可能删除任务/新一轮已接手：Move 之前最后确认一次
                if (cancelled != null && cancelled())
                {
                    Util.Log("收尾已取消，跳过落盘：" + savePath);
                    wasCancelled = true;
                    return "任务已取消，未落盘";
                }

                // 3) 原子替换：先把 .part 改到临时名，再 File.Replace / Move；任一步失败旧文件都还在
                string stagedPath = savePath + ".staged";
                try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
                File.Move(partPath, stagedPath);
                try
                {
                    if (File.Exists(savePath))
                    {
                        File.Replace(stagedPath, savePath, null);
                    }
                    else
                    {
                        File.Move(stagedPath, savePath);
                    }
                }
                catch
                {
                    // 【中等-3】Replace 失败（目标被占用）时把 .staged 改回 .part，否则断点丢失
                    try { if (!File.Exists(partPath) && File.Exists(stagedPath)) File.Move(stagedPath, partPath); } catch { }
                    throw;
                }
                return "";
            }
            catch (Exception ex)
            {
                return "保存失败：" + ex.Message;
            }
        }

        /// <summary>流式计算文件 SHA256（不把整个文件读进内存）。</summary>
        public static string ComputeSha256(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }

    /// <summary>收尾服务入口：默认文件实现，测试可替换。</summary>
    public static class FileFinalizerService
    {
        static IFileFinalizer _current = FileFinalizer.Instance;

        public static IFileFinalizer Current
        {
            get { return _current; }
            set { _current = value ?? FileFinalizer.Instance; }
        }

        public static string Finalize(string partPath, string savePath, long totalBytes, string expectedSha256,
                                      Action<string> onProgress, out string sha256, out bool wasCancelled, Func<bool> cancelled = null)
        {
            return _current.Finalize(partPath, savePath, totalBytes, expectedSha256, onProgress, out sha256, out wasCancelled, cancelled);
        }

        public static void ResetToDefault() { _current = FileFinalizer.Instance; }
    }
}
