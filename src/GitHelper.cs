using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    public static class GitHelper
    {
        static string _cached;

        public static string FindGit()
        {
            if (_cached != null && File.Exists(_cached)) return _cached;
            // 1) 本软件目录下的便携 git（便携版结构：<app>\MinGit\cmd\git.exe）
            string[] rel =
            {
                @"MinGit\cmd\git.exe",
                @"MinGit\bin\git.exe",
                @"vendor\mingit\cmd\git.exe"
            };
            foreach (string r in rel)
            {
                string p = Path.Combine(Util.AppDir, r);
                if (File.Exists(p)) { _cached = p; return p; }
            }
            // 2) 系统 PATH
            try
            {
                string path = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (string dir in path.Split(';'))
                {
                    if (string.IsNullOrEmpty(dir)) continue;
                    try
                    {
                        string p = Path.Combine(dir.Trim(), "git.exe");
                        if (File.Exists(p)) { _cached = p; return p; }
                    }
                    catch { }
                }
            }
            catch { }
            // 3) 常见安装位置
            string[] common =
            {
                @"C:\Program Files\Git\cmd\git.exe",
                @"C:\Program Files (x86)\Git\cmd\git.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Git\cmd\git.exe")
            };
            foreach (string p in common) if (File.Exists(p)) { _cached = p; return p; }
            return null;
        }

        /// <summary>取 git 版本号（带超时，被杀软卡住时不会拖死 UI）</summary>
        public static string Version()
        {
            string git = FindGit();
            if (git == null) return null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(git, "--version");
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return null;

                    // 【P1-17】先把进程跑完再读输出。
                    // 之前是 `ReadLine()` 先阻塞等待 —— 如果 git 被安全软件挂住，
                    // 这个 ReadLine 会一直不返回，后面的 WaitForExit(5000) 根本没机会执行。
                    if (!p.WaitForExit(5000))
                    {
                        try { p.Kill(); } catch { }
                        Util.Log("git --version 超时（5 秒），已终止");
                        return null;
                    }

                    string s = p.StandardOutput.ReadToEnd().Trim();
                    int nl = s.IndexOfAny(new char[] { '\r', '\n' });
                    if (nl > 0) s = s.Substring(0, nl);
                    return string.IsNullOrEmpty(s) ? null : s.Trim();
                }
            }
            catch { return null; }
        }

        /// <summary>生成 -c 形式的镜像加速参数（不改动全局配置）</summary>
        public static void AppendMirrorArgs(List<string> args, MirrorDef mirror)
        {
            if (mirror == null || string.IsNullOrEmpty(mirror.Prefix)) return;
            string from = "https://github.com/";
            string to = mirror.Prefix + "/https://github.com/";
            args.Add("-c");
            args.Add("url." + to + ".insteadOf=" + from);
        }

        public sealed class RunResult
        {
            public int ExitCode;
            public string Output;
            public bool Ok { get { return ExitCode == 0; } }
        }


        /// <summary>
        /// 生成一份"去掉 insteadOf 规则"的临时 git 配置，供克隆时使用。
        ///
        /// 【P2-04】之前直接 `GIT_CONFIG_GLOBAL=NUL` 全盘隔离，副作用太大：
        ///   - credential.helper 没了 → 私有仓库无法认证
        ///   - core.longpaths 没了 → Windows 长路径仓库报错
        ///   - user.name/email 没了 → 某些操作会失败
        ///
        /// 真正要解决的只是「用户全局的 url.*.insteadOf 覆盖了我们选的镜像」。
        /// 所以只过滤掉这一类配置，其余原样保留。
        ///
        /// 返回临时配置文件路径；没有全局配置或没有 insteadOf 时返回 null（不隔离）。
        /// </summary>
        static string BuildIsolatedGitConfig()
        {
            try
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (string.IsNullOrEmpty(home)) return null;
                string globalPath = Path.Combine(home, ".gitconfig");
                if (!File.Exists(globalPath)) return null;

                string[] lines = File.ReadAllLines(globalPath, Encoding.UTF8);
                List<string> keep = new List<string>();
                bool sawInsteadOf = false;
                bool skipSection = false;

                foreach (string raw in lines)
                {
                    string line = raw.Trim();

                    // 段头：[url "https://..."], [url.https://...]
                    if (line.StartsWith("[", StringComparison.Ordinal))
                    {
                        skipSection = line.StartsWith("[url ", StringComparison.OrdinalIgnoreCase) ||
                                      line.StartsWith("[url.", StringComparison.OrdinalIgnoreCase);
                        // 段头本身保留（后面可能还有非 insteadOf 的键）
                        keep.Add(raw);
                        continue;
                    }

                    if (skipSection && line.IndexOf("insteadof", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        sawInsteadOf = true;
                        continue;   // 只丢这一行
                    }

                    keep.Add(raw);
                }

                if (!sawInsteadOf) return null;   // 没有冲突，不用隔离

                string tmp = Path.Combine(Path.GetTempPath(), "ghb_gitconfig_" +
                                          Guid.NewGuid().ToString("N").Substring(0, 8) + ".cfg");
                File.WriteAllLines(tmp, keep.ToArray(), new UTF8Encoding(false));
                Util.Log("已生成隔离的 git 配置（去掉了全局 insteadOf）：" + tmp);
                return tmp;
            }
            catch (Exception ex)
            {
                Util.Log("生成隔离 git 配置失败: " + ex.Message);
                return null;
            }
        }
        public static async Task<RunResult> RunAsync(string gitExe, List<string> args, string workDir,
                                                     Action<string> onLine, CancellationToken ct)
        {
            ProcessStartInfo psi = new ProcessStartInfo(gitExe);
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            if (!string.IsNullOrEmpty(workDir) && Directory.Exists(workDir)) psi.WorkingDirectory = workDir;
            foreach (string a in args) psi.Arguments += Quote(a) + " ";
            // git 需要这些环境变量才能正常输出进度
            psi.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            psi.EnvironmentVariables["GCM_INTERACTIVE"] = "never";
            psi.EnvironmentVariables["LC_ALL"] = "C.UTF-8";

            // 【P2-04】只隔离「全局 insteadOf 规则」，不要全盘禁掉用户配置。
            //
            // 用户机器上常有 `url.https://某镜像/https://github.com/.insteadOf`，
            // 它和我们用 -c 传入的 insteadOf 冲突时，git 会采用全局那条，
            // 导致"程序选 ghfast，实际走 gh-proxy"。
            //
            // 但如果直接 GIT_CONFIG_GLOBAL=NUL，会连带丢掉：
            //   credential.helper（私有仓库无法认证）、core.longpaths（长路径报错）。
            //
            // 所以：生成一份"去掉 insteadOf、其余保留"的临时配置，只替换 GIT_CONFIG_GLOBAL。
            // 没有冲突时（返回 null）就完全不动，用用户自己的配置。
            try
            {
                string iso = BuildIsolatedGitConfig();
                if (!string.IsNullOrEmpty(iso))
                    psi.EnvironmentVariables["GIT_CONFIG_GLOBAL"] = iso;
            }
            catch { }

            StringBuilder sb = new StringBuilder();
            object lockObj = new object();

            using (Process p = new Process())
            {
                p.StartInfo = psi;
                p.OutputDataReceived += delegate (object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (lockObj) sb.AppendLine(e.Data);
                    if (onLine != null) { try { onLine(e.Data); } catch { } }
                };
                p.ErrorDataReceived += delegate (object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (lockObj) sb.AppendLine(e.Data);
                    if (onLine != null) { try { onLine(e.Data); } catch { } }
                };
                if (!p.Start()) throw new Exception("无法启动 git");
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();

                while (!p.WaitForExit(200))
                {
                    if (ct.IsCancellationRequested)
                    {
                        try { p.Kill(); } catch { }
                        break;
                    }
                }
                try { p.WaitForExit(); } catch { }
                string outp;
                lock (lockObj) outp = sb.ToString();
                return new RunResult { ExitCode = p.HasExited ? p.ExitCode : -1, Output = outp };
            }
        }

        static string Quote(string s)
        {
            if (s.Length == 0) return "\"\"";
            if (s.IndexOf(' ') < 0 && s.IndexOf('"') < 0) return s;
            return "\"" + s.Replace("\"", "\\\"") + "\"";
        }

        /// <summary>写全局 gitconfig 的加速规则（可选，默认不用）</summary>
        public static async Task<bool> EnableGlobalMirrorAsync(MirrorDef m, Action<string> log)
        {
            string git = FindGit();
            if (git == null) return false;
            List<string> a1 = new List<string> { "config", "--global", "--replace-all",
                "url." + m.Prefix + "/https://github.com/.insteadOf", "https://github.com/" };
            await RunAsync(git, a1, null, log, CancellationToken.None).ConfigureAwait(false);
            List<string> a2 = new List<string> { "config", "--global", "--replace-all",
                "url.https://github.com/.pushInsteadOf", "https://github.com/" };
            await RunAsync(git, a2, null, log, CancellationToken.None).ConfigureAwait(false);
            return true;
        }

        public static async Task DisableGlobalMirrorAsync(Action<string> log)
        {
            string git = FindGit();
            if (git == null) return;
            List<string> a = new List<string> { "config", "--global", "--remove-section",
                "url." + "https://github.com/" };
            await RunAsync(git, a, null, log, CancellationToken.None).ConfigureAwait(false);
            List<string> b = new List<string> { "config", "--global", "--get-regexp", "^url\\..*insteadof" };
            RunResult r = await RunAsync(git, b, null, log, CancellationToken.None).ConfigureAwait(false);
            foreach (string line in r.Output.Split('\n'))
            {
                string ln = line.Trim();
                if (ln.Length == 0) continue;
                int sp = ln.IndexOf(' ');
                if (sp <= 0) continue;
                string key = ln.Substring(0, sp);
                if (key.StartsWith("url.", StringComparison.OrdinalIgnoreCase) &&
                    key.EndsWith("insteadof", StringComparison.OrdinalIgnoreCase) &&
                    ln.IndexOf("ghfast", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    List<string> un = new List<string> { "config", "--global", "--unset-all", key };
                    await RunAsync(git, un, null, log, CancellationToken.None).ConfigureAwait(false);
                }
            }
        }

        public static bool IsRepo(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) return false;
                return Directory.Exists(Path.Combine(dir, ".git"));
            }
            catch { return false; }
        }

        public static string NormalizeRepoUrl(string input)
        {
            string u = (input ?? "").Trim().Trim('"');
            if (u.Length == 0) return "";
            if (u.StartsWith("git@github.com:"))
                u = "https://github.com/" + u.Substring("git@github.com:".Length);
            if (u.StartsWith("https://github.com/") == false && u.StartsWith("http://github.com/") == false)
            {
                if (u.IndexOf('.') < 0 || u.IndexOf(' ') >= 0)
                {
                    // 形如 owner/repo
                    if (u.Count('/') == 1 && u.IndexOf('.') < 0)
                        u = "https://github.com/" + u;
                }
            }
            if (!u.EndsWith(".git")) { }
            return u;
        }

        public static string RepoName(string url)
        {
            string u = (url ?? "").TrimEnd('/');
            if (u.EndsWith(".git")) u = u.Substring(0, u.Length - 4);
            int i = u.LastIndexOf('/');
            string n = i >= 0 ? u.Substring(i + 1) : u;
            if (n.Length == 0) n = "repo";
            return n;
        }
    }

    public static class StringExt
    {
        public static int Count(this string s, char c)
        {
            int n = 0;
            foreach (char x in s) if (x == c) n++;
            return n;
        }
    }
}
