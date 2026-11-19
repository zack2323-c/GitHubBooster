using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GhBooster
{
    public static class Theme
    {
        public static readonly Color Bg = ColorTranslator.FromHtml("#0D1117");
        public static readonly Color Sidebar = ColorTranslator.FromHtml("#010409");
        public static readonly Color Card = ColorTranslator.FromHtml("#161B22");
        public static readonly Color CardHover = ColorTranslator.FromHtml("#1C2129");
        public static readonly Color Border = ColorTranslator.FromHtml("#30363D");
        public static readonly Color Accent = ColorTranslator.FromHtml("#2F81F7");
        public static readonly Color AccentHover = ColorTranslator.FromHtml("#4C8DF7");
        public static readonly Color Green = ColorTranslator.FromHtml("#3FB950");
        public static readonly Color Yellow = ColorTranslator.FromHtml("#D29922");
        public static readonly Color Red = ColorTranslator.FromHtml("#F85149");
        public static readonly Color Text = ColorTranslator.FromHtml("#E6EDF3");
        public static readonly Color TextDim = ColorTranslator.FromHtml("#8B949E");
        public static readonly Color TextFaint = ColorTranslator.FromHtml("#484F58");
        public static readonly Color Input = ColorTranslator.FromHtml("#0D1117");
        public static readonly Color Selection = ColorTranslator.FromHtml("#264F78");

        public static readonly string FontName = PickFont();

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

        public static Font F(float size, FontStyle style)
        {
            return new Font(FontName, size, style, GraphicsUnit.Point);
        }

        public static Font F(float size) { return F(size, FontStyle.Regular); }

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
    }

    /// <summary>圆角按钮</summary>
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
            Font = Theme.F(9.5f);
            Height = 34;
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
            if (Selected)
            {
                // 选中态：蓝色底 + 白字，和 Primary 接近但不受 hover 影响
                bg = ColorTranslator.FromHtml("#1F6FEB");
                fg = Color.White;
                bd = Theme.Accent;
            }
            else if (Danger)
            {
                bg = _down ? ColorTranslator.FromHtml("#DA3633") : (_hover ? ColorTranslator.FromHtml("#B62324") : ColorTranslator.FromHtml("#21262D"));
                fg = _hover || _down ? Color.White : Theme.Red;
                bd = Theme.Red;
            }
            else if (Primary)
            {
                bg = _down ? ColorTranslator.FromHtml("#1F6FEB") : (_hover ? Theme.AccentHover : Theme.Accent);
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
                bg = _down ? ColorTranslator.FromHtml("#30363D") : (_hover ? ColorTranslator.FromHtml("#21262D") : ColorTranslator.FromHtml("#21262D"));
                fg = Theme.Text;
                bd = Theme.Border;
            }
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (bg != Color.Transparent) Theme.FillRound(g, r, 6, bg);
            if (bd != Color.Transparent) Theme.DrawRound(g, r, 6, bd, 1);
            TextRenderer.DrawText(g, Text, Font, r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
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
            Height = 36;
            Box = new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Theme.Input;
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.F(10f);
            Box.Location = new Point(12, 9);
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
            Box.Width = Math.Max(10, Width - 24);
            Box.Top = (Height - Box.PreferredHeight) / 2;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, r, 6, Theme.Input);
            Theme.DrawRound(g, r, 6, _focus ? Theme.Accent : Theme.Border, _focus ? 1.5f : 1f);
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
            Size = new Size(46, 34);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = ButtonKind == Kind.Close && _hover
                ? ColorTranslator.FromHtml("#DA3633") : (_hover ? ColorTranslator.FromHtml("#21262D") : Theme.Sidebar);
            g.Clear(back);
            using (Pen p = new Pen(_hover ? Color.White : Theme.TextDim, 1.2f))
            {
                int cx = Width / 2, cy = Height / 2;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (ButtonKind == Kind.Close)
                {
                    g.DrawLine(p, cx - 4, cy - 4, cx + 4, cy + 4);
                    g.DrawLine(p, cx + 4, cy - 4, cx - 4, cy + 4);
                }
                else if (ButtonKind == Kind.Minimize)
                {
                    g.DrawLine(p, cx - 5, cy, cx + 5, cy);
                }
                else
                {
                    g.DrawRectangle(p, cx - 4, cy - 4, 8, 8);
                }
            }
        }
    }

    /// <summary>导航项</summary>
    public sealed class NavItem : Control
    {
        public bool Active;
        bool _hover;
        public string IconGlyph = "";

        public NavItem()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = Theme.F(10f);
            Height = 40;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Sidebar);
            if (Active || _hover)
                Theme.FillRound(g, new Rectangle(8, 2, Width - 16, Height - 4), 6,
                    Active ? ColorTranslator.FromHtml("#161B22") : ColorTranslator.FromHtml("#0D1117"));
            if (Active)
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                    g.FillRectangle(b, 8, 10, 3, Height - 20);
            }
            Color fg = Active ? Theme.Text : (_hover ? Theme.Text : Theme.TextDim);
            TextRenderer.DrawText(g, IconGlyph, Theme.F(11f), new Rectangle(18, 0, 26, Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(48, 0, Width - 56, Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>开关</summary>
    public sealed class Toggle : Control
    {
        bool _on;
        public event EventHandler Changed;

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
            Size = new Size(46, 24);
        }

        protected override void OnClick(EventArgs e)
        {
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
            using (SolidBrush b = new SolidBrush(_on ? Theme.Accent : ColorTranslator.FromHtml("#30363D")))
                g.FillPath(b, p);
            int d = Height - 6;
            int x = _on ? Width - d - 3 : 3;
            using (SolidBrush b = new SolidBrush(Color.White))
                g.FillEllipse(b, x, 3, d, d);
        }
    }

    /// <summary>自绘进度条</summary>
    public sealed class ProgressBarX : Control    {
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
            Height = 6;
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
}

namespace GhBooster
{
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
            Height = 18;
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
            Rectangle box = new Rectangle(0, (Height - 16) / 2, 16, 16);
            if (_checked)
            {
                Theme.FillRound(g, box, 4, Theme.Accent);
                using (Pen p = new Pen(Color.White, 1.8f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawLines(p, new Point[] {
                        new Point(box.X + 4, box.Y + 8),
                        new Point(box.X + 7, box.Y + 11),
                        new Point(box.X + 12, box.Y + 5) });
                }
            }
            else
            {
                Theme.FillRound(g, box, 4, _hover ? ColorTranslator.FromHtml("#21262D") : Theme.Input);
                Theme.DrawRound(g, box, 4, ColorTranslator.FromHtml("#484F58"), 1.2f);
            }
            TextRenderer.DrawText(g, Text, Theme.F(9f), new Rectangle(24, 0, Width - 26, Height),
                Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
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
