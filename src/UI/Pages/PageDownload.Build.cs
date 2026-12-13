using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace GhBooster
{
    public sealed partial class PageDownload
    {
        public PageDownload(MainForm main)
        {
            _main = main;
            Title = "下载";
            RefreshModeHint(main.Settings.DownloadLineMode);

            Panel card = new Panel();
            card.BackColor = Theme.Card;
            _card = card;
            card.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.CardBox(e.Graphics, card.ClientRectangle, Theme.S(10));
                Graphics g = e.Graphics;
                int fx = Theme.S(Theme.CardPad);
                Ui.Text(g, "链接", new Rectangle(fx, Theme.S(24), Theme.S(Theme.LabelCol), Theme.S(40)), Theme.TextMute, UiRole.Small);
                Ui.Text(g, "保存到", new Rectangle(fx, Theme.S(76), Theme.S(Theme.LabelCol), Theme.S(36)), Theme.TextMute, UiRole.Small);
                Ui.Text(g, "线路", new Rectangle(fx, Theme.S(124), Theme.S(Theme.LabelCol), Theme.S(36)), Theme.TextMute, UiRole.Small);
                if (_btnConn != null)
                    Ui.Text(g, "并发", new Rectangle(_btnConn.Left - Theme.S(56), Theme.S(124), Theme.S(44), Theme.S(36)),
                        Theme.TextMute, UiRole.Caption);
            };
            Controls.Add(card);

            _input = new FlatTextBox();
            _input.Placeholder = "https://github.com/owner/repo/releases/download/v1.0/app.zip";
            _input.Height = Theme.S(40);
            _input.Font = Theme.F(10f);
            _input.EnterKey += delegate { StartDownload(); };
            card.Controls.Add(_input);

            _btnPaste = new FlatButton();
            _btnPaste.Text = "从剪贴板";
            _btnPaste.Click += delegate
            {
                try
                {
                    string s = Clipboard.GetText();
                    if (!string.IsNullOrEmpty(s)) { _input.Text = s.Trim(); }
                }
                catch { }
            };
            card.Controls.Add(_btnPaste);

            _btnDownload = new FlatButton();
            _btnDownload.Text = "开始下载";
            _btnDownload.Primary = true;
            _btnDownload.Click += delegate { StartDownload(); };
            card.Controls.Add(_btnDownload);

            _dirBox = new FlatTextBox();
            _dirBox.Font = Theme.F(9.5f);
            _dirBox.EnterKey += delegate { SaveDirPref(_dirBox.Text); };
            _dirBox.Box.Leave += delegate { SaveDirPref(_dirBox.Text); };
            card.Controls.Add(_dirBox);

            _btnDir = new FlatButton();
            _btnDir.Text = "浏览";
            _btnDir.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.SelectedPath = _dirBox.Text;
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        _dirBox.Text = d.SelectedPath;
                        _main.Settings.SaveDir = d.SelectedPath;
                        SettingsService.Save(_main.Settings);
                    }
                }
            };
            card.Controls.Add(_btnDir);

            _seg = new Segmented();
            _seg.SetItems("自动推荐", "镜像加速", "IP 加速");
            _seg.Selected = ModeToIndex(main.Settings.DownloadLineMode);
            _seg.Changed += delegate { SetLineMode(_seg.Selected); };
            card.Controls.Add(_seg);

            _btnConn = new FlatButton();
            _btnConn.Field = true;
            _btnConn.Click += delegate { ShowConnMenu(); };
            card.Controls.Add(_btnConn);

            card.Resize += delegate { LayoutCard(); };

            _list = new Panel();
            _list.AutoScroll = false;        // 自己处理滚轮：内容超出才滚，且不画滚动条
            _list.BackColor = Theme.Bg;
            Controls.Add(_list);

            _empty = new DropZone();
            _empty.Dropped = delegate (string text)
            {
                if (!string.IsNullOrEmpty(text)) { _input.Text = text.Trim(); StartDownload(); }
            };
            Controls.Add(_empty);

            Resize += delegate { DoLayout(); };
            DoLayout();

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 300;
            // 【小优化】页面不可见时不必每 300ms 刷新全部任务行
            _timer.Tick += delegate { if (!Visible) return; RefreshItems(); };
            _timer.Start();

            _dirBox.Text = _main.Settings.SaveDir;
            RefreshModeButtons();
            AllowDrop = true;
            DragEnter += delegate (object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.Text)) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate (object s, DragEventArgs e)
            {
                string t = (string)e.Data.GetData(DataFormats.Text);
                if (!string.IsNullOrEmpty(t)) { _input.Text = t.Trim(); StartDownload(); }
            };
        }

        void LayoutCard()
        {
            if (_card == null || _input == null) return;
            int cw = _card.Width;
            int right = cw - Theme.S(Theme.CardPad);
            int fieldX = Theme.S(Theme.CardPad + Theme.LabelCol + Theme.Tight);
            int top = Theme.S(24);
            int mid = Theme.S(76);
            int bot = Theme.S(124);

            _btnDownload.Width = Theme.S(104);
            _btnDownload.Height = Theme.S(40);
            _btnDownload.Location = new Point(right - _btnDownload.Width, top);

            _btnPaste.Width = Theme.S(88);
            _btnPaste.Height = Theme.S(40);
            _btnPaste.Location = new Point(_btnDownload.Left - Theme.S(Theme.Tight) - _btnPaste.Width, top);

            _input.Location = new Point(fieldX, top);
            _input.Width = Math.Max(Theme.S(120), _btnPaste.Left - Theme.S(Theme.Tight) - fieldX);

            _btnDir.Width = Theme.S(72);
            _btnDir.Height = Theme.S(36);
            _btnDir.Location = new Point(right - _btnDir.Width, mid);

            _dirBox.Location = new Point(fieldX, mid);
            _dirBox.Width = Math.Max(Theme.S(120), _btnDir.Left - Theme.S(Theme.Tight) - fieldX);

            _seg.Height = Theme.S(36);
            _seg.Width = _seg.AutoWidth();
            _seg.Location = new Point(fieldX, bot);

            _btnConn.Width = Theme.S(76);
            _btnConn.Height = Theme.S(36);
            _btnConn.Location = new Point(right - _btnConn.Width, bot);
            _btnConn.Text = _main.Settings.DownloadLineMode == 1 ? "1 路" : _main.Settings.Connections + " 路";
            _btnConn.Enabled = _main.Settings.DownloadLineMode != 1;
        }
    }
}
