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
        public static readonly string HostsPath = HostsFile.Path;   // 唯一来源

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
                    bool ok = IpProbeService.TcpAlive(e.Ip, 443, 2500);
                    ipOk[e.Ip] = ok;
                    if (!ok) r.DeadIps.Add(e.Ip);
                }
            }
            return r;
        }

        /// <summary>
        /// 清理 hosts 里的 GitHub 条目（保留注释/空行/其它域名），备份到程序数据目录。
        /// 与写入策略一致：不自动提权；没有权限时返回提示，由用户以管理员身份重试。
        /// </summary>
        public static bool CleanupAsAdmin(out string message)
        {
            message = "";
            try
            {
                if (!System.IO.File.Exists(HostsFile.Path)) { message = "hosts 不存在"; return true; }
                string backup = System.IO.Path.Combine(Util.DataDir, "hosts.backup.txt");
                try { System.IO.Directory.CreateDirectory(Util.DataDir); System.IO.File.Copy(HostsFile.Path, backup, true); } catch { }

                string[] lines = System.IO.File.ReadAllLines(HostsFile.Path, System.Text.Encoding.UTF8);
                System.Collections.Generic.List<string> keep = new System.Collections.Generic.List<string>();
                int removed = 0;
                foreach (string l in lines)
                {
                    string t = l.Trim();
                    if (t.Length == 0 || t.StartsWith("#")) { keep.Add(l); continue; }
                    string x = t;
                    int hash = x.IndexOf('#');
                    if (hash >= 0) x = x.Substring(0, hash).Trim();
                    string[] f = x.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (f.Length < 2) { keep.Add(l); continue; }
                    string domain = string.Join(" ", f, 1, f.Length - 1);
                    if (domain.IndexOf("github", StringComparison.OrdinalIgnoreCase) >= 0) { removed++; continue; }
                    keep.Add(l);
                }
                string msg;
                if (!HostsService.WriteAtomic(keep, out msg)) { message = msg; return false; }
                message = "已清理 hosts 的 GitHub 条目（移除 " + removed + " 条，备份在程序数据目录 hosts.backup.txt）";
                Util.Log("hosts 已清理：" + message);
                return true;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
        }
    }
}
