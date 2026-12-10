using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GhBooster
{
        public sealed class IpRow : Control
        {
            public string Domain = "";
            public string Ip = "";
            public int LatencyMs = -1;
            public bool Alive;
            public bool Pending;
            public bool Waiting;
            bool _hover;

            public IpRow()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                Height = Theme.S(40);
                BackColor = Theme.Bg;
            }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

            public static void Columns(int w, out Rectangle dom, out Rectangle ip, out Rectangle lat, out Rectangle val)
            {
                int pad = Theme.S(12);
                int valW = Theme.S(74);
                int latW = Theme.S(120);
                int ipW = Theme.S(142);
                int x = pad + Theme.S(18);
                int right = w - pad;
                val = new Rectangle(right - valW, 0, valW, 0);
                lat = new Rectangle(val.X - Theme.S(Theme.Tight) - latW, 0, latW, 0);
                ip = new Rectangle(lat.X - Theme.S(Theme.Gutter) - ipW, 0, ipW, 0);
                dom = new Rectangle(x, 0, Math.Max(Theme.S(100), ip.X - Theme.S(Theme.Tight) - x), 0);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.Bg);
                if (_hover) Theme.FillRound(g, new Rectangle(0, 1, Width - 1, Height - 2), Theme.S(4), Theme.Alpha(Theme.Hover, 120));

                Rectangle dom, ip, lat, val;
                Columns(Width, out dom, out ip, out lat, out val);

                // 可达性点
                Color status = Pending ? Theme.TextMute : (Alive ? Theme.Ok : Theme.Bad);
                Ui.Dot(g, Theme.S(12) + Theme.S(3), Height / 2, status, Theme.S(6));

                Ui.Text(g, Domain, new Rectangle(dom.X, 0, dom.Width, Height), Theme.Text, UiRole.Small);
                Ui.Text(g, Ip, new Rectangle(ip.X, 0, ip.Width, Height), Theme.TextMute, UiRole.Mono);

                int ms = LatencyMs;
                Color lc = Theme.TextMute;
                string txt;
                if (Pending)
                {
                    txt = Waiting ? "待写入" : "测速中";
                    lc = Waiting ? Theme.TextMute : Theme.Accent;
                }
                else if (!Alive) { txt = "不可达"; lc = Theme.Bad; }
                else if (ms < 0) { txt = "—"; }
                else
                {
                    // 数值默认中性，只有真的慢才上色：颜色只承担"异常"信号
                    txt = ms + " ms";
                    lc = ms >= PageIp.MaxMs * 0.85 ? Theme.Bad : (ms >= 400 ? Theme.Warn : Theme.TextDim);
                }

                // 延迟条 + 数值（等宽，右对齐）
                if (!Pending && Alive && ms > 0)
                {
                    Rectangle tr = new Rectangle(lat.X, (Height - Theme.S(10)) / 2, lat.Width, Theme.S(10));
                    Chart.Latency(g, tr, ms, PageIp.MaxMs, lc);
                }
                Ui.Text(g, txt, new Rectangle(val.X, 0, val.Width, Height), lc, UiRole.MonoSmall, Ui.Right);

                Theme.Hair(g, Theme.S(12), Height - 1, Width - Theme.S(12));
            }
        }
}
