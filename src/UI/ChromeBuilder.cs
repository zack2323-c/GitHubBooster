using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// 界面骨架：侧栏（品牌 / 导航 / 运行状态）、标题栏、内容区。
    /// 全部尺寸取自 Theme 的 4px 栅格，这里不再出现散数。
    /// </summary>
    internal static class ChromeBuilder
    {
        public const int SideWidth = 236;
        public const int CaptionH = 40;

        public static Panel BuildSidebar(MainForm main, Action<int> showPage)
        {
            Panel side = new Panel();
            side.BackColor = Theme.Sidebar;
            side.Dock = DockStyle.Left;
            side.Width = Theme.S(SideWidth);
            main.SetSide(side);
            main.Controls.Add(side);

            // ---------------- 品牌 ----------------
            Panel brand = new Panel();
            brand.BackColor = Theme.Sidebar;
            brand.Paint += delegate (object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                Icons.Brand(g, Theme.R(20, 24, 36, 36));

                Ui.Text(g, "GitHub 加速器", Theme.R(64, 23, SideWidth - 76, 22), Theme.Text, UiRole.Body,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                Ui.Text(g, "下载 · 克隆 · 网页加速", Theme.R(64, 45, SideWidth - 76, 16), Theme.TextMute, UiRole.Caption);
            };
            side.Controls.Add(brand);

            // ---------------- 底部运行状态 ----------------
            Panel bottom = new Panel();
            bottom.BackColor = Theme.Sidebar;
            bottom.Paint += delegate (object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Theme.Hair(g, Theme.S(20), 0, bottom.Width - Theme.S(20));

                Color dot = main.StatusProxyRunning ? Theme.Ok : Theme.TextMute;
                Ui.Dot(g, Theme.S(26), Theme.S(22), dot, Theme.S(6));
                Ui.Text(g, "代理", Theme.R(36, 12, 44, 20), Theme.TextMute, UiRole.Caption);
                Ui.Text(g, main.StatusProxyText, Theme.R(84, 12, SideWidth - 96, 20),
                    main.StatusProxyRunning ? Theme.TextDim : Theme.TextMute, UiRole.MonoSmall);

                Ui.Text(g, main.StatusFlowText, Theme.R(20, 38, SideWidth - 36, 18), Theme.TextMute, UiRole.MonoSmall);
                Ui.Text(g, main.StatusMirrorText, Theme.R(20, 58, SideWidth - 36, 18), Theme.TextMute, UiRole.MonoSmall);
            };
            side.Controls.Add(bottom);

            // ---------------- 导航 ----------------
            // 与参考版一致：品牌区下面直接是菜单，不再加「工作区」小标题（少一层噪音）
            Panel nav = new Panel();
            nav.BackColor = Theme.Sidebar;
            side.Controls.Add(nav);

            NavItem navDownload = main.CreateNavEx("下载", "", 1);
            NavItem navClone = main.CreateNavEx("克隆仓库", "", 2);
            NavItem navAccel = main.CreateNavEx("网页加速", "", 3);
            NavItem navIp = main.CreateNavEx("IP 优选", "", 5);
            NavItem navSettings = main.CreateNavEx("设置", "", 4);
            NavItem navAbout = main.CreateNavEx("关于", "", 6);
            main.SetNavs(navDownload, navClone, navAccel, navSettings, navIp, navAbout);

            // 顺序照原版菜单：下载 / 克隆仓库 / 网页加速 / 设置 / IP 优选 / 关于
            NavItem[] items = new NavItem[] { navDownload, navClone, navAccel, navSettings, navIp, navAbout };
            foreach (NavItem it in items) { it.Dock = DockStyle.None; nav.Controls.Add(it); }

            navDownload.Click += delegate { showPage(0); };
            navClone.Click += delegate { showPage(1); };
            navAccel.Click += delegate { showPage(2); };
            navIp.Click += delegate { showPage(4); };
            navSettings.Click += delegate { showPage(3); };
            navAbout.Click += delegate { showPage(5); };

            nav.Resize += delegate
            {
                int y = Theme.S(8);
                foreach (NavItem it in items)
                {
                    it.Location = new Point(Theme.S(12), y);
                    it.Width = nav.ClientSize.Width - Theme.S(24);
                    it.Height = Theme.S(38);
                    y += Theme.S(40);
                }
            };

            // 三段用手工布局，不依赖 Dock 顺序：品牌 88 / 导航自适应 / 状态 96
            side.Resize += delegate
            {
                int w = side.ClientSize.Width;
                int h = side.ClientSize.Height;
                brand.Bounds = new Rectangle(0, 0, w, Theme.S(88));
                bottom.Bounds = new Rectangle(0, Math.Max(Theme.S(88), h - Theme.S(96)), w, Theme.S(96));
                nav.Bounds = new Rectangle(0, Theme.S(88), w,
                    Math.Max(0, h - Theme.S(88) - Theme.S(96)));
                nav.PerformLayout();
                side.Invalidate(true);
            };

            return side;
        }

        public static Panel BuildCaption(MainForm main, MouseEventHandler drag)
        {
            Panel cap = new Panel();
            cap.Height = Theme.S(CaptionH);
            cap.Dock = DockStyle.Top;
            cap.BackColor = Theme.Sidebar;
            main.Controls.Add(cap);

            CaptionButton btnClose = new CaptionButton();
            btnClose.ButtonKind = CaptionButton.Kind.Close;
            CaptionButton btnMin = new CaptionButton();
            btnMin.ButtonKind = CaptionButton.Kind.Minimize;
            btnClose.Dock = DockStyle.Right;
            btnMin.Dock = DockStyle.Right;
            btnClose.Click += delegate { main.Close(); };
            btnMin.Click += delegate { main.WindowState = FormWindowState.Minimized; };
            cap.Controls.Add(btnMin);
            cap.Controls.Add(btnClose);

            cap.MouseDown += drag;
            cap.Paint += delegate (object s, PaintEventArgs e)
            {
                // 左侧与侧栏同色，右侧内容区稍微提亮，形成一条不靠描边的分界
                int sx = Theme.S(SideWidth);
                Graphics g = e.Graphics;
                using (SolidBrush b = new SolidBrush(Theme.Bg))
                    g.FillRectangle(b, sx, 0, cap.Width - sx, cap.Height);

                // 窗口名回到标题栏（参考版就是一条灰字，不放图标，避免和下面品牌区重复）
                Ui.Text(g, "GitHub 加速器", Theme.R(20, 0, SideWidth - 32, CaptionH), Theme.TextMute, UiRole.Small);
            };
            return cap;
        }

        public static Panel BuildContent(MainForm main)
        {
            Panel content = new Panel();
            content.Dock = DockStyle.Fill;
            content.BackColor = Theme.Bg;
            main.Controls.Add(content);
            content.BringToFront();
            return content;
        }

        public static void BuildPages(MainForm main, Panel content)
        {
            PageDownload pDownload = new PageDownload(main);
            PageClone pClone = new PageClone(main);
            PageAccel pAccel = new PageAccel(main);
            PageSettings pSettings = new PageSettings(main);
            PageIp pIp = new PageIp(main);
            PageAbout pAbout = new PageAbout(main);
            main.SetPages(pDownload, pClone, pAccel, pSettings, pIp, pAbout);

            content.Controls.Add(pIp);
            content.Controls.Add(pAbout);
            content.Controls.Add(pSettings);
            content.Controls.Add(pAccel);
            content.Controls.Add(pClone);
            content.Controls.Add(pDownload);
        }
    }
}
