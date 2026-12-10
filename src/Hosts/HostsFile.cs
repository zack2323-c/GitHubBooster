using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GhBooster
{
    /// <summary>
    /// hosts 文件的统一入口：路径、托管块标记、解析、原子写。
    ///
    /// 以前这些能力散在 HostsManager / HostsUtil 里：
    ///   - 路径算了两次（SpecialFolder.System vs SpecialFolder.Windows + System32）
    ///   - 托管块解析写了两套（IsApplied / ReadEntries / LastUpdated / HostsUtil.Inspect）
    ///   - 写入的"临时文件 + 直接复制 + 无权限提示"在 HostsManager 里手工拼
    /// 现在统一到这里，其它文件只调用。
    /// </summary>
    internal static class HostsFile
    {
        public static readonly string Path = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");

        public const string BeginMark = "# >>> GitHubBooster (auto-managed, do not edit) >>>";
        public const string EndMark = "# <<< GitHubBooster (auto-managed) <<<";

        public static string ReadText()
        {
            try { return File.Exists(Path) ? File.ReadAllText(Path, Encoding.UTF8) : ""; }
            catch { return ""; }
        }

        public static bool HasBlock(string text)
        {
            return !string.IsNullOrEmpty(text) && text.IndexOf(BeginMark, StringComparison.Ordinal) >= 0;
        }

        /// <summary>当前 hosts 里是否存在本程序的托管块</summary>
        public static bool IsApplied()
        {
            return HasBlock(ReadText());
        }

        /// <summary>去掉托管块，返回剩余行（保持原有顺序与空行）</summary>
        public static List<string> StripBlock(IEnumerable<string> lines)
        {
            List<string> keep = new List<string>();
            bool skipping = false;
            foreach (string l in lines)
            {
                string t = l.Trim();
                if (t == BeginMark) { skipping = true; continue; }
                if (t == EndMark) { skipping = false; continue; }
                if (!skipping) keep.Add(l);
            }
            return keep;
        }

        /// <summary>提取托管块内的行（不含首尾标记），供 ReadEntries / LastUpdated 共用。</summary>
        public static List<string> ExtractBlock(IEnumerable<string> lines)
        {
            List<string> r = new List<string>();
            bool inBlock = false;
            foreach (string l in lines)
            {
                string t = l.Trim();
                if (t == BeginMark) { inBlock = true; continue; }
                if (t == EndMark) { inBlock = false; continue; }
                if (inBlock) r.Add(l);
            }
            return r;
        }

        /// <summary>托管块的行数（含首尾标记），用于写入前的行数安全校验</summary>
        public static int BlockLineCount(IEnumerable<string> lines)
        {
            int n = 0;
            bool inBlock = false;
            foreach (string l in lines)
            {
                string t = l.Trim();
                if (t == BeginMark) { inBlock = true; n++; continue; }
                if (t == EndMark) { inBlock = false; n++; continue; }
                if (inBlock) n++;
            }
            return n;
        }

        /// <summary>
        /// 把完整 hosts 内容原子写入：
        ///   1. 先写到程序数据目录的临时文件（%TEMP% 可能被 ACL 锁住）
        ///   2. 直接复制到 hosts（很多机器对 Users 组开放写权限，不需要 UAC）
        ///   3. 没有权限时不自动提权，返回明确提示
        /// </summary>
        public static bool WriteAtomic(IList<string> lines, out string message)
        {
            message = "";
            string temp = null;
            try
            {
                Directory.CreateDirectory(Util.DataDir);
                temp = System.IO.Path.Combine(Util.DataDir, "ghb_hosts_write.txt");
                string[] arr = new string[lines.Count];
                lines.CopyTo(arr, 0);
                File.WriteAllLines(temp, arr, new UTF8Encoding(false));
                Util.Log("hosts 新内容已写入临时文件：" + temp + "（" + arr.Length + " 行）");
            }
            catch (Exception ex)
            {
                message = "写临时文件失败：" + ex.Message;
                Util.Log("hosts 写入中止：" + message);
                try { if (temp != null && File.Exists(temp)) File.Delete(temp); } catch { }
                return false;
            }

            try
            {
                File.Copy(temp, Path, true);
                Util.Log("hosts 直接写入成功（无需提权）");
                try { DnsRepair.FlushDns(); } catch { }
                return true;
            }
            catch (Exception ex)
            {
                Util.Log("hosts 直接写入失败：" + ex.Message);
                message = "需要管理员权限才能修改 hosts。请右键本程序选择「以管理员身份运行」后重试。";
                Util.Log("hosts 写入需要管理员权限，已按要求不自动提权");
                return false;
            }
            finally
            {
                try { File.Delete(temp); } catch { }
            }
        }
    }
}
