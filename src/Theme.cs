using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// 视觉主题 + 全局 UI 缩放。
    ///
    /// 上一版所有布局按 96 DPI 的像素写死，而字体是"点"单位；
    /// 在 150% 缩放的机器上字体被放大 1.5 倍、坐标没变，于是
    /// 标题、副标题、按钮文字全部叠在一起。
    ///
    /// 这里统一约定：**所有布局数字都是 96 DPI 的设计像素**，
    /// 真正创建控件时用 Theme.S() 换算成当前设备像素；
    /// 字体也按"设计像素 × 缩放"生成，保证文字和控件永远同比例。
    /// </summary>
    public static class Theme
    {
        // ---- 调色板（GitHub 暗色）----
        public static readonly Color Bg = ColorTranslator.FromHtml("#0D1117");
        public static readonly Color Sidebar = ColorTranslator.FromHtml("#080B10");
        public static readonly Color Card = ColorTranslator.FromHtml("#161B22");
        public static readonly Color CardHover = ColorTranslator.FromHtml("#1C2129");
        public static readonly Color Border = ColorTranslator.FromHtml("#30363D");
        public static readonly Color BorderSoft = ColorTranslator.FromHtml("#21262D");
        public static readonly Color Accent = ColorTranslator.FromHtml("#2F81F7");
        public static readonly Color AccentHover = ColorTranslator.FromHtml("#4C8DF7");
        public static readonly Color AccentPressed = ColorTranslator.FromHtml("#1F6FEB");
        public static readonly Color Green = ColorTranslator.FromHtml("#3FB950");
        public static readonly Color Yellow = ColorTranslator.FromHtml("#D29922");
        public static readonly Color Red = ColorTranslator.FromHtml("#F85149");
        public static readonly Color Text = ColorTranslator.FromHtml("#E6EDF3");
        public static readonly Color TextDim = ColorTranslator.FromHtml("#9BA6B2");
        public static readonly Color TextFaint = ColorTranslator.FromHtml("#5A6572");
        public static readonly Color Input = ColorTranslator.FromHtml("#0D1117");
        public static readonly Color Selection = ColorTranslator.FromHtml("#264F78");
        public static readonly Color Sunken = ColorTranslator.FromHtml("#0A0C10");

        public static readonly string FontName = PickFont();

        /// <summary>UI 缩放系数：96 DPI 设计稿 → 当前设备像素</summary>
        public static float UiScale = 1f;

        /// <summary>
        /// 整体界面缩放：1.0 = 1000×700 原设计，0.70 = 窗口与全部控件缩到 70%。
        /// 这个系数只影响布局像素，DPI 系数仍由 UiScale 负责。
        /// </summary>
        public static float LayoutScale = 0.82f;

        /// <summary>字体缩放：必须与 LayoutScale 同步，才能保持文字/控件比例不变。</summary>
        public static float TextScale = 0.95f;

        public static string FontPath = "";

        static string PickFont()
        {
            foreach (string f in new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" })
            {
                try
                {
                    FontFamily ff = new FontFamily(f);
                    if (ff != null) return f;
                }
                catch { }
            }
            return "Segoe UI";
        }

        /// <summary>设计像素 → 设备像素</summary>
        public static int S(int v) { return (int)Math.Round(v * UiScale * LayoutScale); }

        public static int S(float v) { return (int)Math.Round(v * UiScale * LayoutScale); }

        /// <summary>不取整的缩放值（画笔宽度、圆角等需要小数时用）</summary>
        public static float SF(float v) { return v * UiScale * LayoutScale; }

        public static Size S(int w, int h) { return new Size(S(w), S(h)); }

        public static Point P(int x, int y) { return new Point(S(x), S(y)); }

        public static Rectangle R(int x, int y, int w, int h)
        {
            return new Rectangle(S(x), S(y), S(w), S(h));
        }

        /// <summary>
        /// 设计磅值 → 设备像素字体。
        /// 1pt = 4/3 px（96 DPI），再乘全局缩放。
        /// 用 Pixel 单位可以彻底摆脱系统 DPI 报告不一致的问题。
        /// </summary>
        public static Font F(float size, FontStyle style)
        {
            // GraphicsUnit.Pixel 已经会跟随屏幕 DPI 放大，这里不能再乘 UiScale，
            // 否则 144 DPI 下字体会被放大两次（实测 19px 的字渲染成 25px 高）。
            float px = size * 4f / 3f * TextScale;
            if (px < 6) px = 6;
            return new Font(FontName, px, style, GraphicsUnit.Pixel);
        }

        /// <summary>按指定缩放生成字体；用于“这一处不跟随全局字号变化”的例外。</summary>
        public static Font F(float size, FontStyle style, float scale)
        {
            float px = size * 4f / 3f * scale;
            if (px < 6) px = 6;
            return new Font(FontName, px, style, GraphicsUnit.Pixel);
        }

        public static Font F(float size) { return F(size, FontStyle.Regular); }

        /// <summary>行高（用于垂直居中排版）</summary>
        public static int LineH(float size)
        {
            return TextRenderer.MeasureText("Ag汉", F(size)).Height;
        }

        public static int TextW(string text, float size, FontStyle style)
        {
            return TextRenderer.MeasureText(text, F(size, style)).Width;
        }

        /// <summary>按文字实际宽度算按钮宽度（含左右内边距）</summary>
        public static int BtnW(string text, int minDesignWidth, int padDesign)
        {
            int w = TextRenderer.MeasureText(text, F(10f)).Width + S(padDesign * 2);
            return Math.Max(S(minDesignWidth), w);
        }

        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            if (radius <= 0) { p.AddRectangle(r); return p; }
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Rectangle r, int radius, Color c)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = RoundRect(r, radius))
            using (SolidBrush b = new SolidBrush(c))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(b, p);
            }
        }

        public static void DrawRound(Graphics g, Rectangle r, int radius, Color c, float w)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = RoundRect(r, radius))
            using (Pen pen = new Pen(c, w))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawPath(pen, p);
            }
        }

        public static void DrawText(Graphics g, string text, Font f, Color c, Rectangle r,
                                    TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, text, f, r, c, flags | TextFormatFlags.NoPrefix);
        }

        public static Color Alpha(Color c, int a)
        {
            return Color.FromArgb(a, c);
        }
    }

    /// <summary>圆角按钮（高 40 设计像素，主/次/危险/幽灵四种风格）</summary>
    public sealed class FlatButton : Control
    {
        public bool Primary = false;
        public bool Danger = false;
        public bool Ghost = false;
        /// <summary>选中态：用于三选一这类互斥按钮，选中项高亮</summary>
        public bool Selected = false;
        bool _hover, _down;

        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = Theme.F(10f);
            Height = Theme.S(40);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Color bg, fg, bd;
            if (!Enabled)
            {
                bg = ColorTranslator.FromHtml("#161B22");
                fg = Theme.TextFaint;
                bd = Theme.BorderSoft;
            }
            else if (Selected)
            {
                bg = Theme.AccentPressed;
                fg = Color.White;
                bd = Theme.Accent;
            }
            else if (Danger)
            {
                bg = _down ? ColorTranslator.FromHtml("#DA3633") : (_hover ? ColorTranslator.FromHtml("#B62324") : ColorTranslator.FromHtml("#1A1416"));
                fg = _hover || _down ? Color.White : Theme.Red;
                bd = Theme.Alpha(Theme.Red, 150);
            }
            else if (Primary)
            {
                bg = _down ? Theme.AccentPressed : (_hover ? Theme.AccentHover : Theme.Accent);
                fg = Color.White; bd = bg;
            }
            else if (Ghost)
            {
                bg = _down ? ColorTranslator.FromHtml("#21262D") : (_hover ? ColorTranslator.FromHtml("#161B22") : Color.Transparent);
                fg = _hover ? Theme.Text : Theme.TextDim;
                bd = Color.Transparent;
            }
            else
            {
                bg = _down ? ColorTranslator.FromHtml("#30363D") : (_hover ? ColorTranslator.FromHtml("#21262D") : ColorTranslator.FromHtml("#1A2029"));
                fg = Theme.Text;
                bd = Theme.Border;
            }
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            int radius = Theme.S(8);
            if (bg != Color.Transparent) Theme.FillRound(g, r, radius, bg);
            if (bd != Color.Transparent) Theme.DrawRound(g, r, radius, bd, 1);
            TextRenderer.DrawText(g, Text, Font, r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>带占位提示的输入框</summary>
    public sealed class FlatTextBox : Panel
    {
        public TextBox Box;
        string _placeholder;
        bool _focus;

        public string Placeholder
        {
            get { return _placeholder; }
            set { _placeholder = value; ApplyCue(); }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        void ApplyCue()
        {
            try
            {
                if (Box != null && Box.IsHandleCreated && _placeholder != null)
                    SendMessage(Box.Handle, 0x1501, (IntPtr)1, _placeholder);
            }
            catch { }
        }

        public override string Text
        {
            get { return Box.Text; }
            set { Box.Text = value; }
        }

        public FlatTextBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Input;
            Height = Theme.S(44);
            Box = new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Theme.Input;
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.F(10f);
            Box.Location = new Point(Theme.S(14), Theme.S(10));
            Box.Enter += delegate { _focus = true; Invalidate(); };
            Box.Leave += delegate { _focus = false; Invalidate(); };
            Box.TextChanged += delegate { OnTextChanged(EventArgs.Empty); };
            Box.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) OnEnterKey(); };
            Box.HandleCreated += delegate { ApplyCue(); };
            Controls.Add(Box);
            Padding = new Padding(0);
        }

        public event EventHandler EnterKey;
        void OnEnterKey() { EventHandler h = EnterKey; if (h != null) h(this, EventArgs.Empty); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Box == null) return;
            Box.Width = Math.Max(10, Width - Theme.S(28));
            Box.Top = (Height - Box.PreferredHeight) / 2;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            int radius = Theme.S(8);
            Theme.FillRound(g, r, radius, Theme.Input);
            Theme.DrawRound(g, r, radius, _focus ? Theme.Accent : Theme.Border, _focus ? 1.5f : 1f);
        }
    }

    /// <summary>自定义标题栏按钮</summary>
    public sealed class CaptionButton : Control
    {
        public enum Kind { Minimize, Maximize, Close }
        public Kind ButtonKind = Kind.Close;
        bool _hover;

        public CaptionButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Size = Theme.S(48, 48);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = ButtonKind == Kind.Close && _hover
                ? ColorTranslator.FromHtml("#DA3633") : (_hover ? ColorTranslator.FromHtml("#21262D") : Theme.Bg);
            g.Clear(back);
            using (Pen p = new Pen(_hover ? Color.White : Theme.TextDim, Theme.S(1.4f)))
            {
                int cx = Width / 2, cy = Height / 2;
                int d = Theme.S(5);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (ButtonKind == Kind.Close)
                {
                    g.DrawLine(p, cx - d, cy - d, cx + d, cy + d);
                    g.DrawLine(p, cx + d, cy - d, cx - d, cy + d);
                }
                else if (ButtonKind == Kind.Minimize)
                {
                    g.DrawLine(p, cx - Theme.S(6), cy, cx + Theme.S(6), cy);
                }
                else
                {
                    g.DrawRectangle(p, cx - d, cy - d, d * 2, d * 2);
                }
            }
        }
    }

    /// <summary>侧栏导航项</summary>
    public sealed class NavItem : Control
    {
        public bool Active;
        bool _hover;
        public string IconGlyph = "";
        /// <summary>0 下载 / 1 克隆 / 2 网页 / 3 设置 / 4 IP / 5 关于</summary>
        public int IconKind = -1;

        public NavItem()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = Theme.F(10.5f);
            Height = Theme.S(46);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Sidebar);
            Rectangle pill = new Rectangle(Theme.S(10), Theme.S(3), Width - Theme.S(20), Height - Theme.S(6));
            if (Active || _hover)
                Theme.FillRound(g, pill, Theme.S(8), Active ? ColorTranslator.FromHtml("#161B22") : ColorTranslator.FromHtml("#0D1117"));
            if (Active)
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                using (GraphicsPath p = Theme.RoundRect(
                    new Rectangle(Theme.S(10), Theme.S(12), Theme.S(3), Height - Theme.S(24)), Theme.S(2)))
                    g.FillPath(b, p);
            }
            Color fg = Active ? Theme.Text : (_hover ? Theme.Text : Theme.TextDim);
            if (IconKind >= 0)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawIcon(g, Theme.S(35), Height / 2, fg);
            }
            else
            {
                TextRenderer.DrawText(g, IconGlyph, Theme.F(12f),
                    new Rectangle(Theme.S(22), 0, Theme.S(26), Height), fg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Theme.S(54), 0, Width - Theme.S(64), Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        /// <summary>统一风格的线性图标，避免不同字体符号混用（⑂ 这类字形在雅黑里会变形）</summary>
        void DrawIcon(Graphics g, int cx, int cy, Color c)
        {
            using (Pen pen = new Pen(c, Theme.SF(1.5f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                if (IconKind == 0)
                {
                    // 下载：向下箭头 + 托盘
                    g.DrawLine(pen, cx, cy - Theme.S(7), cx, cy + Theme.S(2));
                    g.DrawLine(pen, cx - Theme.S(4), cy - Theme.S(2), cx, cy + Theme.S(2));
                    g.DrawLine(pen, cx + Theme.S(4), cy - Theme.S(2), cx, cy + Theme.S(2));
                    g.DrawLine(pen, cx - Theme.S(6), cy + Theme.S(6), cx - Theme.S(6), cy + Theme.S(3));
                    g.DrawLine(pen, cx + Theme.S(6), cy + Theme.S(6), cx + Theme.S(6), cy + Theme.S(3));
                    g.DrawLine(pen, cx - Theme.S(6), cy + Theme.S(6), cx + Theme.S(6), cy + Theme.S(6));
                }
                else if (IconKind == 1)
                {
                    // 克隆：主干 + 分叉
                    g.DrawLine(pen, cx - Theme.S(4), cy - Theme.S(4), cx - Theme.S(4), cy + Theme.S(6));
                    g.DrawEllipse(pen, cx - Theme.S(6), cy - Theme.S(7), Theme.S(4), Theme.S(4));
                    g.DrawEllipse(pen, cx - Theme.S(6), cy + Theme.S(3), Theme.S(4), Theme.S(4));
                    g.DrawLine(pen, cx - Theme.S(4), cy, cx + Theme.S(3), cy - Theme.S(2));
                    g.DrawEllipse(pen, cx + Theme.S(1), cy - Theme.S(4), Theme.S(4), Theme.S(4));
                }
                else if (IconKind == 2)
                {
                    // 网页：地球
                    g.DrawEllipse(pen, cx - Theme.S(7), cy - Theme.S(7), Theme.S(14), Theme.S(14));
                    g.DrawEllipse(pen, cx - Theme.S(3), cy - Theme.S(7), Theme.S(6), Theme.S(14));
                    g.DrawLine(pen, cx - Theme.S(7), cy, cx + Theme.S(7), cy);
                }
                else if (IconKind == 3)
                {
                    // 设置：滑杆
                    int x1 = cx - Theme.S(7), x2 = cx + Theme.S(7);
                    g.DrawLine(pen, x1, cy - Theme.S(5), x2, cy - Theme.S(5));
                    g.DrawLine(pen, x1, cy, x2, cy);
                    g.DrawLine(pen, x1, cy + Theme.S(5), x2, cy + Theme.S(5));
                    using (SolidBrush b = new SolidBrush(c))
                    {
                        g.FillEllipse(b, cx - Theme.S(3), cy - Theme.S(7), Theme.S(4), Theme.S(4));
                        g.FillEllipse(b, cx + Theme.S(1), cy - Theme.S(2), Theme.S(4), Theme.S(4));
                        g.FillEllipse(b, cx - Theme.S(5), cy + Theme.S(3), Theme.S(4), Theme.S(4));
                    }
                }
                else if (IconKind == 4)
                {
                    // IP 优选：定位针
                    g.DrawEllipse(pen, cx - Theme.S(5), cy - Theme.S(8), Theme.S(10), Theme.S(10));
                    g.DrawLine(pen, cx - Theme.S(4), cy - Theme.S(1), cx, cy + Theme.S(7));
                    g.DrawLine(pen, cx + Theme.S(4), cy - Theme.S(1), cx, cy + Theme.S(7));
                    g.DrawLine(pen, cx, cy - Theme.S(6), cx, cy - Theme.S(3));
                }
                else if (IconKind == 5)
                {
                    // 关于：信息圈
                    g.DrawEllipse(pen, cx - Theme.S(7), cy - Theme.S(7), Theme.S(14), Theme.S(14));
                    using (SolidBrush b = new SolidBrush(c))
                        g.FillEllipse(b, cx - Theme.S(1), cy - Theme.S(4), Theme.S(2), Theme.S(2));
                    g.DrawLine(pen, cx, cy - Theme.S(1), cx, cy + Theme.S(4));
                }
            }
        }
    }

    /// <summary>开关</summary>
    public sealed class Toggle : Control
    {
        bool _on;
        public event EventHandler Changed;

        /// <summary>点击前询问"允许切换吗"，返回 false 则不翻转（用于拦截不成立的开关）。</summary>
        public Func<bool> BeforeToggle;

        public bool On
        {
            get { return _on; }
            set { if (_on != value) { _on = value; Invalidate(); } }
        }

        public Toggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Size = Theme.S(50, 28);
        }

        protected override void OnClick(EventArgs e)
        {
            if (!Enabled) return;
            if (BeforeToggle != null && !BeforeToggle()) return;
            _on = !_on;
            Invalidate();
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Theme.RoundRect(track, Height / 2))
            using (SolidBrush b = new SolidBrush(!Enabled ? ColorTranslator.FromHtml("#21262D") :
                                                 (_on ? Theme.Accent : ColorTranslator.FromHtml("#30363D"))))
            {
                g.FillPath(b, p);
            }
            int d = Height - Theme.S(8);
            int x = _on ? Width - d - Theme.S(4) : Theme.S(4);
            using (SolidBrush b = new SolidBrush(Enabled ? Color.White : Theme.TextFaint))
                g.FillEllipse(b, x, Theme.S(4), d, d);
        }
    }

    /// <summary>自绘进度条</summary>
    public sealed class ProgressBarX : Control
    {
        double _value;
        Color _color = Theme.Accent;

        public double Value
        {
            get { return _value; }
            set { _value = Math.Max(0, Math.Min(1, value)); Invalidate(); }
        }

        public Color BarColor { get { return _color; } set { _color = value; Invalidate(); } }

        public ProgressBarX()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(8);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath bg = Theme.RoundRect(new Rectangle(0, 0, Width, Height), Height / 2))
            using (SolidBrush b = new SolidBrush(ColorTranslator.FromHtml("#21262D")))
                g.FillPath(b, bg);
            int w = (int)(Width * _value);
            if (w > 0)
            {
                using (GraphicsPath fg = Theme.RoundRect(new Rectangle(0, 0, w, Height), Height / 2))
                using (SolidBrush b = new SolidBrush(_color))
                    g.FillPath(b, fg);
            }
        }
    }

    /// <summary>暗色勾选框</summary>
    public sealed class DarkCheck : Control
    {
        bool _checked;
        bool _hover;

        public bool Checked
        {
            get { return _checked; }
            set { _checked = value; Invalidate(); }
        }

        public event EventHandler Changed;

        public DarkCheck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Height = Theme.S(26);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnClick(EventArgs e)
        {
            _checked = !_checked;
            Invalidate();
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int boxS = Theme.S(18);
            Rectangle box = new Rectangle(0, (Height - boxS) / 2, boxS, boxS);
            if (_checked)
            {
                Theme.FillRound(g, box, Theme.S(5), Theme.Accent);
                using (Pen p = new Pen(Color.White, Theme.S(2f)))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawLines(p, new Point[] {
                        new Point(box.X + Theme.S(4), box.Y + Theme.S(9)),
                        new Point(box.X + Theme.S(8), box.Y + Theme.S(13)),
                        new Point(box.X + Theme.S(14), box.Y + Theme.S(5)) });
                }
            }
            else
            {
                Theme.FillRound(g, box, Theme.S(5), _hover ? ColorTranslator.FromHtml("#21262D") : Theme.Input);
                Theme.DrawRound(g, box, Theme.S(5), ColorTranslator.FromHtml("#484F58"), 1.2f);
            }
            TextRenderer.DrawText(g, Text, Theme.F(9.5f),
                new Rectangle(Theme.S(28), 0, Width - Theme.S(30), Height),
                Theme.TextDim, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                             TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>暗色下拉菜单渲染器</summary>
    public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? Color.White : Theme.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.TextDim;
            base.OnRenderArrow(e);
        }
    }

    public sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Accent; } }
        public override Color MenuItemSelected { get { return ColorTranslator.FromHtml("#21262D"); } }
        public override Color MenuItemSelectedGradientBegin { get { return ColorTranslator.FromHtml("#21262D"); } }
        public override Color MenuItemSelectedGradientEnd { get { return ColorTranslator.FromHtml("#21262D"); } }
        public override Color MenuStripGradientBegin { get { return Theme.Card; } }
        public override Color MenuStripGradientEnd { get { return Theme.Card; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Border; } }
    }
}
