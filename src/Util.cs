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

        public static void Log(string fmt, params object[] args)
        {
            try
            {
                string line = DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " +
                              (args == null || args.Length == 0 ? fmt : string.Format(fmt, args));
                lock (LogLock)
                {
                    FileInfo fi = new FileInfo(LogFile);
                    if (fi.Exists && fi.Length > 2 * 1024 * 1024)
                    {
                        try { File.Delete(LogFile); } catch { }
                    }
                    File.AppendAllText(LogFile, line + Environment.NewLine, Encoding.UTF8);
                }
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

        public static string SafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "download";
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            name = name.Trim();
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
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                IntPtr r = ShellExecute(IntPtr.Zero, "open", path, null, null, 1);
                if ((long)r > 32) return true;
                Log("OpenFile 失败（ShellExecute 返回 " + r + "）：" + path);
                return false;
            }
            catch (Exception ex) { Log("OpenFile 异常: " + ex.Message); return false; }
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
    public sealed class Notifier
    {
        private readonly SynchronizationContext _ctx;
        private readonly Action<string> _sink;

        public Notifier(SynchronizationContext ctx, Action<string> sink)
        {
            _ctx = ctx; _sink = sink;
        }

        public void Send(string msg)
        {
            if (_sink == null) return;
            if (_ctx != null) _ctx.Post(delegate { _sink(msg); }, null);
            else _sink(msg);
        }
    }
}
