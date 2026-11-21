using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

namespace GhBooster
{
    public sealed class PageAbout : PageBase
    {
        readonly MainForm _main;
        Panel _card;
        Panel _info;
        FlatButton _logBtn, _dataBtn, _elevateBtn;

        public static readonly string Version =
            typeof(PageAbout).Assembly.GetName().Version.ToString(3);
        public const string BuildDate = "2026-11-20";

        /// <summary>关于页“版本/构建日期”和简介保持 3.1.4 的字号，不跟随全局字体放大。</summary>
        const float FixedTextScale = 0.70f;

        public PageAbout(MainForm main)
        {
            _main = main;
            Title = "关于";
            Subtitle = "版本信息与运行环境";

            _card = new Panel();
            _card.BackColor = Theme.Card;
            _card.Location = new Point(Theme.S(36), Theme.S(ContentTop));
            _card.Height = Theme.S(160);
            _card.Paint += delegate (object s, PaintEventArgs e)
            {
                Rectangle r = new Rectangle(0, 0, _card.Width - 1, _card.Height - 1);
                Theme.FillRound(e.Graphics, r, Theme.S(12), Theme.Card);
                Theme.DrawRound(e.Graphics, r, Theme.S(12), Theme.Border, 1);
            };
            Controls.Add(_card);

            Panel logoBox = new Panel();
            logoBox.Location = new Point(Theme.S(28), Theme.S(28));
            logoBox.Size = Theme.S(84, 84);
            logoBox.BackColor = Theme.Card;
            logoBox.Paint += delegate (object s, PaintEventArgs e)
            {
                Image img = IconFactory.Logo();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                if (img != null)
                    e.Graphics.DrawImage(img, new Rectangle(0, 0, logoBox.Width, logoBox.Height));
            };
            _card.Controls.Add(logoBox);

            Label name = new Label();
            name.Text = "GitHub 加速器";
            name.Font = Theme.F(16f, FontStyle.Bold);
            name.ForeColor = Theme.Text;
            name.AutoSize = false;
            name.TextAlign = ContentAlignment.MiddleLeft;
            name.Location = new Point(Theme.S(132), Theme.S(30));
            name.Size = Theme.S(400, 34);
            _card.Controls.Add(name);

            Label ver = new Label();
            ver.Text = "版本 " + Version + "    构建于 " + BuildDate;
            ver.Font = Theme.F(9.5f, FontStyle.Regular, FixedTextScale);
            ver.ForeColor = Theme.TextDim;
            ver.AutoSize = false;
            ver.TextAlign = ContentAlignment.MiddleLeft;
            ver.Location = new Point(Theme.S(132), Theme.S(66));
            ver.Size = Theme.S(500, 24);
            _card.Controls.Add(ver);

            Label desc = new Label();
            desc.Text = "独立的 Windows 桌面工具，把 GitHub 的下载、克隆、网页访问都放到浏览器外面做：\r\n" +
                        "多镜像并发 · 镜像加速 clone · 本地智能代理";
            desc.Font = Theme.F(9.5f, FontStyle.Regular, FixedTextScale);
            desc.ForeColor = Theme.TextFaint;
            desc.AutoSize = false;
            desc.Location = new Point(Theme.S(132), Theme.S(96));
            desc.Size = Theme.S(640, 52);
            _card.Controls.Add(desc);

            _info = new Panel();
            _info.BackColor = Theme.Card;
            _info.Location = new Point(Theme.S(36), Theme.S(ContentTop + 176));
            _info.Paint += delegate (object s, PaintEventArgs e)
            {
                Rectangle r = new Rectangle(0, 0, _info.Width - 1, _info.Height - 1);
                Theme.FillRound(e.Graphics, r, Theme.S(12), Theme.Card);
                Theme.DrawRound(e.Graphics, r, Theme.S(12), Theme.Border, 1);
                using (Pen pen = new Pen(ColorTranslator.FromHtml("#21262D")))
                    e.Graphics.DrawLine(pen, Theme.S(26), Theme.S(58), _info.Width - Theme.S(26), Theme.S(58));
            };
            Controls.Add(_info);

            Label t2 = new Label();
            t2.Text = "运行环境";
            t2.Font = Theme.F(13f, FontStyle.Bold);
            t2.ForeColor = Theme.Text;
            t2.AutoSize = false;
            t2.TextAlign = ContentAlignment.MiddleLeft;
            t2.Location = new Point(Theme.S(26), Theme.S(16));
            t2.Size = Theme.S(300, 32);
            _info.Controls.Add(t2);

            _logBtn = new FlatButton();
            _logBtn.Text = "打开日志";
            _logBtn.Width = Theme.S(120);
            _logBtn.Height = Theme.S(36);
            _logBtn.Location = new Point(Theme.S(26), Theme.S(72));
            _logBtn.Click += delegate { OpenLogAction(this); };
            _info.Controls.Add(_logBtn);

            _dataBtn = new FlatButton();
            _dataBtn.Text = "数据目录";
            _dataBtn.Width = Theme.S(120);
            _dataBtn.Height = Theme.S(36);
            _dataBtn.Location = new Point(Theme.S(158), Theme.S(72));
            _dataBtn.Click += delegate { OpenDataAction(this); };
            _info.Controls.Add(_dataBtn);

            _elevateBtn = new FlatButton();
            _elevateBtn.Text = "以管理员重启";
            _elevateBtn.Width = Theme.S(140);
            _elevateBtn.Height = Theme.S(36);
            _elevateBtn.Location = new Point(Theme.S(290), Theme.S(72));
            _elevateBtn.Visible = !IsAdmin();
            _elevateBtn.Click += delegate { RestartAsAdmin(); };
            _info.Controls.Add(_elevateBtn);

            Resize += delegate { DoLayout(); };
            DoLayout();
        }

        /// <summary>
        /// 以管理员身份重新启动（UAC 提权）。
        /// </summary>
        public static void RestartAsAdmin()
        {
            try
            {
                Util.Log("请求以管理员重启：" + Application.ExecutablePath);
                System.Diagnostics.ProcessStartInfo psi =
                    new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, "--restart");
                    psi.UseShellExecute = true;
                psi.Verb = "runas";
                System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi);
                Util.Log("提权进程已启动" + (p != null ? " pid=" + p.Id : ""));
                Application.Exit();
            }
            catch (Exception ex)
            {
                Util.Log("提权启动失败（已静默忽略）: " + ex.Message);
            }
        }

        public static bool IsAdmin()
        {
            try
            {
                System.Security.Principal.WindowsIdentity id =
                    System.Security.Principal.WindowsIdentity.GetCurrent();
                System.Security.Principal.WindowsPrincipal p =
                    new System.Security.Principal.WindowsPrincipal(id);
                return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static void OpenLogAction(IWin32Window owner)
        {
            string p = Util.LogFile;
            try { if (!System.IO.File.Exists(p)) System.IO.File.WriteAllText(p, ""); } catch { }

            if (!Util.IsAdmin())
            {
                try { Clipboard.SetText(p); } catch { }
                MessageBox.Show(owner,
                    "打开日志需要管理员权限。\r\n\r\n" +
                    "请关闭软件，右键 GitHubBooster.exe →「以管理员身份运行」，再点这个按钮。\r\n\r\n" +
                    "日志路径（已复制到剪贴板）：\r\n" + p,
                    "需要管理员权限", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (!Util.OpenFile(p))
                MessageBox.Show(owner, "系统拒绝打开文件。\r\n\r\n路径：\r\n" + p,
                    "打开失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public static void OpenDataAction(IWin32Window owner)
        {
            string p = Util.DataDir;
            try { if (!System.IO.Directory.Exists(p)) System.IO.Directory.CreateDirectory(p); } catch { }

            if (!Util.IsAdmin())
            {
                try { Clipboard.SetText(p); } catch { }
                MessageBox.Show(owner,
                    "打开数据目录需要管理员权限。\r\n\r\n" +
                    "请关闭软件，右键 GitHubBooster.exe →「以管理员身份运行」，再点这个按钮。\r\n\r\n" +
                    "目录路径（已复制到剪贴板）：\r\n" + p,
                    "需要管理员权限", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (!Util.OpenFolder(p))
                MessageBox.Show(owner, "系统拒绝打开文件夹。\r\n\r\n路径：\r\n" + p,
                    "打开失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void DoLayout()
        {
            if (_card == null) return;
            _card.Width = Width - Theme.S(72);
            _info.Width = Width - Theme.S(72);
            _info.Top = _card.Bottom + Theme.S(16);
            _info.Height = Math.Max(Theme.S(200),
                Math.Min(Theme.S(300), Height - _info.Top - Theme.S(26)));
            BuildEnvText();
        }

        Label _env;

        void BuildEnvText()
        {
            if (_env == null)
            {
                _env = new Label();
                _env.AutoSize = false;
                _env.Font = Theme.F(9.5f);
                _env.ForeColor = Theme.TextFaint;
                _env.BackColor = Theme.Card;
                _info.Controls.Add(_env);
            }
            _env.Location = new Point(Theme.S(26), Theme.S(126));
            _env.Size = new Size(Math.Max(Theme.S(200), _info.Width - Theme.S(52)),
                Math.Max(Theme.S(40), _info.Height - Theme.S(140)));

            string git = GitHelper.FindGit();
            string gitVer = GitHelper.Version();
            _env.Text =
                "配置目录  " + Util.DataDir + "\r\n" +
                "运行框架  .NET Framework " + System.Environment.Version + "\r\n" +
                "权限      " + (IsAdmin() ? "管理员" : "普通用户（部分机器的「打开日志 / 数据目录」需要管理员才能调用 shell）") + "\r\n" +
                "Git       " + (git == null ? "未检测到" : (gitVer + "\r\n          " + git)) + "\r\n" +
                "下载镜像  " + _main.Settings.Mirrors.Count + " 条（启用 " +
                _main.Settings.Mirrors.FindAll(delegate (MirrorDef m) { return m.Enabled; }).Count + " 条）\r\n" +
                "下载目录  " + _main.Settings.SaveDir + "\r\n" +
                "克隆目录  " + _main.Settings.CloneDir;
        }

        public void RefreshEnv() { BuildEnvText(); }

        static string FindGuide()
        {
            string[] tries =
            {
                System.IO.Path.Combine(Util.AppDir, @"docs\GUIDE.md"),
                System.IO.Path.Combine(Util.AppDir, "GUIDE.md"),
                System.IO.Path.Combine(Util.AppDir, @"..\docs\GUIDE.md")
            };
            foreach (string p in tries)
            {
                try { if (System.IO.File.Exists(p)) return System.IO.Path.GetFullPath(p); }
                catch { }
            }
            return null;
        }
    }
}
