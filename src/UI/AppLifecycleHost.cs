using System;
using System.Collections.Generic;

namespace GhBooster
{
    /// <summary>P3-6：应用生命周期（启动看门狗、孤儿清理、环境检查、自启动）——从 MainForm 迁出。</summary>
    internal sealed class AppLifecycleHost
    {
        readonly MainForm _main;
        public AppLifecycleHost(MainForm main) { _main = main; }

        [System.Runtime.InteropServices.DllImport("wininet.dll", SetLastError = true)]
        static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        public void StartProxyWatchdog()
{
    _main.ProxyWatchdogTimer = new System.Windows.Forms.Timer();
    _main.ProxyWatchdogTimer.Interval = 5000;
    _main.ProxyWatchdogTimer.Tick += delegate
    {
        try
        {
            // 退出清理期间不要插手：_main.Proxy.Stop() 之后看门狗会误判"代理意外停止"，
            // 把已经还原过的系统代理再清一遍，还会弹一条误导性的提示。
            if (_main.ReallyExitFlag || _main.ExitCleanupDone) return;
            bool shouldRun = _main.Settings.ProxyEnabled;
            bool isRunning = _main.Proxy != null && _main.Proxy.Running;
            if (!shouldRun || isRunning) return;

            // 幂等说明：OnProxyDied 会补发 ProxyExited，状态机（SystemProxy 状态下）也会做一次
            // SetSystemProxyOff/EnvOff/Save。两次都安全；保留这里的直接清理是为了
            // 在状态机之外也保证「断网前一定还原系统代理」。
            // 【复核修复】在清理之前捕获「死亡前是否是系统代理」，供 OnProxyDied 判定；
            // 清理之后再算 CurrentWebState() 一定得到非 SystemProxy，ProxyExited 会空转。
            bool wasSystemProxy = _main.Settings.SetSystemProxy;
            Util.Log("看门狗：代理已停止但系统代理仍开着，自动还原（避免整机断网）");
            SystemProxyService.Set(false, AppSettings.DefaultProxyPort);
            _main.Settings.ProxyEnabled = false;
            SettingsService.Save(_main.Settings);
            if (_main.AccelPage != null) _main.AccelPage.OnProxyDied(wasSystemProxy);
            _main.Toast("代理意外停止，系统代理已自动还原");
        }
        catch (Exception ex) { Util.Log("看门狗异常: " + ex.Message); }
    };
    _main.ProxyWatchdogTimer.Start();
}

        public void CleanupOrphanHosts()
{
    if (Util.TestMode) return;   // P0：测试模式跳过构造副作用
    try
    {
        if (_main.Settings.AutoHosts) return;          // 用户明确要开着，不动
        if (!HostsManager.IsApplied()) return;   // 本来就没有，不折腾

        Util.Log("检测到残留的 hosts 托管块（设置里已关闭优选），清理");
        string msg;
        bool ok = HostsManager.Remove(out msg);
        if (ok) Util.Log("孤儿 hosts 已清理");
        else Util.Log("孤儿 hosts 清理失败：" + msg);
    }
    catch (Exception ex) { Util.Log("清理孤儿 hosts 异常: " + ex.Message); }
}

public void ApplyAutoStart(bool on)
{
    if (Util.TestMode) return;   // P0：测试模式不得改真实注册表（HKCU\...\Run）
    try
    {
        using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Run", true))
        {
            if (k == null) return;
            object cur = k.GetValue("GitHubBooster");
            if (on)
            {
                string want = "\"" + System.Windows.Forms.Application.ExecutablePath + "\"";
                if (cur == null || cur.ToString() != want) k.SetValue("GitHubBooster", want);
            }
            else if (cur != null)
            {
                k.DeleteValue("GitHubBooster", false);
            }
        }
    }
    catch { }
}

        public void RunEnvCheckInBackground()
{
    if (Util.TestMode) return;   // P0：测试模式跳过构造副作用
    System.Threading.Tasks.Task.Run(delegate
    {
        try
        {
            System.Threading.Thread.Sleep(1500);   // 别和启动抢资源
            System.Collections.Generic.List<EnvIssue> issues = EnvCheck.Run();
            if (issues.Count == 0) return;
            Util.Log("环境自检发现 " + issues.Count + " 个问题:");
            foreach (EnvIssue e in issues) Util.Log("  - " + e.ToString());
            try
            {
                _main.BeginInvoke(new Action(delegate
                {
                    if (_main.AccelPage != null) _main.AccelPage.SetEnvIssues(issues);
                    if (_main.Tray != null && !_main.Visible)
                        _main.Tray.ShowBalloonTip(5000, "GitHub 加速器",
                            "检测到 " + issues.Count + " 个环境问题（可能与 GitHub 连不上有关），打开软件可一键修复",
                            System.Windows.Forms.ToolTipIcon.Warning);
                }));
            }
            catch { }
        }
        catch { }

    });
}

internal void ShowHostsNeedsAdmin(string msg)
{
    try
    {
        if (!_main.IsHandleCreated) return;
        _main.BeginInvoke(new Action(delegate
        {
            try
            {
                System.Windows.Forms.MessageBox.Show(_main,
                    "修改 hosts 需要管理员权限。\r\n\r\n" +
                    "程序不会自动弹出 UAC 授权：请右键「GitHubBooster.exe」→「以管理员身份运行」后再试。\r\n\r\n" +
                    "详细信息：" + msg,
                    "需要管理员权限", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning);
            }
            catch { }
        }));
    }
    catch { }
}

        public void RefreshLineBadge()
{
    if (_main.DownloadPage != null)
    {
        _main.DownloadPage.LineBadge = "线路：" + Util.DownloadModeName(_main.Settings.DownloadLineMode);
        _main.DownloadPage.RefreshModeHint(_main.Settings.DownloadLineMode);
        _main.DownloadPage.Invalidate();
    }
    if (_main.ClonePage != null)
    {
        _main.ClonePage.LineBadge = _main.Settings.CloneUseMirror ? "线路：镜像加速" : "线路：直连（IP）";
        _main.ClonePage.Invalidate();
    }
    if (_main.AccelPage != null)
    {
        _main.AccelPage.LineBadge = _main.Settings.WebExitMode == 0 ? "线路：IP 直连" : "线路：系统代理";
        _main.AccelPage.Invalidate();
    }
}


        public void ApplySettings()
        {
            SettingsService.Save(_main.Settings);
            _main.ApplyAutoStart(_main.Settings.AutoStart);
        }

        public static void NotifyProxyChangedImpl()
        {
            try
            {
                InternetSetOption(IntPtr.Zero, 39, IntPtr.Zero, 0);   // INTERNET_OPTION_SETTINGS_CHANGED
                InternetSetOption(IntPtr.Zero, 37, IntPtr.Zero, 0);   // INTERNET_OPTION_REFRESH
            }
            catch { }
        }

        public void ShowTip()
        {
            if (_main.Tray != null)
                _main.Tray.ShowBalloonTip(3000, "GitHub 加速器", "已收进托盘，单击托盘蓝色图标即可恢复（也可以再双击程序图标）", System.Windows.Forms.ToolTipIcon.Info);
        }
    }
}
