using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace GhBooster
{
    public sealed class DownloadItemView : Control
    {
        public DownloadJob Job;
        Rectangle _btnOpen, _btnCancel, _btnRetry, _btnRemove, _btnPause;
        int _btnHover = -1;

        public DownloadItemView(DownloadJob job)
        {
            Job = job;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(132);
            BackColor = Theme.Bg;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitButton(e.Location);
            if (h != _btnHover) { _btnHover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _btnHover = -1; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e);
        }

        int HitButton(Point p)
        {
            if (_btnOpen != Rectangle.Empty && _btnOpen.Contains(p)) return 0;
            if (_btnCancel != Rectangle.Empty && _btnCancel.Contains(p)) return 1;
            if (_btnRetry != Rectangle.Empty && _btnRetry.Contains(p)) return 2;
            if (_btnRemove != Rectangle.Empty && _btnRemove.Contains(p)) return 3;
            if (_btnPause != Rectangle.Empty && _btnPause.Contains(p)) return 4;
            return -1;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int b = HitButton(e.Location);
            if (b == 0 && Job.Status == JobStatus.Completed) Util.OpenFolder(Job.SavePath);
            else if (b == 0 && Job.Status == JobStatus.Downloading) Util.OpenFolder(Path.GetDirectoryName(Job.SavePath));
            else if (b == 4 && Job.IsActive && Job.Cts != null)
            {
                Job.PauseRequested = true;
                CancellationTokenSource cts = Job.Cts;
                System.Threading.Tasks.Task.Run(delegate { try { cts.Cancel(); } catch { } });
            }
            else if (b == 4 && Job.Status == JobStatus.Paused)
            {
                Job.PauseRequested = false;
                Job.CancelAndDelete = false;
                ContinueRequested(this, EventArgs.Empty);
            }
            else if (b == 1 && Job.IsActive && Job.Cts != null)
            {
                Job.CancelAndDelete = true;
                CancellationTokenSource cts = Job.Cts;
                System.Threading.Tasks.Task.Run(delegate { try { cts.Cancel(); } catch { } });
            }
            else if (b == 2) RetryRequested(this, EventArgs.Empty);
            else if (b == 3) RemoveRequested(this, EventArgs.Empty);
            base.OnMouseClick(e);
        }

        public event EventHandler RetryRequested;
        public event EventHandler RemoveRequested;
        public event EventHandler ContinueRequested;

        public void Refresh2() { Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Rectangle card = new Rectangle(0, Theme.S(2), Width - 1, Height - Theme.S(8));
            Theme.FillRound(g, card, Theme.S(10), Theme.Card);
            Theme.DrawRound(g, card, Theme.S(10), Theme.Border, 1);

            Color stColor = Job.Status == JobStatus.Completed ? Theme.Green
                          : Job.Status == JobStatus.Failed ? Theme.Red
                          : Job.Status == JobStatus.Downloading ? Theme.Accent
                          : Theme.TextDim;

            // 左侧状态条
            Theme.FillRound(g, new Rectangle(Theme.S(1), Theme.S(22), Theme.S(3), Height - Theme.S(44)),
                Theme.S(2), stColor);

            int left = Theme.S(20);
            // 右侧按钮组占的宽度按任务状态算：活动任务有「打开目录 + 暂停 + 取消」，
            // 完成 / 失败只有两个按钮。文字区一直用到最左边那个按钮前面，
            // 不再一律预留 330，把右边空出一大截。
            int rightReserve;
            if (Job.IsActive) rightReserve = Theme.S(276);
            else if (Job.Status == JobStatus.Completed) rightReserve = Theme.S(166);
            else if (Job.Status == JobStatus.Failed || Job.Status == JobStatus.Canceled) rightReserve = Theme.S(142);
            else rightReserve = Theme.S(66);
            int textW = Math.Max(Theme.S(160), Width - left - rightReserve);

            // 文件名：按钮组垂直居中在下面，标题这一行在按钮上方，
            // 所以直接用整张卡片的宽度，不再和状态行挤同一块 textW。
            string name = Job.FileName;
            if (string.IsNullOrEmpty(name)) name = Util.SafeFileName(Resolver.LastSegment(Job.InputUrl));
            TextRenderer.DrawText(g, name, Theme.F(10.5f, FontStyle.Bold),
                new Rectangle(left, Theme.S(12), Math.Max(Theme.S(160), Width - left - Theme.S(20)), Theme.S(22)), Theme.Text,
                TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            // 状态行：三段铺开（左：已下载 / 总大小，中：百分比，右：速度 / 用时）。
            // 原来是一整串往左挤，IP 一长就被省略号截掉；现在 IP 挪到下面的来源行，
            // 三段按可用宽度分别左对齐 / 居中 / 右对齐。
            string st1 = "", st2 = "", st3 = "";
            if (Job.Status == JobStatus.Downloading || Job.Status == JobStatus.Probing)
            {
                st1 = Util.HumanSize(Job.DoneBytes) + " / " +
                      (Job.TotalBytes > 0 ? Util.HumanSize(Job.TotalBytes) : "?");
                if (Job.TotalBytes > 0) st2 = (Job.Progress * 100).ToString("0.0") + "%";
                st3 = Util.HumanSpeed(Job.SpeedBps);
            }
            else if (Job.Status == JobStatus.Completed)
            {
                st1 = "已完成  " + Util.HumanSize(Job.TotalBytes > 0 ? Job.TotalBytes : Job.DoneBytes);
                st3 = "用时 " + Util.HumanTime(Job.ElapsedMs / 1000.0);
            }
            else if (Job.Status == JobStatus.Failed)
            {
                st1 = "失败：" + (Job.Error ?? "");
            }
            else st1 = Job.Message ?? "";

            DrawSpread(g, left, Theme.S(42), textW, Theme.S(22), Theme.F(9.5f), st1, st2, st3,
                Job.Status == JobStatus.Failed ? Theme.Red : Theme.TextDim);

            // 进度条
            Rectangle bar = new Rectangle(left, Theme.S(72), Math.Max(Theme.S(80), textW - Theme.S(20)), Theme.S(8));
            Theme.FillRound(g, bar, bar.Height / 2, ColorTranslator.FromHtml("#21262D"));
            double prog = Job.Status == JobStatus.Completed ? 1 : Job.Progress;
            if (prog > 0)
            {
                int w = Math.Max(Theme.S(4), (int)(bar.Width * prog));
                Theme.FillRound(g, new Rectangle(bar.X, bar.Y, w, bar.Height), bar.Height / 2, stColor);
            }

            // 来源信息：同样三段铺开（线路 / 主用 / IP），不再挤在左边
            string s1 = Job.EndpointCount > 0 ? "线路 " + Job.EndpointCount : "";
            string s2 = !string.IsNullOrEmpty(Job.PrimarySource) ? "主用 " + Job.PrimarySource : "";
            string s3 = !string.IsNullOrEmpty(Job.ResolvedIp) ? "IP " + Job.ResolvedIp : "";
            if (s1.Length == 0 && s2.Length == 0) { s1 = s3; s3 = ""; }
            DrawSpread(g, left, Theme.S(86), textW, Theme.S(18), Theme.F(8.5f), s1, s2, s3, Theme.TextFaint);

            // 下载路线：这个任务用的策略 + 实际走的线路（直连时带上 IP）
            string modeName = Job.Mode == DownloadMode.IpOnly ? "IP 加速"
                            : Job.Mode == DownloadMode.MirrorOnly ? "镜像加速" : "自动推荐";
            string used = Job.PrimarySource;
            if (used == "直连" && !string.IsNullOrEmpty(Job.ResolvedIp)) used = "直连 " + Job.ResolvedIp;
            if (string.IsNullOrEmpty(used)) used = Job.Status == JobStatus.Probing ? "探测中…" : "—";
            TextRenderer.DrawText(g, "下载路线：" + modeName + " → " + used, Theme.F(8.5f),
                new Rectangle(left, Theme.S(104), textW, Theme.S(18)), Theme.TextDim,
                TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            // 按钮组（右侧，垂直居中；从右往左依次排，避免「打开目录」盖住「暂停」）
            int bh = Theme.S(34);
            int by = (Height - bh) / 2;
            int gap = Theme.S(8);
            int bx = Width - Theme.S(20);

            _btnRemove = Rectangle.Empty;
            _btnRetry = Rectangle.Empty;
            _btnPause = Rectangle.Empty;
            _btnCancel = Rectangle.Empty;
            _btnOpen = Rectangle.Empty;

            if (!Job.IsActive)
            {
                bx -= Theme.S(34);
                _btnRemove = new Rectangle(bx, by, Theme.S(34), bh);
                bx -= gap;
            }
            else
            {
                bx -= Theme.S(68);
                _btnCancel = new Rectangle(bx, by, Theme.S(68), bh);
                bx -= gap;
                bx -= Theme.S(68);
                _btnPause = new Rectangle(bx, by, Theme.S(68), bh);
                bx -= gap;
            }

            if (Job.Status == JobStatus.Completed || Job.Status == JobStatus.Downloading)
            {
                bx -= Theme.S(92);
                _btnOpen = new Rectangle(bx, by, Theme.S(92), bh);
                bx -= gap;
            }
            else if (!Job.IsActive && (Job.Status == JobStatus.Failed || Job.Status == JobStatus.Canceled))
            {
                bx -= Theme.S(68);
                _btnRetry = new Rectangle(bx, by, Theme.S(68), bh);
                bx -= gap;
            }

            if (_btnRemove != Rectangle.Empty) DrawBtn(g, _btnRemove, "×", _btnHover == 3, Theme.Border);
            if (_btnRetry != Rectangle.Empty) DrawBtn(g, _btnRetry, "重试", _btnHover == 2, Theme.Accent);
            if (_btnPause != Rectangle.Empty) DrawBtn(g, _btnPause, "暂停", _btnHover == 4, Theme.Yellow);
            if (_btnCancel != Rectangle.Empty) DrawBtn(g, _btnCancel, "取消", _btnHover == 1, Theme.Red);
            if (_btnOpen != Rectangle.Empty)
                DrawBtn(g, _btnOpen, "打开目录", _btnHover == 0,
                    Job.Status == JobStatus.Completed ? Theme.Accent : Theme.TextDim);
        }

        /// <summary>三段铺开：左对齐 / 居中 / 右对齐；宽度不够时退回单行省略。</summary>
        void DrawSpread(Graphics g, int left, int y, int w, int h, Font f, string a, string b, string c, Color color)
        {
            a = a ?? ""; b = b ?? ""; c = c ?? "";
            Size sa = TextRenderer.MeasureText(g, a, f);
            Size sb = TextRenderer.MeasureText(g, b, f);
            Size sc = TextRenderer.MeasureText(g, c, f);
            int gap = Theme.S(16);
            int need = sa.Width + sc.Width + (b.Length > 0 ? sb.Width + gap * 2 : gap);
            if (need > w)
            {
                string one = a + (b.Length > 0 ? "   " + b : "") + (c.Length > 0 ? "   " + c : "");
                TextRenderer.DrawText(g, one, f, new Rectangle(left, y, w, h), color,
                    TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }
            TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            Rectangle box = new Rectangle(left, y, w, h);
            TextRenderer.DrawText(g, a, f, box, color, flags);
            if (b.Length > 0)
                TextRenderer.DrawText(g, b, f, box, color, flags | TextFormatFlags.HorizontalCenter);
            if (c.Length > 0)
                TextRenderer.DrawText(g, c, f, box, color, flags | TextFormatFlags.Right);
        }

        void DrawBtn(Graphics g, Rectangle r, string text, bool hover, Color accent)
        {
            Color bg = hover ? ColorTranslator.FromHtml("#21262D") : ColorTranslator.FromHtml("#161B22");
            Color fg = accent == Theme.Border ? Theme.TextDim : accent;
            Theme.FillRound(g, r, Theme.S(7), bg);
            Theme.DrawRound(g, r, Theme.S(7), accent == Theme.Border ? Theme.Border : accent, 1);
            TextRenderer.DrawText(g, text, Theme.F(9.5f), r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    public sealed class PageDownload : PageBase
    {
        readonly MainForm _main;
        WheelScrollFilter _wheel;
        FlatTextBox _input;
        FlatTextBox _dirBox;
        FlatButton _btnDownload, _btnDir, _btnPaste;
        FlatButton _btnModeAuto, _btnModeMirror, _btnModeIp, _btnConn;
        Label _lblConn;
        Label _lblConnHint;

        public void RefreshModeHint(int mode)
        {
            if (mode == 1)
                Subtitle = "IP 加速：走 hosts 优选 IP，单线路下载（并发锁定为 1）";
            else if (mode == 2)
                Subtitle = "镜像加速：多条镜像分摊带宽，完全不走 github.com 直连";
            else
                Subtitle = "自动推荐：先测速，选最快的线路独占全部并发（其余仅作故障备用）";
            Invalidate();
        }

        Panel _card;
        Panel _list;
        DropZone _empty;
        System.Windows.Forms.Timer _timer;
        int _listOffset;
        int _listContentH;
        readonly List<DownloadItemView> _items = new List<DownloadItemView>();
        public readonly List<DownloadJob> Jobs = new List<DownloadJob>();

        public PageDownload(MainForm main)
        {
            _main = main;
            Title = "下载";
            Subtitle = "粘贴任意 GitHub 链接 —— 自动测速选最快线路，断点续传";
            RefreshModeHint(main.Settings.DownloadLineMode);

            Panel card = new Panel();
            card.BackColor = Theme.Card;
            card.Location = new Point(Theme.S(36), Theme.S(ContentTop));
            card.Height = Theme.S(218);
            _card = card;
            card.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.CardBox(e.Graphics, card.ClientRectangle, Theme.S(12));
            };
            Controls.Add(card);

            _input = new FlatTextBox();
            _input.Placeholder = "粘贴 GitHub 链接，例如 …/releases/download/v1.0/app.zip";
            _input.Location = new Point(Theme.S(26), Theme.S(26));
            _input.Height = Theme.S(46);
            _input.Font = Theme.F(10.5f);
            _input.EnterKey += delegate { StartDownload(); };
            card.Controls.Add(_input);

            _btnPaste = new FlatButton();
            _btnPaste.Text = "从剪贴板";
            _btnPaste.Width = Theme.S(116);
            _btnPaste.Height = Theme.S(46);
            _btnPaste.Location = new Point(0, Theme.S(26));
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
            _btnDownload.Width = Theme.S(136);
            _btnDownload.Height = Theme.S(46);
            _btnDownload.Location = new Point(0, Theme.S(26));
            _btnDownload.Click += delegate { StartDownload(); };
            card.Controls.Add(_btnDownload);

            Label lblDir = new Label();
            lblDir.Text = "保存到";
            lblDir.ForeColor = Theme.TextDim;
            lblDir.Font = Theme.F(9.5f);
            lblDir.AutoSize = false;
            lblDir.TextAlign = ContentAlignment.MiddleLeft;
            lblDir.Location = new Point(Theme.S(26), Theme.S(90));
            lblDir.Size = Theme.S(74, 46);
            card.Controls.Add(lblDir);

            _dirBox = new FlatTextBox();
            _dirBox.Height = Theme.S(46);
            _dirBox.Location = new Point(Theme.S(102), Theme.S(90));
            _dirBox.Font = Theme.F(9.5f);
            _dirBox.EnterKey += delegate { SaveDirPref(_dirBox.Text); };
            _dirBox.Box.Leave += delegate { SaveDirPref(_dirBox.Text); };
            card.Controls.Add(_dirBox);

            _btnDir = new FlatButton();
            _btnDir.Text = "浏览";
            _btnDir.Width = Theme.S(108);
            _btnDir.Height = Theme.S(46);
            _btnDir.Location = new Point(0, Theme.S(90));
            _btnDir.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.SelectedPath = _dirBox.Text;
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        _dirBox.Text = d.SelectedPath;
                        _main.Settings.SaveDir = d.SelectedPath;
                        SettingsStore.Save(_main.Settings);
                    }
                }
            };
            card.Controls.Add(_btnDir);

            // ---- 加速线路 ----
            Label lblMode = new Label();
            lblMode.Text = "加速线路";
            lblMode.ForeColor = Theme.TextDim;
            lblMode.Font = Theme.F(9.5f);
            lblMode.AutoSize = false;
            lblMode.TextAlign = ContentAlignment.MiddleLeft;
            lblMode.Location = new Point(Theme.S(26), Theme.S(154));
            lblMode.Size = Theme.S(90, 36);
            card.Controls.Add(lblMode);

            _btnModeAuto = new FlatButton();
            _btnModeAuto.Text = "自动推荐";
            _btnModeAuto.Width = Theme.S(112);
            _btnModeAuto.Height = Theme.S(36);
            _btnModeAuto.Location = new Point(Theme.S(120), Theme.S(154));
            _btnModeAuto.Click += delegate { SetLineMode(0); };
            card.Controls.Add(_btnModeAuto);

            _btnModeMirror = new FlatButton();
            _btnModeMirror.Text = "镜像加速";
            _btnModeMirror.Width = Theme.S(112);
            _btnModeMirror.Height = Theme.S(36);
            _btnModeMirror.Location = new Point(Theme.S(240), Theme.S(154));
            _btnModeMirror.Click += delegate { SetLineMode(2); };
            card.Controls.Add(_btnModeMirror);

            _btnModeIp = new FlatButton();
            _btnModeIp.Text = "IP 加速";
            _btnModeIp.Width = Theme.S(88);
            _btnModeIp.Height = Theme.S(36);
            _btnModeIp.Location = new Point(Theme.S(360), Theme.S(154));
            _btnModeIp.Click += delegate { SetLineMode(1); };
            card.Controls.Add(_btnModeIp);

            _lblConnHint = new Label();
            _lblConnHint.ForeColor = Theme.TextFaint;
            _lblConnHint.Font = Theme.F(9.5f);
            _lblConnHint.AutoSize = false;
            _lblConnHint.TextAlign = ContentAlignment.MiddleLeft;
            _lblConnHint.Location = new Point(Theme.S(470), Theme.S(154));
            _lblConnHint.Size = Theme.S(240, 36);
            _lblConnHint.Visible = false;   // 这一行已经被三个线路按钮和并发按钮占满，提示文案会和按钮重叠
            card.Controls.Add(_lblConnHint);

            _lblConn = new Label();
            _lblConn.Text = "并发下载数";
            _lblConn.ForeColor = Theme.TextDim;
            _lblConn.Font = Theme.F(10f);
            _lblConn.AutoSize = false;
            _lblConn.TextAlign = ContentAlignment.MiddleLeft;
            _lblConn.Size = Theme.S(96, 36);
            _lblConn.Location = new Point(0, Theme.S(154));
            card.Controls.Add(_lblConn);

            _btnConn = new FlatButton();
            _btnConn.Width = Theme.S(88);
            _btnConn.Height = Theme.S(36);
            _btnConn.Font = Theme.F(10f);
            _btnConn.Location = new Point(0, Theme.S(154));
            _btnConn.Click += delegate { ShowConnMenu(); };
            card.Controls.Add(_btnConn);

            card.Resize += delegate
            {
                int cw = card.Width;
                _btnDownload.Left = cw - Theme.S(26) - _btnDownload.Width;
                _btnPaste.Left = _btnDownload.Left - Theme.S(12) - _btnPaste.Width;
                _input.Width = _btnPaste.Left - Theme.S(26) - Theme.S(14);
                _btnDir.Left = cw - Theme.S(26) - _btnDir.Width;
                _dirBox.Width = _btnDir.Left - Theme.S(102) - Theme.S(14);
                _btnConn.Left = cw - Theme.S(26) - _btnConn.Width;
                _lblConn.Left = _btnConn.Left - Theme.S(10) - _lblConn.Width;
                _lblConnHint.Width = Math.Max(Theme.S(80), _btnConn.Left - Theme.S(470) - Theme.S(12));
            };

            _list = new Panel();
            _list.AutoScroll = false;        // 自己处理滚轮：内容超出才滚，且不画滚动条
            _list.BackColor = Theme.Bg;
            _list.Location = new Point(Theme.S(36), Theme.S(ContentTop + 234));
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
            _timer.Tick += delegate { RefreshItems(); };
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

        void DoLayout()
        {
            if (_list == null) return;
            _card.Width = Width - Theme.S(72);
            int listTop = _card.Bottom + Theme.S(16);
            _list.Location = new Point(Theme.S(36), listTop);
            _list.Size = new Size(Width - Theme.S(72), Math.Max(Theme.S(80), Height - listTop - Theme.S(26)));
            _empty.Bounds = new Rectangle(Theme.S(36), listTop, Width - Theme.S(72),
                Math.Max(Theme.S(60), Height - listTop - Theme.S(26)));
            if (_items.Count == 0) { _list.Visible = false; _empty.Visible = true; }
            RelayoutList();
            foreach (Control c in Controls) { c.Invalidate(); }
        }

        // ---- 下载列表：内容超出才滚，滚轮处理，但不显示滚动条 ----
        // Panel.AutoScroll 在 Windows 上一定会画出系统滚动条（白色），
        // 这里把列表当成一个固定视口，手动改每个任务卡片的 Top。
        int ListScrollMax()
        {
            return Math.Max(0, _listContentH - _list.ClientSize.Height);
        }

        bool ScrollList(int delta)
        {
            int max = ListScrollMax();
            if (max <= 0) { _listOffset = 0; return false; }
            int next = _listOffset + delta;
            if (next < 0) next = 0;
            if (next > max) next = max;
            if (next == _listOffset) return false;
            _listOffset = next;
            RelayoutList();
            return true;
        }


        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_wheel == null) _wheel = new WheelScrollFilter(this, _list, delegate { return _list != null && ListScrollMax() > 0; }, ScrollList);
            Application.AddMessageFilter(_wheel);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_wheel != null) Application.RemoveMessageFilter(_wheel);
            base.OnHandleDestroyed(e);
        }

        public void FocusInput()
        {
            _input.Box.Focus();
            _input.Box.SelectAll();
            try
            {
                string s = Clipboard.GetText();
                if (!string.IsNullOrEmpty(s) && s.StartsWith("http") && _input.Text.Length == 0)
                    _input.Text = s.Trim();
            }
            catch { }
        }

        public bool HasInput() { return _input.Text.Trim().Length > 0; }

        void SaveDirPref(string dir)
        {
            dir = (dir ?? "").Trim();
            if (dir.Length == 0 || !System.IO.Directory.Exists(dir)) return;
            if (dir == _main.Settings.SaveDir) return;
            _main.Settings.SaveDir = dir;
            SettingsStore.Save(_main.Settings);
            _main.Toast("下载目录已记住：" + dir);
        }

        public void SetUrl(string url) { _input.Text = (url ?? "").Trim(); }

        /// <summary>切换下载加速线路（规格：镜像加速 / IP 加速）。</summary>
        void SetLineMode(int mode)
        {
            _main.Settings.DownloadLineMode = mode;
            SettingsStore.Save(_main.Settings);
            _main.OnLineModeChanged();
            RefreshModeHint(mode);
            RefreshModeButtons();
            if (mode == 1)
                _main.Toast("IP 加速模式仅支持单线路下载，并发数已锁定为 1");
        }

        void RefreshModeButtons()
        {
            int m = _main.Settings.DownloadLineMode;
            if (_btnModeAuto != null) { _btnModeAuto.Primary = m == 0; _btnModeAuto.Invalidate(); }
            if (_btnModeMirror != null) { _btnModeMirror.Primary = m == 2; _btnModeMirror.Invalidate(); }
            if (_btnModeIp != null) { _btnModeIp.Primary = m == 1; _btnModeIp.Invalidate(); }
            if (_btnConn != null)
            {
                _btnConn.Enabled = m != 1;
                _btnConn.Text = m == 1 ? "1 条" : ("" + _main.Settings.Connections + " 条");
                _btnConn.Invalidate();
            }
            if (_lblConnHint != null)
                _lblConnHint.Text = m == 1
                    ? "单线路，锁定 1"
                    : "镜像分摊带宽，并发越多通常越快";
        }

        /// <summary>并发连接数选择菜单（原设置页的那个，现在归下载页）。</summary>
        void ShowConnMenu()
        {
            if (_main.Settings.DownloadLineMode == 1)
            {
                _main.Toast("IP 加速模式仅支持单线路下载，并发数已锁定为 1");
                return;
            }
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new DarkMenuRenderer();
            m.BackColor = Theme.Card;
            m.ForeColor = Theme.Text;
            m.ShowImageMargin = false;
            foreach (int n in new[] { 4, 5, 8, 12, 16, 24, 32, 48, 64 })
            {
                int v = n;
                ToolStripMenuItem it = new ToolStripMenuItem(n + (n == 5 ? "  (默认)" : ""));
                it.ForeColor = Theme.Text;
                it.Click += delegate
                {
                    _main.Settings.Connections = v;
                    SettingsStore.Save(_main.Settings);
                    RefreshModeButtons();
                    _main.Toast("并发连接数已设为 " + v + " 条");
                };
                m.Items.Add(it);
            }
            m.Show(_btnConn, new Point(0, _btnConn.Height + 2));
        }

        public void StartDownload()
        {
            string url = _input.Text.Trim();
            if (string.IsNullOrEmpty(url)) { _main.Toast("请先粘贴 GitHub 链接"); return; }
            ResolvedUrl r = Resolver.Parse(url, _main.Settings.DownloadMirrors());

            // ---- Gist：Resolver 已经把 Normalized 设成归档地址（<gist>/download），
            //      这里直接用第一次解析结果。以前再拼一次 /download 会变成
            //      /download/download，必然 404。
            if (r.Kind == UrlKind.Gist)
            {
                if (r.Candidates.Count > 0) { AddJob(url, r); return; }
                _main.Toast("无法解析这个 Gist 链接（需要 gist.githubusercontent.com 格式）");
                return;
            }

            if (r.Kind == UrlKind.RepoPage)
            {
                // 【P1-01】仓库页 → 下载 zip。
                //
                // 修复前用的是 /archive/refs/heads/HEAD.zip —— 实测 404，
                // 因为 HEAD 不是真实分支名。GitHub 支持的是 /archive/HEAD.zip，
                // 它会自动使用仓库的默认分支。
                string zip = r.Normalized.TrimEnd('/') + "/archive/HEAD.zip";
                ResolvedUrl z = Resolver.Parse(zip, _main.Settings.DownloadMirrors());
                if (z.FileName.IndexOf(".zip", StringComparison.OrdinalIgnoreCase) < 0)
                    z.FileName = (string.IsNullOrEmpty(r.Repo) ? "repo" : r.Repo) + ".zip";
                AddJob(url, z);
                return;
            }

            if (r.Candidates.Count == 0) { _main.Toast("无法识别的链接"); return; }
            AddJob(url, r);
        }

        void AddJob(string originalUrl, ResolvedUrl r)
        {
            DownloadJob job = new DownloadJob();
            job.InputUrl = originalUrl;
            job.NormalizedUrl = r.Normalized;
            job.Resolved = r;   // 【P1-02】保存解析结果，RunJob/重试都用它
            job.FileName = Util.SafeFileName(string.IsNullOrEmpty(r.FileName) ? "download" : r.FileName);
            job.Cts = new CancellationTokenSource();
            Jobs.Add(job);

            DownloadItemView item = new DownloadItemView(job);
            item.RetryRequested += delegate { Retry(item); };
            item.ContinueRequested += delegate { ContinueJob(item); };
            item.RemoveRequested += delegate
            {
                // × = 彻底清理：先从列表移除（界面立刻有反馈），
                // 再在后台删文件——删除要重试、要等句柄释放，放 UI 线程会卡界面。
                Jobs.Remove(job);
                _items.Remove(item);
                _list.Controls.Remove(item);
                item.Dispose();
                RelayoutList();

                DownloadJob target = job;
                System.Threading.Tasks.Task.Run(delegate { DeleteJobFiles(target); });
            };
            _items.Add(item);
            _list.Controls.Add(item);
            RelayoutList();

            _input.Text = "";
            RunJob(job);
        }

        void RunJob(DownloadJob job)
        {
            DownloadEngine eng = new DownloadEngine();
            eng.OnUpdate = delegate (DownloadJob j)
            {
                try { BeginInvoke(new Action(delegate { RefreshItems(); })); } catch { }
            };

            // 【P1-02】优先使用创建任务时保存的解析结果。
            // 重新 Parse(job.InputUrl) 会把"仓库页"再次解析成 RepoPage（HTML），
            // 而任务实际要下的是 archive zip —— 重解析等于把 P1-01 的修正丢掉了。
            ResolvedUrl r = job.Resolved ?? Resolver.Parse(job.InputUrl, _main.Settings.DownloadMirrors());
            if (job.Resolved == null) job.Resolved = r;

            if (job.NormalizedUrl != r.Normalized && job.DoneBytes > 0) { }
            string dir = _dirBox.Text.Trim();
            if (dir.Length == 0 || !System.IO.Directory.Exists(dir)) dir = _main.Settings.SaveDir;
            int conns = _main.Settings.Connections;
            DownloadMode mode = (DownloadMode)Math.Max(0, Math.Min(2, _main.Settings.DownloadLineMode));
            // 规格：IP 加速模式强制单连接（镜像才允许并发分摊）
            if (mode == DownloadMode.IpOnly) conns = 1;
            job.Cts = new CancellationTokenSource();
            CancellationToken ct = job.Cts.Token;
            System.Threading.Tasks.Task.Run(async delegate
            {
                await eng.RunAsync(job, r, dir, conns, mode, ct).ConfigureAwait(false);
                try { BeginInvoke(new Action(delegate { RefreshItems(); })); } catch { }
            });
        }

        /// <summary>
        /// 删除任务相关的磁盘文件：临时文件 + 已下载的成品。
        /// 由「×」按钮调用（用户明确要"从列表移除并删掉文件"）。
        /// </summary>
        void DeleteJobFiles(DownloadJob job)
        {
            if (job == null) return;

            // 还在跑的任务先停下，否则文件被占用删不掉
            if (job.IsActive)
            {
                job.CancelAndDelete = true;
                // 【P1-10】给引擎一点时间真正退出，否则它可能刚好在 FinalizeFile，
                // 文件删掉之后又被它 move 回来（"已删除的文件复活"）。
                job.Cancelled = true;
                try { if (job.Cts != null) job.Cts.Cancel(); } catch { }
                System.Threading.Thread.Sleep(250);
            }

            List<string> gone = new List<string>();
            List<string> targets = new List<string>();
            if (!string.IsNullOrEmpty(job.SavePath))
            {
                targets.Add(job.SavePath + ".part");
                targets.Add(job.SavePath + ".ghdl");
                targets.Add(job.SavePath);
            }

                foreach (string p in targets)
                {
                    bool existed = File.Exists(p);
                    string delErr;
                    if (!Util.DeleteWithRetry(p, out delErr))
                    {
                        if (!string.IsNullOrEmpty(delErr)) Util.Log("删除文件失败: " + p + " — " + delErr);
                        continue;
                    }
                    if (existed) { gone.Add(Path.GetFileName(p)); Util.Log("删除任务文件：" + p); }
                }

            if (gone.Count > 0) ToastUi("已删除 " + string.Join("、", gone.ToArray()));
            else ToastUi("已从列表移除");
        }

        /// <summary>从任意线程安全地弹提示（Toast 会碰控件，必须回 UI 线程）</summary>
        void ToastUi(string msg)
        {
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(new Action(delegate { _main.Toast(msg); }));
                else _main.Toast(msg);
            }
            catch { }
        }

        /// <summary>暂停后继续：重新跑一次引擎，断点会被 ResumeOrUnique 认出来并续传</summary>
        void ContinueJob(DownloadItemView item)
        {
            DownloadJob job = item.Job;
            job.PauseRequested = false;
            job.CancelAndDelete = false;
            job.Error = "";
            DownloadJobState.Queued(job, null);
            job.Message = "继续下载…";
            job.Cts = new CancellationTokenSource();
            RunJob(job);
        }

        void Retry(DownloadItemView item)
        {
            DownloadJob old = item.Job;
            // 先让旧引擎停下，但不在 UI 线程上等它——
            // 这里只取消，真正的"等句柄释放"由新引擎的 CanWrite/换名逻辑兜底。
            try { if (old.Cts != null) old.Cts.Cancel(); } catch { }
            old.PauseRequested = false;
            old.CancelAndDelete = false;

            DownloadJob job = new DownloadJob();
            job.InputUrl = old.InputUrl;
            job.NormalizedUrl = old.NormalizedUrl;
            job.FileName = old.FileName;
            job.SavePath = old.SavePath;
            job.Cts = new CancellationTokenSource();
            Jobs.Remove(old);
            Jobs.Add(job);
            item.Job = job;
            RunJob(job);
        }

        void RelayoutList()
        {
            if (_list == null) return;
            int y = 0;
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                DownloadItemView it = _items[i];
                it.Width = _list.ClientSize.Width - 2;
                it.Left = 0;
                it.Top = y;
                y += it.Height + 4;
            }
            _listContentH = y;
            int max = ListScrollMax();
            if (max <= 0) _listOffset = 0;
            else if (_listOffset > max) _listOffset = max;

            if (_listOffset > 0)
                foreach (DownloadItemView it in _items) it.Top -= _listOffset;

            _empty.Visible = _items.Count == 0;
            _list.Visible = _items.Count > 0;
        }


        void RefreshItems()
        {
            foreach (DownloadItemView it in _items) it.Refresh2();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            DoLayout();
            RelayoutList();
        }
    }

    /// <summary>
    /// 下载页空状态：虚线拖拽区。拖入链接直接开始下载；平时用来把“没有任务”这件事讲清楚。
    /// </summary>
    public sealed class DropZone : Control
    {
        public Action<string> Dropped;
        bool _hot;

        public DropZone()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            AllowDrop = true;
            TabStop = false;

            DragEnter += delegate (object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.Text))
                {
                    e.Effect = DragDropEffects.Copy;
                    _hot = true;
                    Invalidate();
                }
            };
            DragLeave += delegate { _hot = false; Invalidate(); };
            DragDrop += delegate (object s, DragEventArgs e)
            {
                _hot = false;
                Invalidate();
                if (Dropped != null) Dropped((string)e.Data.GetData(DataFormats.Text));
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle border = new Rectangle(Theme.S(1), Theme.S(1),
                Width - Theme.S(2), Height - Theme.S(2));
            using (GraphicsPath path = Theme.RoundRect(border, Theme.S(12)))
            using (Pen pen = new Pen(_hot ? Theme.Accent : ColorTranslator.FromHtml("#252C35"), Theme.SF(1.2f)))
            {
                pen.DashStyle = DashStyle.Dash;
                pen.DashPattern = new float[] { 4f, 4f };
                g.DrawPath(pen, path);
            }

            int cx = Width / 2;
            int cy = Height / 2;
            int box = Theme.S(56);
            Rectangle ib = new Rectangle(cx - box / 2, cy - Theme.S(76), box, box);
            Theme.FillRound(g, ib, box / 2, ColorTranslator.FromHtml("#0D1117"));
            Theme.DrawRound(g, ib, box / 2, ColorTranslator.FromHtml("#21262D"), 1);

            Color ac = _hot ? Theme.AccentHover : Theme.Accent;
            using (Pen p = new Pen(ac, Theme.SF(2f)))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                int ax = cx, ay = ib.Top + Theme.S(18);
                g.DrawLine(p, ax, ay, ax, ay + Theme.S(16));
                g.DrawLine(p, ax - Theme.S(6), ay + Theme.S(10), ax, ay + Theme.S(16));
                g.DrawLine(p, ax + Theme.S(6), ay + Theme.S(10), ax, ay + Theme.S(16));
            }

            Font titleF = Theme.F(12.5f, FontStyle.Bold);
            Font subF = Theme.F(9.5f);
            Font hintF = Theme.F(8.5f);

            Rectangle tr = new Rectangle(Theme.S(20), ib.Bottom + Theme.S(14),
                Width - Theme.S(40), Theme.S(26));
            TextRenderer.DrawText(g, _hot ? "松开鼠标，立即开始下载" : "还没有下载任务", titleF, tr,
                Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix);

            Rectangle sr = new Rectangle(Theme.S(20), tr.Bottom + Theme.S(2),
                Width - Theme.S(40), Theme.S(24));
            TextRenderer.DrawText(g,
                _hot ? "会使用当前选中的加速线路" : "复制 GitHub 链接后点「开始下载」，或直接把链接拖进来",
                subF, sr, Theme.TextDim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle hr = new Rectangle(Theme.S(20), sr.Bottom + Theme.S(6),
                Width - Theme.S(40), Theme.S(20));
            TextRenderer.DrawText(g, "支持 release 直链、archive 压缩包与仓库页链接", hintF, hr,
                Theme.TextFaint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }
}
