using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// 视觉基础：4px 栅格、降噪配色、双字体族（无衬线 + 等宽数字）、线性图标。
    ///
    /// 约定
    ///   1) 所有布局数字都是 96 DPI 设计像素，且必须落在 4px 栅格上；
    ///      真正创建控件时用 Theme.S() 换算成设备像素。
    ///   2) 层级只用「底色差 + 间距」表达：卡片不描边、按钮不描边，
    ///      全项目只有一条 1px 分隔线（Theme.Line）用于表格行。
    ///   3) 界面里只有四种颜色有语义：Accent（可交互）、Ok / Warn / Bad（状态）。
    /// </summary>
    public static class Theme
    {
        // ---------------------------------------------------------------- 栅格
        /// <summary>栅格步长（设计像素）。所有间距、字号基线、控件高度都取它的整数倍。</summary>
        public const int Grid = 4;

        /// <summary>页面左右留白</summary>
        public const int Gutter = 32;
        /// <summary>卡片内边距</summary>
        public const int CardPad = 24;
        /// <summary>卡片之间 / 表单行之间的间距</summary>
        public const int Gap = 16;
        /// <summary>同一行内控件之间的间距</summary>
        public const int Tight = 8;
        /// <summary>表单标签列宽</summary>
        public const int LabelCol = 84;
        /// <summary>标准控件高度</summary>
        public const int ControlH = 36;

        // ---------------------------------------------------------------- 配色
        // 三层底面：侧栏 < 页面 < 卡片；再往下是卡片里的凹槽（输入框 / 日志）。
        public static readonly Color Bg = ColorTranslator.FromHtml("#0F1216");
        public static readonly Color Sidebar = ColorTranslator.FromHtml("#0A0C10");
        public static readonly Color Card = ColorTranslator.FromHtml("#151A21");
        public static readonly Color Sunken = ColorTranslator.FromHtml("#0B0E12");
        public static readonly Color Hover = ColorTranslator.FromHtml("#1C222A");
        public static readonly Color Line = ColorTranslator.FromHtml("#212730");

        public static readonly Color Text = ColorTranslator.FromHtml("#E7EBF0");
        public static readonly Color TextDim = ColorTranslator.FromHtml("#98A3B2");
        public static readonly Color TextMute = ColorTranslator.FromHtml("#626D7D");

        public static readonly Color Accent = ColorTranslator.FromHtml("#4C8DFF");
        public static readonly Color AccentHover = ColorTranslator.FromHtml("#6BA1FF");
        public static readonly Color AccentPressed = ColorTranslator.FromHtml("#3A76E0");

        // 状态色刻意压暗，只在小面积（点 / 条 / 数字）出现
        public static readonly Color Ok = ColorTranslator.FromHtml("#4FA97A");
        public static readonly Color Warn = ColorTranslator.FromHtml("#C79A4E");
        public static readonly Color Bad = ColorTranslator.FromHtml("#DE6B77");

        // 旧名保留：项目其它文件仍在使用
        public static readonly Color Border = Line;
        public static readonly Color BorderSoft = ColorTranslator.FromHtml("#191E25");
        public static readonly Color Green = Ok;
        public static readonly Color Yellow = Warn;
        public static readonly Color Red = Bad;
        public static readonly Color TextFaint = TextMute;
        public static readonly Color Input = Sunken;

        // ---------------------------------------------------------------- 字体
        /// <summary>中文界面字：微软雅黑（拉丁字形与 Segoe UI 同构）</summary>
        public static readonly string FaceCjk = Pick("Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI");
        /// <summary>纯英文 / 路径 / 域名：Segoe UI</summary>
        public static readonly string FaceLatin = Pick("Segoe UI Variable Text", "Segoe UI", "Microsoft YaHei UI");
        /// <summary>数字与代码：Cascadia Mono（等宽，表格数字才能对齐）</summary>
        public static readonly string FaceMono = Pick("Cascadia Mono", "Consolas", "Courier New");
        /// <summary>兼容旧调用</summary>
        public static readonly string FontName = FaceCjk;

        /// <summary>UI 缩放系数：96 DPI 设计稿 → 当前设备像素</summary>
        public static float UiScale = 1f;
        /// <summary>整体界面缩放（窗口与全部控件同比例）</summary>
        public static float LayoutScale = 0.80f;
        /// <summary>字体缩放：与 LayoutScale 解耦，保证字号在栅格上不掉到 8px 以下</summary>
        public static float TextScale = 1.10f;

        public static string FontPath = "";

        static string Pick(params string[] names)
        {
            foreach (string n in names)
            {
                try
                {
                    using (FontFamily ff = new FontFamily(n)) { if (ff.Name.Length > 0) return n; }
                }
                catch { }
            }
            return names[names.Length - 1];
        }

        // ---------------------------------------------------------------- 换算
        /// <summary>设计像素 → 设备像素</summary>
        public static int S(int v) { return (int)Math.Round(v * UiScale * LayoutScale); }
        public static int S(float v) { return (int)Math.Round(v * UiScale * LayoutScale); }
        /// <summary>不取整的缩放（画笔宽度、圆角）</summary>
        public static float SF(float v) { return v * UiScale * LayoutScale; }
        public static Size S(int w, int h) { return new Size(S(w), S(h)); }
        public static Point P(int x, int y) { return new Point(S(x), S(y)); }
        public static Rectangle R(int x, int y, int w, int h) { return new Rectangle(S(x), S(y), S(w), S(h)); }
        /// <summary>把任意数值吸附到 4px 栅格</summary>
        public static int Snap(int v) { return (int)Math.Round(v / (double)Grid) * Grid; }

        static readonly Dictionary<string, Font> _fontCache = new Dictionary<string, Font>();

        static Font Make(string face, float px, FontStyle style)
        {
            if (px < 6) px = 6;
            string key = face + "|" + px.ToString("0.##") + "|" + (int)style;
            Font f;
            if (_fontCache.TryGetValue(key, out f)) return f;
            f = new Font(face, px, style, GraphicsUnit.Pixel);
            _fontCache[key] = f;
            return f;
        }

        // 说明：GDI+ 会按屏幕 DPI 再放一次字号，所以这里只补 LayoutScale，
        // 字号才能和 Theme.S() 的布局同比例，4px 栅格才对得上。

        /// <summary>设计磅值 → 设备像素字体（界面字）</summary>
        public static Font F(float size, FontStyle style)
        {
            return Make(FaceCjk, size * 4f / 3f * TextScale * LayoutScale, style);
        }
        public static Font F(float size, FontStyle style, float scale)
        {
            return Make(FaceCjk, size * 4f / 3f * scale * LayoutScale, style);
        }
        public static Font F(float size) { return F(size, FontStyle.Regular); }

        /// <summary>等宽字体（数字 / 路径 / 日志）</summary>
        public static Font M(float size, FontStyle style)
        {
            return Make(FaceMono, size * 4f / 3f * TextScale * LayoutScale, style);
        }
        public static Font M(float size) { return M(size, FontStyle.Regular); }

        /// <summary>按内容选字族：含中文用雅黑，纯 ASCII 用 Segoe UI</summary>
        public static Font T(string text, float size, FontStyle style)
        {
            string face = HasCjk(text) ? FaceCjk : FaceLatin;
            return Make(face, size * 4f / 3f * TextScale * LayoutScale, style);
        }

        public static bool HasCjk(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s) if (c >= 0x2E80) return true;
            return false;
        }

        public static int TextW(string text, float size, FontStyle style)
        {
            return TextRenderer.MeasureText(text, T(text, size, style)).Width;
        }
        public static int TextW(string text, Font font)
        {
            return TextRenderer.MeasureText(text, font).Width;
        }

        // ---------------------------------------------------------------- 形状
        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            if (radius <= 0) { p.AddRectangle(r); return p; }
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0) { p.AddRectangle(r); return p; }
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

        /// <summary>统一卡片：只填充，不描边。</summary>
        public static void CardBox(Graphics g, Rectangle bounds, int radius)
        {
            Rectangle r = new Rectangle(0, 0, bounds.Width, bounds.Height);
            FillRound(g, r, radius, Card);
        }

        public static Color Alpha(Color c, int a) { return Color.FromArgb(a, c); }

        /// <summary>1px 分隔线（全项目唯一的线）</summary>
        public static void Hair(Graphics g, int x1, int y, int x2)
        {
            using (Pen p = new Pen(Line, 1f))
            {
                p.Alignment = PenAlignment.Inset;
                g.DrawLine(p, x1, y, x2, y);
            }
        }
    }

    /// <summary>文字角色：字号与字族成对出现，页面里不再手写字号。</summary>
    public enum UiRole
    {
        Display,    // 页面标题 19
        H2,         // 卡片标题 13
        Body,       // 正文 10
        Small,      // 次要正文 9.5
        Caption,    // 说明 8.75
        Mono,       // 数字 / 路径 9.5
        MonoSmall   // 表格里的数字 8.75
    }

    /// <summary>绘制原语：卡片、文字、状态点、胶囊、分段控件。</summary>
    public static class Ui
    {
        public const TextFormatFlags Left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                             TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        public const TextFormatFlags LeftTop = TextFormatFlags.Left | TextFormatFlags.Top |
                                               TextFormatFlags.NoPrefix;
        public const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                              TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        public const TextFormatFlags Right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                                             TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        public const TextFormatFlags Wrap = TextFormatFlags.Left | TextFormatFlags.Top |
                                            TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

        public static float SizeOf(UiRole role)
        {
            switch (role)
            {
                case UiRole.Display: return 19f;
                case UiRole.H2: return 13f;
                case UiRole.Caption: return 8.75f;
                case UiRole.Mono: return 9.5f;
                case UiRole.MonoSmall: return 8.75f;
                case UiRole.Small: return 9.5f;
                default: return 10f;
            }
        }

        public static Font FontOf(UiRole role, string sample)
        {
            float px = SizeOf(role);
            if (role == UiRole.Mono || role == UiRole.MonoSmall)
                return Theme.M(px, FontStyle.Regular);
            FontStyle st = role == UiRole.Display || role == UiRole.H2 ? FontStyle.Bold : FontStyle.Regular;
            return Theme.T(sample, px, st);
        }

        public static void Text(Graphics g, string s, Rectangle r, Color c, UiRole role)
        {
            Text(g, s, r, c, role, Left);
        }

        public static void Text(Graphics g, string s, Rectangle r, Color c, UiRole role, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(s) || r.Width <= 0) return;
            TextRenderer.DrawText(g, s, FontOf(role, s), r, c, flags);
        }

        public static int Measure(string s, UiRole role)
        {
            return TextRenderer.MeasureText(s, FontOf(role, s)).Width;
        }

        public static void Card(Graphics g, Rectangle r)
        {
            Theme.FillRound(g, r, Theme.S(10), Theme.Card);
        }

        /// <summary>8px 状态点</summary>
        public static void Dot(Graphics g, int cx, int cy, Color c, int d)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(c))
                g.FillEllipse(b, cx - d / 2f, cy - d / 2f, d, d);
        }

        /// <summary>状态胶囊：底色取状态色的 14%，无描边</summary>
        public static void Pill(Graphics g, Rectangle r, string text, Color c)
        {
            Theme.FillRound(g, r, r.Height / 2, Theme.Alpha(c, 26));
            int cy = r.Y + r.Height / 2;
            Dot(g, r.X + Theme.S(12), cy, c, Theme.S(6));
            Ui.Text(g, text, new Rectangle(r.X + Theme.S(20), r.Y, r.Width - Theme.S(28), r.Height), c, UiRole.Caption);
        }

        /// <summary>主标签 + 说明的两行文本块</summary>
        public static void Field(Graphics g, string title, string hint, Rectangle r, Color titleColor, Color hintColor)
        {
            Ui.Text(g, title, new Rectangle(r.X, r.Y, r.Width, Theme.S(20)), titleColor, UiRole.Body);
            if (!string.IsNullOrEmpty(hint))
                Ui.Text(g, hint, new Rectangle(r.X, r.Y + Theme.S(20), r.Width, Theme.S(16)), hintColor, UiRole.Caption);
        }
    }

    /// <summary>单色线性图标：统一 16×16 网格、1.5px 描边、圆形端点。</summary>
    public static class Icons
    {
        public enum Kind
        {
            None, Download, Branch, Globe, Sliders, Target, Info,
            Check, Alert, Close, Folder, Refresh, Play, Pause, Trash,
            ChevronDown, ArrowUpRight, Terminal, Copy, Shield, Link, Clock, Gauge, Pin
        }

        public static void Draw(Graphics g, Kind kind, Rectangle box, Color color, float weight)
        {
            if (kind == Kind.None || box.Width <= 0) return;
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(box.X, box.Y);
            float k = box.Width / 16f;
            g.ScaleTransform(k, k);
            using (Pen p = new Pen(color, Math.Max(1f, weight)))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                Path(g, p, kind, color);
            }
            g.Restore(st);
        }

        /// <summary>应用标识：优先用 assets 里的真图标（白底圆角 + 黑猫闪电），缺失时才画兜底方块。</summary>
        public static void Brand(Graphics g, Rectangle box)
        {
            Image img = IconFactory.Logo();
            if (img == null) { BrandMark(g, box); return; }
            InterpolationMode old = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawImage(img, box);
            g.InterpolationMode = old;
        }

        /// <summary>兜底标识：圆角方块 + 单色下载箭头（真图标缺失时才用）</summary>
        public static void BrandMark(Graphics g, Rectangle box)
        {
            Theme.FillRound(g, box, Theme.S(9), Theme.Accent);
            int inner = Math.Max(8, (int)(box.Width * 0.55f));
            Rectangle gl = new Rectangle(box.X + (box.Width - inner) / 2,
                                         box.Y + (box.Height - inner) / 2, inner, inner);
            Draw(g, Kind.Download, gl, Color.White, Theme.SF(1.9f));
        }

        static void Path(Graphics g, Pen p, Kind kind, Color c)
        {
            switch (kind)
            {
                case Kind.Download:
                    g.DrawLine(p, 8, 2.5f, 8, 10.5f);
                    g.DrawLines(p, new PointF[] { new PointF(4.6f, 7.3f), new PointF(8, 10.7f), new PointF(11.4f, 7.3f) });
                    g.DrawLines(p, new PointF[] { new PointF(2.8f, 12f), new PointF(2.8f, 13.4f), new PointF(13.2f, 13.4f), new PointF(13.2f, 12f) });
                    break;
                case Kind.Branch:
                    g.DrawEllipse(p, 2.6f, 1.8f, 3.4f, 3.4f);
                    g.DrawEllipse(p, 2.6f, 10.8f, 3.4f, 3.4f);
                    g.DrawEllipse(p, 10f, 5.4f, 3.4f, 3.4f);
                    g.DrawLine(p, 4.3f, 5.4f, 4.3f, 10.6f);
                    g.DrawLines(p, new PointF[] { new PointF(4.3f, 7.4f), new PointF(11.7f, 7.4f), new PointF(11.7f, 8.6f) });
                    break;
                case Kind.Globe:
                    g.DrawEllipse(p, 2, 2, 12, 12);
                    g.DrawEllipse(p, 6.2f, 2, 3.6f, 12);
                    g.DrawLine(p, 2, 8, 14, 8);
                    break;
                case Kind.Sliders:
                    // 三条轨道各带一个圆钮：线在圆钮两侧断开 1px，16px 下也能看出是"滑杆"而不是三横
                    SliderRow(g, p, 4.2f, 5.6f);
                    SliderRow(g, p, 8f, 10.4f);
                    SliderRow(g, p, 11.8f, 7.4f);
                    break;
                case Kind.Target:
                    g.DrawEllipse(p, 2.2f, 2.2f, 11.6f, 11.6f);
                    g.DrawLine(p, 8, 1f, 8, 3.4f);
                    g.DrawLine(p, 8, 12.6f, 8, 15f);
                    g.DrawLine(p, 1f, 8, 3.4f, 8);
                    g.DrawLine(p, 12.6f, 8, 15f, 8);
                    Fill(g, c, 6.9f, 6.9f, 2.2f, 2.2f);
                    break;
                case Kind.Info:
                    g.DrawEllipse(p, 2, 2, 12, 12);
                    Fill(g, c, 7.3f, 4.4f, 1.6f, 1.6f);
                    g.DrawLine(p, 8, 7f, 8, 11.6f);
                    break;
                case Kind.Check:
                    g.DrawLines(p, new PointF[] { new PointF(3f, 8.4f), new PointF(6.4f, 11.8f), new PointF(13f, 4.6f) });
                    break;
                case Kind.Alert:
                    g.DrawLines(p, new PointF[] { new PointF(8f, 2.2f), new PointF(14.2f, 13.2f), new PointF(1.8f, 13.2f), new PointF(8f, 2.2f) });
                    g.DrawLine(p, 8, 6.4f, 8, 9.6f);
                    Fill(g, c, 7.3f, 10.8f, 1.5f, 1.5f);
                    break;
                case Kind.Close:
                    g.DrawLine(p, 4f, 4f, 12f, 12f);
                    g.DrawLine(p, 12f, 4f, 4f, 12f);
                    break;
                case Kind.Folder:
                    g.DrawLines(p, new PointF[] { new PointF(2f, 12.5f), new PointF(2f, 4f), new PointF(6.4f, 4f), new PointF(7.8f, 6f), new PointF(14f, 6f), new PointF(14f, 12.5f), new PointF(2f, 12.5f) });
                    break;
                case Kind.Refresh:
                    g.DrawArc(p, 2.4f, 2.4f, 11.2f, 11.2f, 40, 280);
                    g.DrawLines(p, new PointF[] { new PointF(11.4f, 1.6f), new PointF(13.4f, 4.4f), new PointF(10.2f, 5.2f) });
                    break;
                case Kind.Play:
                    g.DrawLines(p, new PointF[] { new PointF(4.6f, 3f), new PointF(12.4f, 8f), new PointF(4.6f, 13f), new PointF(4.6f, 3f) });
                    break;
                case Kind.Pause:
                    g.DrawLine(p, 5.6f, 3.4f, 5.6f, 12.6f);
                    g.DrawLine(p, 10.4f, 3.4f, 10.4f, 12.6f);
                    break;
                case Kind.Trash:
                    g.DrawLine(p, 2.6f, 4.2f, 13.4f, 4.2f);
                    g.DrawLine(p, 6.2f, 4.2f, 6.6f, 2.4f);
                    g.DrawLine(p, 9.8f, 4.2f, 9.4f, 2.4f);
                    g.DrawLine(p, 6.6f, 2.4f, 9.4f, 2.4f);
                    g.DrawLines(p, new PointF[] { new PointF(4f, 4.2f), new PointF(4.8f, 13.6f), new PointF(11.2f, 13.6f), new PointF(12f, 4.2f) });
                    break;
                case Kind.ChevronDown:
                    g.DrawLines(p, new PointF[] { new PointF(4.2f, 6.2f), new PointF(8f, 10f), new PointF(11.8f, 6.2f) });
                    break;
                case Kind.ArrowUpRight:
                    g.DrawLine(p, 4.4f, 11.6f, 11.6f, 4.4f);
                    g.DrawLines(p, new PointF[] { new PointF(5.6f, 4.4f), new PointF(11.6f, 4.4f), new PointF(11.6f, 10.4f) });
                    break;
                case Kind.Terminal:
                    g.DrawLines(p, new PointF[] { new PointF(2.2f, 3.4f), new PointF(13.8f, 3.4f), new PointF(13.8f, 12.6f), new PointF(2.2f, 12.6f), new PointF(2.2f, 3.4f) });
                    g.DrawLines(p, new PointF[] { new PointF(5f, 6.6f), new PointF(7.4f, 8.4f), new PointF(5f, 10.2f) });
                    g.DrawLine(p, 8.8f, 10.4f, 11.4f, 10.4f);
                    break;
                case Kind.Copy:
                    g.DrawLines(p, new PointF[] { new PointF(2.6f, 2.6f), new PointF(10f, 2.6f), new PointF(10f, 10f) });
                    g.DrawLines(p, new PointF[] { new PointF(5.4f, 5.4f), new PointF(13.4f, 5.4f), new PointF(13.4f, 13.4f), new PointF(5.4f, 13.4f), new PointF(5.4f, 5.4f) });
                    break;
                case Kind.Shield:
                    g.DrawLines(p, new PointF[] { new PointF(8f, 1.8f), new PointF(13.4f, 4f), new PointF(13.4f, 8.2f),
                                                  new PointF(8f, 14.2f), new PointF(2.6f, 8.2f), new PointF(2.6f, 4f), new PointF(8f, 1.8f) });
                    break;
                case Kind.Link:
                    g.DrawLines(p, new PointF[] { new PointF(6.6f, 9.4f), new PointF(9.4f, 6.6f) });
                    g.DrawArc(p, 1.6f, 6.2f, 6.4f, 5.2f, 130, 200);
                    g.DrawArc(p, 8f, 4.6f, 6.4f, 5.2f, 310, 200);
                    break;
                case Kind.Clock:
                    g.DrawEllipse(p, 2.2f, 2.2f, 11.6f, 11.6f);
                    g.DrawLines(p, new PointF[] { new PointF(8f, 5f), new PointF(8f, 8.2f), new PointF(10.6f, 9.6f) });
                    break;
                case Kind.Gauge:
                    g.DrawArc(p, 2.2f, 4.2f, 11.6f, 11.6f, 180, 180);
                    g.DrawLine(p, 8, 9.2f, 11.2f, 6.4f);
                    break;
                case Kind.Pin:
                    g.DrawEllipse(p, 3.7f, 1.8f, 8.6f, 8.6f);
                    g.DrawLines(p, new PointF[] { new PointF(5f, 9.2f), new PointF(8f, 14.2f), new PointF(11f, 9.2f) });
                    Fill(g, c, 7.1f, 5.2f, 1.8f, 1.8f);
                    break;
            }
        }

        static void Fill(Graphics g, Color c, float x, float y, float w, float h)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, x, y, w, h);
        }

        /// <summary>滑杆的一行：轨道 + 断口 + 圆钮。</summary>
        static void SliderRow(Graphics g, Pen p, float y, float knobX)
        {
            const float r = 2f;      // 圆钮半径
            const float gap = 3f;    // 断口半宽
            g.DrawLine(p, 2.4f, y, knobX - gap, y);
            g.DrawLine(p, knobX + gap, y, 13.6f, y);
            Fill(g, p.Color, knobX - r, y - r, r * 2, r * 2);
        }
    }

    /// <summary>图表原语：延迟条、速度曲线。数字一律等宽，便于纵向比较。</summary>
    public static class Chart
    {
        /// <summary>横向延迟条：轨道 + 实测值 + 200/400 网格刻度</summary>
        public static void Latency(Graphics g, Rectangle r, int ms, int maxMs, Color c)
        {
            if (maxMs <= 0) maxMs = 1;
            int track = Theme.S(3);
            int y = r.Y + r.Height / 2;
            using (Pen tick = new Pen(Theme.Line, 1f))
            {
                // 刻度只画在轨道高度内：填充条经过时会被盖住，不切断条形
                foreach (int f in new int[] { 25, 50 })
                {
                    int x = r.X + (int)(r.Width * f / 100.0);
                    g.DrawLine(tick, x, y - track / 2, x, y + track / 2);
                }
            }
            Theme.FillRound(g, new Rectangle(r.X, y - track / 2, r.Width, track), track / 2, Theme.Hover);
            if (ms > 0)
            {
                int w = Math.Max(Theme.S(2), (int)(r.Width * Math.Min(1.0, ms / (double)maxMs)));
                Theme.FillRound(g, new Rectangle(r.X, y - track / 2, w, track), track / 2, c);
            }
        }

        /// <summary>速度曲线：折线 + 面积填充（无网格线，避免噪音）</summary>
        public static void Spark(Graphics g, Rectangle r, IList<float> pts, Color c)
        {
            if (pts == null || pts.Count < 2) return;
            float max = 0.0001f;
            for (int i = 0; i < pts.Count; i++) if (pts[i] > max) max = pts[i];
            PointF[] line = new PointF[pts.Count];
            float step = r.Width / (float)(pts.Count - 1);
            for (int i = 0; i < pts.Count; i++)
                line[i] = new PointF(r.X + i * step, r.Bottom - (pts[i] / max) * r.Height);

            GraphicsPath area = new GraphicsPath();
            area.AddLines(line);
            area.AddLine(new PointF(r.Right, r.Bottom), new PointF(r.X, r.Bottom));
            area.CloseFigure();
            using (LinearGradientBrush b = new LinearGradientBrush(
                new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 1),
                Theme.Alpha(c, 30), Theme.Alpha(c, 0), LinearGradientMode.Vertical))
                g.FillPath(b, area);
            area.Dispose();

            using (Pen p = new Pen(c, Theme.SF(1.4f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawLines(p, line);
            }
        }

        /// <summary>离散柱：用于镜像延迟对比（越高越慢，超时画成红点）</summary>
        public static void Bars(Graphics g, Rectangle r, IList<int> values, int maxMs, Color ok, Color bad)
        {
            if (values == null || values.Count == 0) return;
            float gap = Theme.SF(3f);
            float bw = (r.Width - gap * (values.Count - 1)) / values.Count;
            if (bw < 1) bw = 1;
            using (SolidBrush b = new SolidBrush(Theme.Hover))
                g.FillRectangle(b, r);
            for (int i = 0; i < values.Count; i++)
            {
                int v = values[i];
                float x = r.X + i * (bw + gap);
                if (v < 0) continue;
                float h = (float)(r.Height * Math.Min(1.0, v / (double)maxMs));
                using (SolidBrush b = new SolidBrush(v > maxMs * 0.7 ? bad : ok))
                    g.FillRectangle(b, x, r.Bottom - h, bw, h);
            }
        }
    }

    /// <summary>按钮：主色填充 / 透明悬停两种，一律不描边</summary>
    public sealed class FlatButton : Control
    {
        public bool Primary = false;
        public bool Danger = false;
        public bool Ghost = false;
        /// <summary>分段控件里的选中项</summary>
        public bool Selected = false;
        /// <summary>只画图标的方形按钮</summary>
        public Icons.Kind IconKind = Icons.Kind.None;
        /// <summary>外观像下拉字段（凹槽底 + 右侧小箭头），用于"5 路"这类选择器</summary>
        public bool Field = false;
        bool _hover, _down;

        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = Theme.F(10f);
            Height = Theme.S(Theme.ControlH);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            int radius = Theme.S(6);
            Rectangle r = new Rectangle(0, 0, Width, Height);
            Color fg;

            if (!Enabled)
            {
                fg = Theme.TextMute;
                if (Primary) Theme.FillRound(g, r, radius, Theme.Alpha(Theme.Accent, 60));
                // 【小问题】Field 禁用态也要画凹槽底，否则「1 路」看起来像一行裸文字
                else if (Field) Theme.FillRound(g, r, radius, Theme.Sunken);
            }
            else if (Selected)
            {
                Theme.FillRound(g, r, radius, Theme.Hover);
                fg = Theme.Text;
            }
            else if (Field)
            {
                Theme.FillRound(g, r, radius, _hover || _down ? Theme.Hover : Theme.Sunken);
                fg = _hover ? Theme.Text : Theme.TextDim;
                int box = Theme.S(12);
                Icons.Draw(g, Icons.Kind.ChevronDown,
                    new Rectangle(Width - Theme.S(12) - box, (Height - box) / 2, box, box), Theme.TextMute, Theme.SF(1.4f));
            }
            else if (Primary)
            {
                Theme.FillRound(g, r, radius, _down ? Theme.AccentPressed : (_hover ? Theme.AccentHover : Theme.Accent));
                fg = Color.White;
            }
            else if (Danger)
            {
                if (_hover || _down) Theme.FillRound(g, r, radius, Theme.Alpha(Theme.Bad, 30));
                fg = _hover ? ColorTranslator.FromHtml("#F08C96") : Theme.TextDim;
            }
            else if (Ghost)
            {
                if (_hover || _down) Theme.FillRound(g, r, radius, Theme.Hover);
                fg = _hover ? Theme.Text : Theme.TextDim;
            }
            else
            {
                if (_hover || _down) Theme.FillRound(g, r, radius, _down ? Theme.Line : Theme.Hover);
                fg = _hover ? Theme.Text : Theme.TextDim;
            }

            if (IconKind != Icons.Kind.None && string.IsNullOrEmpty(Text))
            {
                int box = Theme.S(16);
                Icons.Draw(g, IconKind, new Rectangle((Width - box) / 2, (Height - box) / 2, box, box), fg, Theme.SF(1.4f));
                return;
            }

            Font f = Theme.T(Text, 10f, FontStyle.Regular);
            Rectangle tr = Field ? new Rectangle(r.X, r.Y, r.Width - Theme.S(14), r.Height) : r;
            TextRenderer.DrawText(g, Text, f, tr, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>输入框：凹槽底色 + 焦点细环，平时无描边</summary>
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
            BackColor = Theme.Sunken;
            Height = Theme.S(Theme.ControlH);
            Box = new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Theme.Sunken;
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.F(10f);
            Box.Location = new Point(Theme.S(10), Theme.S(10));
            Box.Enter += delegate { _focus = true; Invalidate(); };
            Box.Leave += delegate { _focus = false; Invalidate(); };
            Box.TextChanged += delegate { OnTextChanged(EventArgs.Empty); };
            Box.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) OnEnterKey(); };
            Box.HandleCreated += delegate { ApplyCue(); };
            Controls.Add(Box);
            Padding = new Padding(0);
        }

        /// <summary>【小问题】外部设置 Font 时同步给内部 TextBox，否则 .dirBox.Font = ... 不生效。</summary>
        public override Font Font
        {
            get { return base.Font; }
            set
            {
                base.Font = value;
                if (Box != null) Box.Font = value;
            }
        }

        public event EventHandler EnterKey;
        void OnEnterKey() { EventHandler h = EnterKey; if (h != null) h(this, EventArgs.Empty); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Box == null) return;
            Box.Width = Math.Max(10, Width - Theme.S(20));
            Box.Top = (Height - Box.PreferredHeight) / 2;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            Rectangle r = new Rectangle(0, 0, Width, Height);
            int radius = Theme.S(6);
            Theme.FillRound(g, r, radius, Theme.Sunken);
            if (_focus) Theme.DrawRound(g, new Rectangle(0, 0, Width - 1, Height - 1), radius, Theme.Accent, Theme.SF(1.2f));
        }
    }

    /// <summary>窗口标题栏按钮</summary>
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
            Size = Theme.S(44, 40);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            bool close = ButtonKind == Kind.Close;
            Color back = _hover ? (close ? Theme.Alpha(Theme.Bad, 38) : Theme.Hover) : Theme.Bg;
            g.Clear(back);
            Color fg = _hover ? (close ? ColorTranslator.FromHtml("#F08C96") : Theme.Text) : Theme.TextMute;
            int cx = Width / 2, cy = Height / 2, d = Theme.S(6);
            using (Pen p = new Pen(fg, Theme.SF(1.3f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (close) { g.DrawLine(p, cx - d, cy - d, cx + d, cy + d); g.DrawLine(p, cx + d, cy - d, cx - d, cy + d); }
                else if (ButtonKind == Kind.Minimize) g.DrawLine(p, cx - d, cy, cx + d, cy);
                else g.DrawRectangle(p, cx - d, cy - d, d * 2, d * 2);
            }
        }
    }

    /// <summary>侧栏导航项：选中态用底色 + 2px 竖条，不描边</summary>
    public sealed class NavItem : Control
    {
        public bool Active;
        bool _hover;
        public string IconGlyph = "";
        public int IconKind = -1;

        public NavItem()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = Theme.F(10f);
            Height = Theme.S(38);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        static readonly Icons.Kind[] Map =
        {
            Icons.Kind.Download, Icons.Kind.Branch, Icons.Kind.Globe,
            Icons.Kind.Sliders, Icons.Kind.Pin, Icons.Kind.Info
        };

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Sidebar);
            int pad = Theme.S(12);
            Rectangle pill = new Rectangle(pad, 0, Width - pad * 2, Height);
            if (Active) Theme.FillRound(g, pill, Theme.S(6), Theme.Hover);
            else if (_hover) Theme.FillRound(g, pill, Theme.S(6), ColorTranslator.FromHtml("#12161C"));

            if (Active)
                Theme.FillRound(g, new Rectangle(pad, Theme.S(9), Theme.S(2), Height - Theme.S(18)), Theme.S(1), Theme.Accent);

            Color fg = Active ? Theme.Text : (_hover ? Theme.TextDim : Theme.TextMute);
            if (IconKind >= 0 && IconKind < Map.Length)
            {
                int box = Theme.S(16);
                Icons.Draw(g, Map[IconKind], new Rectangle(pad + Theme.S(12), (Height - box) / 2, box, box), fg, Theme.SF(1.4f));
            }
            Ui.Text(g, Text, new Rectangle(pad + Theme.S(40), 0, Width - pad - Theme.S(48), Height), fg, UiRole.Body);
        }
    }

    /// <summary>开关：40×22，无描边</summary>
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
            Size = Theme.S(40, 22);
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
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bg = !Enabled ? Theme.Hover : (_on ? Theme.Accent : ColorTranslator.FromHtml("#2A313A"));
            using (GraphicsPath p = Theme.RoundRect(track, Height / 2))
            using (SolidBrush b = new SolidBrush(bg))
                g.FillPath(b, p);
            int d = Height - Theme.S(8);
            int x = _on ? Width - d - Theme.S(4) : Theme.S(4);
            using (SolidBrush b = new SolidBrush(Enabled ? Color.White : Theme.TextMute))
                g.FillEllipse(b, x, Theme.S(4), d, d);
        }
    }

    /// <summary>分段选择器：一个凹槽里排 2–4 项，选中项提亮，无描边</summary>
    public sealed class Segmented : Control
    {
        public string[] Items = new string[0];
        public int Selected;
        public event EventHandler Changed;
        int _hover = -1;
        int PadPx { get { return Theme.S(3); } }

        public Segmented()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Height = Theme.S(32);
        }

        public void SetItems(params string[] items)
        {
            Items = items ?? new string[0];
            Width = AutoWidth();
            Invalidate();
        }

        public int AutoWidth()
        {
            int w = PadPx * 2;
            for (int i = 0; i < Items.Length; i++) w += ItemWidth(i);
            return w;
        }

        int ItemWidth(int i)
        {
            return Ui.Measure(Items[i], UiRole.Small) + Theme.S(26);
        }

        Rectangle ItemRect(int i)
        {
            int x = PadPx;
            for (int k = 0; k < i; k++) x += ItemWidth(k);
            return new Rectangle(x, PadPx, ItemWidth(i), Height - PadPx * 2);
        }

        int Hit(Point p)
        {
            for (int i = 0; i < Items.Length; i++) if (ItemRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int h = Hit(e.Location);
                if (h >= 0 && h != Selected)
                {
                    Selected = h;
                    Invalidate();
                    EventHandler ev = Changed;
                    if (ev != null) ev(this, EventArgs.Empty);
                }
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            Theme.FillRound(g, new Rectangle(0, 0, Width, Height), Theme.S(7), Theme.Sunken);
            for (int i = 0; i < Items.Length; i++)
            {
                Rectangle r = ItemRect(i);
                if (i == Selected) Theme.FillRound(g, r, Theme.S(5), Theme.Hover);
                else if (i == _hover) Theme.FillRound(g, r, Theme.S(5), Theme.Alpha(Theme.Hover, 140));
                Color fg = i == Selected ? Theme.Text : Theme.TextMute;
                Ui.Text(g, Items[i], r, fg, UiRole.Small, Ui.Center);
            }
        }
    }

    /// <summary>进度轨：4px，无圆角夸张，只表达进度</summary>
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
            Height = Theme.S(4);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            int track = Math.Max(Theme.S(4), Height);
            Rectangle bg = new Rectangle(0, (Height - track) / 2, Width, track);
            using (SolidBrush b = new SolidBrush(Theme.Hover)) g.FillRectangle(b, bg);
            int w = (int)(Width * _value);
            if (w > 0)
                using (SolidBrush b = new SolidBrush(_color)) g.FillRectangle(b, 0, bg.Y, w, track);
        }
    }

    /// <summary>勾选框：16×16 无描边方块</summary>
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
            Height = Theme.S(24);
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
            int boxS = Theme.S(16);
            Rectangle box = new Rectangle(0, (Height - boxS) / 2, boxS, boxS);
            if (_checked)
            {
                Theme.FillRound(g, box, Theme.S(4), Theme.Accent);
                using (Pen p = new Pen(Color.White, Theme.SF(1.6f)))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawLines(p, new Point[] {
                        new Point(box.X + Theme.S(4), box.Y + Theme.S(8)),
                        new Point(box.X + Theme.S(7), box.Y + Theme.S(11)),
                        new Point(box.X + Theme.S(12), box.Y + Theme.S(5)) });
                }
            }
            else
            {
                Theme.FillRound(g, box, Theme.S(4), _hover ? Theme.Hover : Theme.Sunken);
            }
            Ui.Text(g, Text, new Rectangle(Theme.S(26), 0, Width - Theme.S(26), Height), Theme.TextDim, UiRole.Small);
        }
    }

    /// <summary>暗色下拉菜单渲染器（无描边、无图标列）</summary>
    public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? Theme.Text : Theme.TextDim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.TextMute;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle r = new Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2);
            if (e.Item.Selected) Theme.FillRound(e.Graphics, r, Theme.S(4), Theme.Hover);
            else base.OnRenderMenuItemBackground(e);
        }
    }

    public sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
        public override Color MenuBorder { get { return Theme.Line; } }
        public override Color MenuItemBorder { get { return Theme.Hover; } }
        public override Color MenuItemSelected { get { return Theme.Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Hover; } }
        public override Color MenuStripGradientBegin { get { return Theme.Card; } }
        public override Color MenuStripGradientEnd { get { return Theme.Card; } }
        public override Color SeparatorDark { get { return Theme.Line; } }
        public override Color SeparatorLight { get { return Theme.Line; } }
    }
}
