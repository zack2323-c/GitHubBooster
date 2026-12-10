using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GhBooster
{
    public sealed class PageClone : PageBase
    {
        readonly MainForm _main;
        FlatTextBox _url;
        FlatTextBox _dir;
        FlatButton _btnClone, _btnBrowse, _btnOpenRepo;
        Toggle _tShallow, _tMirror, _tPartial;
        RichTextBox _log;
        Panel _logWrap;
        Panel _gitLine;
        Panel _card;

        public PageClone(MainForm main)
        {
            _main = main;
            Title = "克隆仓库";
            Subtitle = "git clone 走镜像前缀 · 浅克隆 --depth 1 · blob 过滤按需拉取";

            _card = new Panel();
            _card.BackColor = Theme.Card;
            _card.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.CardBox(e.Graphics, _card.ClientRectangle, Theme.S(10));
                Graphics g = e.Graphics;
                int fx = Theme.S(Theme.CardPad);
                Ui.Text(g, "仓库", new Rectangle(fx, Theme.S(24), Theme.S(Theme.LabelCol), Theme.S(40)), Theme.TextMute, UiRole.Small);
                Ui.Text(g, "克隆到", new Rectangle(fx, Theme.S(76), Theme.S(Theme.LabelCol), Theme.S(36)), Theme.TextMute, UiRole.Small);
            };
            Controls.Add(_card);

            _url = new FlatTextBox();
            _url.Placeholder = "https://github.com/owner/repo   或   owner/repo";
            _url.Height = Theme.S(40);
            _url.EnterKey += delegate { DoClone(); };
            _card.Controls.Add(_url);

            _btnClone = new FlatButton();
            _btnClone.Text = "开始克隆";
            _btnClone.Primary = true;
            _btnClone.Click += delegate { DoClone(); };
            _card.Controls.Add(_btnClone);

            _dir = new FlatTextBox();
            _dir.Font = Theme.F(9.5f);
            _dir.EnterKey += delegate { SaveClonePrefs(); };
            _card.Controls.Add(_dir);

            _btnBrowse = new FlatButton();
            _btnBrowse.Text = "浏览";
            _btnBrowse.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.SelectedPath = _dir.Text;
                    if (d.ShowDialog(this) == DialogResult.OK) { _dir.Text = d.SelectedPath; SaveClonePrefs(); }
                }
            };
            _card.Controls.Add(_btnBrowse);

            _btnOpenRepo = new FlatButton();
            _btnOpenRepo.Text = "在网页打开";
            _btnOpenRepo.Ghost = true;
            _btnOpenRepo.Click += delegate
            {
                string u = GitHelper.NormalizeRepoUrl(_url.Text);
                if (u.Length > 0) Util.OpenUrl(u);
            };
            _card.Controls.Add(_btnOpenRepo);

            // 本页独立的加速选项：克隆用「镜像加速」开关（关闭即直连 GitHub）。
            _tMirror = AddOpt("镜像加速", "前缀重写，不经直连");
            _tMirror.On = _main.Settings.CloneUseMirror;
            _tMirror.Changed += delegate
            {
                _main.Settings.CloneUseMirror = _tMirror.On;
                SettingsService.Save(_main.Settings);
                _main.OnLineModeChanged();
            };
            _tShallow = AddOpt("浅克隆", "--depth 1 只取最新");
            _tShallow.On = _main.Settings.CloneShallow;
            _tPartial = AddOpt("按需下载", "--filter=blob:none");
            _tPartial.On = _main.Settings.ClonePartial;

            _tShallow.Changed += delegate { _main.Settings.CloneShallow = _tShallow.On; SettingsService.Save(_main.Settings); };
            _tPartial.Changed += delegate { _main.Settings.ClonePartial = _tPartial.On; SettingsService.Save(_main.Settings); };

            // ---- git 版本行：图标 + 等宽路径 ----
            _gitLine = new Panel();
            _gitLine.BackColor = Theme.Bg;
            _gitLine.Paint += delegate (object s, PaintEventArgs e)
            {
                DrawGitLine(e.Graphics, _gitLine.Width);
            };
            Controls.Add(_gitLine);

            // ---- 克隆日志：凹槽圆角底 + 等宽正文 ----
            _logWrap = new Panel();
            _logWrap.BackColor = Theme.Bg;
            _logWrap.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.FillRound(e.Graphics, new Rectangle(0, 0, _logWrap.Width, _logWrap.Height), Theme.S(8), Theme.Sunken);
                if (_log != null && _log.TextLength == 0)
                {
                    Ui.Text(e.Graphics, "克隆输出会显示在这里",
                        new Rectangle(Theme.S(16), Theme.S(14), _logWrap.Width - Theme.S(32), Theme.S(18)),
                        Theme.TextMute, UiRole.MonoSmall);
                }
            };
            Controls.Add(_logWrap);

            _log = new RichTextBox();
            _log.BackColor = Theme.Sunken;
            _log.ForeColor = Theme.TextDim;
            _log.Font = Theme.M(9.5f, FontStyle.Regular);
            _log.BorderStyle = BorderStyle.None;
            _log.ReadOnly = true;
            _log.ScrollBars = RichTextBoxScrollBars.Vertical;
            _log.DetectUrls = false;
            _log.TextChanged += delegate { if (_logWrap != null) _logWrap.Invalidate(); };
            _logWrap.Controls.Add(_log);

            Resize += delegate { DoLayout(); };
            DoLayout();
            _url.Text = _main.Settings.LastCloneUrl;
            _dir.Text = string.IsNullOrEmpty(_main.Settings.CloneDir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "GitHub")
                : _main.Settings.CloneDir;
            _url.EnterKey += delegate { DoClone(); };
            _dir.EnterKey += delegate { SaveClonePrefs(); };
            LoadGitInfo();
        }

        string _gitStatus = "";
        bool _gitOk;
        string _gitVersion = "";

        void DrawGitLine(Graphics g, int w)
        {
            Color c = _gitOk ? Theme.Ok : Theme.Bad;
            Icons.Kind k = _gitOk ? Icons.Kind.Check : Icons.Kind.Alert;
            int box = Theme.S(14);
            Icons.Draw(g, k, new Rectangle(0, (Theme.S(20) - box) / 2, box, box), c, Theme.SF(1.4f));
            Ui.Text(g, _gitOk ? _gitVersion : "未找到 git",
                new Rectangle(Theme.S(22), 0, Theme.S(86), Theme.S(20)), _gitOk ? Theme.TextDim : Theme.Bad, UiRole.MonoSmall);
            Ui.Text(g, _gitStatus, new Rectangle(Theme.S(116), 0, w - Theme.S(116), Theme.S(20)), Theme.TextMute, UiRole.MonoSmall);
        }

        void SaveClonePrefs()
        {
            _main.Settings.CloneDir = _dir.Text.Trim();
            _main.Settings.LastCloneUrl = _url.Text.Trim();
            SettingsService.Save(_main.Settings);
        }

        Toggle AddOpt(string title, string sub)
        {
            Toggle t = new Toggle();
            _card.Controls.Add(t);

            Label lt = Lbl(title, Theme.Text, UiRole.Body);
            Label ls = Lbl(sub, Theme.TextMute, UiRole.Caption);
            _card.Controls.Add(lt);
            _card.Controls.Add(ls);
            t.Tag = new Control[] { lt, ls };
            return t;
        }

        Label Lbl(string text, Color c, UiRole role)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = c;
            l.Font = role == UiRole.Caption ? Theme.F(8.75f) : Theme.T(text, 10f, FontStyle.Regular);
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.BackColor = Theme.Card;
            return l;
        }

        void DoLayout()
        {
            if (_log == null) return;
            int cw = Math.Max(Theme.S(320), Width - Theme.S(Theme.Gutter * 2));
            _card.Bounds = new Rectangle(Theme.S(Theme.Gutter), Theme.S(ContentTop), cw, Theme.S(208));

            int fx = Theme.S(Theme.CardPad + Theme.LabelCol + Theme.Tight);
            int right = cw - Theme.S(Theme.CardPad);
            int top = Theme.S(24), mid = Theme.S(76), opts = Theme.S(128);

            _btnClone.Width = Theme.S(104);
            _btnClone.Height = Theme.S(40);
            _btnClone.Location = new Point(right - _btnClone.Width, top);

            _url.Location = new Point(fx, top);
            _url.Width = Math.Max(Theme.S(120), _btnClone.Left - Theme.S(Theme.Tight) - fx);

            _btnOpenRepo.Width = Theme.S(96);
            _btnOpenRepo.Height = Theme.S(36);
            _btnOpenRepo.Location = new Point(right - _btnOpenRepo.Width, mid);

            _btnBrowse.Width = Theme.S(64);
            _btnBrowse.Height = Theme.S(36);
            _btnBrowse.Location = new Point(_btnOpenRepo.Left - Theme.S(Theme.Tight) - _btnBrowse.Width, mid);

            _dir.Location = new Point(fx, mid);
            _dir.Width = Math.Max(Theme.S(120), _btnBrowse.Left - Theme.S(Theme.Tight) - fx);

            int colW = Math.Max(Theme.S(150), (cw - Theme.S(Theme.CardPad * 2)) / 3);
            PlaceOpt(_tMirror, Theme.S(Theme.CardPad), opts, colW);
            PlaceOpt(_tShallow, Theme.S(Theme.CardPad) + colW, opts, colW);
            PlaceOpt(_tPartial, Theme.S(Theme.CardPad) + colW * 2, opts, colW);

            _gitLine.Location = new Point(Theme.S(Theme.Gutter), _card.Bottom + Theme.S(Theme.Gap));
            _gitLine.Size = new Size(cw, Theme.S(20));

            int logTop = _gitLine.Bottom + Theme.S(Theme.Tight);
            _logWrap.Bounds = new Rectangle(Theme.S(Theme.Gutter), logTop, cw,
                Math.Max(Theme.S(80), Height - logTop - Theme.S(Theme.CardPad)));
            _log.Bounds = new Rectangle(Theme.S(16), Theme.S(14),
                Math.Max(Theme.S(40), _logWrap.Width - Theme.S(32)),
                Math.Max(Theme.S(20), _logWrap.Height - Theme.S(28)));
        }

        void PlaceOpt(Toggle t, int x, int y, int colW)
        {
            if (t == null) return;
            t.Location = new Point(x, y + Theme.S(4));
            Control[] ls = t.Tag as Control[];
            if (ls == null || ls.Length < 2) return;
            int lx = x + Theme.S(54);
            int lw = Math.Max(Theme.S(80), colW - Theme.S(64));
            ls[0].Bounds = new Rectangle(lx, y - Theme.S(4), lw, Theme.S(20));
            ls[1].Bounds = new Rectangle(lx, y + Theme.S(18), lw, Theme.S(16));
        }

        void LoadGitInfo()
        {
            string git = GitHelper.FindGit();
            if (git == null)
            {
                _gitOk = false;
                _gitVersion = "未找到 git";
                _gitStatus = "安装 Git for Windows，或把 MinGit 放进 工具\\MinGit";
            }
            else
            {
                _gitOk = true;
                _gitVersion = ShortGitVersion(GitHelper.Version());
                _gitStatus = git;
            }
            if (_gitLine != null) _gitLine.Invalidate();
        }

        /// <summary>"git version 2.56.0.windows.4" → "git 2.56.0"，把宽度留给路径。</summary>
        static string ShortGitVersion(string v)
        {
            if (string.IsNullOrEmpty(v)) return "git";
            System.Text.RegularExpressions.Match m =
                System.Text.RegularExpressions.Regex.Match(v, @"\d+\.\d+\.\d+");
            return m.Success ? "git " + m.Value : v;
        }

        void LogLine(string s)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) { BeginInvoke(new Action<string>(LogLine), s); return; }
                _log.SelectionColor = s.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ? Theme.Bad
                                    : s.IndexOf("warning", StringComparison.OrdinalIgnoreCase) >= 0 ? Theme.Warn
                                    : Theme.TextDim;
                _log.AppendText(s + "\n");
                _log.SelectionStart = _log.TextLength;
                _log.ScrollToCaret();
            }
            catch { }
        }

        async void DoClone()
        {
            string git = GitHelper.FindGit();
            if (git == null) { LogLine("未找到 git，请先安装 Git for Windows"); return; }
            string url = GitHelper.NormalizeRepoUrl(_url.Text);
            if (string.IsNullOrEmpty(url) || url.IndexOf("github.com", StringComparison.OrdinalIgnoreCase) < 0)
            {
                LogLine("请输入正确的仓库地址，例如 https://github.com/microsoft/vscode");
                return;
            }
            string baseDir = _dir.Text.Trim();
            if (baseDir.Length == 0) baseDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!Directory.Exists(baseDir)) Directory.CreateDirectory(baseDir);
            SaveClonePrefs();
            string name = GitHelper.RepoName(url);
            string target = Path.Combine(baseDir, name);
            MirrorDef mirror = null;
            List<MirrorDef> gitMirrors = _main.Settings.GitMirrors();
            if (gitMirrors.Count > 0) mirror = gitMirrors[0];

            if (Directory.Exists(target))
            {
                DialogResult dr = MessageBox.Show(this, "目录已存在：\n" + target + "\n\n是否更新（git pull）？",
                    "目录已存在", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr == DialogResult.No) return;
                _btnClone.Enabled = false;
                List<string> pargs = new List<string>();
                if (_main.Settings.CloneUseMirror) GitHelper.AppendMirrorArgs(pargs, mirror);
                pargs.Add("-C"); pargs.Add(target);
                pargs.Add("pull"); pargs.Add("--progress");
                LogLine("$ git pull " + target);
                GitHelper.RunResult rr = await GitHelper.RunAsync(git, pargs, null, LogLine, CancellationToken.None);
                _btnClone.Enabled = true;
                LogLine(rr.Ok ? "更新完成" : "更新失败（退出码 " + rr.ExitCode + "）");
                return;
            }

            List<string> args = new List<string>();
            if (_main.Settings.CloneUseMirror) GitHelper.AppendMirrorArgs(args, mirror);
            args.Add("clone");
            args.Add("--progress");
            // 子模块并行拉取（git 2.28+）；无子模块的仓库不会有副作用
            args.Add("--recurse-submodules");
            args.Add("--jobs");
            args.Add("4");
            if (_tShallow.On) { args.Add("--depth"); args.Add("1"); }
            if (_tPartial.On) { args.Add("--filter"); args.Add("blob:none"); }
            args.Add(url);
            args.Add(target);

            _btnClone.Enabled = false;
            _log.Clear();
            LogLine("$ git " + string.Join(" ", args.ToArray()));
            Stopwatch sw = Stopwatch.StartNew();
            GitHelper.RunResult r = await GitHelper.RunAsync(git, args, baseDir, LogLine, CancellationToken.None);
            sw.Stop();
            _btnClone.Enabled = true;
            if (r.Ok)
            {
                LogLine("克隆完成，用时 " + Util.HumanTime(sw.Elapsed.TotalSeconds));
                LogLine("目录：" + target);
                if (MessageBox.Show(this, "克隆完成，是否打开目录？", "完成",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    Util.OpenFolder(target);
            }
            else
            {
                LogLine("克隆失败（退出码 " + r.ExitCode + "）");
                if (!_main.Settings.CloneUseMirror) LogLine("可切回「镜像加速」后重试");
            }
            LoadGitInfo();
        }
    }
}
