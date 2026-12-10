using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace GhBooster
{
    /// <summary>
    /// 用户级代理环境变量。
    ///
    /// 系统代理只对"读系统代理"的程序生效（浏览器、部分桌面软件）。
    /// VSCode 的扩展主机、Node.js、npm、git、pip 这些只认 HTTP(S)_PROXY 环境变量，
    /// 所以要让它们也走加速，必须写这两个变量。
    ///
    /// 【所有权语义·P0-03】
    /// 启用前把用户原有的值快照下来，关闭时**只有 EnvProxyOwned=true 才恢复快照**。
    /// 没有快照时一律 no-op —— 绝不再用"包含 127.0.0.1 就删"这种泛匹配，
    /// 那会把用户自己配的 127.0.0.1:7890 一起删掉。
    /// </summary>
    public static class ProxyEnv
    {
        const string RegPath = @"Environment";

        static readonly string[] Keys =
        {
            "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY",
            "http_proxy", "https_proxy", "all_proxy"
        };

        const string NoProxyKey = "NO_PROXY";
        const string NoProxyValue = "localhost,127.0.0.1,::1";

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern IntPtr SendMessageTimeout(IntPtr hWnd, int Msg, IntPtr wParam, string lParam,
                                                int fuFlags, int uTimeout, out IntPtr lpdwResult);

        static void Broadcast()
        {
            try
            {
                IntPtr r;
                SendMessageTimeout((IntPtr)0xffff, 0x001A /*WM_SETTINGCHANGE*/, IntPtr.Zero,
                                   "Environment", 2 /*SMTO_ABORTIFHUNG*/, 1000, out r);
            }
            catch { }
        }

        static AppSettings St { get { return MainForm.CurrentSettings; } }

        /// <summary>
        /// 环境变量是不是**我们**设的。
        ///
        /// 判断依据：有所有权标记 + 值等于我们自己的端口。
        /// 不再用"包含 127.0.0.1"——那个判断会把用户的 7890 误认成我们的。
        /// </summary>
        public static bool IsEnabled
        {
            get
            {
                try
                {
                    AppSettings s = St;
                    if (s == null || !s.EnvProxyOwned) return false;

                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegPath, false))
                    {
                        if (k == null) return false;
                        object v = k.GetValue("HTTPS_PROXY");
                        if (v == null) return false;

                        // 只认指向我们端口的
                        string expect = "127.0.0.1:" + s.ProxyPort;
                        return v.ToString().IndexOf(expect, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                catch { return false; }
            }
        }

        public static string CurrentValue()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegPath, false))
                {
                    if (k == null) return "";
                    object v = k.GetValue("HTTPS_PROXY");
                    return v == null ? "" : v.ToString();
                }
            }
            catch { return ""; }
        }

        /// <summary>写入用户环境变量（同时给大写和小写版本，Node 与 curl 都认）</summary>
        public static void Enable(int port)
        {
            string url = "http://127.0.0.1:" + port;
            try
            {
                AppSettings s = St;

                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegPath, true))
                {
                    if (k == null) throw new Exception("无法打开 HKCU 的 Environment 键");

                    // ---- 只在第一次接管时快照，重复启用不能把"我们自己的值"备份进去 ----
                    if (s != null && !s.EnvProxyOwned)
                    {
                        s.BackupEnvHttpExisted = k.GetValue("HTTP_PROXY") != null;
                        s.BackupEnvHttp = Exc(k, "HTTP_PROXY");
                        s.BackupEnvHttpsExisted = k.GetValue("HTTPS_PROXY") != null;
                        s.BackupEnvHttps = Exc(k, "HTTPS_PROXY");
                        s.BackupEnvAllExisted = k.GetValue("ALL_PROXY") != null;
                        s.BackupEnvAll = Exc(k, "ALL_PROXY");
                        s.BackupEnvNoProxyExisted = k.GetValue(NoProxyKey) != null;
                        s.BackupEnvNoProxy = Exc(k, NoProxyKey);
                        s.EnvProxyOwned = true;
                        try { SettingsService.Save(s); } catch { }

                        Util.Log("已备份用户原有环境变量（HTTPS_PROXY=" +
                                 (s.BackupEnvHttpsExisted ? s.BackupEnvHttps : "(空)") + "）");
                    }

                    foreach (string key in Keys) k.SetValue(key, url, RegistryValueKind.String);
                    k.SetValue(NoProxyKey, NoProxyValue, RegistryValueKind.String);
                }
                Broadcast();
                Util.Log("已设置代理环境变量 " + url);
            }
            catch (Exception ex)
            {
                Util.Log("设置代理环境变量失败: " + ex.Message);
                throw;
            }
        }

        static string Exc(RegistryKey k, string name)
        {
            object v = k.GetValue(name);
            return v == null ? "" : v.ToString();
        }

        /// <summary>
        /// 还原环境变量。
        ///
        /// 只有 EnvProxyOwned=true（确实是我们改的）才恢复快照；
        /// 否则直接返回，不碰用户任何变量。
        /// </summary>
        public static void Disable()
        {
            try
            {
                AppSettings s = St;
                if (s == null || !s.EnvProxyOwned)
                {
                    // 没有所有权：什么都不做。绝不"顺手清理"。
                    return;
                }

                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegPath, true))
                {
                    if (k == null) return;

                    Restore(k, "HTTP_PROXY", s.BackupEnvHttpExisted, s.BackupEnvHttp);
                    Restore(k, "HTTPS_PROXY", s.BackupEnvHttpsExisted, s.BackupEnvHttps);
                    Restore(k, "ALL_PROXY", s.BackupEnvAllExisted, s.BackupEnvAll);
                    Restore(k, NoProxyKey, s.BackupEnvNoProxyExisted, s.BackupEnvNoProxy);

                    // 小写版本我们没有单独快照，只有在"原值不存在"时才清掉
                    if (!s.BackupEnvHttpsExisted)
                    {
                        foreach (string lk in new string[] { "http_proxy", "https_proxy", "all_proxy" })
                        {
                            object v = k.GetValue(lk);
                            if (v != null) k.DeleteValue(lk, false);
                        }
                    }
                }

                s.EnvProxyOwned = false;
                try { SettingsService.Save(s); } catch { }

                Broadcast();
                Util.Log("已还原用户代理环境变量");
            }
            catch (Exception ex) { Util.Log("还原代理环境变量失败: " + ex.Message); }
        }

        static void Restore(RegistryKey k, string name, bool existed, string value)
        {
            if (existed) k.SetValue(name, value ?? "", RegistryValueKind.String);
            else k.DeleteValue(name, false);
        }
    }
}
