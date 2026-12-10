using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// 下载任务行。
    /// 视觉结构从上到下：状态图标 + 文件名 + 操作图标 → 吞吐数据 → 进度轨 → 线路信息 + 速度曲线。
    /// 所有数字走等宽字体，横向能对上；操作按钮只画图标，不描边。
    /// </summary>
    public sealed class DownloadItemView : Control
    {
        public DownloadJob Job;
        Rectangle _btnOpen, _btnCancel, _btnRetry, _btnRemove, _btnPause;
        int _btnHover = -1;
        readonly List<float> _spark = new List<float>();

        public DownloadItemView(DownloadJob job)
        {
            Job = job;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(96);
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

        public void Refresh2()
        {
            if (Job.Status == JobStatus.Downloading && Job.SpeedBps > 0)
            {
                _spark.Add((float)Job.SpeedBps);
                if (_spark.Count > 32) _spark.RemoveAt(0);
            }
            Invalidate();
        }

        static Icons.Kind StatusIcon(JobStatus s)
        {
            switch (s)
            {
                case JobStatus.Downloading: return Icons.Kind.Download;
                case JobStatus.Probing: return Icons.Kind.Target;
                case JobStatus.Completed: return Icons.Kind.Check;
                case JobStatus.Failed: return Icons.Kind.Alert;
                case JobStatus.Canceled: return Icons.Kind.Close;
                case JobStatus.Paused: return Icons.Kind.Pause;
                default: return Icons.Kind.Clock;
            }
        }

        static Color StatusColor(JobStatus s)
        {
            switch (s)
            {
                case JobStatus.Completed: return Theme.Ok;
                case JobStatus.Failed: return Theme.Bad;
                case JobStatus.Downloading: return Theme.Accent;
                case JobStatus.Probing: return Theme.Warn;
                default: return Theme.TextMute;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Rectangle card = new Rectangle(0, 0, Width, Height);
            Ui.Card(g, card);

            Color sc = StatusColor(Job.Status);
            int left = Theme.S(20);
            int right = Width - Theme.S(20);

            // ---- 第一行：状态图标 + 文件名 + 操作 ----
            int iconBox = Theme.S(16);
            Icons.Draw(g, StatusIcon(Job.Status), new Rectangle(left, Theme.S(16), iconBox, iconBox), sc, Theme.SF(1.4f));

            int bh = Theme.S(26);
            int by = Theme.S(11);
            int bx = right;
            _btnOpen = Rectangle.Empty; _btnCancel = Rectangle.Empty; _btnRetry = Rectangle.Empty;
            _btnRemove = Rectangle.Empty; _btnPause = Rectangle.Empty;

            if (Job.Status == JobStatus.Completed || Job.Status == JobStatus.Downloading)
            {
                bx -= bh; _btnOpen = new Rectangle(bx, by, bh, bh);
            }
            if (Job.IsActive)
            {
                bx -= bh + Theme.S(Theme.Tight); _btnPause = new Rectangle(bx, by, bh, bh);
                bx -= bh + Theme.S(Theme.Tight); _btnCancel = new Rectangle(bx, by, bh, bh);
            }
            else if (Job.Status == JobStatus.Failed || Job.Status == JobStatus.Canceled)
            {
                bx -= bh + Theme.S(Theme.Tight); _btnRetry = new Rectangle(bx, by, bh, bh);
            }
            if (!Job.IsActive)
            {
                bx -= bh + Theme.S(Theme.Tight); _btnRemove = new Rectangle(bx, by, bh, bh);
            }

            string name = Job.FileName;
            if (string.IsNullOrEmpty(name)) name = Util.SafeFileName(Resolver.LastSegment(Job.InputUrl));
            Ui.Text(g, name, new Rectangle(left + Theme.S(28), Theme.S(12), bx - left - Theme.S(40), Theme.S(24)),
                Theme.Text, UiRole.Body,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.PathEllipsis);

            // ---- 第二行：吞吐数据 ----
            string a, b, c;
            Color metaColor = Theme.TextDim;
            if (Job.Status == JobStatus.Downloading || Job.Status == JobStatus.Probing)
            {
                a = Util.HumanSize(Job.DoneBytes) + " / " + (Job.TotalBytes > 0 ? Util.HumanSize(Job.TotalBytes) : "?");
                b = Job.TotalBytes > 0 ? (Job.Progress * 100).ToString("0.0") + "%" : "—";
                c = Util.HumanSpeed(Job.SpeedBps);
            }
            else if (Job.Status == JobStatus.Completed)
            {
                a = Util.HumanSize(Job.TotalBytes > 0 ? Job.TotalBytes : Job.DoneBytes);
                b = "用时 " + Util.HumanTime(Job.ElapsedMs / 1000.0);
                c = Job.ElapsedMs > 0
                    ? Util.HumanSpeed(Job.DoneBytes / (Job.ElapsedMs / 1000.0)) + " 均值"
                    : "";
            }
            else if (Job.Status == JobStatus.Failed)
            {
                a = Job.Error ?? "下载失败";
                b = ""; c = "";
                metaColor = Theme.Bad;
            }
            else
            {
                a = Job.Message ?? ""; b = ""; c = "";
                metaColor = Theme.TextMute;
            }
            Spread(g, left + Theme.S(28), Theme.S(38), right - left - Theme.S(28), Theme.S(18),
                a, b, c, metaColor, UiRole.Mono);

            // ---- 第三行：进度轨 ----
            int barY = Theme.S(64);
            int barW = right - left - Theme.S(28);
            Rectangle track = new Rectangle(left + Theme.S(28), barY, barW, Theme.S(4));
            using (SolidBrush tb = new SolidBrush(Theme.Hover)) g.FillRectangle(tb, track);
            double prog = Job.Status == JobStatus.Completed ? 1 : Job.Progress;
            if (prog > 0)
            {
                using (SolidBrush fb = new SolidBrush(sc))
                    g.FillRectangle(fb, new Rectangle(track.X, track.Y, Math.Max(Theme.S(2), (int)(track.Width * prog)), track.Height));
            }

            // ---- 第四行：线路信息 + 速度曲线 ----
            int fy = Theme.S(74);
            string modeName = Job.Mode == DownloadMode.IpOnly ? "IP 加速"
                            : Job.Mode == DownloadMode.MirrorOnly ? "镜像加速" : "自动";
            string used = Job.PrimarySource;
            if (string.IsNullOrEmpty(used)) used = Job.Status == JobStatus.Probing ? "探测中" : "—";
            string route = modeName + " · " + used + (Job.EndpointCount > 0 ? " · " + Job.EndpointCount + " 路" : "");
            if (!string.IsNullOrEmpty(Job.ResolvedIp) && used != Job.ResolvedIp) route += " · " + Job.ResolvedIp;

            int sparkW = _spark.Count > 2 ? Theme.S(88) : 0;
            Ui.Text(g, route, new Rectangle(left + Theme.S(28), fy, right - left - Theme.S(28) - sparkW, Theme.S(19)),
                Theme.TextMute, UiRole.Caption);
            if (sparkW > 0)
            {
                Rectangle sr = new Rectangle(right - sparkW, Theme.S(72), sparkW, Theme.S(18));
                Chart.Spark(g, sr, _spark, Theme.Alpha(Theme.Accent, 190));
            }

            // ---- 图标按钮 ----
            if (_btnRemove != Rectangle.Empty) DrawIconBtn(g, _btnRemove, Icons.Kind.Trash, _btnHover == 3, Theme.TextMute);
            if (_btnRetry != Rectangle.Empty) DrawIconBtn(g, _btnRetry, Icons.Kind.Refresh, _btnHover == 2, Theme.Accent);
            if (_btnPause != Rectangle.Empty) DrawIconBtn(g, _btnPause, Icons.Kind.Pause, _btnHover == 4, Theme.TextDim);
            if (_btnCancel != Rectangle.Empty) DrawIconBtn(g, _btnCancel, Icons.Kind.Close, _btnHover == 1, Theme.TextDim);
            if (_btnOpen != Rectangle.Empty) DrawIconBtn(g, _btnOpen, Icons.Kind.Folder, _btnHover == 0, Theme.TextDim);
        }

        /// <summary>三段铺开：左对齐 / 居中 / 右对齐；宽度不够时退回单行省略。</summary>
        void Spread(Graphics g, int left, int y, int w, int h, string a, string b, string c, Color color, UiRole role)
        {
            a = a ?? ""; b = b ?? ""; c = c ?? "";
            int wa = Ui.Measure(a, role), wb = Ui.Measure(b, role), wc = Ui.Measure(c, role);
            int gap = Theme.S(16);
            int need = wa + wc + (b.Length > 0 ? wb + gap * 2 : gap);
            if (need > w)
            {
                string one = a + (b.Length > 0 ? "   " + b : "") + (c.Length > 0 ? "   " + c : "");
                Ui.Text(g, one, new Rectangle(left, y, w, h), color, role);
                return;
            }
            Rectangle box = new Rectangle(left, y, w, h);
            Ui.Text(g, a, box, color, role);
            if (b.Length > 0) Ui.Text(g, b, box, color, role, Ui.Center);
            if (c.Length > 0) Ui.Text(g, c, box, color, role, Ui.Right);
        }

        void DrawIconBtn(Graphics g, Rectangle r, Icons.Kind kind, bool hover, Color c)
        {
            if (hover) Theme.FillRound(g, r, Theme.S(5), Theme.Hover);
            int box = Theme.S(16);
            Icons.Draw(g, kind, new Rectangle(r.X + (r.Width - box) / 2, r.Y + (r.Height - box) / 2, box, box),
                hover ? Theme.Text : c, Theme.SF(1.4f));
        }
    }

    public sealed class PageDownload : PageBase
    {
        readonly MainForm _main;
        WheelScrollFilter _wheel;
        FlatTextBox _input;
        FlatTextBox _dirBox;
        FlatButton _btnDownload, _btnDir, _btnPaste;
        Segmented _seg;
        FlatButton _btnConn;

        public void RefreshModeHint(int mode)
        {
            int mirrors = _main.Settings.DownloadMirrors().Count;
            int conns = _main.Settings.Connections;
            if (mode == 1)
                Subtitle = "IP 加速 · hosts 优选 IP 直连，单路连接（并发锁定 1）";
            else if (mode == 2)
                Subtitle = "镜像加速 · " + conns + " 路分片全部走镜像前缀，不建立 github.com 直连";
            else
                Subtitle = "自动 · 握手 " + mirrors + " 个镜像取最快线路，" + conns + " 路分片，其余留作故障切换";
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
                        SettingsStore.Save(_main.Settings);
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

        /// <summary>行内布局：两列固定、主按钮贴右，宽度变化时只拉伸输入框。</summary>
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

        void DoLayout()
        {
            if (_list == null) return;
            int cw = Math.Max(Theme.S(320), Width - Theme.S(Theme.Gutter * 2));
            _card.Bounds = new Rectangle(Theme.S(Theme.Gutter), Theme.S(ContentTop), cw, Theme.S(184));
            LayoutCard();

            int listTop = _card.Bottom + Theme.S(Theme.Gap);
            _list.Location = new Point(Theme.S(Theme.Gutter), listTop);
            _list.Size = new Size(cw, Math.Max(Theme.S(80), Height - listTop - Theme.S(Theme.CardPad)));
            _empty.Bounds = new Rectangle(Theme.S(Theme.Gutter), listTop, cw,
                Math.Max(Theme.S(60), Height - listTop - Theme.S(Theme.CardPad)));
            if (_items.Count == 0) { _list.Visible = false; _empty.Visible = true; }
            RelayoutList();
            foreach (Control c in Controls) { c.Invalidate(); }
        }

        // ---- 下载列表：内容超出才滚，滚轮处理，但不显示滚动条 ----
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

        static int ModeToIndex(int mode)
        {
            if (mode == 1) return 2;
            if (mode == 2) return 1;
            return 0;
        }

        static int IndexToMode(int index)
        {
            if (index == 2) return 1;
            if (index == 1) return 2;
            return 0;
        }

        /// <summary>切换下载加速线路（0 自动 / 1 IP / 2 镜像）。</summary>
        void SetLineMode(int index)
        {
            int mode = IndexToMode(index);
            _main.Settings.DownloadLineMode = mode;
            SettingsStore.Save(_main.Settings);
            _main.OnLineModeChanged();
            RefreshModeHint(mode);
            RefreshModeButtons();
            if (mode == 1)
                _main.Toast("IP 加速只走单路直连：并发已锁定为 1");
        }

        void RefreshModeButtons()
        {
            int m = _main.Settings.DownloadLineMode;
            if (_seg != null)
            {
                _seg.Selected = ModeToIndex(m);
                _seg.Invalidate();
            }
            if (_btnConn != null)
            {
                _btnConn.Enabled = m != 1;
                _btnConn.Text = m == 1 ? "1 路" : _main.Settings.Connections + " 路";
                _btnConn.Invalidate();
            }
            if (_empty != null) _empty.SetStats(_main.Settings.DownloadMirrors().Count, m == 1 ? 1 : _main.Settings.Connections);
        }

        /// <summary>并发连接数选择菜单（原设置页的那个，现在归下载页）。</summary>
        void ShowConnMenu()
        {
            if (_main.Settings.DownloadLineMode == 1)
            {
                _main.Toast("IP 加速只走单路直连，并发固定为 1");
                return;
            }
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new DarkMenuRenderer();
            m.BackColor = Theme.Card;
            m.ForeColor = Theme.Text;
            m.ShowImageMargin = false;
            m.Font = Theme.F(10f);
            foreach (int n in new[] { 4, 5, 8, 12, 16, 24, 32, 48, 64 })
            {
                int v = n;
                ToolStripMenuItem it = new ToolStripMenuItem(n + " 路" + (n == 5 ? "（默认）" : ""));
                it.ForeColor = Theme.Text;
                it.Click += delegate
                {
                    _main.Settings.Connections = v;
                    SettingsStore.Save(_main.Settings);
                    RefreshModeButtons();
                    RefreshModeHint(_main.Settings.DownloadLineMode);
                    _main.Toast("并发分片数已设为 " + v);
                };
                m.Items.Add(it);
            }
            m.Show(_btnConn, new Point(0, _btnConn.Height + Theme.S(4)));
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
                it.Width = _list.ClientSize.Width - Theme.S(2);
                it.Left = 0;
                it.Top = y;
                y += it.Height + Theme.S(Theme.Tight);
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
    /// 下载页空状态：拖入链接即可开始。
    /// 不画虚线框（视觉噪音），只用居中的图标 + 三类支持的链接 + 一行运行参数。
    /// </summary>
    public sealed class DropZone : Control
    {
        public Action<string> Dropped;
        bool _hot;
        int _mirrors = 13, _conns = 5;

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

        public void SetStats(int mirrors, int conns)
        {
            _mirrors = mirrors;
            _conns = conns;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            if (_hot)
            {
                Theme.FillRound(g, new Rectangle(0, 0, Width, Height), Theme.S(10), Theme.Alpha(Theme.Accent, 18));
            }

            int cx = Width / 2;
            int top = Theme.S(56);
            if (top + Theme.S(120) > Height) top = Math.Max(Theme.S(8), (Height - Theme.S(120)) / 2);

            int iconBox = Theme.S(22);
            Icons.Draw(g, Icons.Kind.Download, new Rectangle(cx - iconBox / 2, top, iconBox, iconBox),
                _hot ? Theme.Accent : Theme.TextMute, Theme.SF(1.5f));

            Ui.Text(g, _hot ? "松开鼠标开始下载" : "拖入链接开始下载",
                new Rectangle(Theme.S(24), top + Theme.S(36), Width - Theme.S(48), Theme.S(24)),
                _hot ? Theme.Text : Theme.TextDim, UiRole.H2, Ui.Center);

            Ui.Text(g, "release 资源 · /archive 压缩包 · 仓库主页（自动打包默认分支）",
                new Rectangle(Theme.S(24), top + Theme.S(64), Width - Theme.S(48), Theme.S(18)),
                Theme.TextMute, UiRole.Small, Ui.Center);

            string stats = _mirrors + " 个镜像  ·  " + _conns + " 路分片  ·  .ghdl 断点续传";
            Ui.Text(g, stats, new Rectangle(Theme.S(24), top + Theme.S(88), Width - Theme.S(48), Theme.S(18)),
                Theme.TextMute, UiRole.MonoSmall, Ui.Center);
        }
    }
}
