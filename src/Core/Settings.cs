using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace GhBooster
{
    public sealed class MirrorDef
    {
        public string Name;
        public string Prefix;      // https://ghfast.top
        public bool Enabled = true;
        public string Note = "";
        public bool Builtin = false;
        // 镜像分类：dl=下载镜像  git=Git 镜像
        public string Kind = "dl";
        // 运行期统计
        public double SpeedScore = 0;    // bytes/sec 估算
        public int FailCount = 0;
        public int OkCount = 0;
        public DateTime LastProbe = DateTime.MinValue;
        public int LatencyMs = -1;      // 最近一次测速延迟（-1=未测/失败）

        public MirrorDef() { }
        public MirrorDef(string name, string prefix, string note)
        {
            Name = name; Prefix = prefix.TrimEnd('/'); Note = note;
        }

        public string Build(string originalUrl)
        {
            return Prefix + "/" + originalUrl;
        }

        public override string ToString() { return Name + "  " + Prefix; }
    }


    public sealed class AppSettings
    {
        public List<MirrorDef> Mirrors = new List<MirrorDef>();
        public int Connections = 5;        // 镜像模式并发（规格默认 5；IP 模式运行时强制 1）
        public string SaveDir = "";
        public string CloneDir = "";
        public string LastCloneUrl = "";
        public bool ProxyEnabled = false;
        public const int DefaultProxyPort = 8899;   // 全项目唯一默认端口
        public int ProxyPort = DefaultProxyPort;
        public bool SetSystemProxy = false;
        public bool GlobalEnv = false;          // 全局加速：写 HTTP(S)_PROXY 环境变量
        public bool AutoHosts = false;          // 自动 IP 优选：把 GitHub 域名写进 hosts 指向最优 IP
        public bool WatchClipboard = true;
        public bool AutoStart = false;
        public bool MinimizeToTray = true;
        // 克隆页的三个开关，下次打开保持上次的选择
        public bool CloneUseMirror = true;
        // 下载线路策略：0=自动推荐 1=IP加速 2=镜像加速（规格默认镜像）
        public int DownloadLineMode = 0;
        // 网页加速页：0=镜像 1=IP 加速（Next UI 使用；默认 IP）
        public int WebLineMode = 1;
        // 网络出口模式：0=IP 直连（走 hosts 优选） 1=系统代理（默认 IP 直连）
        public int WebExitMode = 0;
        // hosts 定时刷新（规格：收归高级设置）
        public bool AutoRefreshHosts = true;
        public bool CloneShallow = false;
        public bool ClonePartial = false;
        public List<string> DisabledMirrors = new List<string>();
        // 镜像节点管理中心：默认自动选择延迟最低节点
        public bool MirrorAutoSelect = true;
        // 设置页镜像管理当前标签：dl=下载镜像 git=Git 镜像（记住上次选择）
        public string MirrorTab = "dl";
        // 首次启动已做全量测速（之后只手动触发）
        public bool FirstRunProbeDone = false;

        // ---- 系统代理快照 ----
        // 启用加速前把用户原有的代理配置记下来，关闭时原样恢复。
        // 否则用户如果本来配了公司代理或自己的 PAC，被我们一改就永久丢了。
        public bool ProxyBackupValid = false;
        public int BackupProxyEnable = 0;
        public string BackupProxyServer = "";
        public string BackupAutoConfigURL = "";
        public string BackupProxyOverride = "";

        // ---- 代理所有权（P0）----
        // 只有 ProxyOwned=true 时，关闭加速才允许"恢复快照"。
        // 没有所有权证明时一律 no-op——绝不按"用户没有代理"去清理，
        // 否则用户自己配的 7890 / PAC 会被当成残留删掉。
        public bool ProxyOwned = false;

        // ---- 环境变量快照（P0-03）----
        // 同样是所有权语义：只有 EnvProxyOwned=true 才恢复快照。
        public bool EnvProxyOwned = false;
        public string BackupEnvHttp = "";
        public string BackupEnvHttps = "";
        public string BackupEnvAll = "";
        public string BackupEnvNoProxy = "";
        public bool BackupEnvHttpExisted = false;
        public bool BackupEnvHttpsExisted = false;
        public bool BackupEnvAllExisted = false;
        public bool BackupEnvNoProxyExisted = false;

        /// <summary>按分类取「启用」的镜像：dl=下载镜像，git=Git 镜像。</summary>
        public List<MirrorDef> MirrorsOfKind(string kind)
        {
            List<MirrorDef> r = new List<MirrorDef>();
            foreach (MirrorDef m in Mirrors)
                if (m.Enabled && (m.Kind ?? "dl") == kind) r.Add(m);
            return r;
        }

        /// <summary>下载用镜像；下载分类为空时回退到全部启用的镜像。</summary>
        public List<MirrorDef> DownloadMirrors()
        {
            List<MirrorDef> r = MirrorsOfKind("dl");
            if (r.Count == 0) foreach (MirrorDef m in Mirrors) if (m.Enabled) r.Add(m);
            return r;
        }

        /// <summary>Git 克隆用镜像；Git 分类为空时回退到下载分类 / 全部启用。</summary>
        public List<MirrorDef> GitMirrors()
        {
            List<MirrorDef> r = MirrorsOfKind("git");
            if (r.Count == 0) r = DownloadMirrors();
            return r;
        }

        public static AppSettings Default()        {
            AppSettings s = new AppSettings();
            // 内置下载镜像池（参考 release-downloader v1.7.2 的线路列表扩充）
            s.Mirrors.Add(new MirrorDef("ghfast", "https://ghfast.top", "主力，国内快") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("gh-proxy", "https://gh-proxy.com", "稳定，可分摊") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("ghproxy.net", "https://ghproxy.net", "备用") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("ghproxy.cc", "https://ghproxy.cc", "备用") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("gh.llkk.cc", "https://gh.llkk.cc", "备用") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("gh-proxy.org", "https://gh-proxy.org", "备用") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("ghp.ci", "https://ghp.ci", "备用") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("ghproxy.cfd", "https://ghproxy.cfd", "备用") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("gh-proxy.net", "https://gh-proxy.net", "备用") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("gitmirror", "https://gitmirror.com", "备用") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("moeyy", "https://moeyy.cn", "备用") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("gh.ddlc.top", "https://gh.ddlc.top", "备用") { Builtin = true, Kind = "dl" });
            s.Mirrors.Add(new MirrorDef("gh.api.99988866", "https://gh.api.99988866.xyz", "备用") { Builtin = true, Kind = "dl" });
            // Git 分类默认节点（内置：可禁用，不可删）
            s.Mirrors.Add(new MirrorDef("ghfast", "https://ghfast.top", "Git 镜像加速") { Builtin = true, Kind = "git" });
            s.Mirrors.Add(new MirrorDef("gh-proxy", "https://gh-proxy.com", "Git 备选") { Builtin = true, Kind = "git" });
            s.SaveDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            s.CloneDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "GitHub");
            // 规格：下载/克隆默认镜像加速；网页加速默认 IP 加速；修改 hosts 默认开启
            s.DownloadLineMode = 0;
            s.CloneUseMirror = true;
            s.Connections = 5;
            s.AutoHosts = true;
            s.MirrorAutoSelect = true;
            s.MirrorTab = "dl";
            s.WebLineMode = 1;
            s.WebExitMode = 0;
            s.AutoRefreshHosts = true;
            return s;
        }
    }

    public static class SettingsStore
    {
        public static string FilePath
        {
            get { return Path.Combine(Util.DataDir, "settings.json"); }
        }

        public static AppSettings Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return AppSettings.Default();
                string json = File.ReadAllText(FilePath, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 4 * 1024 * 1024;
                AppSettings s = ser.Deserialize<AppSettings>(json);
                if (s == null) return AppSettings.Default();
                if (s.Mirrors == null || s.Mirrors.Count == 0) s.Mirrors = AppSettings.Default().Mirrors;
                if (string.IsNullOrEmpty(s.SaveDir)) s.SaveDir = AppSettings.Default().SaveDir;
                if (string.IsNullOrEmpty(s.CloneDir)) s.CloneDir = AppSettings.Default().CloneDir;
                // 老配置里没有 Builtin 标记的，按名字认一下内置镜像
                foreach (MirrorDef m in s.Mirrors)
                {
                    if (!m.Builtin && (m.Prefix == "https://ghfast.top" || m.Prefix == "https://gh-proxy.com" || m.Prefix == "https://ghproxy.net"))
                        m.Builtin = true;
                    if (string.IsNullOrEmpty(m.Note)) m.Note = "";
                }
                // 内置镜像池已扩充：老配置补齐缺失的内置下载镜像（不覆盖用户已有/自定义）
                foreach (MirrorDef d in AppSettings.Default().Mirrors)
                {
                    if (d.Kind != "dl") continue;
                    bool exists = false;
                    foreach (MirrorDef m in s.Mirrors) { if (m.Prefix == d.Prefix) { exists = true; break; } }
                    if (!exists) s.Mirrors.Add(new MirrorDef(d.Name, d.Prefix, d.Note) { Builtin = true, Kind = "dl", Enabled = true });
                }
                // 【小问题】越界时夹到合法范围，而不是重置成 5（用户设了 100 会被莫名打回 5）
                if (s.Connections < 1) s.Connections = 1;
                else if (s.Connections > 64) s.Connections = 64;
                if (s.WebLineMode != 0 && s.WebLineMode != 1) s.WebLineMode = 1;
                if (s.MirrorTab != "dl" && s.MirrorTab != "git") s.MirrorTab = "dl";
                return s;
            }
            catch (Exception ex)
            {
                Util.Log("读取设置失败: " + ex.Message);
                return AppSettings.Default();
            }
        }

        public static void Save(AppSettings s)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 4 * 1024 * 1024;
                string json = ser.Serialize(s);

                // 原子写：先写临时文件再替换。
                // 直接 File.WriteAllText 覆盖时，如果写到一半崩溃/断电，
                // 留下的是半个 JSON，下次启动解析失败会静默回退默认值，
                // 用户的下载目录、镜像配置全丢。
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));

                if (File.Exists(FilePath))
                {
                    try { File.Replace(tmp, FilePath, FilePath + ".bak"); }
                    catch { File.Copy(tmp, FilePath, true); try { File.Delete(tmp); } catch { } }
                }
                else
                {
                    File.Move(tmp, FilePath);
                }
            }
            catch (Exception ex) { Util.Log("保存设置失败: " + ex.Message); }
        }
    }
}
