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
        FlatButton _logBtn, _dataBtn;

        public const string Version = "2.6.7";
        public const string BuildDate = "2026-11-18";

        public PageAbout(MainForm main)
        {
            _main = main;
            Title = "关于";
            Subtitle = "版本信息与运行环境";

            _card = new Panel();
            _card.BackColor = Theme.Card;
            _card.Location = new Point(32, 92);
            _card.Height = 168;
            _card.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.FillRound(e.Graphics, new Rectangle(0, 0, _card.Width - 1, _card.Height - 1), 10, Theme.Card);
                Theme.DrawRound(e.Graphics, new Rectangle(0, 0, _card.Width - 1, _card.Height - 1), 10, Theme.Border, 1);
            };
            Controls.Add(_card);

            Panel logoBox = new Panel();
            logoBox.Location = new Point(24, 24);
            logoBox.Size = new Size(72, 72);
            logoBox.BackColor = Theme.Card;
            logoBox.Paint += delegate (object s, PaintEventArgs e)
            {
                Image img = IconFactory.Logo();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                if (img != null) e.Graphics.DrawImage(img, new Rectangle(0, 0, 72, 72));
            };
            _card.Controls.Add(logoBox);

            Label name = new Label();
            name.Text = "GitHub 加速器";
            name.Font = Theme.F(15f, FontStyle.Bold);
            name.ForeColor = Theme.Text;
            name.AutoSize = true;
            name.Location = new Point(112, 26);
            _card.Controls.Add(name);

            Label ver = new Label();
            ver.Text = "版本 " + Version + "    构建于 " + BuildDate;
            ver.Font = Theme.F(9f);
            ver.ForeColor = Theme.TextDim;
            ver.AutoSize = true;
            ver.Location = new Point(114, 56);
            _card.Controls.Add(ver);

            Label desc = new Label();
            desc.Text = "独立的 Windows 桌面工具，把 GitHub 的下载、克隆、网页访问\r\n都放到浏览器外面做：多镜像并发 · 镜像加速 clone · 本地智能代理";
            desc.Font = Theme.F(9f);
            desc.ForeColor = Theme.TextFaint;
            desc.AutoSize = true;
            desc.MaximumSize = new Size(720, 0);
            desc.Location = new Point(114, 80);
            _card.Controls.Add(desc);

            _info = new Panel();
            _info.BackColor = Theme.Card;
            _info.Location = new Point(32, 276);
            Controls.Add(_info);

            Label t2 = new Label();
            t2.Text = "运行环境";
            t2.Font = Theme.F(10.5f, FontStyle.Bold);
            t2.ForeColor = Theme.Text;
            t2.AutoSize = true;
            t2.Location = new Point(24, 14);
            _info.Controls.Add(t2);

            _logBtn = new FlatButton();
            _logBtn.Text = "打开日志";
            _logBtn.Width = 96;
            _logBtn.Height = 30;
            _logBtn.Location = new Point(24, 46);
            _logBtn.Click += delegate { OpenLogAction(this); };
            _info.Controls.Add(_logBtn);

            _dataBtn = new FlatButton();
            _dataBtn.Text = "数据目录";
            _dataBtn.Width = 96;
            _dataBtn.Height = 30;
            _dataBtn.Location = new Point(152, 46);
            _dataBtn.Click += delegate { OpenDataAction(this); };
            _info.Controls.Add(_dataBtn);

            // 非管理员时提供一键提权重启（打开日志 / 数据目录需要管理员）
            _elevateBtn = new FlatButton();
            _elevateBtn.Text = "以管理员重启";
            _elevateBtn.Width = 108;
            _elevateBtn.Height = 30;
            _elevateBtn.Location = new Point(268, 46);
            _elevateBtn.Visible = !IsAdmin();
            _elevateBtn.Click += delegate { RestartAsAdmin(); };
            _info.Controls.Add(_elevateBtn);

            Resize += delegate { DoLayout(); };
            DoLayout();
        }

        FlatButton _elevateBtn;

        /// <summary>
        /// 以管理员身份重新启动（UAC 提权）。
        /// 新进程带 --restart：旧进程还没退完时不会被单实例锁挡回去。
        /// 提权失败（比如用户在 UAC 点了"否"）静默记录，不弹窗。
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

        /// <summary>
        /// 打开日志。非管理员直接提示，不去尝试调用系统程序。
        /// （这台机器上普通权限进程创建子进程会被系统拒绝，试也白试，还会弹系统错误框。）
        /// </summary>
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

        /// <summary>打开数据目录。非管理员直接提示。</summary>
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
            _card.Width = Width - 64;
            _info.Width = Width - 64;
            _info.Height = Math.Max(120, Height - 276 - 20);
            BuildEnvText();
        }

        Label _env;

        void BuildEnvText()
        {
            if (_env == null)
            {
                _env = new Label();
                _env.AutoSize = false;
                _env.Font = Theme.F(8.5f);
                _env.ForeColor = Theme.TextFaint;
                _env.Location = new Point(24, 88);
                _env.BackColor = Theme.Card;
                _info.Controls.Add(_env);
            }
            _env.Size = new Size(Math.Max(200, _info.Width - 48), Math.Max(40, _info.Height - 100));

            string git = GitHelper.FindGit();
            string gitVer = GitHelper.Version();
            _env.Text =
                "配置目录  " + Util.DataDir + "\r\n" +
                "运行框架  " + System.Environment.Version + " / .NET Framework 4.\r\n" +
                "权限      " + (IsAdmin() ? "管理员" : "普通用户（部分机器的「打开日志 / 数据目录」需要管理员才能调用 shell）") + "\r\n" +
                "Git       " + (git == null ? "未检测到" : (gitVer + "   " + git)) + "\r\n" +
                "下载镜像  " + _main.Settings.Mirrors.Count + " 条（启用 " +
                _main.Settings.Mirrors.FindAll(delegate (MirrorDef m) { return m.Enabled; }).Count + " 条）\r\n" +
                "下载目录  " + _main.Settings.SaveDir + "\r\n" +
                "克隆目录  " + _main.Settings.CloneDir;
        }

        public void RefreshEnv() { BuildEnvText(); }

        /// <summary>按顺序找用户指南：便携版 docs\GUIDE.md，或者程序同目录的 GUIDE.md</summary>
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
