using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GhBooster
{
    // P3-6：MainForm 按职责拆成多个 partial 文件，主文件控制在 800 行以内。
    public sealed partial class MainForm
    {
        public void InitTray()
        {
            _tray = new NotifyIcon();
            _tray.Icon = IconFactory.TrayIcon(false);
            _tray.Text = "GitHub 加速器 · 未加速";
            _tray.Visible = true;
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("显示主窗口", null, delegate { RestoreWindow(); });
            menu.Items.Add("下载文件…", null, delegate { RestoreWindow(); ShowPage(0); _pDownload.FocusInput(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { ReallyExit(); });
            _tray.ContextMenuStrip = menu;
            _tray.MouseClick += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) RestoreWindow();
            };
            _tray.DoubleClick += delegate { RestoreWindow(); };
        }

        public void ReallyExit()
        {
            ReallyExitFlag = true;
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
            try { if (_hostsTimer != null) { _hostsTimer.Dispose(); _hostsTimer = null; } } catch { }
            try { if (_healthTimer != null) { _healthTimer.Dispose(); _healthTimer = null; } } catch { }
            if (_healthTimer != null) { _healthTimer.Dispose(); _healthTimer = null; }
            // BUG-18：退出时必须取消在飞的测速任务，否则它会在 OnFormClosing
            // 删完 hosts 之后再写回去，用户下次开机发现 hosts 又被改了。
            try { try { if (_hostsCts != null) { _hostsCts.Cancel(); } } catch { } } catch { }
            Close();   // 统一入口：OnFormClosing
        }

        public void RestoreWindow()
        {
            try
            {
                if (!Visible) Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                ShowInTaskbar = true;
                Activate();
                BringToFront();
                TopMost = true;
                TopMost = false;
            }
            catch { }
        }

        void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
            }
        }

        public void ShowTip()
        {
            _lifeHost.ShowTip();
        }

    }
}
