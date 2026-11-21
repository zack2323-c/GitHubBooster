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
        Label _lblGit;
        Panel _card;

        public PageClone(MainForm main)
        {
            _main = main;
            Title = "克隆仓库";
            Subtitle = "内置镜像加速的 git clone，自动挑选最快线路；大仓库可开启浅克隆";

            _card = new Panel();
            _card.BackColor = Theme.Card;
            _card.Location = new Point(Theme.S(36), Theme.S(ContentTop));
            _card.Height = Theme.S(284);
            _card.Paint += delegate (object s, PaintEventArgs e)
            {
                Rectangle r = new Rectangle(0, 0, _card.Width - 1, _card.Height - 1);
                Theme.FillRound(e.Graphics, r, Theme.S(12), Theme.Card);
                Theme.DrawRound(e.Graphics, r, Theme.S(12), Theme.Border, 1);
            };
            Controls.Add(_card);

            _card.Controls.Add(Lbl("仓库地址", 26, 22, Theme.TextDim, 9.5f, 200, 26));
            _url = new FlatTextBox();
            _url.Placeholder = "https://github.com/owner/repo   或   owner/repo";
            _url.Location = new Point(Theme.S(26), Theme.S(50));
            _url.Height = Theme.S(46);
            _card.Controls.Add(_url);

            _btnClone = new FlatButton();
            _btnClone.Text = "开始克隆";
            _btnClone.Primary = true;
            _btnClone.Width = Theme.S(146);
            _btnClone.Height = Theme.S(46);
            _btnClone.Location = new Point(0, Theme.S(50));
            _btnClone.Click += delegate { DoClone(); };
            _card.Controls.Add(_btnClone);

            _card.Controls.Add(Lbl("克隆到", 26, 114, Theme.TextDim, 9.5f, 200, 26));
            _dir = new FlatTextBox();
            _dir.Location = new Point(Theme.S(26), Theme.S(142));
            _dir.Height = Theme.S(46);
            _dir.Font = Theme.F(9.5f);
            _card.Controls.Add(_dir);

            _btnBrowse = new FlatButton();
            _btnBrowse.Text = "浏览";
            _btnBrowse.Width = Theme.S(108);
            _btnBrowse.Height = Theme.S(46);
            _btnBrowse.Location = new Point(0, Theme.S(142));
            _card.Controls.Add(_btnBrowse);
            _btnBrowse.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.SelectedPath = _dir.Text;
                    if (d.ShowDialog(this) == DialogResult.OK) { _dir.Text = d.SelectedPath; SaveClonePrefs(); }
                }
            };

            _btnOpenRepo = new FlatButton();
            _btnOpenRepo.Text = "在网页打开";
            _btnOpenRepo.Width = Theme.S(132);
            _btnOpenRepo.Height = Theme.S(46);
            _btnOpenRepo.Location = new Point(0, Theme.S(142));
            _card.Controls.Add(_btnOpenRepo);
            _btnOpenRepo.Click += delegate
            {
                string u = GitHelper.NormalizeRepoUrl(_url.Text);
                if (u.Length > 0) Util.OpenUrl(u);
            };

            // 本页独立的加速选项：克隆用「镜像加速」开关（关闭即直连 GitHub）。
            _tMirror = AddOpt("镜像加速", "关闭则直连 GitHub", 26, 212);
            _tMirror.On = _main.Settings.CloneUseMirror;
            _tMirror.Changed += delegate
            {
                _main.Settings.CloneUseMirror = _tMirror.On;
                SettingsStore.Save(_main.Settings);
                _main.OnLineModeChanged();
            };
            _tShallow = AddOpt("浅克隆", "只取最新提交，最快", 330, 212);
            _tShallow.On = _main.Settings.CloneShallow;
            _tPartial = AddOpt("按需下载", "blob:none，大仓用", 640, 212);
            _tPartial.On = _main.Settings.ClonePartial;

            _tShallow.Changed += delegate { _main.Settings.CloneShallow = _tShallow.On; SettingsStore.Save(_main.Settings); };
            _tPartial.Changed += delegate { _main.Settings.ClonePartial = _tPartial.On; SettingsStore.Save(_main.Settings); };

            _lblGit = new Label();
            _lblGit.AutoSize = false;
            _lblGit.Font = Theme.F(9.5f);
            _lblGit.ForeColor = Theme.TextFaint;
            _lblGit.Location = new Point(Theme.S(36), Theme.S(ContentTop + 296));
            _lblGit.Size = new Size(Theme.S(600), Theme.S(24));
            _lblGit.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(_lblGit);

            _log = new RichTextBox();
            _log.BackColor = ColorTranslator.FromHtml("#0A0C10");
            _log.ForeColor = ColorTranslator.FromHtml("#C9D1D9");
            _log.Font = new Font("Consolas", Theme.S(10f), FontStyle.Regular, GraphicsUnit.Pixel);
            _log.BorderStyle = BorderStyle.None;
            _log.ReadOnly = true;
            _log.ScrollBars = RichTextBoxScrollBars.Vertical;
            _log.Location = new Point(Theme.S(36), Theme.S(ContentTop + 330));
            _log.DetectUrls = false;
            Controls.Add(_log);

            Resize += delegate { DoLayout(); };
            DoLayout();
            _url.Text = _main.Settings.LastCloneUrl;
            _dir.Text = string.IsNullOrEmpty(_main.Settings.CloneDir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "GitHub")
                : _main.Settings.CloneDir;
            _dir.EnterKey += delegate { SaveClonePrefs(); };
            _url.EnterKey += delegate { DoClone(); };
            LoadGitInfo();
        }

        void SaveClonePrefs()
        {
            _main.Settings.CloneDir = _dir.Text.Trim();
            _main.Settings.LastCloneUrl = _url.Text.Trim();
            SettingsStore.Save(_main.Settings);
        }

        Toggle AddOpt(string title, string sub, int x, int y)
        {
            Toggle t = new Toggle();
            t.Size = Theme.S(50, 28);
            t.Location = new Point(Theme.S(x), Theme.S(y));
            _card.Controls.Add(t);
            Label lt = Lbl(title, x + 64, y - 2, Theme.Text, 10f, 240, 24);
            Label ls = Lbl(sub, x + 64, y + 24, Theme.TextFaint, 9f, 240, 22);
            _card.Controls.Add(lt);
            _card.Controls.Add(ls);
            t.Tag = new Label[] { lt, ls };
            return t;
        }

        Label Lbl(string text, int x, int y, Color c, float size, int w, int h)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = c;
            l.Font = Theme.F(size);
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Location = new Point(Theme.S(x), Theme.S(y));
            l.Size = Theme.S(w, h);
            return l;
        }

        void DoLayout()
        {
            if (_log == null) return;
            _card.Width = Width - Theme.S(72);
            _btnClone.Left = _card.Width - Theme.S(26) - _btnClone.Width;
            _url.Width = _btnClone.Left - Theme.S(26) - Theme.S(14);
            _btnOpenRepo.Left = _card.Width - Theme.S(26) - _btnOpenRepo.Width;
            _btnBrowse.Left = _btnOpenRepo.Left - Theme.S(12) - _btnBrowse.Width;
            _dir.Width = _btnBrowse.Left - Theme.S(26) - Theme.S(14);

            // 三个开关原来固定在 26 / 330 / 640，窗口缩到 1080 后
            // 最后一个「按需下载」的标签被卡片右边缘裁掉。
            // 改成按卡片宽度三等分，标签宽度也跟着列宽走。
            int colW = Math.Max(Theme.S(150), (_card.Width - Theme.S(52)) / 3);
            PlaceOpt(_tMirror, Theme.S(26), colW);
            PlaceOpt(_tShallow, Theme.S(26) + colW, colW);
            PlaceOpt(_tPartial, Theme.S(26) + colW * 2, colW);

            _lblGit.Location = new Point(Theme.S(36), _card.Bottom + Theme.S(12));
            _log.Location = new Point(Theme.S(36), _card.Bottom + Theme.S(48));
            _log.Size = new Size(Width - Theme.S(72),
                Math.Max(Theme.S(80), Height - _card.Bottom - Theme.S(48) - Theme.S(26)));
        }

        void PlaceOpt(Toggle t, int x, int colW)
        {
            if (t == null) return;
            t.Left = x;
            Label[] ls = t.Tag as Label[];
            if (ls == null || ls.Length < 2) return;
            int lx = x + Theme.S(64);
            int lw = Math.Max(Theme.S(100), colW - Theme.S(64));
            foreach (Label l in ls) { l.Left = lx; l.Width = lw; }
        }

        void LoadGitInfo()
        {
            string git = GitHelper.FindGit();
            if (git == null)
            {
                _lblGit.Text = "⚠ 未检测到 Git，请安装 Git for Windows（或把 MinGit 放进工具的 工具\\MinGit 目录）";
                _lblGit.ForeColor = Theme.Red;
            }
            else
            {
                string v = GitHelper.Version();
                _lblGit.Text = "✓ " + (v ?? "git") + "    " + git;
                _lblGit.ForeColor = Theme.Green;
            }
        }

        void LogLine(string s)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) { BeginInvoke(new Action<string>(LogLine), s); return; }
                _log.SelectionColor = s.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ? Theme.Red
                                    : s.IndexOf("warning", StringComparison.OrdinalIgnoreCase) >= 0 ? Theme.Yellow
                                    : ColorTranslator.FromHtml("#C9D1D9");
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
                LogLine(rr.Ok ? "✓ 更新完成" : "✗ 更新失败（退出码 " + rr.ExitCode + "）");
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
                LogLine("✓ 克隆完成，用时 " + Util.HumanTime(sw.Elapsed.TotalSeconds));
                LogLine("  目录：" + target);
                if (MessageBox.Show(this, "克隆完成，是否打开目录？", "完成",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    Util.OpenFolder(target);
            }
            else
            {
                LogLine("✗ 克隆失败（退出码 " + r.ExitCode + "）");
                if (!_main.Settings.CloneUseMirror) LogLine("提示：可切换为「镜像加速」再试");
            }
            LoadGitInfo();
        }
    }
}
