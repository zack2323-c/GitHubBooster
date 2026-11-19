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
        bool _hover;
        Rectangle _btnOpen, _btnCancel, _btnRetry, _btnRemove, _btnPause;
        int _btnHover = -1;

        public DownloadItemView(DownloadJob job)
        {
            Job = job;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 104;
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
            // Rectangle.Empty 的 Contains 对 (0,0) 会误判，先排掉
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
                // 暂停：标记意图后取消 token，引擎会把状态设成 Paused 并保留断点。
                // Cancel() 会同步执行所有注册的回调（关闭 socket、杀进程），
                // 放在 UI 线程上会卡界面，所以丢给后台。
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
                // 取消 = 放弃这次下载，连没下完的 .part/.ghdl 一起删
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
            Rectangle card = new Rectangle(0, 4, Width, Height - 10);
            Theme.FillRound(g, card, 8, _hover ? Theme.CardHover : Theme.Card);
            Theme.DrawRound(g, card, 8, Theme.Border, 1);

            Color stColor = Job.Status == JobStatus.Completed ? Theme.Green
                          : Job.Status == JobStatus.Failed ? Theme.Red
                          : Job.Status == JobStatus.Downloading ? Theme.Accent
                          : Theme.TextDim;

            // 左侧状态条
            using (SolidBrush b = new SolidBrush(stColor))
            using (GraphicsPath p = Theme.RoundRect(new Rectangle(0, 4, 3, Height - 10), 2))
            { }
            Theme.FillRound(g, new Rectangle(1, 20, 3, Height - 42), 2, stColor);

            // 文件名
            string name = Job.FileName;
            if (string.IsNullOrEmpty(name)) name = Util.SafeFileName(Resolver.LastSegment(Job.InputUrl));
            TextRenderer.DrawText(g, name, Theme.F(10f, FontStyle.Bold),
                new Rectangle(16, 12, Width - 260, 22), Theme.Text,
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            // 状态行
            string line2;
            if (Job.Status == JobStatus.Downloading || Job.Status == JobStatus.Probing)
            {
                string pct = Job.TotalBytes > 0 ? (Job.Progress * 100).ToString("0.0") + "%" : "";
                line2 = string.Format("{0} / {1}   {2}   {3}",
                    Util.HumanSize(Job.DoneBytes), Job.TotalBytes > 0 ? Util.HumanSize(Job.TotalBytes) : "?",
                    pct, Util.HumanSpeed(Job.SpeedBps));
            }            else if (Job.Status == JobStatus.Completed)
            {
                line2 = "已完成  " + Util.HumanSize(Job.TotalBytes > 0 ? Job.TotalBytes : Job.DoneBytes) +
                        "   用时 " + Util.HumanTime(Job.ElapsedMs / 1000.0);
            }
            else if (Job.Status == JobStatus.Failed)
            {
                line2 = "失败：" + (Job.Error ?? "");
            }
            else line2 = Job.Message;

            // 直连时把实际连的 IP 接在状态行后面，不额外占垂直空间
            if (!string.IsNullOrEmpty(Job.ResolvedIp))
                line2 += "   ·   IP " + Job.ResolvedIp;

            TextRenderer.DrawText(g, line2, Theme.F(8.5f),
                new Rectangle(16, 34, Width - 260, 18),
                Job.Status == JobStatus.Failed ? Theme.Red : Theme.TextDim,
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            // 进度条
            int barW = Width - 320;
            Rectangle bar = new Rectangle(16, 56, Math.Max(60, barW), 5);
            using (GraphicsPath bgp = Theme.RoundRect(bar, 3))
            using (SolidBrush b = new SolidBrush(ColorTranslator.FromHtml("#21262D")))
                g.FillPath(b, bgp);
            double prog = Job.Status == JobStatus.Completed ? 1 : Job.Progress;
            if (prog > 0)
            {
                int w = Math.Max(2, (int)(bar.Width * prog));
                using (GraphicsPath fgp = Theme.RoundRect(new Rectangle(bar.X, bar.Y, w, bar.Height), 3))
                using (SolidBrush b = new SolidBrush(stColor))
                    g.FillPath(b, fgp);
            }

            // 来源信息（直连时把实际连的 IP 也标出来）
            string src = Job.EndpointCount > 0 ? "线路 " + Job.EndpointCount + "  主用 " + Job.PrimarySource : "";
            TextRenderer.DrawText(g, src, Theme.F(8f),
                new Rectangle(16, 68, Width - 320, 14), Theme.TextFaint, TextFormatFlags.NoPrefix);

            // 按钮
            int bx = Width - 320;
            int by = (Height - 30) / 2;

            // 「打开目录」只在下载完成后出现
            _btnOpen = new Rectangle(bx, by, 74, 30);
            if (Job.Status == JobStatus.Completed)
                DrawBtn(g, _btnOpen, "打开目录", _btnHover == 0, Theme.Accent);
            else
                _btnOpen = Rectangle.Empty;

            // 暂停 / 继续（下载中显示"暂停"，暂停后显示"继续"）
            _btnPause = new Rectangle(bx + 80, by, 60, 30);
            if (Job.IsActive)
                DrawBtn(g, _btnPause, "暂停", _btnHover == 4, Theme.Yellow);
            else if (Job.Status == JobStatus.Paused)
                DrawBtn(g, _btnPause, "继续", _btnHover == 4, Theme.Accent);
            else
                _btnPause = Rectangle.Empty;

            _btnCancel = new Rectangle(bx + 146, by, 60, 30);
            if (Job.IsActive)
                DrawBtn(g, _btnCancel, "取消", _btnHover == 1, Theme.Red);
            else
                _btnCancel = Rectangle.Empty;

            _btnRetry = new Rectangle(bx + 146, by, 60, 30);
            if (!Job.IsActive && (Job.Status == JobStatus.Failed || Job.Status == JobStatus.Canceled))
                DrawBtn(g, _btnRetry, "重试", _btnHover == 2, Theme.Accent);
            else
                _btnRetry = Rectangle.Empty;

            _btnRemove = new Rectangle(bx + 212, by, 30, 30);
            if (!Job.IsActive)
                DrawBtn(g, _btnRemove, "×", _btnHover == 3, Theme.Border);
            else
                _btnRemove = Rectangle.Empty;
        }

        void DrawBtn(Graphics g, Rectangle r, string text, bool hover, Color accent)
        {
            Color bg = hover ? ColorTranslator.FromHtml("#21262D") : ColorTranslator.FromHtml("#161B22");
            Theme.FillRound(g, r, 6, bg);
            Theme.DrawRound(g, r, 6, accent, 1);
            TextRenderer.DrawText(g, text, Theme.F(8.5f), r,
                accent == Theme.Border ? Theme.TextDim : accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    public sealed class PageDownload : PageBase
    {
        readonly MainForm _main;
        FlatTextBox _input;
        FlatTextBox _dirBox;
        FlatButton _btnDownload, _btnDir, _btnPaste;
        /// <summary>
        /// 按当前线路策略更新副标题，让用户一眼知道"这次下载会怎么走"。
        /// </summary>
        public void RefreshModeHint(int mode)
        {
            if (mode == 1)
                Subtitle = "只用直连 —— 走 hosts 优选 IP，单线路多连接分块下载（不能用镜像分摊）";
            else if (mode == 2)
                Subtitle = "只用镜像 —— 多条镜像分摊带宽，完全不走 github.com 直连";
            else
                Subtitle = "自动推荐 —— 先测速，选最快的那条线路独占全部并发（其余仅作故障备用）";
            Invalidate();
        }

        Panel _card;
        Panel _list;
        Label _empty;
        System.Windows.Forms.Timer _timer;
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
            card.Location = new Point(32, 92);
            card.Height = 132;
            _card = card;
            card.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.FillRound(e.Graphics, new Rectangle(0, 0, card.Width - 1, card.Height - 1), 10, Theme.Card);
                Theme.DrawRound(e.Graphics, new Rectangle(0, 0, card.Width - 1, card.Height - 1), 10, Theme.Border, 1);
            };
            Controls.Add(card);

            _input = new FlatTextBox();
            _input.Placeholder = "粘贴 GitHub 链接，例如 https://github.com/owner/repo/releases/download/v1.0/app.zip";
            _input.Location = new Point(20, 20);
            _input.Height = 40;
            _input.Font = Theme.F(10.5f);
            _input.EnterKey += delegate { StartDownload(); };
            card.Controls.Add(_input);

            _btnPaste = new FlatButton();
            _btnPaste.Text = "从剪贴板";
            _btnPaste.Width = 92;
            _btnPaste.Height = 40;
            _btnPaste.Location = new Point(card.Width - 232, 20);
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
            _btnDownload.Width = 118;
            _btnDownload.Height = 40;
            _btnDownload.Location = new Point(card.Width - 132, 20);
            _btnDownload.Click += delegate { StartDownload(); };
            card.Controls.Add(_btnDownload);

            Label lblDir = new Label();
            lblDir.Text = "保存到";
            lblDir.ForeColor = Theme.TextDim;
            lblDir.Font = Theme.F(9f);
            lblDir.AutoSize = true;
            lblDir.Location = new Point(20, 82);
            card.Controls.Add(lblDir);

            _dirBox = new FlatTextBox();
            _dirBox.Height = 32;
            _dirBox.Location = new Point(74, 76);
            _dirBox.Font = Theme.F(9f);
            _dirBox.EnterKey += delegate { SaveDirPref(_dirBox.Text); };
            _dirBox.Box.Leave += delegate { SaveDirPref(_dirBox.Text); };
            card.Controls.Add(_dirBox);

            _btnDir = new FlatButton();
            _btnDir.Text = "浏览";
            _btnDir.Width = 64;
            _btnDir.Height = 32;
            _btnDir.Location = new Point(card.Width - 80, 76);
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

            card.Resize += delegate
            {
                _input.Width = card.Width - 20 - 132 - 92 - 12;
                _btnPaste.Left = card.Width - 232;
                _btnDownload.Left = card.Width - 132;
                _btnDir.Left = card.Width - 76;
                _dirBox.Width = card.Width - 74 - 80 - 20;
            };

            _list = new Panel();
            _list.AutoScroll = true;
            _list.BackColor = Theme.Bg;
            _list.Location = new Point(32, 240);
            Controls.Add(_list);

            _empty = new Label();
            _empty.Text = "还没有下载任务\r\n复制 GitHub 链接后点「开始下载」，或直接拖文件链接进来";
            _empty.ForeColor = Theme.TextFaint;
            _empty.Font = Theme.F(9.5f);
            _empty.AutoSize = false;
            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.BackColor = Theme.Bg;
            Controls.Add(_empty);

            Resize += delegate { DoLayout(); };
            DoLayout();

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 300;
            _timer.Tick += delegate { RefreshItems(); };
            _timer.Start();

            _dirBox.Text = _main.Settings.SaveDir;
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
            _card.Width = Width - 64;
            _list.Location = new Point(32, 240);
            _list.Size = new Size(Width - 64, Height - 240 - 24);
            _empty.Bounds = new Rectangle(32, 240, Width - 64, Height - 264);
            foreach (Control c in Controls) { c.Invalidate(); }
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

        public void StartDownload()
        {
            string url = _input.Text.Trim();
            if (string.IsNullOrEmpty(url)) { _main.Toast("请先粘贴 GitHub 链接"); return; }
            ResolvedUrl r = Resolver.Parse(url, _main.Settings.Mirrors);

            // ---- Gist：走 Gist 归档地址，不要把页面 HTML 当 zip 下 ----
            if (r.Kind == UrlKind.Gist)
            {
                string gz = BuildGistArchiveUrl(r);
                if (!string.IsNullOrEmpty(gz))
                {
                    ResolvedUrl g = Resolver.Parse(gz, _main.Settings.Mirrors);
                    if (g.Candidates.Count > 0) { AddJob(url, g); return; }
                }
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
                ResolvedUrl z = Resolver.Parse(zip, _main.Settings.Mirrors);
                if (z.FileName.IndexOf(".zip", StringComparison.OrdinalIgnoreCase) < 0)
                    z.FileName = (string.IsNullOrEmpty(r.Repo) ? "repo" : r.Repo) + ".zip";
                AddJob(url, z);
                return;
            }

            if (r.Candidates.Count == 0) { _main.Toast("无法识别的链接"); return; }
            AddJob(url, r);
        }

        /// <summary>
        /// 从 Gist 页面 URL 推出归档地址。
        /// 支持：
        ///   https://gist.github.com/user/gistid          →  https://gist.github.com/user/gistid/download
        ///   https://gist.github.com/gistid               →  同上（无 user 时用 /gistid/download）
        /// </summary>
        static string BuildGistArchiveUrl(ResolvedUrl r)
        {
            try
            {
                string norm = (r.Normalized ?? "").TrimEnd('/');
                if (norm.Length == 0) return null;
                return norm + "/download";
            }
            catch { return null; }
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
            ResolvedUrl r = job.Resolved ?? Resolver.Parse(job.InputUrl, _main.Settings.Mirrors);
            if (job.Resolved == null) job.Resolved = r;

            if (job.NormalizedUrl != r.Normalized && job.DoneBytes > 0) { }
            string dir = _dirBox.Text.Trim();
            if (dir.Length == 0 || !System.IO.Directory.Exists(dir)) dir = _main.Settings.SaveDir;
            int conns = _main.Settings.Connections;
            DownloadMode mode = (DownloadMode)Math.Max(0, Math.Min(2, _main.Settings.DownloadLineMode));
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
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        if (File.Exists(p))
                        {
                            File.Delete(p);
                            gone.Add(Path.GetFileName(p));
                            Util.Log("删除任务文件：" + p);
                        }
                        break;
                    }
                    catch (Exception ex)
                    {
                        if (attempt == 2) Util.Log("删除文件失败: " + p + " — " + ex.Message);
                        else System.Threading.Thread.Sleep(150);
                    }
                }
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
            job.Status = JobStatus.Queued;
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
            int y = 0;
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                DownloadItemView it = _items[i];
                it.Width = _list.ClientSize.Width - 2;
                it.Left = 0;
                it.Top = y;
                y += it.Height + 4;
            }
            _empty.Visible = _items.Count == 0;
            _list.Visible = _items.Count > 0;
        }

        public void TickRefresh() { }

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
}
