using System;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace GhBooster
{
    /// <summary>
    /// DNS 污染检测与一键修复。
    ///
    /// 背景：部分路由器/运营商会把 github.com 解析到不可用的 IP（例如 20.6.7.17），
    /// 导致浏览器直连超时；改用公共 DNS（223.5.5.5 / 119.29.29.29）就能拿到真实 IP。
    ///
    /// 本类只做两件事：
    ///   1) 对比「系统 DNS 解析」和「公共 DNS 解析」的 443 连通性，判断是否被污染；
    ///   2) 在用户确认后，把活动网卡的 DNS 改成公共 DNS，并记录原值以便还原。
    /// 所有修改都需要管理员权限；非管理员时只返回提示，不自动提权。
    /// </summary>
    internal static class DnsRepair
    {
        public sealed class Result
        {
            public string SystemIp;      // 系统 DNS 解析出的第一个 IP
            public string PublicIp;      // 公共 DNS 解析出的第一个 IP
            public bool SystemOk;        // 系统 IP 443 是否可连
            public bool PublicOk;        // 公共 IP 443 是否可连
            public bool Polluted;        // 判定为污染：系统 IP 不通、公共 IP 通
            public string Adapter;       // 活动网卡名
            public string Summary()
            {
                if (string.IsNullOrEmpty(SystemIp) && string.IsNullOrEmpty(PublicIp))
                    return "解析失败：系统 DNS 和公共 DNS 都没有返回结果";
                if (Polluted)
                    return "检测到 DNS 污染：系统 DNS → " + SystemIp + "（443 不通），公共 DNS → " + PublicIp + "（443 可通）";
                if (!string.IsNullOrEmpty(SystemIp) && SystemOk)
                    return "DNS 正常：系统 DNS → " + SystemIp + "（443 可通）";
                if (!string.IsNullOrEmpty(PublicIp) && PublicOk)
                    return "系统 DNS 解析结果不可用，但公共 DNS → " + PublicIp + " 可用，可以切换到公共 DNS";
                return "两个 DNS 的解析结果都不可用（可能是网络本身不通）";
            }
        }

        // ---------- 检测 ----------

        public static Result Check()
        {
            Result r = new Result();
            try
            {
                r.Adapter = ActiveAdapterName();
                r.SystemIp = FirstIp(Resolve(Environment.MachineName, "github.com", null));
                r.PublicIp = FirstIp(QueryWithPublicDns("github.com"));
                r.SystemOk = IpProbeService.TcpAlive(r.SystemIp, 443, 2500);
                r.PublicOk = IpProbeService.TcpAlive(r.PublicIp, 443, 2500);
                r.Polluted = !r.SystemOk && r.PublicOk
                    && !string.IsNullOrEmpty(r.SystemIp) && r.SystemIp != r.PublicIp;
                Util.Log("DNS 检查：系统=" + (r.SystemIp ?? "") + "(443 " + (r.SystemOk ? "通" : "不通") + ")"
                    + "，公共=" + (r.PublicIp ?? "") + "(443 " + (r.PublicOk ? "通" : "不通") + ")"
                    + "，判定污染=" + r.Polluted);
            }
            catch { }
            return r;
        }

        static string[] Resolve(string server, string host, string ignore)
        {
            try
            {
                IPAddress[] addrs = Dns.GetHostAddresses(host);
                // 只取 IPv4：浏览器主要是 IPv4，IPv6 结果会掩盖 IPv4 被污染的情况
                System.Collections.Generic.List<string> v4 = new System.Collections.Generic.List<string>();
                foreach (IPAddress a in addrs)
                    if (a.AddressFamily == AddressFamily.InterNetwork) v4.Add(a.ToString());
                return v4.ToArray();
            }
            catch { return new string[0]; }
        }

        /// <summary>用 nslookup 问公共 DNS（系统 DNS 被污染时用这个拿真实 IP）</summary>
        static string[] QueryWithPublicDns(string host)
        {
            foreach (string server in new string[] { "223.5.5.5", "119.29.29.29" })
            {
                string[] ips = Nslookup(server, host);
                if (ips.Length > 0) return ips;
            }
            return new string[0];
        }

        /// <summary>启动外部进程并取回输出（DnsRepair 内部统一用它，减少 ProcessStartInfo 样板）。</summary>
        static string RunProcess(string exe, string args, int timeoutMs, out int exitCode)
        {
            exitCode = -1;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                psi.StandardOutputEncoding = Encoding.Default;
                psi.StandardErrorEncoding = Encoding.Default;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    try { p.WaitForExit(timeoutMs); } catch { }
                    exitCode = p.ExitCode;
                    return output;
                }
            }
            catch { return ""; }
        }

        static string[] Nslookup(string server, string host)
        {
            int exitCode;
            string output = RunProcess("nslookup", host + " " + server, 5000, out exitCode);
            return ParseAddresses(output, server);
        }

        /// <summary>从 nslookup 输出里挑 IPv4（跳过服务器自身地址那一行）</summary>
        static string[] ParseAddresses(string output, string serverIp)
        {
            System.Collections.Generic.List<string> list = new System.Collections.Generic.List<string>();
            if (string.IsNullOrEmpty(output)) return list.ToArray();
            string[] lines = output.Split(new string[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            foreach (string raw in lines)
            {
                string[] tokens = raw.Split(new char[] { (char)32, (char)9, (char)44, (char)58, (char)61 }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string token in tokens)
                {
                    IPAddress ip;
                    if (!IPAddress.TryParse(token.Trim(), out ip)) continue;
                    if (ip.AddressFamily != AddressFamily.InterNetwork) continue;
                    string s = ip.ToString();
                    if (s == serverIp) continue;
                    if (!list.Contains(s)) list.Add(s);
                }
            }
            return list.ToArray();
        }

        static string FirstIp(string[] ips)
        {
            return (ips != null && ips.Length > 0) ? ips[0] : "";
        }

        static string ActiveAdapterName()
        {
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    IPInterfaceProperties props = ni.GetIPProperties();
                    if (props.GatewayAddresses == null || props.GatewayAddresses.Count == 0) continue;
                    return ni.Name;
                }
            }
            catch { }
            return "";
        }

        // ---------- 修复 / 还原 ----------

        public static string SetPublicDns(out string detail)
        {
            detail = "";
            if (!ElevationService.IsAdmin()) return "需要管理员权限才能修改 DNS。请右键本程序「以管理员身份运行」后重试。";
            string adapter = ActiveAdapterName();
            if (string.IsNullOrEmpty(adapter)) return "没有找到活动网卡，无法修改 DNS。";

            string original = CurrentDns(adapter);
            SaveOriginal(adapter, original);

            string out1, out2;
            bool ok1 = RunNetsh("interface ip set dns \"" + adapter + "\" static 223.5.5.5", out out1);
            bool ok2 = RunNetsh("interface ip add dns \"" + adapter + "\" 119.29.29.29 index=2", out out2);
            FlushDns();

            if (ok1) { detail = "网卡「" + adapter + "」DNS 已改为 223.5.5.5" + (ok2 ? " / 119.29.29.29" : ""); return ""; }
            detail = out1;
            return "修改 DNS 失败：" + out1;
        }

        public static string RestoreDns(out string detail)
        {
            detail = "";
            if (!ElevationService.IsAdmin()) return "需要管理员权限才能还原 DNS。";
            string adapter, original;
            LoadOriginal(out adapter, out original);
            if (string.IsNullOrEmpty(adapter)) return "没有找到可还原的记录。";
            if (string.IsNullOrEmpty(original) || original == "DHCP")
            {
                RunNetsh("interface ip set dns \"" + adapter + "\" dhcp", out detail);
                FlushDns();
                return "";
            }
            string[] parts = original.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            string out1;
            RunNetsh("interface ip set dns \"" + adapter + "\" static " + parts[0].Trim(), out out1);
            for (int i = 1; i < parts.Length; i++)
                RunNetsh("interface ip add dns \"" + adapter + "\" " + parts[i].Trim() + " index=" + (i + 1), out out1);
            FlushDns();
            return "";
        }

        static string CurrentDns(string adapter)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("netsh", "interface ip show dns \"" + adapter + "\"");
                psi.UseShellExecute = false; psi.RedirectStandardOutput = true; psi.CreateNoWindow = true;
                psi.StandardOutputEncoding = Encoding.Default;
                using (Process p = Process.Start(psi))
                {
                    string text = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(5000);
                    if (text.IndexOf("DHCP", StringComparison.OrdinalIgnoreCase) >= 0) return "DHCP";
                    System.Collections.Generic.List<string> list = new System.Collections.Generic.List<string>();
                    foreach (string line in text.Replace("\r", "").Split('\n'))
                    {
                        IPAddress ip;
                        foreach (string token in line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                            if (IPAddress.TryParse(token, out ip) && ip.AddressFamily == AddressFamily.InterNetwork && !list.Contains(ip.ToString()))
                                list.Add(ip.ToString());
                    }
                    return string.Join(",", list.ToArray());
                }
            }
            catch { return ""; }
        }

        static void SaveOriginal(string adapter, string dns)
        {
            try
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(Util.DataDir, "dns.orig.txt"),
                    adapter + Environment.NewLine + (dns ?? ""), Encoding.UTF8);
            }
            catch { }
        }

        static void LoadOriginal(out string adapter, out string dns)
        {
            adapter = ""; dns = "";
            try
            {
                string path = System.IO.Path.Combine(Util.DataDir, "dns.orig.txt");
                if (!System.IO.File.Exists(path)) return;
                string[] lines = System.IO.File.ReadAllLines(path, Encoding.UTF8);
                if (lines.Length > 0) adapter = lines[0].Trim();
                if (lines.Length > 1) dns = lines[1].Trim();
            }
            catch { }
        }

        static bool RunNetsh(string args, out string output)
        {
            int exitCode;
            output = RunProcess("netsh", args, 8000, out exitCode);
            return exitCode == 0;
        }

        /// <summary>刷 DNS 缓存（普通权限即可）。全项目只保留这一份实现。</summary>
        public static void FlushDns()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("ipconfig", "/flushdns");
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(5000); }
            }
            catch { }
        }
    }
}
