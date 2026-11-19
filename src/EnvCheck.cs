using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;

namespace GhBooster
{
    public enum EnvIssueKind
    {
        HostsDeadIp,        // hosts 里写死的 GitHub IP 已经连不上
        SystemProxyDead,    // 系统代理指向一个没人监听的端口
        EnvProxyDead,       // 环境变量指向一个没人监听的端口
        WinHttpDead         // WinHTTP 代理指向一个没人监听的端口
    }

    public sealed class EnvIssue
    {
        public EnvIssueKind Kind;
        public string Title;
        public string Detail;

        public override string ToString() { return Title + "：" + Detail; }
    }

    /// <summary>
    /// 环境自检。
    ///
    /// 这些不是"某台机器"的特例，而是所有用户都可能踩到的坑：
    ///   - 按网上教程往 hosts 写死 GitHub IP，换网络后那个 IP 死了
    ///   - 上一个代理软件被强杀，系统代理 / 环境变量 / WinHTTP 残留成死配置
    ///
    /// 所以做成启动即检、检完可一键修复，而不是让用户自己去查。
    /// </summary>
    public static class EnvCheck
    {
        public static List<EnvIssue> Run()
        {
            List<EnvIssue> issues = new List<EnvIssue>();

            // 1) hosts 里写死的 GitHub IP
            try
            {
                HostsUtil.HostsReport hr = HostsUtil.Inspect();
                if (hr.EntryCount > 0 && hr.DeadIps.Count > 0)
                {
                    EnvIssue e = new EnvIssue();
                    e.Kind = EnvIssueKind.HostsDeadIp;
                    e.Title = "hosts 里写死的 GitHub IP 已失效";
                    e.Detail = string.Join("、", hr.DeadIps.ToArray()) + " 连不上（浏览器/git/VSCode 会一直超时）";
                    issues.Add(e);
                }
            }
            catch { }

            // 2) 系统代理指向死端口
            try
            {
                int port = GetSystemProxyPort();
                if (port > 0 && !PortListening(port))
                {
                    EnvIssue e = new EnvIssue();
                    e.Kind = EnvIssueKind.SystemProxyDead;
                    e.Title = "系统代理指向一个没在运行的端口";
                    e.Detail = "127.0.0.1:" + port + " 没有程序监听，所有走系统代理的软件都会连不上网";
                    issues.Add(e);
                }
            }
            catch { }

            // 3) 环境变量指向死端口
            try
            {
                if (ProxyEnv.IsEnabled)
                {
                    int port = ParsePort(ProxyEnv.CurrentValue());
                    if (port > 0 && !PortListening(port))
                    {
                        EnvIssue e = new EnvIssue();
                        e.Kind = EnvIssueKind.EnvProxyDead;
                        e.Title = "代理环境变量指向一个没在运行的端口";
                        e.Detail = ProxyEnv.CurrentValue() + " 没有程序监听，git / npm / VSCode 扩展会一直超时";
                        issues.Add(e);
                    }
                }
            }
            catch { }

            // 4) WinHTTP 指向死端口
            try
            {
                int port = GetWinHttpPort();
                if (port > 0 && !PortListening(port))
                {
                    EnvIssue e = new EnvIssue();
                    e.Kind = EnvIssueKind.WinHttpDead;
                    e.Title = "WinHTTP 代理指向一个没在运行的端口";
                    e.Detail = "127.0.0.1:" + port + " 没有程序监听，依赖 WinHTTP 的系统组件会失败";
                    issues.Add(e);
                }
            }
            catch { }

            return issues;
        }

        /// <summary>修复所有问题，返回给人看的说明</summary>
        public static string FixAll(List<EnvIssue> issues, int runningProxyPort, bool allowFixForeignDeadProxy = false)
        {
            StringBuilder sb = new StringBuilder();
            foreach (EnvIssue e in issues)
            {
                switch (e.Kind)
                {
                    case EnvIssueKind.HostsDeadIp:
                        {
                            string msg;
                            bool ok = HostsUtil.CleanupAsAdmin(out msg);
                            sb.AppendLine((ok ? "✓ " : "✗ ") + "hosts：" + msg);
                        }
                        break;
                    case EnvIssueKind.SystemProxyDead:
                        // 【P0-04】只有确认是**本程序**留下的才动手；
                        // 用户自己配的失效代理只报告，不删除。
                        {
                            AppSettings st = MainForm.CurrentSettings;
                            int ourPort = st != null ? st.ProxyPort : 8899;
                            int deadPort = GetSystemProxyPort();
                            if (deadPort == ourPort || (st != null && st.ProxyOwned))
                            {
                                MainForm.SetSystemProxy(false);
                                sb.AppendLine("✓ 系统代理：已还原（本程序残留）");
                            }
                            else if (allowFixForeignDeadProxy)
                            {
                                // 用户已确认要关闭这个"不是我们设的、但指向死端口"的代理。
                                // 这是最常见的断网原因：某个加速器退出时没恢复系统代理，
                                // 所有走系统代理的程序（豆包、Chrome 等）全部卡在 SYN_SENT。
                                try
                                {
                                    using (Microsoft.Win32.RegistryKey k2 = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                                        "Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings", true))
                                    {
                                        if (k2 != null)
                                        {
                                            k2.SetValue("ProxyEnable", 0);
                                            k2.DeleteValue("ProxyServer", false);
                                        }
                                    }
                                    MainForm.NotifyProxyChanged();
                                    sb.AppendLine("✓ 系统代理：已关闭 127.0.0.1:" + deadPort +
                                                  "（用户确认，指向无人监听的端口）");
                                    Util.Log("用户确认后关闭了失效的系统代理 127.0.0.1:" + deadPort);
                                }
                                catch (Exception ex)
                                {
                                    sb.AppendLine("✗ 系统代理：关闭失败 - " + ex.Message);
                                }
                            }
                            else
                            {
                                sb.AppendLine("· 系统代理：指向 127.0.0.1:" + deadPort +
                                              "，不是本程序端口（" + ourPort + "），已保留未改动");
                            }
                        }
                        break;
                    case EnvIssueKind.EnvProxyDead:
                        {
                            AppSettings st2 = MainForm.CurrentSettings;
                            if (st2 != null && st2.EnvProxyOwned)
                            {
                                ProxyEnv.Disable();
                                sb.AppendLine("✓ 环境变量：已还原（本程序残留）");
                            }
                            else
                            {
                                sb.AppendLine("· 环境变量：指向的代理不是本程序设置，已保留未改动");
                            }
                        }
                        break;
                    case EnvIssueKind.WinHttpDead:
                        try
                        {
                            System.Diagnostics.ProcessStartInfo psi =
                                new System.Diagnostics.ProcessStartInfo("netsh", "winhttp reset proxy");
                            psi.UseShellExecute = false;
                            psi.CreateNoWindow = true;
                            psi.RedirectStandardOutput = true;
                            using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                                if (p != null) p.WaitForExit(4000);
                            sb.AppendLine("✓ WinHTTP：已重置");
                        }
                        catch (Exception ex) { sb.AppendLine("✗ WinHTTP：" + ex.Message); }
                        break;
                }
            }
            GC.Collect();
            return sb.ToString();
        }

        // ---------------- 小工具 ----------------

        static int GetSystemProxyPort()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", false))
                {
                    if (k == null) return 0;
                    object en = k.GetValue("ProxyEnable");
                    object srv = k.GetValue("ProxyServer");
                    if (en == null || en.ToString() != "1" || srv == null) return 0;
                    string s = srv.ToString();
                    if (s.IndexOf("127.0.0.1", StringComparison.OrdinalIgnoreCase) < 0 &&
                        s.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) < 0) return 0;
                    return ParsePort(s);
                }
            }
            catch { return 0; }
        }

        static int GetWinHttpPort()
        {
            try
            {
                System.Diagnostics.ProcessStartInfo psi =
                    new System.Diagnostics.ProcessStartInfo("netsh", "winhttp show proxy");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    if (p == null) return 0;
                    string outp = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    if (outp.IndexOf("127.0.0.1", StringComparison.OrdinalIgnoreCase) < 0) return 0;
                    return ParsePort(outp);
                }
            }
            catch { return 0; }
        }

        static int ParsePort(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            int i = s.LastIndexOf(':');
            if (i < 0) return 0;
            StringBuilder digits = new StringBuilder();
            for (int k = i + 1; k < s.Length && k < i + 7; k++)
            {
                if (char.IsDigit(s[k])) digits.Append(s[k]);
                else break;
            }
            int p;
            if (digits.Length > 0 && int.TryParse(digits.ToString(), out p) && p > 0 && p < 65536) return p;
            return 0;
        }

        static bool PortListening(int port)
        {
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect("127.0.0.1", port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(800, false) && c.Connected;
                    if (c.Connected) c.EndConnect(ar);
                    return ok;
                }
            }
            catch { return false; }
        }
    }
}
