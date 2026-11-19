using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;

namespace GhBooster
{
    public static class IconFactory
    {
        static Icon _appIcon;
        static Icon _trayOn;
        static Icon _trayOff;
        static Image _logo;
        static Image _settings;

        static Image LoadRes(string name)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(name))
                {
                    if (s == null) return null;
                    return new Bitmap(s);
                }
            }
            catch (Exception ex) { Util.Log("读取资源失败 " + name + ": " + ex.Message); return null; }
        }

        public static Image Logo()
        {
            if (_logo == null) _logo = LoadRes("GhBooster.app.png");
            return _logo;
        }

        public static Image SettingsIcon()
        {
            if (_settings == null) _settings = LoadRes("GhBooster.settings.png");
            return _settings;
        }

        /// <summary>托盘图标：加速运行时是闪电猫，未运行是常态猫</summary>
        public static Icon TrayIcon(bool running)
        {
            Icon cached = running ? _trayOn : _trayOff;
            if (cached != null) return cached;
            Image img = LoadRes(running ? "GhBooster.tray_on.png" : "GhBooster.tray_off.png");
            if (img == null) return AppIcon();
            Bitmap bmp = new Bitmap(img, 32, 32);
            Icon ic = Icon.FromHandle(bmp.GetHicon());
            if (running) _trayOn = ic; else _trayOff = ic;
            return ic;
        }

        public static Icon AppIcon()
        {
            if (_appIcon != null) return _appIcon;
            // 直接用 exe 自己嵌入的图标，保证任务栏/标题栏和文件图标一致
            try
            {
                Icon ic = Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath);
                if (ic != null) { _appIcon = ic; return ic; }
            }
            catch { }
            Image img = LoadRes("GhBooster.app.png");
            if (img != null)
            {
                Bitmap b = new Bitmap(img, 64, 64);
                _appIcon = Icon.FromHandle(b.GetHicon());
                return _appIcon;
            }
            Bitmap fallback = Render(64);
            _appIcon = Icon.FromHandle(fallback.GetHicon());
            return _appIcon;
        }

        /// <summary>PIL 生成的图标缺失时的兜底：画一个圆角方块</summary>
        static Bitmap Render(int size)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                int r = size / 4;
                using (GraphicsPath p = Theme.RoundRect(new Rectangle(1, 1, size - 2, size - 2), r))
                using (LinearGradientBrush br = new LinearGradientBrush(
                    new Rectangle(0, 0, size, size),
                    ColorTranslator.FromHtml("#2F81F7"),
                    ColorTranslator.FromHtml("#1F4FD8"), 45f))
                    g.FillPath(br, p);
                float sc = size / 64f;
                using (Pen pen = new Pen(Color.White, 5f * sc))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, 32 * sc, 16 * sc, 32 * sc, 44 * sc);
                    g.DrawLine(pen, 22 * sc, 36 * sc, 32 * sc, 46 * sc);
                    g.DrawLine(pen, 42 * sc, 36 * sc, 32 * sc, 46 * sc);
                }
            }
            return bmp;
        }
    }
}
