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
            _card.Location = new Point(32, 92);
            _card.Height = 206;
            _card.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.FillRound(e.Graphics, new Rectangle(0, 0, _card.Width - 1, _card.Height - 1), 10, Theme.Card);
                Theme.DrawRound(e.Graphics, new Rectangle(0, 0, _card.Width - 1, _card.Height - 1), 10, Theme.Border, 1);
            };
            Controls.Add(_card);

            _card.Controls.Add(Lbl("仓库地址", 20, 14, Theme.TextDim, 8.5f));
            _url = new FlatTextBox();
            _url.Placeholder = "https://github.com/owner/repo   或   owner/repo";
            _url.Location = new Point(20, 34);
            _url.Height = 38;
            _card.Controls.Add(_url);

            _btnClone = new FlatButton();
            _btnClone.Text = "开始克隆";
            _btnClone.Primary = true;
            _btnClone.Width = 118;
            _btnClone.Height = 38;
            _btnClone.Location = new Point(20, 34);
            _btnClone.Click += delegate { DoClone(); };
            _card.Controls.Add(_btnClone);

            _card.Controls.Add(Lbl("克隆到", 20, 86, Theme.TextDim, 8.5f));
            _dir = new FlatTextBox();
            _dir.Location = new Point(20, 106);
            _dir.Height = 34;
            _dir.Font = Theme.F(9f);
            _card.Controls.Add(_dir);

            _btnBrowse = new FlatButton();
            _btnBrowse.Text = "浏览";
            _btnBrowse.Width = 64;
            _btnBrowse.Height = 34;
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
            _btnOpenRepo.Width = 96;
            _btnOpenRepo.Height = 34;
            _card.Controls.Add(_btnOpenRepo);
            _btnOpenRepo.Click += delegate
            {
                string u = GitHelper.NormalizeRepoUrl(_url.Text);
                if (u.Length > 0) Util.OpenUrl(u);
            };

            // 选项行（状态从设置里恢复，切换后立刻存盘）
            _tMirror = AddOpt("镜像加速", "关闭则直连 GitHub", 20, 158);
            _tMirror.On = _main.Settings.CloneUseMirror;
            _tShallow = AddOpt("浅克隆", "只取最新提交，最快", 300, 158);
            _tShallow.On = _main.Settings.CloneShallow;
            _tPartial = AddOpt("按需下载", "blob:none，超大仓库用", 560, 158);
            _tPartial.On = _main.Settings.ClonePartial;

            _tMirror.Changed += delegate { _main.Settings.CloneUseMirror = _tMirror.On; SettingsStore.Save(_main.Settings); };
            _tShallow.Changed += delegate { _main.Settings.CloneShallow = _tShallow.On; SettingsStore.Save(_main.Settings); };
            _tPartial.Changed += delegate { _main.Settings.ClonePartial = _tPartial.On; SettingsStore.Save(_main.Settings); };

            _lblGit = new Label();
            _lblGit.AutoSize = false;
            _lblGit.Font = Theme.F(8.5f);
            _lblGit.ForeColor = Theme.TextFaint;
            _lblGit.Location = new Point(32, 312);
            _lblGit.Size = new Size(600, 20);
            Controls.Add(_lblGit);

            _log = new RichTextBox();
            _log.BackColor = ColorTranslator.FromHtml("#0A0C10");
            _log.ForeColor = ColorTranslator.FromHtml("#C9D1D9");
            _log.Font = new Font("Consolas", 8.5f);
            _log.BorderStyle = BorderStyle.None;
            _log.ReadOnly = true;
            _log.ScrollBars = RichTextBoxScrollBars.Vertical;
            _log.Location = new Point(32, 340);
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
            t.Location = new Point(x, y);
            _card.Controls.Add(t);
            _card.Controls.Add(Lbl(title, x + 56, y + 1, Theme.Text, 9.5f));
            _card.Controls.Add(Lbl(sub, x + 56, y + 20, Theme.TextFaint, 8f));
            return t;
        }

        Label Lbl(string text, int x, int y, Color c, float size)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = c;
            l.Font = Theme.F(size);
            l.AutoSize = true;
            l.Location = new Point(x, y);
            return l;
        }

        void DoLayout()
        {
            if (_log == null) return;
            _card.Width = Width - 64;
            _btnClone.Left = _card.Width - 138;
            _url.Width = _card.Width - 138 - 20 - 16;
            _dir.Width = _card.Width - 20 - 64 - 96 - 32;
            _btnBrowse.Left = _card.Width - 64 - 96 - 24;
            _btnBrowse.Top = 106;
            _btnOpenRepo.Left = _card.Width - 96 - 16;
            _btnOpenRepo.Top = 106;
            _log.Location = new Point(32, 340);
            _log.Size = new Size(Width - 64, Height - 340 - 18);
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
            MirrorDef mirror = _main.Settings.Mirrors.Find(delegate (MirrorDef m) { return m.Enabled; });

            if (Directory.Exists(target))
            {
                DialogResult dr = MessageBox.Show(this, "目录已存在：\n" + target + "\n\n是否更新（git pull）？",
                    "目录已存在", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr == DialogResult.No) return;
                _btnClone.Enabled = false;
                List<string> pargs = new List<string>();
                if (_tMirror.On) GitHelper.AppendMirrorArgs(pargs, mirror);
                pargs.Add("-C"); pargs.Add(target);
                pargs.Add("pull"); pargs.Add("--progress");
                LogLine("$ git pull " + target);
                GitHelper.RunResult rr = await GitHelper.RunAsync(git, pargs, null, LogLine, CancellationToken.None);
                _btnClone.Enabled = true;
                LogLine(rr.Ok ? "✓ 更新完成" : "✗ 更新失败（退出码 " + rr.ExitCode + "）");
                return;
            }

            List<string> args = new List<string>();
            if (_tMirror.On) GitHelper.AppendMirrorArgs(args, mirror);
            args.Add("clone");
            args.Add("--progress");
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
                if (!_tMirror.On) LogLine("提示：可打开「镜像加速」再试");
            }
            LoadGitInfo();
        }
    }
}
