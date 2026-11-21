using System;
using System.Drawing;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// 软件内的深色确认框（无边框），用于"两个开关只能开一个"这类必须让用户选的情况。
    /// </summary>
    public sealed class ConfirmDialog : Form
    {
        bool _ok;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public static bool Ask(IWin32Window owner, string title, string message,
                               string primaryText, string cancelText)
        {
            using (ConfirmDialog d = new ConfirmDialog(title, message, primaryText, cancelText))
                return d.ShowDialog(owner) == DialogResult.OK;
        }

        ConfirmDialog(string title, string message, string primaryText, string cancelText)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ShowInTaskbar = false;
            DoubleBuffered = true;

            int pad = Theme.S(32);
            int textW = Theme.S(464);
            Font bodyFont = Theme.F(10f);
            Size textSize = TextRenderer.MeasureText(message, bodyFont,
                new Size(textW, Theme.S(1000)), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            int bodyH = Math.Max(Theme.S(40), textSize.Height);

            int okW = Math.Max(Theme.S(110), TextRenderer.MeasureText(primaryText, Theme.F(10f)).Width + Theme.S(36));
            int cancelW = Math.Max(Theme.S(96), TextRenderer.MeasureText(cancelText, Theme.F(10f)).Width + Theme.S(36));
            int btnY = Theme.S(48 + 20) + bodyH + Theme.S(20);
            Width = Math.Max(Theme.S(520), pad * 2 + Math.Max(textW, okW + Theme.S(10) + cancelW));
            Height = btnY + Theme.S(40) + Theme.S(26);

            Panel cap = new Panel();
            cap.Height = Theme.S(48);
            cap.Dock = DockStyle.Top;
            cap.BackColor = Theme.Sidebar;
            cap.MouseDown += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
            };
            cap.Paint += delegate (object s, PaintEventArgs e)
            {
                TextRenderer.DrawText(e.Graphics, title, Theme.F(11f, FontStyle.Bold),
                    new Rectangle(Theme.S(24), 0, Width - Theme.S(80), cap.Height), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            Controls.Add(cap);

            CaptionButton close = new CaptionButton();
            close.ButtonKind = CaptionButton.Kind.Close;
            close.Dock = DockStyle.Right;
            close.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            cap.Controls.Add(close);

            Label body = new Label();
            body.Text = message;
            body.ForeColor = Theme.TextDim;
            body.Font = bodyFont;
            body.AutoSize = false;
            body.Location = new Point(pad, Theme.S(68));
            body.Size = new Size(Width - pad * 2, bodyH);
            Controls.Add(body);

            FlatButton cancel = new FlatButton();
            cancel.Text = cancelText;
            cancel.Width = cancelW;
            cancel.Height = Theme.S(40);
            cancel.Location = new Point(Width - pad - okW - Theme.S(10) - cancelW, btnY);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            FlatButton ok = new FlatButton();
            ok.Text = primaryText;
            ok.Primary = true;
            ok.Width = okW;
            ok.Height = Theme.S(40);
            ok.Location = new Point(Width - pad - okW, btnY);
            ok.Click += delegate { _ok = true; DialogResult = DialogResult.OK; Close(); };
            Controls.Add(ok);

            KeyPreview = true;
            KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
                else if (e.KeyCode == Keys.Enter) { _ok = true; DialogResult = DialogResult.OK; Close(); }
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(Theme.Border))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }
}
