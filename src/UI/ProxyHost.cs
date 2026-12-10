using System;
using Microsoft.Win32;

namespace GhBooster
{
    /// <summary>
    /// P3-6：系统代理接管/还原 + 启动残留清理（从 MainForm 迁出）。
    ///
    /// 所有权语义：
    ///   - 接管前把用户原有的 ProxyEnable / ProxyServer / AutoConfigURL / ProxyOverride 快照进 settings；
    ///   - 只有 ProxyOwned=true 且 ProxyBackupValid=true 才还原；
    ///   - 没有所有权时只清掉"值等于我们端口"的项，绝不删用户自己的 7890 或别人的 PAC。
    /// </summary>
    internal static class ProxyHost
    {
        const string InetSettings = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

        /// <summary>启动时清理上次崩溃/强杀留下的代理残留。</summary>
        public static void CleanupLeftover(AppSettings settings, bool proxyRunning)
        {
            if (Util.TestMode) return;   // P0：测试模式跳过构造副作用
            if (proxyRunning) return;    // 代理正在跑，说明是在用，不清理

            int ourPort = settings != null ? settings.ProxyPort : AppSettings.DefaultProxyPort;

            // 【崩溃保护·优先级最高】
            // 上次如果在"已接管系统代理"状态下被强杀：settings 里留着 ProxyOwned + ProxyBackupValid，
            // 注册表可能已被外部改过。必须先无条件还原用户配置，否则备份会被下一次接管覆盖。
            try
            {
                if (settings != null && settings.ProxyOwned && settings.ProxyBackupValid)
                {
                    Util.Log("崩溃保护：发现上次未完成的代理备份，先还原用户原有配置");
                    SetSystemProxy(false, ourPort);
                }
            }
            catch (Exception ex) { Util.Log("崩溃保护还原失败: " + ex.Message); }

            string ourPac = "127.0.0.1:" + ourPort + "/proxy.pac";

            // 1) 系统代理（WinINET）
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(InetSettings, false))
                {
                    if (k != null)
                    {
                        object en = k.GetValue("ProxyEnable");
                        object srv = k.GetValue("ProxyServer");
                        object pac = k.GetValue("AutoConfigURL");

                        bool fixedProxyOurs = en != null && en.ToString() == "1" && srv != null &&
                                              IsOurProxyString(srv.ToString(), ourPort);
                        bool pacOurs = pac != null && pac.ToString().IndexOf(ourPac, StringComparison.OrdinalIgnoreCase) >= 0;

                        if (fixedProxyOurs)
                        {
                            Util.Log("检测到本程序残留的固定代理（" + srv + "），还原");
                            if (settings != null && settings.ProxyOwned) SetSystemProxy(false, ourPort);
                            else ClearOwnProxyValues(k, ourPort);
                        }
                        else if (pacOurs)
                        {
                            Util.Log("检测到本程序残留的 PAC（" + pac + "），还原");
                            if (settings != null && settings.ProxyOwned) SetSystemProxy(false, ourPort);
                            else ClearOwnProxyValues(k, ourPort);
                        }
                        else if (pac != null && pac.ToString().Length > 0)
                        {
                            Util.Log("检测到非本程序的 PAC（" + pac + "），保持不动");
                        }
                        else if (srv != null && srv.ToString().Length > 0 && en != null && en.ToString() == "1")
                        {
                            Util.Log("检测到非本程序的系统代理（" + srv + "），保持不动");
                        }
                    }
                }
            }
            catch { }

            // 2) 环境变量 —— 只在 EnvProxyOwned 时还原
            try
            {
                if (EnvProxyService.IsEnabled)
                {
                    Util.Log("检测到本程序残留的代理环境变量（" + ProxyEnv.CurrentValue() + "），还原");
                    EnvProxyService.Disable();
                }
            }
            catch { }

            // 3) WinHTTP —— 只重置指向我们端口的那个
            try
            {
                int winhttpPort = QueryWinHttpPort();
                if (winhttpPort == ourPort)
                {
                    Util.Log("检测到本程序残留的 WinHTTP 代理（端口 " + winhttpPort + "），重置");
                    ResetWinHttp();
                }
                else if (winhttpPort > 0)
                {
                    Util.Log("WinHTTP 指向 127.0.0.1:" + winhttpPort + "（不是本程序端口 " + ourPort + "），保持不动");
                }
            }
            catch { }
        }

        /// <summary>接管（on=true）或还原（on=false）系统代理。默认端口 8899。</summary>
        public static void SetSystemProxy(bool on, int port = AppSettings.DefaultProxyPort)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(InetSettings, true))
                {
                    if (k == null) return;
                    AppSettings st = MainForm.CurrentSettings;

                    if (on)
                    {
                        if (st != null && !st.ProxyBackupValid)
                        {
                            st.BackupProxyEnable = ToInt(k.GetValue("ProxyEnable"));
                            st.BackupProxyServer = (k.GetValue("ProxyServer") as string) ?? "";
                            st.BackupAutoConfigURL = (k.GetValue("AutoConfigURL") as string) ?? "";
                            st.BackupProxyOverride = (k.GetValue("ProxyOverride") as string) ?? "";
                            st.ProxyBackupValid = true;
                            st.ProxyOwned = true;
                            try { SettingsService.Save(st); } catch { }
                            Util.Log("代理所有权：接管系统代理（原 ProxyEnable=" + st.BackupProxyEnable
                                     + ", ProxyServer=" + (st.BackupProxyServer.Length > 0 ? st.BackupProxyServer : "(空)")
                                     + ", AutoConfigURL=" + (st.BackupAutoConfigURL.Length > 0 ? st.BackupAutoConfigURL : "(空)") + "）");
                        }

                        k.SetValue("ProxyEnable", 0);
                        try { k.DeleteValue("ProxyServer", false); } catch { }
                        k.SetValue("AutoConfigURL", "http://127.0.0.1:" + port + "/proxy.pac");
                    }
                    else
                    {
                        if (st == null || !st.ProxyOwned || !st.ProxyBackupValid)
                        {
                            Util.Log("代理所有权：当前不是本程序接管的状态，跳过还原（不改动用户配置）");
                            return;
                        }

                        k.SetValue("ProxyEnable", st.BackupProxyEnable);
                        if (!string.IsNullOrEmpty(st.BackupProxyServer)) k.SetValue("ProxyServer", st.BackupProxyServer);
                        else { try { k.DeleteValue("ProxyServer", false); } catch { } }

                        if (!string.IsNullOrEmpty(st.BackupAutoConfigURL)) k.SetValue("AutoConfigURL", st.BackupAutoConfigURL);
                        else { try { k.DeleteValue("AutoConfigURL", false); } catch { } }

                        if (!string.IsNullOrEmpty(st.BackupProxyOverride)) k.SetValue("ProxyOverride", st.BackupProxyOverride);
                        else { try { k.DeleteValue("ProxyOverride", false); } catch { } }

                        st.ProxyOwned = false;
                        st.ProxyBackupValid = false;
                        try { SettingsService.Save(st); } catch { }
                        Util.Log("代理所有权：已还原用户原有系统代理");

                        if (!string.IsNullOrEmpty(st.BackupAutoConfigURL))
                            Util.Log("注意：用户原有 PAC 已恢复（" + st.BackupAutoConfigURL + "）");
                    }
                }
                MainForm.NotifyProxyChanged();
                Util.Log(on ? ("系统代理已切换为 PAC（仅 GitHub 走代理，端口 " + port + "）")
                            : "系统代理已关闭");
            }
            catch (Exception ex) { Util.Log("设置系统代理失败: " + ex.Message); }
        }

        /// <summary>这个 ProxyServer 字符串是不是指向我们的端口</summary>
        static bool IsOurProxyString(string sv, int ourPort)
        {
            if (string.IsNullOrEmpty(sv)) return false;
            string[] parts = sv.Split(new char[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string p in parts)
            {
                string s = p.Trim();
                if (s.EndsWith(":" + ourPort, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>没有所有权快照时：只清掉值等于我们自己端口的项，别的一概不动</summary>
        static void ClearOwnProxyValues(RegistryKey k, int ourPort)
        {
            try
            {
                object pac = k.GetValue("AutoConfigURL");
                string ourPac = "127.0.0.1:" + ourPort + "/proxy.pac";
                if (pac != null && pac.ToString().IndexOf(ourPac, StringComparison.OrdinalIgnoreCase) >= 0)
                    k.DeleteValue("AutoConfigURL", false);

                object srv = k.GetValue("ProxyServer");
                if (srv != null && IsOurProxyString(srv.ToString(), ourPort))
                {
                    k.DeleteValue("ProxyServer", false);
                    k.SetValue("ProxyEnable", 0);
                }
                Util.Log("已清除本程序写入的代理值（无所有权快照，只清自己的）");
            }
            catch (Exception ex) { Util.Log("清除自有代理值失败: " + ex.Message); }
        }

        /// <summary>读 WinHTTP 里指向本机的端口（委托 EnvCheck）</summary>
        static int QueryWinHttpPort() { return EnvCheck.GetWinHttpPort(); }

        /// <summary>重置 WinHTTP 代理（委托 EnvCheck）</summary>
        static bool ResetWinHttp() { return EnvCheck.ResetWinHttpProxy(); }

        static int ToInt(object v)
        {
            try { return v == null ? 0 : Convert.ToInt32(v); }
            catch { return 0; }
        }
    }

    /// <summary>P3-6：IP 池定时刷新 + 代理停机收尾（从 MainForm 迁出）。</summary>
    internal static class ProxyHostPool
    {
        static System.Windows.Forms.Timer _poolTimer;
        static int _poolRefreshing;

        /// <summary>后台刷新 IP 池（并发门：定时器与页面刷新同时触发时只跑一轮）。</summary>
        public static void RefreshPoolNow(MainForm main)
        {
            if (System.Threading.Interlocked.Exchange(ref _poolRefreshing, 1) == 1) return;
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    System.Collections.Generic.Dictionary<string, string> best = HostsManager.ProbeBest(false, null);
                    IpPool.SaveFrom(best);
                    Util.Log("IP 池已刷新（" + (best == null ? 0 : best.Count) + " 个域名）");
                }
                catch (Exception ex) { Util.Log("IP 池刷新失败：" + ex.Message); }
                finally { System.Threading.Interlocked.Exchange(ref _poolRefreshing, 0); }
            });
        }

        public static void RefreshPoolNowIfProxy(MainForm main)
        {
            try { if (main != null && main.Proxy != null && main.Proxy.Running) RefreshPoolNow(main); } catch { }
        }

        public static void EnsurePoolTimer(MainForm main)
        {
            try
            {
                if (main == null || main.Proxy == null || !main.Proxy.Running) return;
                if (_poolTimer != null)
                {
                    if (!_poolTimer.Enabled) _poolTimer.Start();   // 复用已有定时器，不重置 45 分钟
                    return;
                }
                StartPoolTimer(main);
            }
            catch { }
        }

        public static void StopPoolTimer()
        {
            try { if (_poolTimer != null) _poolTimer.Stop(); } catch { }
        }

        public static void StartPoolTimer(MainForm main)
        {
            try { if (_poolTimer != null) { _poolTimer.Stop(); _poolTimer.Dispose(); } } catch { }
            _poolTimer = new System.Windows.Forms.Timer();
            _poolTimer.Interval = 45 * 60 * 1000;
            _poolTimer.Tick += delegate { RefreshPoolNow(main); };
            _poolTimer.Start();
        }

        /// <summary>停代理的统一收尾：停进程 + 关系统代理 + 清环境变量 + 清设置。</summary>
        public static void ProxyShutdown(MainForm main)
        {
            if (main == null) return;
            try { if (main.Proxy != null) main.Proxy.Stop(); } catch { }
            try { SystemProxyService.Set(false, AppSettings.DefaultProxyPort); } catch { }
            try { main.Settings.SetSystemProxy = false; main.Settings.ProxyEnabled = false; } catch { }
            try { if (EnvProxyService.IsEnabled) EnvProxyService.Disable(); } catch { }
            try { SettingsService.Save(main.Settings); } catch { }
            try { if (_poolTimer != null) _poolTimer.Stop(); } catch { }   // 代理关掉后不再定时刷池
        }
    }
}
