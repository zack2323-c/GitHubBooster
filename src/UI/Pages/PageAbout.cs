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
        /// <summary>是否显示「以管理员重启」：布局按它算，不能读 Visible（父容器未显示时 Visible 恒为 false）</summary>
        bool _showElevate;

        public static readonly string Version =
            typeof(PageAbout).Assembly.GetName().Version.ToString(3);
        public const string BuildDate = "2026-12-11";

        readonly string[] _labels = { "版本", "运行框架", "权限", "Git", "镜像节点", "下载目录", "克隆目录", "配置文件" };
        string[] _values = new string[8];

        public PageAbout(MainForm main)
        {
            _main = main;
            Title = "关于";
            Subtitle = "版本、运行时与目录位置";

            _card = new Panel();
            _card.BackColor = Theme.Card;
            _card.Paint += delegate (object s, PaintEventArgs e) { PaintBrand(e.Graphics, _card.Width); };
            Controls.Add(_card);

            Panel logoBox = new Panel();
            logoBox.BackColor = Theme.Card;
            logoBox.Paint += delegate (object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Icons.Brand(e.Graphics, new Rectangle(0, 0, logoBox.Width, logoBox.Height));
            };
            _card.Controls.Add(logoBox);
            _logo = logoBox;

            _info = new Panel();
            _info.BackColor = Theme.Card;
            _info.Paint += delegate (object s, PaintEventArgs e) { PaintEnv(e.Graphics, _info.Width, _info.Height); };
            Controls.Add(_info);

            _logBtn = new FlatButton();
            _logBtn.Text = "打开日志";
            _logBtn.Click += delegate { OpenLogAction(this); };
            _info.Controls.Add(_logBtn);

            _dataBtn = new FlatButton();
            _dataBtn.Text = "数据目录";
            _dataBtn.Click += delegate { OpenDataAction(this); };
            _info.Controls.Add(_dataBtn);

            _elevateBtn = new FlatButton();
            _elevateBtn.Text = "以管理员重启";
            _elevateBtn.Ghost = true;
            _showElevate = !ElevationService.IsAdmin();
            _elevateBtn.Visible = _showElevate;
            _elevateBtn.Click += delegate { RestartAsAdmin(); };
            _info.Controls.Add(_elevateBtn);

            Resize += delegate { DoLayout(); };
            DoLayout();
            RefreshEnv();
        }

        Panel _logo;

        void PaintBrand(Graphics g, int w)
        {
            Theme.CardBox(g, new Rectangle(0, 0, w, _card.Height), Theme.S(10));
            Ui.Text(g, "GitHub 加速器", Theme.R(100, 24, 400, 26), Theme.Text, UiRole.H2);
            Ui.Text(g, "v" + Version + "  ·  构建 " + BuildDate, Theme.R(100, 50, 400, 18), Theme.TextMute, UiRole.MonoSmall);
            Ui.Text(g, "多镜像分片下载  ·  镜像克隆  ·  hosts IP 优选  ·  本地域名代理",
                Theme.R(100, 72, w - Theme.S(120), 18), Theme.TextDim, UiRole.Small);
        }

        void PaintEnv(Graphics g, int w, int h)
        {
            Theme.CardBox(g, new Rectangle(0, 0, w, h), Theme.S(10));
            Ui.Text(g, "运行环境", Theme.R(24, 18, 200, 24), Theme.Text, UiRole.H2);

            int y = Theme.S(56);
            int rowH = Theme.S(30);
            int labelW = Theme.S(92);
            int valueX = Theme.S(24 + 92 + 16);

            for (int i = 0; i < _labels.Length; i++)
            {
                if (i > 0) Theme.Hair(g, Theme.S(24), y, w - Theme.S(24));
                Ui.Text(g, _labels[i], new Rectangle(Theme.S(24), y, labelW, rowH), Theme.TextMute, UiRole.Small);
                Ui.Text(g, _values[i] ?? "", new Rectangle(valueX, y, w - valueX - Theme.S(24), rowH),
                    Theme.TextDim, UiRole.Mono);
                y += rowH;
            }
        }

        void DoLayout()
        {
            if (_card == null) return;
            int cw = Math.Max(Theme.S(320), Width - Theme.S(Theme.Gutter * 2));
            _card.Bounds = new Rectangle(Theme.S(Theme.Gutter), Theme.S(ContentTop), cw, Theme.S(112));
            _logo.Bounds = Theme.R(24, 28, 56, 56);

            int infoTop = _card.Bottom + Theme.S(Theme.Gap);
            int h = Theme.S(56 + _labels.Length * 30 + 28);
            int max = Math.Max(Theme.S(160), Height - infoTop - Theme.S(Theme.CardPad));
            _info.Bounds = new Rectangle(Theme.S(Theme.Gutter), infoTop, cw, Math.Min(h, max));

            int right = cw - Theme.S(Theme.CardPad);
            int by = Theme.S(16);
            // 视觉顺序（左 → 右）：以管理员重启 · 打开日志 · 数据目录
            // 从右端反向排：最后一枚贴齐卡片内边距，其余按 8 栅格往左串；
            // 标题行右对齐只看得到的那几枚，隐藏的提权按钮不占位、不留空洞。
            FlatButton[] row = _showElevate
                ? new[] { _elevateBtn, _logBtn, _dataBtn }
                : new[] { _logBtn, _dataBtn };
            int x = right;
            for (int i = row.Length - 1; i >= 0; i--)
            {
                FlatButton b = row[i];
                b.Width = GhostW(b.Text);
                b.Height = Theme.S(30);
                b.Location = new Point(x - b.Width, by);
                x = b.Left - Theme.S(Theme.Tight);
            }
        }

        static int GhostW(string s)
        {
            return Ui.Measure(s ?? "", UiRole.Body) + Theme.S(12);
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

        public static void OpenLogAction(IWin32Window owner)
        {
            string p = Util.LogFile;
            try { if (!System.IO.File.Exists(p)) System.IO.File.WriteAllText(p, ""); } catch { }

            if (!ElevationService.IsAdmin())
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

            if (!ElevationService.IsAdmin())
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

        /// <summary>读注册表得到实际安装的 .NET Framework 版本（Environment.Version 只给 4.0.30319 这一层）。</summary>
        static string FrameworkName()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
                {
                    object o = k == null ? null : k.GetValue("Release");
                    if (o != null)
                    {
                        int r = Convert.ToInt32(o);
                        if (r >= 533320) return ".NET Framework 4.8.1";
                        if (r >= 528040) return ".NET Framework 4.8";
                        if (r >= 461808) return ".NET Framework 4.7.2";
                        if (r >= 460798) return ".NET Framework 4.7";
                        if (r > 0) return ".NET Framework 4.x";
                    }
                }
            }
            catch { }
            return ".NET Framework";
        }

        static string ShortGit(string v)
        {
            if (string.IsNullOrEmpty(v)) return "git";
            System.Text.RegularExpressions.Match m =
                System.Text.RegularExpressions.Regex.Match(v, @"\d+\.\d+\.\d+");
            return m.Success ? "git " + m.Value : v;
        }

        public void RefreshEnv()
        {
            string git = GitHelper.FindGit();
            string gitVer = GitHelper.Version();
            int total = 0, enabled = 0;
            foreach (MirrorDef m in _main.Settings.Mirrors)
            {
                total++;
                if (m.Enabled) enabled++;
            }

            _values[0] = "v" + Version + " (" + BuildDate + ")";
            _values[1] = FrameworkName() + " · " + System.Environment.Version;
            _values[2] = ElevationService.IsAdmin() ? "管理员" : "普通用户";
            _values[3] = git == null ? "未检测到" : (ShortGit(gitVer) + " · " + git);
            _values[4] = total + " 个 · 启用 " + enabled;
            _values[5] = _main.Settings.SaveDir;
            _values[6] = _main.Settings.CloneDir;
            _values[7] = Util.DataDir;
            if (_info != null) _info.Invalidate();
        }
    }
}

