using System;
using System.Drawing;

namespace GhBooster
{
    /// <summary>P3-6：状态刷新与提示条（从 MainForm 迁出）。</summary>
    internal sealed class StatusHost
    {
        readonly MainForm _main;
        public StatusHost(MainForm main) { _main = main; }

public void ShowToast(string msg)
{
    if (_main.ToastBox == null) return;
    PositionToast();
    _main.ToastBox.ShowText(msg, _main.ContentPanel != null ? _main.ContentPanel.Width : _main.Width);
    _main.ToastTimer.Stop();
    _main.ToastTimer.Start();
}

public void PositionToast()
{
    if (_main.ToastBox == null) return;
    int w = _main.ToastBox.Width > 0 ? _main.ToastBox.Width : Theme.S(360);
    _main.ToastBox.Location = new Point((_main.Width - w) / 2, _main.Height - Theme.S(84));
}

public void RestoreSwitchesInBackground()
{
    if (Util.TestMode) return;   // P0：测试模式跳过构造副作用
    // 按网页加速的出口模式决定是否恢复代理（网页访问只有 IP 直连 / 系统代理）
    if (_main.Settings.WebExitMode == 0) return;     // IP 直连：不恢复代理
    if (!_main.Settings.ProxyEnabled && !_main.Settings.GlobalEnv) return;
    System.Threading.Tasks.Task.Run(delegate
    {
        try
        {
            System.Threading.Thread.Sleep(900);
            _main.BeginInvoke(new Action(delegate
            {
                try { if (_main.AccelPage != null) _main.AccelPage.RestoreSavedState(); }
                catch (Exception ex) { Util.Log("恢复代理开关失败: " + ex.Message); }
            }));
        }
        catch { }
    });
}

        public void RefreshIpPage()
{
    // 不在 hosts 完成的回调里同步刷新：那时界面还在收尾，直接 RefreshAll 会拖住 UI（表现为未响应）。
    try
    {
        if (!_main.IsHandleCreated) return;
        System.Threading.Tasks.Task.Run(delegate
        {
            try { System.Threading.Thread.Sleep(300); } catch { }
            try { _main.BeginInvoke(new Action(delegate { try { if (_main.IpPage != null) _main.IpPage.RefreshAll(true); } catch { } })); } catch { }
        });
    }
    catch { }
}

    }
}
