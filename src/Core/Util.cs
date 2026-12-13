using System;
using System.IO;
using System.Text;
using System.Threading;

namespace GhBooster
{
    public static class Util
    {
        public static readonly object LogLock = new object();

        public static string AppDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); }
        }

        /// <summary>
        /// 数据目录。便携模式：exe 同目录存在 "portable.txt" 或 "data" 文件夹时，
        /// 配置和日志都放程序目录，不往用户 AppData 里写东西。
        /// </summary>
        public static string DataDir
        {
            get
            {
                // P0：GHB_DATA_DIR 覆盖数据目录（测试/CI 隔离；默认行为不变）
                string envDir = Environment.GetEnvironmentVariable("GHB_DATA_DIR");
                if (!string.IsNullOrEmpty(envDir))
                {
                    if (!Directory.Exists(envDir)) Directory.CreateDirectory(envDir);
                    return envDir;
                }
                string d;
                if (IsPortable)
                {
                    d = Path.Combine(AppDir, "data");
                }
                else
                {
                    d = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        "GitHubBooster");
                }
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }

        static bool? _portable;

        public static bool IsPortable
        {
            get
            {
                if (_portable.HasValue) return _portable.Value;
                bool p = false;
                try
                {
                    p = File.Exists(Path.Combine(AppDir, "portable.txt")) ||
                        Directory.Exists(Path.Combine(AppDir, "data"));
                }
                catch { }
                _portable = p;
                return p;
            }
        }

        public static string LogFile { get { return Path.Combine(DataDir, "log.txt"); } }

        /// <summary>P6：结构化日志——任务 ID + 阶段 + 耗时，便于定位并发问题。</summary>
        public static void LogTask(string jobId, string phase, long elapsedMs, string extra = null)
        {
            if (string.IsNullOrEmpty(extra)) Log("[task {0}] {1} {2}ms", jobId, phase, elapsedMs);
            else Log("[task {0}] {1} {2}ms {3}", jobId, phase, elapsedMs, extra);
        }

        /// <summary>P0：日志输出接缝。默认写文件；测试可替换为内存实现。</summary>
        public static ILogSink LogSink = new FileLogSink();

        /// <summary>测试用：替换日志输出（传 null 恢复默认文件实现）。</summary>
        public static void SetLogSink(ILogSink sink)
        {
            LogSink = sink ?? new FileLogSink();
        }

        /// <summary>P0：GHB_TEST_MODE=1 时跳过构造副作用（CleanupOrphanHosts/启动恢复/单实例）。</summary>
        public static bool TestMode
        {
            get { return Environment.GetEnvironmentVariable("GHB_TEST_MODE") == "1"; }
        }

        /// <summary>P0 测试环境守卫：TestMode 下断言 DataDir 在临时目录。</summary>
        public static bool TestGuard()
        {
            if (!TestMode) return true;
            try
            {
                string data = DataDir;
                string temp = Path.GetTempPath();
                if (!data.StartsWith(temp, StringComparison.OrdinalIgnoreCase))
                {
                    try { Log("测试环境守卫失败：DataDir 不在临时目录（" + data + "）"); } catch { }
                    return false;
                }
                return true;
            }
            catch { return false; }
        }

        public static void Log(string fmt, params object[] args)
        {
            try
            {
                string line;
                try
                {
                    line = DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " +
                           (args == null || args.Length == 0 ? fmt : string.Format(fmt, args));
                }
                catch (FormatException)
                {
                    // 【P1】格式串写错时至少留下原文：之前异常被 catch {} 吞掉，整条日志消失
                    line = DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + fmt;
                }
                ILogSink sink = LogSink;
                if (sink != null) { lock (LogLock) { sink.Write(line); } }
            }
            catch { }
        }

        public static string HumanSize(long bytes)
        {
            if (bytes < 0) return "-";
            if (bytes < 1024) return bytes + " B";
            double v = bytes;
            string[] units = { "KB", "MB", "GB", "TB" };
            int i = -1;
            do { v /= 1024.0; i++; } while (v >= 1024 && i < units.Length - 1);
            return v.ToString(v >= 100 ? "0" : (v >= 10 ? "0.0" : "0.00"),
                System.Globalization.CultureInfo.InvariantCulture) + " " + units[i];
        }

        public static string HumanSpeed(double bytesPerSec)
        {
            return HumanSize((long)Math.Max(0, bytesPerSec)) + "/s";
        }

        public static string HumanTime(double seconds)
        {
            if (seconds < 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return "--:--";
            long s = (long)Math.Round(seconds);
            if (s < 60) return s + " 秒";
            if (s < 3600) return (s / 60) + " 分 " + (s % 60) + " 秒";
            return (s / 3600) + " 时 " + ((s % 3600) / 60) + " 分";
        }

        /// <summary>删除文件；句柄没释放时重试几次（下载 .part/.ghdl 经常被占用）。返回 true 表示最终不存在。</summary>
        public static bool DeleteWithRetry(string path, out string error)
        {
            error = "";
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    if (!File.Exists(path)) return true;
                    File.Delete(path);
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    if (i < 2) System.Threading.Thread.Sleep(150);
                }
            }
            return false;
        }

        public static string SafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "download";
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            name = name.Trim();
            // 【小问题】Windows 不允许文件名以「.」或空格结尾（创建时会失败）
            name = name.TrimEnd('.', ' ');
            if (name.Length > 180) name = name.Substring(0, 180);
            if (name.Length == 0) name = "download";
            return name;
        }

        /// <summary>下载线路策略的中文名</summary>
        public static string DownloadModeName(int mode)
        {
            if (mode == 1) return "IP 直连";
            if (mode == 2) return "仅镜像";
            return "自动";
        }

        // ---- 打开操作：只用最直接的方式，失败就静默返回 false ----
        // 这台机器上普通权限进程创建子进程会被系统拒绝，所以不在底层做各种兜底，
        // 由调用方（按钮）先判断权限、给出明确提示。

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr ShellExecute(IntPtr hwnd, string op, string file,
                                          string prm, string dir, int show);

        public static bool OpenFolder(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return false;
                if (File.Exists(path)) path = Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return false;
                IntPtr r = ShellExecute(IntPtr.Zero, "open", path, null, null, 1);
                if ((long)r > 32) return true;
                Log("OpenFolder 失败（ShellExecute 返回 " + r + "）：" + path);
                return false;
            }
            catch (Exception ex) { Log("OpenFolder 异常: " + ex.Message); return false; }
        }

        public static bool OpenFile(string path)
        {
            // ShellExecute 对文件/目录通用，OpenFolder 已经处理好异常与日志
            return OpenFolder(path);
        }

        /// <summary>当前进程是否具有管理员权限</summary>
        public static bool IsAdmin()
        {
            try
            {
                System.Security.Principal.WindowsIdentity id =
                    System.Security.Principal.WindowsIdentity.GetCurrent();
                System.Security.Principal.WindowsPrincipal p =
                    new System.Security.Principal.WindowsPrincipal(id);
                return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static void OpenUrl(string url)
        {
            try
            {
                System.Diagnostics.ProcessStartInfo psi =
                    new System.Diagnostics.ProcessStartInfo(url);
                psi.UseShellExecute = true;
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception ex) { Log("打开链接失败: " + ex.Message); }
        }
    }

    /// <summary>带取消的简单事件通知器</summary>
}
