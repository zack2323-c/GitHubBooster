using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GhBooster
{
    // P3-6：MainForm 按职责拆成多个 partial 文件，主文件控制在 800 行以内。
    public sealed partial class MainForm
    {
        // 侧栏底部状态块的数据（分开存，才能按等宽字体分两行排版）
        public bool StatusProxyRunning;
        public string StatusProxyText = "未启动";
        public string StatusFlowText = "连接 0 · 0 B";
        public string StatusMirrorText = "镜像 0 / 0";

        public void RefreshStatus()
        {
            bool running = Proxy != null && Proxy.Running;
            StatusProxyRunning = running;
            if (running)
            {
                StatusProxyText = "127.0.0.1:" + Proxy.Port;
                StatusFlowText = "连接 " + Proxy.ActiveConnections +
                                 " · " + Util.HumanSize(Interlocked.Read(ref Proxy.TotalBytes));
            }
            else
            {
                StatusProxyText = "未启动";
                StatusFlowText = "连接 0 · 0 B";
            }

            List<MirrorDef> all = Settings.Mirrors;
            int enabled = 0;
            foreach (MirrorDef m in all) if (m.Enabled) enabled++;
            StatusMirrorText = "镜像 " + enabled + " / " + all.Count + " 启用";

            string s = (running ? "网页加速中" : "网页加速未开启") + "\n" + StatusProxyText + "\n" + StatusFlowText + "\n" + StatusMirrorText;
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
