using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace GhBooster
{
    /// <summary>
    /// hosts 自动 IP 优选。
    ///
    /// 思路：把 GitHub 相关域名直接解析到实测最快的 IP，写进 hosts。
    /// 好处是不依赖任何程序"认代理"——浏览器、git、VSCode、甚至 Electron 应用
    /// 都会走系统 DNS 解析，hosts 优先级最高，全部生效。
    ///
    /// 只改动自己标记块内的内容，绝不碰用户其他条目：
    ///
    ///   # >>> GitHubBooster (auto-managed, do not edit) >>>
    ///   20.205.243.166 github.com
    ///   ...
    ///   # &lt;&lt;&lt; GitHubBooster (auto-managed) &lt;&lt;&lt;
    ///
    /// 写 hosts 需要管理员权限，走一次 UAC。
    /// </summary>
    public static class HostsManager
    {
        public static readonly string HostsPath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                         @"drivers\etc\hosts");

        const string BeginMark = "# >>> GitHubBooster (auto-managed, do not edit) >>>";
        const string EndMark = "# <<< GitHubBooster (auto-managed) <<<";

        /// <summary>
        /// 会被写进 hosts 的域名——**只包含网页访问必需的**。
        ///
        /// 为什么不写下载/克隆那一组（codeload / objects / uploads）：
        ///   这几个域名几乎只在"下载 release 文件 / git clone"时出现，
        ///   而这两件事走镜像（ghfast.top 等）又快又稳，根本不需要解析 github.com。
        ///   把它们写死到 hosts 反而有风险：优选 IP 一失效，直连下载就会失败，
        ///   而此时镜像明明是可用的。
        ///
        ///   raw.githubusercontent.com 保留在列表里，因为很多工具（VSCode 扩展、
        ///   脚本 install.sh）会直连 raw 拉文件，没有镜像可用。
        /// </summary>
        public static readonly string[] WebDomains =
        {
            "github.com",
            "api.github.com",
            "gist.github.com",
            "github.githubassets.com",
            "avatars.githubusercontent.com",
            "raw.githubusercontent.com",
        };

        /// <summary>
        /// 不写 hosts 的域名（下载/克隆用）。
        /// 只保留在这里做说明，方便以后想扩展时一眼看到"哪些是故意排除的"。
        /// </summary>
        public static readonly string[] DownloadDomains =
        {
            "codeload.github.com",          // git clone 的打包下载
            "objects.githubusercontent.com", // release 文件的实际对象存储
            "uploads.github.com",           // 上传
        };

        /// <summary>全部托管的域名（用于统计显示）</summary>
        public static readonly string[] Domains = WebDomains;

        // ---------------------------------------------------------------- 读写

        /// <summary>读取 hosts 并按"是否是自己管理的块"拆分</summary>
        static List<string> ReadHosts(out bool inOwnBlock)
        {
            inOwnBlock = false;
            List<string> lines = new List<string>();
            try
            {
                if (!File.Exists(HostsPath)) return lines;
                lines.AddRange(File.ReadAllLines(HostsPath, Encoding.UTF8));
            }
            catch (Exception ex) { Util.Log("读取 hosts 失败: " + ex.Message); }
            foreach (string l in lines)
                if (l.Trim() == BeginMark) { inOwnBlock = true; break; }
            return lines;
        }

        /// <summary>当前 hosts 里有没有我们的块</summary>
        public static bool IsApplied()
        {
            try
            {
                if (!File.Exists(HostsPath)) return false;
                return File.ReadAllText(HostsPath, Encoding.UTF8).IndexOf(BeginMark, StringComparison.Ordinal) >= 0;
            }
            catch { return false; }
        }

        /// <summary>当前块里写了哪些域名（用于展示）</summary>
        public static List<string> CurrentEntries()
        {
            List<string> result = new List<string>();
            try
            {
                bool inside = false;
                foreach (string l in File.ReadAllLines(HostsPath, Encoding.UTF8))
                {
                    string t = l.Trim();
                    if (t == BeginMark) { inside = true; continue; }
                    if (t == EndMark) break;
                    if (inside && t.Length > 0 && !t.StartsWith("#")) result.Add(t);
                }
            }
            catch { }
            return result;
        }

        // ---------------------------------------------------------------- 应用
        // ---------------------------------------------------------------- 状态汇报

        /// <summary>一条宿主记录的可读状态</summary>
        public sealed class Entry
        {
            public string Domain;
            public string Ip;
            public int LatencyMs = -1;      // -1 = 未测 / 失败
            public bool Alive;
            public bool IsCurrent;
        }

        /// <summary>把 hosts 里我们写的那一段读成结构化列表</summary>
        public static List<Entry> ReadEntries()
        {
            List<Entry> list = new List<Entry>();
            try
            {
                if (!File.Exists(HostsPath)) return list;
                bool inside = false;
                foreach (string raw in File.ReadAllLines(HostsPath, Encoding.UTF8))
                {
                    string t = raw.Trim();
                    if (t == BeginMark) { inside = true; continue; }
                    if (t == EndMark) break;
                    if (!inside || t.Length == 0 || t.StartsWith("#")) continue;
                    string[] parts = t.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2) continue;
                    Entry e = new Entry();
                    e.Ip = parts[0];
                    e.Domain = parts[1];
                    e.IsCurrent = true;
                    list.Add(e);
                }
            }
            catch (Exception ex) { Util.Log("读取 hosts 条目失败: " + ex.Message); }
            return list;
        }

        /// <summary>hosts 块的写入时间</summary>
        public static DateTime? LastUpdated()
        {
            try
            {
                bool inside = false;
                foreach (string raw in File.ReadAllLines(HostsPath, Encoding.UTF8))
                {
                    string t = raw.Trim();
                    if (t == BeginMark) { inside = true; continue; }
                    if (t == EndMark) break;
                    if (!inside || !t.StartsWith("#")) continue;
                    string s = t.TrimStart('#', ' ');
                    int sp = s.IndexOf(' ');
                    if (sp <= 0) continue;
                    string datePart = s.Substring(0, sp);
                    string timePart = s.Substring(sp + 1).Trim();
                    int sp2 = timePart.IndexOf(' ');
                    if (sp2 > 0) timePart = timePart.Substring(0, sp2);
                    DateTime dt;
                    if (DateTime.TryParse(datePart + " " + timePart, out dt)) return dt;
                }
            }
            catch { }
            return null;
        }

        /// <summary>逐个测当前写入的 IP 是否还能用</summary>
        public static void MeasureEntries(List<Entry> entries, int timeoutMs)
        {
            if (entries == null) return;
            System.Threading.Tasks.Task[] tasks = new System.Threading.Tasks.Task[entries.Count];
            for (int i = 0; i < entries.Count; i++)
            {
                Entry e = entries[i];
                tasks[i] = System.Threading.Tasks.Task.Run(delegate
                {
                    int ms;
                    bool ok = IpProbe.TcpProbe(e.Ip, 443, timeoutMs, out ms);
                    e.Alive = ok;
                    e.LatencyMs = ok ? ms : -1;
                });
            }
            try { System.Threading.Tasks.Task.WaitAll(tasks, timeoutMs + 2000); } catch { }
        }


        /// <summary>
        /// 把映射写进 hosts（替换旧块）。需要管理员权限：
        /// 当前不是管理员时，会用 runas 起一个提权进程去写，并等待结果。
        /// </summary>
        public static bool Apply(Dictionary<string, string> mapping, out string message)
        {
            message = "";
            if (mapping == null || mapping.Count == 0) { message = "没有可写入的 IP"; return false; }

            StringBuilder block = new StringBuilder();
            block.AppendLine(BeginMark);
            block.AppendLine("# " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " 自动测速生成");
            foreach (string d in WebDomains)
            {
                string ip;
                if (mapping.TryGetValue(d, out ip) && !string.IsNullOrEmpty(ip))
                    block.AppendLine(ip + " " + d);
            }
            block.AppendLine(EndMark);

            string payload = block.ToString();
            return WriteViaPowerShell(payload, out message);
        }

        /// <summary>删除我们自己那一段（恢复原样）</summary>
        public static bool Remove(out string message)
        {
            message = "";
            // 【P1-15】没有托管块就直接返回，不要启动 UAC。
            // 用户没开过优选时关闭开关，之前也会弹一次提权窗口，很莫名其妙。
            if (!IsApplied())
            {
                // 顺手清掉上次写入留下的状态标记和快照，别让它们变成残留
                try { File.Delete(Path.Combine(Util.DataDir, "hosts.state")); } catch { }
                try { File.Delete(Path.Combine(Util.DataDir, "hosts.orig")); } catch { }
                message = "hosts 里没有本程序的条目，无需移除";
                return true;
            }
            return WriteViaPowerShell(null, out message);
        }
        /// <summary>清理 etc 目录下历史遗留的 hosts.bak-时间戳（需管理员权限，会弹 UAC）</summary>
        public static bool CleanOldBackups(out string message)
        {
            message = "";
            try
            {
                string etcDir = Path.GetDirectoryName(HostsPath);
                string script =
                    "Get-ChildItem -LiteralPath '" + etcDir + "' -Filter 'hosts.bak-*' -File -ErrorAction SilentlyContinue | " +
                    "ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }; Write-Output OK";
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -Command \"" + script + "\"");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null) { message = "无法启动提权进程"; return false; }
                    if (!proc.WaitForExit(20000)) { message = "提权进程超时"; return false; }
                }
                message = "已清理 hosts 旧备份";
                Util.Log("已清理 hosts 旧备份（etc 目录）");
                return true;
            }
            catch (Exception ex)
            {
                message = "清理失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>Windows 默认的 hosts 内容（只有注释，没有任何条目）</summary>
        const string DefaultHostsContent =
@"# Copyright (c) 1993-2009 Microsoft Corp.
#
# This is a sample HOSTS file used by Microsoft TCP/IP for Windows.
#
# This file contains the mappings of IP addresses to host names. Each
# entry should be kept on an individual line. The IP address should
# be placed in the first column followed by the corresponding host name.
# The IP address and the host name should be separated by at least one
# space.
#
# Additionally, comments (such as these) may be inserted on individual
# lines or following the machine name denoted by a '#' symbol.
#
# For example:
#
#      102.54.94.97     rhino.acme.com          # source server
#       38.25.63.10     x.acme.com              # x client host

# localhost name resolution is handled within DNS itself.
#	127.0.0.1       localhost
#	::1             localhost
";

        /// <summary>
        /// 把 hosts **整体恢复成 Windows 初始状态**（只剩注释，没有任何条目）。
        /// 与 Remove() 的区别：Remove 只删本程序写的那段，用户条目保留；
        /// 这个会清空全部条目，所以 UI 上必须先确认，且自动备份。
        /// </summary>
        public static bool RestoreDefault(out string message)
        {
            message = "";
            try
            {
                // 备份放程序数据目录、固定名字覆盖：不再往系统 etc 目录里丢 hosts.bak-时间戳
                string backup = Path.Combine(Util.DataDir, "hosts.backup.txt");
                try { Directory.CreateDirectory(Util.DataDir); } catch { }
                string temp = Path.Combine(Path.GetTempPath(),
                    "ghb_hosts_default_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
                File.WriteAllText(temp, DefaultHostsContent, new UTF8Encoding(false));

                string script = "Copy-Item -LiteralPath '" + HostsPath + "' -Destination '" + backup + "' -Force; " +
                                "Copy-Item -LiteralPath '" + temp + "' -Destination '" + HostsPath + "' -Force; " +
                                "ipconfig /flushdns | Out-Null; Write-Output OK";
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -Command \"" + script + "\"");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null) { message = "无法启动提权进程"; return false; }
                    if (!proc.WaitForExit(20000)) { message = "提权进程超时"; return false; }
                    if (proc.ExitCode != 0) { message = "写入失败（退出码 " + proc.ExitCode + "）"; return false; }
                }
                try { File.Delete(temp); } catch { }

                message = "hosts 已恢复为 Windows 默认内容（原文件备份在程序数据目录 hosts.backup.txt）";
                Util.Log("hosts 已整体重置：" + message);
                return true;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                Util.Log("重置 hosts 异常: " + ex);
                return false;
            }
        }

        /// <summary>用记事本打开 hosts（管理员权限，因为保存需要提权）</summary>
        public static bool OpenInEditor(out string message)
        {
            message = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("notepad.exe", "\"" + HostsPath + "\"");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                message = "已用记事本打开 hosts";
                return true;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                Util.Log("打开 hosts 失败: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// payload 为 null 表示只删除旧块；否则用 payload 替换旧块。
        ///
        /// ★ 教训：之前把"读 hosts → 去旧块 → 插新块"整套逻辑塞进 PowerShell 脚本，
        ///   结果标记里的 `>>>` 被命令行当成重定向符，脚本被截断，hosts 被写成了空文件。
        ///   现在所有字符串处理都在 C# 里做完，提权进程只做一件事：把一个临时文件复制过去。
        /// </summary>
        /// <summary>逐行比较（快照还原用）</summary>
        static bool SameLines(List<string> a, string[] b)
        {
            if (a == null || b == null) return false;
            if (a.Count != b.Length) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        static bool WriteViaPowerShell(string payload, out string message)
        {
            message = "";
            try
            {
                // ---------- 1. 在 C# 里算出完整的新 hosts ----------
                List<string> lines = new List<string>();
                try
                {
                    if (File.Exists(HostsPath))
                        lines.AddRange(File.ReadAllLines(HostsPath, Encoding.UTF8));
                }
                catch (Exception ex)
                {
                    message = "读取 hosts 失败：" + ex.Message;
                    return false;
                }

                // 安全检查 0：文件明明有内容却读出 0 行 —— 读取异常，
                // 继续写下去会把系统 hosts 清空（这个坑真的踩到了）。
                long fileLen = 0;
                try { fileLen = new FileInfo(HostsPath).Length; } catch { }
                if (fileLen > 0 && lines.Count == 0)
                {
                    message = "hosts 非空但读取结果为空，已中止写入（避免清空系统文件）";
                    Util.Log("hosts 写入中止：" + message);
                    return false;
                }

                // 去掉我们自己的旧块
                List<string> keep = new List<string>();
                bool skipping = false;
                foreach (string l in lines)
                {
                    string t = l.Trim();
                    if (t == BeginMark) { skipping = true; continue; }
                    if (t == EndMark) { skipping = false; continue; }
                    if (!skipping) keep.Add(l);
                }

                // 写入前保存原始 hosts 快照（仅首次），移除时整文件还原，保证一字不差。
                // 快照只存"去掉托管块后的原文"，用户自己加的条目也包含在内。
                string snapPath = Path.Combine(Util.DataDir, "hosts.orig");
                if (payload != null && !File.Exists(snapPath))
                {
                    try
                    {
                        Directory.CreateDirectory(Util.DataDir);
                        File.WriteAllLines(snapPath, keep.ToArray(), new UTF8Encoding(false));
                        Util.Log("hosts 原始内容已快照：" + keep.Count + " 行");
                    }
                    catch (Exception exSnap) { Util.Log("hosts 快照失败: " + exSnap.Message); }
                }

                // 追加新块（如果 payload 为空就是只删除）
                bool addedBlank = false;
                string body = null;
                if (payload != null)
                {
                    body = payload.TrimEnd('\r', '\n');
                    addedBlank = keep.Count > 0 && keep[keep.Count - 1].Trim().Length > 0;
                    if (addedBlank) keep.Add("");
                    // payload 以换行结尾，Split 会多出一个空元素——写进去就是块后多一行空行
                    if (body.Length > 0)
                        keep.AddRange(body.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None));
                }
                else
                {
                    // 只删除：优先按快照整文件精确还原；没有快照再按 state 兜底
                    bool restored = false;
                    try
                    {
                        if (File.Exists(snapPath))
                        {
                            string[] snap = File.ReadAllLines(snapPath, Encoding.UTF8);
                            if (SameLines(keep, snap))
                            {
                                keep = new List<string>(snap);
                                restored = true;
                                Util.Log("hosts 按快照精确还原（" + snap.Length + " 行）");
                            }
                            else
                            {
                                Util.Log("hosts 快照与当前内容不一致（加速期间被改过），只剥离托管块");
                            }
                            File.Delete(snapPath);
                        }
                    }
                    catch { }

                    if (!restored)
                    {
                        // 精确去掉"上次写入时为分隔块而加的那一个空行"，
                        // 用户 hosts 末尾原有的空行一律保留（之前误删过 13 行）。
                        bool needDrop = false;
                        try
                        {
                            string st = Path.Combine(Util.DataDir, "hosts.state");
                            if (File.Exists(st)) needDrop = File.ReadAllText(st).Trim() == "1";
                        }
                        catch { }
                        if (needDrop && keep.Count > 0 && keep[keep.Count - 1].Trim().Length == 0)
                            keep.RemoveAt(keep.Count - 1);
                    }
                    try { File.Delete(Path.Combine(Util.DataDir, "hosts.state")); } catch { }
                }

                // 记下这次写入是否在块前加了空行，删除时据此精确还原
                if (payload != null)
                {
                    try
                    {
                        Directory.CreateDirectory(Util.DataDir);
                        File.WriteAllText(Path.Combine(Util.DataDir, "hosts.state"), addedBlank ? "1" : "0");
                    }
                    catch { }
                }

                // 安全检查：新内容不该凭空变空
                int realCount = 0;
                foreach (string l in keep)
                {
                    string t = l.Trim();
                    if (t.Length > 0 && !t.StartsWith("#")) realCount++;
                }
                if (keep.Count == 0 || (payload != null && realCount == 0))
                {
                    message = "生成的新 hosts 为空，已中止（避免破坏系统文件）";
                    Util.Log("hosts 写入中止：" + message);
                    return false;
                }

                // 安全检查 2：写入前的原始行数不能大幅缩水。
                // 之前某次读取到空内容，导致标准注释和 localhost 条目被整段清掉。
                // 这里要求"保留的原始行数"至少是"原文件行数 - 托管块行数"。
                int ownBlockLines = 0;
                bool inOwn = false;
                foreach (string l in lines)
                {
                    string t = l.Trim();
                    if (t == BeginMark) { inOwn = true; ownBlockLines++; continue; }
                    if (t == EndMark) { inOwn = false; ownBlockLines++; continue; }
                    if (inOwn) ownBlockLines++;
                }
                int expectKeep = lines.Count - ownBlockLines;
                int payloadLines = (body != null && body.Length > 0)
                    ? body.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None).Length : 0;
                int actualKeep = keep.Count - payloadLines;
                // 删除时可能精确去掉 1 个分隔空行，允许 -1
                if (expectKeep > 0 && actualKeep < expectKeep - (payload == null ? 1 : 0))
                {
                    message = "新 hosts 比原来少了 " + (expectKeep - actualKeep) + " 行，已中止（防止误删用户条目）";
                    Util.Log("hosts 写入中止：" + message);
                    return false;
                }

                // ---------- 2. 写临时文件 ----------
                // 之前写 %TEMP%，在部分机器上 Temp 目录被 ACL / 安全软件锁住，
                // File.WriteAllLines 直接抛异常（"对路径 ...\Temp\ghb_hosts_xxx.txt 的访问被拒绝"），
                // 异常一路往上抛，界面表现为"写入失败 + 未响应"。
                // 现在：优先写程序数据目录，并整体兜住异常——失败就立刻返回，不再往上抛。
                string temp = null;
                try
                {
                    Directory.CreateDirectory(Util.DataDir);
                    temp = Path.Combine(Util.DataDir, "ghb_hosts_write.txt");
                    File.WriteAllLines(temp, keep.ToArray(), new UTF8Encoding(false));
                    Util.Log("hosts 新内容已写入临时文件：" + temp + "（" + keep.Count + " 行）");
                }
                catch (Exception exTemp)
                {
                    message = "写临时文件失败（" + Path.GetFileName(temp ?? "") + "）：" + exTemp.Message;
                    Util.Log("hosts 写入中止：" + message);
                    try { if (temp != null && File.Exists(temp)) File.Delete(temp); } catch { }
                    return false;
                }

                // ---------- 3. 提权复制 ----------
                // ---------- 3. 写入 hosts ----------
                // 先尝试**直接写**：很多机器的 hosts 对 BUILTIN\Users 组开放写权限，
                // 这样完全不用弹 UAC。之前一律走 runas，UAC 期间主窗口被挡住，
                // 用户看到的就是"一写入就卡死"。
                bool directOk = false;
                try
                {
                    File.Copy(temp, HostsPath, true);
                    directOk = true;
                    Util.Log("hosts 直接写入成功（无需提权）");
                    FlushDnsCache();
                }
                catch (Exception exDirect)
                {
                    Util.Log("hosts 直接写入失败：" + exDirect.Message);
                }

                if (!directOk)
                {
                    // 用户要求：需要管理员权限时**不要自动弹 UAC**，直接返回失败让界面提示。
                    message = "需要管理员权限才能修改 hosts。请右键本程序选择「以管理员身份运行」后重试。";
                    Util.Log("hosts 写入需要管理员权限，已按要求不自动提权");
                    try { File.Delete(temp); } catch { }
                    return false;
                }

                try { File.Delete(temp); } catch { }

                // ---------- 4. 验证 ----------
                if (!IsApplied() && payload != null)
                {
                    message = "写入后没找到托管块，可能被其他程序覆盖了";
                    return false;
                }

                message = payload != null ? "已写入 hosts（" + realCount + " 条）" : "已从 hosts 移除";
                Util.Log("hosts 更新：" + message);
                return true;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                Util.Log("写 hosts 异常: " + ex);
                return false;
            }
        }

        [System.Runtime.InteropServices.DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
        static extern uint DnsFlushResolverCache();

        /// <summary>刷 DNS 解析缓存（普通权限即可，不需要管理员）。</summary>
        static void FlushDnsCache()
        {
            try { DnsFlushResolverCache(); }
            catch { }
        }

        static int CountLines(string s)
        {
            int n = 0;
            foreach (string l in s.Split('\n'))
            {
                string t = l.Trim();
                if (t.Length > 0 && !t.StartsWith("#")) n++;
            }
            return n;
        }

        // ---------------------------------------------------------------- 测速
        /// <summary>
        /// 测出每个域名的优选 IP。
        ///
        /// 增量策略：先看 hosts 里现有的 IP 还能不能用，
        ///   - 能用 → 原样保留，不参与测速（省时间，也避免把好 IP 换成抖动的）
        ///   - 不能用 / 本来就没有 → 才去重新优选
        ///
        /// keepExisting=false 时强制全部重测（用户点"刷新 IP"就是这种语义）。
        /// </summary>
        /// <summary>
        /// 测出每个域名的优选 IP。
        ///
        /// 规则（按用户要求）：
        ///   1. 先测 hosts 里**当前正在用的** IP 质量
        ///   2. 质量达标（>= GoodEnoughScore）→ 直接沿用，**不测其他候选**
        ///   3. 不达标 / 已经失效 → 才去测全部候选，选最优的
        ///
        /// 这样绝大多数更新只是"确认现有 IP 还行"，耗时 1~2 秒；
        /// 只有真的坏了才走完整测速（5~10 秒）。
        ///
        /// keepExisting=false（用户点"刷新 IP"）时跳过第 1、2 步，强制全测。
        /// </summary>
        public static Dictionary<string, string> ProbeBest(bool keepExisting = true,
            Action<string, string> onDomainDone = null)
        {
            Dictionary<string, string> result = new Dictionary<string, string>();

            // 读当前 hosts 里正在用的 IP
            Dictionary<string, string> current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (Entry e in ReadEntries()) current[e.Domain] = e.Ip;
            }
            catch { }

            List<string> needProbe = new List<string>();

            // ---- 第一步：当前 IP 还够好就沿用 ----
            foreach (string d in WebDomains)
            {
                string curIp;
                if (!keepExisting || !current.TryGetValue(d, out curIp) || string.IsNullOrEmpty(curIp))
                {
                    needProbe.Add(d);
                    continue;
                }

                // 用网页评估器快速测 1 轮（TCP + TLS + TTFB），拿到分数
                double score = -1;
                try
                {
                    WebIpQuality q = WebIpQualityEvaluator.EvaluateAsync(curIp, d, "/", 1, 4000)
                                                          .GetAwaiter().GetResult();
                    if (q != null && q.Passed) score = q.Score;
                }
                catch { }

                if (score >= GoodEnoughScore)
                {
                    result[d] = curIp;
                    Util.Log("hosts 沿用：{0} → {1}（质量 {2:0.0} 分，达标）", d, curIp, score);
                    if (onDomainDone != null) { try { onDomainDone(d, curIp); } catch { } }
                }
                else
                {
                    needProbe.Add(d);
                    Util.Log("hosts 需重测：{0} 的现有 IP {1} 质量 {2}，低于 {3} 分",
                        d, curIp, score < 0 ? "不可用" : (score.ToString("0.0") + " 分"), GoodEnoughScore);
                }
            }

            if (needProbe.Count == 0) return result;

            // ---- 第二步：只对需要更新的域名做完整优选（并行）----
            System.Threading.Tasks.Task[] tasks = new System.Threading.Tasks.Task[needProbe.Count];
            for (int i = 0; i < needProbe.Count; i++)
            {
                string d = needProbe[i];
                tasks[i] = System.Threading.Tasks.Task.Run(delegate
                {
                        List<string> ips = null;
                    try
                    {
                        System.Threading.Tasks.Task<List<string>> t =
                            System.Threading.Tasks.Task.Run(async delegate
                            {
                                return await IpPicker.PickAllAsync(d, 443, System.Threading.CancellationToken.None)
                                                     .ConfigureAwait(false);
                            });
                        if (t.Wait(12000)) ips = t.Result;
                        if (ips != null && ips.Count > 0)
                        {
                            lock (result) { result[d] = ips[0]; }
                            Util.Log("hosts 优选 {0} → {1}（{2} 个可用）", d, ips[0], ips.Count);
                            if (onDomainDone != null) { try { onDomainDone(d, ips[0]); } catch { } }
                        }
                        else
                        {
                            Util.Log("hosts 优选 {0} 失败，跳过", d);
                            if (onDomainDone != null) { try { onDomainDone(d, ""); } catch { } }
                        }
                    }
                    catch (Exception ex)
                    {
                        Util.Log("hosts 优选 {0} 异常: {1}", d, ex.Message);
                        if (onDomainDone != null) { try { onDomainDone(d, ""); } catch { } }
                    }
                });
            }

            try { System.Threading.Tasks.Task.WaitAll(tasks, 20000); }
            catch { }
            return result;
        }

        /// <summary>现有 IP 质量达到这个分数就沿用，不再测其他候选</summary>
        public const double GoodEnoughScore = 70;
    }
}
