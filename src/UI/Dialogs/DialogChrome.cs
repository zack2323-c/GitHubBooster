using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// 软件内对话框的标题栏（暗色、可拖动、右上角关闭）。
    /// ConfirmDialog / MirrorDialog 共用这一份，避免两段一模一样的面板代码。
    /// </summary>
    internal static class DialogChrome
    {
        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>给对话框挂上标题栏；titleRightMargin 控制标题右侧留白（不同对话框按钮宽度不同）。</summary>
        public static Panel Attach(Form form, string title, int titleRightMargin = 80)
        {
            Panel cap = new Panel();
            cap.Height = Theme.S(48);
            cap.Dock = DockStyle.Top;
            cap.BackColor = Theme.Sidebar;
            cap.MouseDown += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(form.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
            };
            cap.Paint += delegate (object s, PaintEventArgs e)
            {
                TextRenderer.DrawText(e.Graphics, title, Theme.F(11f, FontStyle.Bold),
                    new Rectangle(Theme.S(24), 0, cap.Width - Theme.S(titleRightMargin), cap.Height), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            form.Controls.Add(cap);

            CaptionButton close = new CaptionButton();
            close.ButtonKind = CaptionButton.Kind.Close;
            close.Dock = DockStyle.Right;
            close.Click += delegate { form.DialogResult = DialogResult.Cancel; form.Close(); };
            cap.Controls.Add(close);
            return cap;
        }
    }
}
