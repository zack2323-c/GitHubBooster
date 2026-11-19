using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace GhBooster
{
    public sealed class PageSettings : PageBase
    {
        readonly MainForm _main;
        FlatButton _cbConn;
        FlatTextBox _dir;
        FlatButton _browse, _openLog, _openData;
        Toggle _tAutoStart, _tTray, _tClipboard;
        FlatButton _btnModeAuto, _btnModeIp, _btnModeMirror;

        /// <summary>造一个"线路模式"按钮</summary>
        FlatButton MakeModeBtn(string text, int x, int y, int w, EventHandler onClick)
        {
            FlatButton b = new FlatButton();
            b.Text = text;
            b.Width = w;
            b.Height = 26;
            b.Location = new Point(x, y);
            b.Click += onClick;
            return b;
        }

        /// <summary>切换下载线路策略（0 自动 / 1 仅 IP / 2 仅镜像）</summary>
        void SetMode(int mode)
        {
            _main.Settings.DownloadLineMode = mode;
            SettingsStore.Save(_main.Settings);
            RefreshModeButtons();
            _main.OnLineModeChanged();          // 同步三个页面右上角的线路标识
            _main.Toast("下载线路：" + Util.DownloadModeName(mode));
        }

        static string ModeName(int mode)
        {
            if (mode == 1) return "只用 IP（直连）";
            if (mode == 2) return "只用镜像";
            return "自动推荐";
        }

        void RefreshModeButtons()
        {
            int m = _main.Settings.DownloadLineMode;
            if (_btnModeAuto != null) { _btnModeAuto.Selected = m == 0; _btnModeAuto.Invalidate(); }
            if (_btnModeIp != null) { _btnModeIp.Selected = m == 1; _btnModeIp.Invalidate(); }
            if (_btnModeMirror != null) { _btnModeMirror.Selected = m == 2; _btnModeMirror.Invalidate(); }
        }
        Panel _card1, _card2, _card3;
        readonly List<DarkCheck> _mirrorChecks = new List<DarkCheck>();

        public PageSettings(MainForm main)
        {
            _main = main;
            Title = "设置";
            TitleIcon = IconFactory.SettingsIcon();
            Subtitle = "连接数越多通常越快，但部分镜像会限制单 IP 并发，建议 16 ~ 24";

            _card1 = Card(92, 132);
            Controls.Add(_card1);
            _card1.Controls.Add(SectionTitle("下载", 0));

            _card1.Controls.Add(Hint("并发连接数", 24, 42));
            _cbConn = new FlatButton();
            _cbConn.Width = 92;
            _cbConn.Height = 30;
            _cbConn.Location = new Point(24, 62);
            _cbConn.Click += delegate { ShowConnMenu(); };
            _card1.Controls.Add(_cbConn);

            _card1.Controls.Add(Hint("默认保存目录", 140, 44));
            _dir = new FlatTextBox();
            _dir.Location = new Point(140, 63);
            _dir.Height = 32;
            _dir.Font = Theme.F(9f);
            _card1.Controls.Add(_dir);

            _browse = new FlatButton();
            _browse.Text = "浏览";
            _browse.Width = 64;
            _browse.Height = 32;
            _browse.Location = new Point(300, 63);
            _browse.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.SelectedPath = _dir.Text;
                    if (d.ShowDialog(this) == DialogResult.OK) SaveDir(d.SelectedPath);
                }
            };
            _card1.Controls.Add(_browse);

            _dir.EnterKey += delegate { SaveDir(_dir.Text); };

            _card2 = Card(236, 132);
            Controls.Add(_card2);
            _card2.Controls.Add(SectionTitle("常规", 0));

            _tTray = AddToggle(_card2, "关闭窗口时最小化到托盘", 24, 48);
            _tAutoStart = AddToggle(_card2, "开机自动启动", 24, 84);
            _tClipboard = AddToggle(_card2, "监听剪贴板：复制 GitHub 链接后自动填入", 400, 48);

            _tTray.Changed += delegate { _main.Settings.MinimizeToTray = _tTray.On; SettingsStore.Save(_main.Settings); };
            _tAutoStart.Changed += delegate { _main.Settings.AutoStart = _tAutoStart.On; _main.ApplySettings(); };
            _tClipboard.Changed += delegate { _main.Settings.WatchClipboard = _tClipboard.On; SettingsStore.Save(_main.Settings); };

            // ---- 下载线路策略（三选一）----
            Label lblMode = new Label();
            lblMode.Text = "下载线路";
            lblMode.Font = Theme.F(9.5f);
            lblMode.ForeColor = Theme.Text;
            lblMode.AutoSize = true;
            lblMode.Location = new Point(400, 84);
            _card2.Controls.Add(lblMode);

            _btnModeAuto = MakeModeBtn("自动推荐", 490, 80, 88, delegate { SetMode(0); });
            _btnModeIp = MakeModeBtn("只用 IP", 582, 80, 80, delegate { SetMode(1); });
            _btnModeMirror = MakeModeBtn("只用镜像", 666, 80, 88, delegate { SetMode(2); });
            _card2.Controls.Add(_btnModeAuto);
            _card2.Controls.Add(_btnModeIp);
            _card2.Controls.Add(_btnModeMirror);

            Label lblModeHint = new Label();
            lblModeHint.Text = "自动推荐 = 直连和镜像一起测，谁快用谁";
            lblModeHint.Font = Theme.F(8f);
            lblModeHint.ForeColor = Theme.TextFaint;
            lblModeHint.AutoSize = true;
            lblModeHint.Location = new Point(400, 112);
            _card2.Controls.Add(lblModeHint);

            _card3 = Card(380, 200);
            Controls.Add(_card3);
            _card3.Controls.Add(SectionTitle("下载镜像", 0));

            _openLog = new FlatButton();
            _openLog.Text = "打开日志";
            _openLog.Width = 90;
            _openLog.Height = 28;
            _openLog.Click += delegate { OpenLogSafe(); };
            _card3.Controls.Add(_openLog);

            _openData = new FlatButton();
            _openData.Text = "数据目录";
            _openData.Width = 90;
            _openData.Height = 28;
            _openData.Click += delegate { OpenDataSafe(); };
            _card3.Controls.Add(_openData);

            Resize += delegate { DoLayout(); };
            DoLayout();
            LoadValues();
        }

        void SaveDir(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            _main.Settings.SaveDir = dir;
            SettingsStore.Save(_main.Settings);
            _dir.Text = dir;
            _main.Toast("保存目录已更新");
        }

        /// <summary>
        /// 打开日志：真正调用系统打开。
        /// 四条回退通道（Shell.Application → shell COM → ShellExecute → CreateProcess），
        /// 失败时把每一条的结果都写进日志。
        /// </summary>
        void OpenLogSafe() { PageAbout.OpenLogAction(this); }

        void OpenDataSafe() { PageAbout.OpenDataAction(this); }

        void ShowError(string title, Exception ex)
        {
            MessageBox.Show(this, title + "：\r\n\r\n" + ex.Message, "出错了",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void ShowConnMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new DarkMenuRenderer();
            m.BackColor = Theme.Card;
            m.ForeColor = Theme.Text;
            m.ShowImageMargin = false;
            foreach (int n in new[] { 4, 8, 12, 16, 24, 32, 48, 64 })
            {
                int v = n;
                ToolStripMenuItem it = new ToolStripMenuItem(n + (n == 16 ? "  (推荐)" : ""));
                it.ForeColor = Theme.Text;
                it.Click += delegate
                {
                    _main.Settings.Connections = v;
                    SettingsStore.Save(_main.Settings);
                    _cbConn.Text = v + " 条";
                };
                m.Items.Add(it);
            }
            m.Show(_cbConn, new Point(0, _cbConn.Height + 2));
        }

        Panel Card(int top, int height)
        {
            Panel p = new Panel();
            p.BackColor = Theme.Card;
            p.Location = new Point(32, top);
            p.Height = height;
            p.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.FillRound(e.Graphics, new Rectangle(0, 0, p.Width - 1, p.Height - 1), 10, Theme.Card);
                Theme.DrawRound(e.Graphics, new Rectangle(0, 0, p.Width - 1, p.Height - 1), 10, Theme.Border, 1);
            };
            return p;
        }

        Label SectionTitle(string text, int x)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = Theme.F(10.5f, FontStyle.Bold);
            l.ForeColor = Theme.Text;
            l.AutoSize = true;
            l.Location = new Point(24 + x, 14);
            return l;
        }

        Label Hint(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Theme.TextDim;
            l.Font = Theme.F(8.5f);
            l.AutoSize = true;
            l.Location = new Point(x, y);
            return l;
        }

        Toggle AddToggle(Panel card, string text, int x, int y)
        {
            Toggle t = new Toggle();
            t.Location = new Point(x, y);
            card.Controls.Add(t);
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Theme.Text;
            l.Font = Theme.F(9.5f);
            l.AutoSize = true;
            l.Location = new Point(x + 56, y + 3);
            card.Controls.Add(l);
            return t;
        }

        void DoLayout()
        {
            if (_card1 == null) return;
            _card1.Width = Width - 64;
            _card2.Width = Width - 64;
            _card3.Width = Width - 64;
            _card3.Height = Math.Max(150, Height - 380 - 20);
            _dir.Width = Math.Max(120, _card1.Width - 140 - 76);
            _browse.Left = _card1.Width - 76;
            _openLog.Left = _card3.Width - 200;
            _openLog.Top = 12;
            _openData.Left = _card3.Width - 104;
            _openData.Top = 12;
            foreach (DarkCheck c in _mirrorChecks) c.Width = _card3.Width - 48;
        }

        void LoadValues()
        {
            _cbConn.Text = _main.Settings.Connections + " 条";
            _dir.Text = _main.Settings.SaveDir;
            _tTray.On = _main.Settings.MinimizeToTray;
            _tAutoStart.On = _main.Settings.AutoStart;
            _tClipboard.On = _main.Settings.WatchClipboard;
            RefreshModeButtons();
        }

        public void RebuildMirrors()
        {
            foreach (DarkCheck c in _mirrorChecks) { _card3.Controls.Remove(c); c.Dispose(); }
            _mirrorChecks.Clear();
            int y = 44;
            foreach (MirrorDef m in _main.Settings.Mirrors)
            {
                DarkCheck cb = new DarkCheck();
                cb.Text = m.Name + "    " + m.Prefix + "   " + m.Note;
                cb.Checked = m.Enabled;
                cb.Location = new Point(24, y);
                cb.Height = 22;
                cb.Width = _card3.Width - 48;
                DarkCheck cc = cb;
                MirrorDef mm = m;
                cb.Changed += delegate
                {
                    mm.Enabled = cc.Checked;
                    SettingsStore.Save(_main.Settings);
                };
                _card3.Controls.Add(cb);
                _mirrorChecks.Add(cb);
                y += 28;
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) RebuildMirrors();
        }
    }
}
