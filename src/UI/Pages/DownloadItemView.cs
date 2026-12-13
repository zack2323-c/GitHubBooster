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
        readonly ToolTip _tip = new ToolTip();   // 【13】失败原因多行时用 tooltip 显示全文
        public DownloadJob Job;
        Rectangle _btnOpen, _btnCancel, _btnRetry, _btnRemove, _btnPause, _btnPlay;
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
            if (_btnPlay != Rectangle.Empty && _btnPlay.Contains(p)) return 5;
            return -1;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int b = HitButton(e.Location);
            if (b == 0 && Job.Status == JobStatus.Completed) Util.OpenFolder(Job.SavePath);
            else if (b == 0 && Job.Status == JobStatus.Downloading) Util.OpenFolder(Path.GetDirectoryName(Job.SavePath));
            else if (b == 4 && Job.IsActive && Job.Cts != null)
            {
                // 连点只算一次：暂停请求已经发出，剩下的交给引擎收尾
                if (!Job.PauseRequested)
                {
                    Job.PauseRequested = true;
                    Job.Message = "正在暂停…";
                    Invalidate();                     // 立刻把速度位换成「正在暂停…」，别让人以为没点上
                    CancellationTokenSource cts = Job.Cts;
                    System.Threading.Tasks.Task.Run(delegate { try { cts.Cancel(); } catch { } });
                }
            }
            else if (b == 5 && Job.Status == JobStatus.Paused) { Job.PauseRequested = false; ContinueRequested(this, EventArgs.Empty); }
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

        protected override void Dispose(bool disposing)
        {
            if (disposing) { try { _tip.Dispose(); } catch { } }
            base.Dispose(disposing);
        }

        protected override void OnMouseHover(EventArgs e)
        {
            base.OnMouseHover(e);
            if (Job != null && Job.Status == JobStatus.Failed && !string.IsNullOrEmpty(Job.Error))
                _tip.SetToolTip(this, Job.Error);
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
            _btnRemove = Rectangle.Empty; _btnPause = Rectangle.Empty; _btnPlay = Rectangle.Empty;

            if (Job.Status == JobStatus.Completed || Job.Status == JobStatus.Downloading)
            {
                bx -= bh; _btnOpen = new Rectangle(bx, by, bh, bh);
            }
            if (Job.IsActive)
            {
                bx -= bh + Theme.S(Theme.Tight); _btnPause = new Rectangle(bx, by, bh, bh);
                bx -= bh + Theme.S(Theme.Tight); _btnCancel = new Rectangle(bx, by, bh, bh);
            }
            else if (Job.Status == JobStatus.Paused)
            {
                // 暂停后必须还能继续：以前暂停完这一格是空的，点了只能删任务
                bx -= bh + Theme.S(Theme.Tight); _btnPlay = new Rectangle(bx, by, bh, bh);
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
                // 已下字节理论上不会超过总长；真遇上重复计数也别显示成「92.8 MB / 88.6 MB」
                long shownDone = (Job.TotalBytes > 0 && Job.DoneBytes > Job.TotalBytes) ? Job.TotalBytes : Job.DoneBytes;
                a = Util.HumanSize(shownDone) + " / " + (Job.TotalBytes > 0 ? Util.HumanSize(Job.TotalBytes) : "?");
                b = Job.TotalBytes > 0 ? (Job.Progress * 100).ToString("0.0") + "%" : "—";
                c = Job.PauseRequested ? "正在暂停…" : Util.HumanSpeed(Job.SpeedBps);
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
                // 进度轨只做"到哪了"的示意：完成/失败的饱和色留给左侧状态图标
                Color barC = Job.Status == JobStatus.Completed ? Theme.Alpha(Theme.Ok, 150)
                           : Job.Status == JobStatus.Failed ? Theme.Alpha(Theme.Bad, 140)
                           : sc;
                using (SolidBrush fb = new SolidBrush(barC))
                    g.FillRectangle(fb, new Rectangle(track.X, track.Y, Math.Max(Theme.S(2), (int)(track.Width * prog)), track.Height));
            }

            // ---- 第四行：线路信息 + 速度曲线 ----
            int fy = Theme.S(74);
            string modeName = Job.Mode == DownloadMode.IpOnly ? "IP 加速"
                            : Job.Mode == DownloadMode.MirrorOnly ? "镜像加速" : "自动";
            string used = Job.PrimarySource;
            if (string.IsNullOrEmpty(used)) used = Job.Status == JobStatus.Probing ? "探测中" : "—";
            string route = modeName + " · " + used + (Job.EndpointCount > 0 ? " · " + Job.EndpointCount + " 条线路" : "");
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
            if (_btnPlay != Rectangle.Empty) DrawIconBtn(g, _btnPlay, Icons.Kind.Play, _btnHover == 5, Theme.Accent);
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
}
