using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>P3-6：界面骨架构建（侧栏/标题栏/内容区/Toast）——从 MainForm 构造迁出。</summary>
    internal static class ChromeBuilder
    {
        public static Panel BuildSidebar(MainForm main, Action<int> showPage)
        {
            Panel side = new Panel();
            side.BackColor = Theme.Sidebar;
            side.Dock = DockStyle.Left;
            side.Width = Theme.S(250);
            main.SetSide(side);
            main.Controls.Add(side);

            Panel logo = new Panel();
            logo.Height = Theme.S(96);
            logo.Dock = DockStyle.Top;
            logo.BackColor = Theme.Sidebar;
            logo.Paint += delegate (object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                Image img = IconFactory.Logo();
                Rectangle box = new Rectangle(Theme.S(20), Theme.S(26), Theme.S(40), Theme.S(40));
                if (img != null) g.DrawImage(img, box);
                else Theme.FillRound(g, box, Theme.S(10), Theme.Accent);
                TextRenderer.DrawText(g, "GitHub 加速器", Theme.F(11f, FontStyle.Bold),
                    new Rectangle(Theme.S(70), Theme.S(26), Theme.S(172), Theme.S(24)), Theme.Text,
                    TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, "下载 · 克隆 · 网页加速", Theme.F(8f),
                    new Rectangle(Theme.S(70), Theme.S(52), Theme.S(172), Theme.S(20)), Theme.TextFaint,
                    TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = Theme.S(124);
            bottom.BackColor = Theme.Sidebar;
            bottom.Paint += delegate (object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                using (Pen p = new Pen(ColorTranslator.FromHtml("#161B22")))
                    g.DrawLine(p, Theme.S(20), 0, bottom.Width - Theme.S(20), 0);
                TextRenderer.DrawText(g, main.StatusText, Theme.F(8.5f),
                    new Rectangle(Theme.S(22), Theme.S(16), bottom.Width - Theme.S(40), Theme.S(96)),
                    Theme.TextFaint, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
            };
            side.Controls.Add(bottom);

            NavItem navAbout = main.CreateNavEx("关于", "ⓘ", 6);
            NavItem navIp = main.CreateNavEx("IP 优选", "⬡", 5);
            NavItem navSettings = main.CreateNavEx("设置", "⚙", 4);
            NavItem navAccel = main.CreateNavEx("网页加速", "◎", 3);
            NavItem navClone = main.CreateNavEx("克隆仓库", "⑂", 2);
            NavItem navDownload = main.CreateNavEx("下载", "↓", 1);
            main.SetNavs(navDownload, navClone, navAccel, navSettings, navIp, navAbout);

            side.Controls.Add(navAbout);
            side.Controls.Add(navIp);
            side.Controls.Add(navSettings);
            side.Controls.Add(navAccel);
            side.Controls.Add(navClone);
            side.Controls.Add(navDownload);

            navDownload.Click += delegate { showPage(0); };
            navClone.Click += delegate { showPage(1); };
            navAccel.Click += delegate { showPage(2); };
            navSettings.Click += delegate { showPage(3); };
            navIp.Click += delegate { showPage(4); };
            navAbout.Click += delegate { showPage(5); };

            Panel navGap = new Panel();
            navGap.Dock = DockStyle.Top;
            navGap.Height = Theme.S(10);
            navGap.BackColor = Theme.Sidebar;
            side.Controls.Add(navGap);

            side.Controls.Add(logo);   // 最后加 → 排在最上面
            return side;
        }

        public static Panel BuildCaption(MainForm main, MouseEventHandler drag)
        {
            Panel cap = new Panel();
            cap.Height = Theme.S(48);
            cap.Dock = DockStyle.Top;
            cap.BackColor = Theme.Bg;
            main.Controls.Add(cap);

            CaptionButton btnClose = new CaptionButton(); btnClose.ButtonKind = CaptionButton.Kind.Close;
            CaptionButton btnMin = new CaptionButton(); btnMin.ButtonKind = CaptionButton.Kind.Minimize;
            btnMin.Dock = DockStyle.Right; btnClose.Dock = DockStyle.Right;
            btnClose.Click += delegate { main.Close(); };
            btnMin.Click += delegate { main.WindowState = FormWindowState.Minimized; };
            cap.Controls.Add(btnMin); cap.Controls.Add(btnClose);

            cap.MouseDown += drag;
            cap.Paint += delegate (object s, PaintEventArgs e)
            {
                TextRenderer.DrawText(e.Graphics, "GitHub 加速器", Theme.F(9.5f),
                    new Rectangle(Theme.S(22), 0, Theme.S(600), cap.Height), Theme.TextFaint,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using (Pen p = new Pen(ColorTranslator.FromHtml("#161B22")))
                    e.Graphics.DrawLine(p, Theme.S(220), cap.Height - 1, cap.Width, cap.Height - 1);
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
