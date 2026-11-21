using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>
    /// hosts 文件里 GitHub 条目的检查与清理。
    ///
    /// 很多"GitHub 加速教程"会让你往 hosts 里写死 IP（比如 20.205.243.166 github.com）。
    /// 一旦那个 IP 在当前网络不通，浏览器和 git 就会全部超时——而且换网络之后仍然是死的。
    /// 这是 VSCode 登录失败最常见的坑之一。
    /// </summary>
    public static class HostsUtil
    {
        public static readonly string HostsPath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                         @"System32\drivers\etc\hosts");

        sealed class Entry
        {
            public string Ip;
            public string Host;
            public string Line;
        }

        static List<Entry> ParseGithubEntries(out List<string> rawLines)
        {
            List<Entry> list = new List<Entry>();
            rawLines = new List<string>();
            try
            {
                if (!File.Exists(HostsPath)) return list;
                string[] lines = File.ReadAllLines(HostsPath, Encoding.UTF8);
                bool inOwnBlock = false;
                foreach (string line in lines)
                {
                    rawLines.Add(line);
                    string t = line.Trim();

                    // 跳过本程序自己维护的托管块：
                    // 那是"自动 IP 优选"写进去的，失效时由优选流程自动替换，
                    // 不该当成"用户写死的坏 IP"报环境问题（否则天天误报警）。
                    if (t.IndexOf("GitHubBooster (auto-managed", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        inOwnBlock = t.IndexOf(">>>", StringComparison.Ordinal) >= 0;
                        continue;
                    }
                    if (inOwnBlock) continue;

                    if (t.Length == 0 || t.StartsWith("#")) continue;
                    int hash = t.IndexOf('#');
                    if (hash >= 0) t = t.Substring(0, hash).Trim();
                    string[] parts = t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2) continue;
                    string ip = parts[0];
                    for (int i = 1; i < parts.Length; i++)
                    {
                        string host = parts[i].ToLowerInvariant();
                        if (host.Contains("github.com") || host.Contains("githubusercontent.com")
                            || host.Contains("githubassets.com") || host.Contains("fastly.net"))
                        {
                            Entry e = new Entry();
                            e.Ip = ip; e.Host = host; e.Line = line;
                            list.Add(e);
                        }
                    }
                }
            }
            catch (Exception ex) { Util.Log("读取 hosts 失败: " + ex.Message); }
            return list;
        }

        public sealed class HostsReport
        {
            public int EntryCount;
            public List<string> Lines = new List<string>();     // 形如 "20.205.243.166 github.com"
            public List<string> DeadIps = new List<string>();   // 连 443 都不通的 IP
            public bool Healthy { get { return EntryCount == 0 || DeadIps.Count == 0; } }
        }

        /// <summary>检查 hosts 里的 GitHub 条目，并测试这些 IP 是否可达</summary>
        public static HostsReport Inspect()
        {
            HostsReport r = new HostsReport();
            List<string> raw;
            List<Entry> entries = ParseGithubEntries(out raw);
            r.EntryCount = entries.Count;
            Dictionary<string, bool> ipOk = new Dictionary<string, bool>();
            foreach (Entry e in entries)
            {
                r.Lines.Add(e.Ip + "  " + e.Host);
                if (!ipOk.ContainsKey(e.Ip))
                {
                    bool ok = TcpOk(e.Ip, 443, 2500);
                    ipOk[e.Ip] = ok;
                    if (!ok) r.DeadIps.Add(e.Ip);
                }
            }
            return r;
        }

        static bool TcpOk(string ip, int port, int timeoutMs)
        {
            return IpProbe.TcpAlive(ip, port, timeoutMs);
        }

        /// <summary>
        /// 生成清理脚本并用管理员权限执行：
        /// 备份 hosts -> 删除所有 GitHub 相关行。
        /// 用户会看到一次 UAC 提示。
        /// </summary>
        public static bool CleanupAsAdmin(out string message)
        {
            message = "";
            try
            {
                // 备份放程序数据目录，不往系统 etc 目录丢 hosts.bak-时间戳
                string backup = Path.Combine(Util.DataDir, "hosts.backup.txt");
                try { Directory.CreateDirectory(Util.DataDir); } catch { }
                string script =
                    "$p='" + HostsPath + "';" +
                    "Copy-Item -LiteralPath $p -Destination '" + backup + "' -Force;" +
                    "$lines = Get-Content -LiteralPath $p -Encoding UTF8;" +
                    "$keep = $lines | Where-Object { $t=$_.Trim(); if ($t -eq '' -or $t.StartsWith('#')) { $true } else { " +
                    "$x=$t -replace '#.*',''; $x=$x.Trim(); $f=$x -split '\\s+'; " +
                    "if ($f.Count -lt 2) { $true } else { -not (($f[1..($f.Count-1)] -join ' ') -match 'github|githubusercontent|githubassets|fastly') } } };" +
                    "Set-Content -LiteralPath $p -Value $keep -Encoding UTF8;" +
                    "Write-Output ('removed=' + ($lines.Count - $keep.Count))";

                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "`\"") + "\"");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process p = Process.Start(psi))
                {
                    if (p == null) { message = "未启动清理进程"; return false; }
                    if (!p.WaitForExit(20000))
                    {
                        message = "清理进程超时";
                        return false;
                    }
                    message = "已清理 hosts（备份在程序数据目录 hosts.backup.txt），可能需要重启浏览器 / VSCode";
                    Util.Log("hosts 已清理，备份 " + backup);
                    return p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                message = "清理失败：" + ex.Message;
                Util.Log("清理 hosts 失败: " + ex);
                return false;
            }
        }
    }
}
