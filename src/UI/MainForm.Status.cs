using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GhBooster
{
    // P3-6：MainForm 按职责拆成多个 partial 文件，主文件控制在 800 行以内。
    public sealed partial class MainForm
    {
        public void RefreshStatus()
        {
            string s = "";
            bool running = Proxy != null && Proxy.Running;
            if (running)
                s += "● 网页加速中  127.0.0.1:" + Proxy.Port + "\n连接 " + Proxy.ActiveConnections +
                     "  流量 " + Util.HumanSize(Interlocked.Read(ref Proxy.TotalBytes));
            else
                s += "○ 网页加速未开启";
            s += "\n镜像 " + Settings.Mirrors.FindAll(delegate (MirrorDef m) { return m.Enabled; }).Count + " 条";
            if (s != _statusText)
            {
                _statusText = s;
                if (_side != null) _side.Invalidate(true);
            }
            if (running != _trayRunning)
            {
                _trayRunning = running;
                if (_tray != null)
                {
                    _tray.Icon = IconFactory.TrayIcon(running);
                    _tray.Text = running ? "GitHub 加速器 · 加速中" : "GitHub 加速器 · 未加速";
                }
            }
            CheckClipboard();
        }

        public void CheckClipboard()
        {
            if (!Settings.WatchClipboard) return;
            if ((DateTime.Now - _lastClipCheck).TotalMilliseconds < 1400) return;
            _lastClipCheck = DateTime.Now;
            try
            {
                if (!Clipboard.ContainsText()) return;
                string s = Clipboard.GetText().Trim();
                if (s.Length == 0 || s.Length > 2048 || s == _lastClip) return;
                _lastClip = s;
                if (!s.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
                if (s.IndexOf("github.com", StringComparison.OrdinalIgnoreCase) < 0 &&
                    s.IndexOf("githubusercontent.com", StringComparison.OrdinalIgnoreCase) < 0) return;
                if (_pDownload.HasInput()) return;
                _pDownload.SetUrl(s);
                bool focused = Visible && ContainsFocus;
                if (focused) ShowPage(0);
                Toast("检测到 GitHub 链接，已填入下载框");
                if (_tray != null && !focused)
                    _tray.ShowBalloonTip(1600, "GitHub 加速器", "已捕获 GitHub 链接，点托盘图标去下载", ToolTipIcon.Info);
            }
            catch { }
        }

        public void RefreshIpPage()
        {
            _statusHost.RefreshIpPage();
        }

        void RefreshLineBadge()
        {
            _lifeHost.RefreshLineBadge();
        }

    }
}
