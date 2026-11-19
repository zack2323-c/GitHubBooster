using System;
using System.Drawing;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>添加/编辑自定义镜像的小窗口</summary>
    public sealed class MirrorDialog : Form
    {
        public MirrorDef Result;
        FlatTextBox _name, _prefix, _note;
        Label _err;
        readonly MirrorDef _editing;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public MirrorDialog(MirrorDef editing)
        {
            _editing = editing;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(460, 300);
            BackColor = Theme.Bg;
            ShowInTaskbar = false;
            DoubleBuffered = true;

            Panel cap = new Panel();
            cap.Height = 44;
            cap.Dock = DockStyle.Top;
            cap.BackColor = Theme.Sidebar;
            cap.MouseDown += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
            };
            cap.Paint += delegate (object s, PaintEventArgs e)
            {
                TextRenderer.DrawText(e.Graphics, editing == null ? "添加自定义镜像" : "编辑镜像",
                    Theme.F(10.5f, FontStyle.Bold), new Rectangle(18, 0, 300, 44), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            Controls.Add(cap);

            CaptionButton close = new CaptionButton();
            close.ButtonKind = CaptionButton.Kind.Close;
            close.Dock = DockStyle.Right;
            close.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            cap.Controls.Add(close);

            _name = Field("名称", 70);
            _prefix = Field("地址前缀", 130);
            _note = Field("说明（可空）", 190);

            _err = new Label();
            _err.ForeColor = Theme.Red;
            _err.Font = Theme.F(8.5f);
            _err.AutoSize = false;
            _err.Location = new Point(28, 236);
            _err.Size = new Size(400, 16);
            Controls.Add(_err);

            FlatButton cancel = new FlatButton();
            cancel.Text = "取消";
            cancel.Width = 84;
            cancel.Height = 32;
            cancel.Location = new Point(250, 258);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            FlatButton ok = new FlatButton();
            ok.Text = editing == null ? "添加" : "保存";
            ok.Primary = true;
            ok.Width = 84;
            ok.Height = 32;
            ok.Location = new Point(344, 258);
            ok.Click += delegate { Confirm(); };
            Controls.Add(ok);

            if (editing != null)
            {
                _name.Text = editing.Name;
                _prefix.Text = editing.Prefix;
                _note.Text = editing.Note;
            }
            else
            {
                _prefix.Text = "https://";
            }
            AcceptButton = null;
            KeyPreview = true;
            KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
                else if (e.KeyCode == Keys.Enter) Confirm();
            };
        }

        FlatTextBox Field(string label, int top)
        {
            Label l = new Label();
            l.Text = label;
            l.ForeColor = Theme.TextDim;
            l.Font = Theme.F(8.5f);
            l.AutoSize = true;
            l.Location = new Point(28, top);
            Controls.Add(l);

            FlatTextBox t = new FlatTextBox();
            t.Location = new Point(28, top + 18);
            t.Width = 400;
            t.Height = 34;
            t.Font = Theme.F(9.5f);
            Controls.Add(t);
            return t;
        }

        void Confirm()
        {
            string name = _name.Text.Trim();
            string prefix = _prefix.Text.Trim().TrimEnd('/');
            string note = _note.Text.Trim();

            if (name.Length == 0)
            {
                // 名字留空就用域名当名字
                try { name = new Uri(prefix).Host; } catch { name = "mirror"; }
            }
            if (!prefix.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !prefix.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                _err.Text = "地址要以 http:// 或 https:// 开头";
                return;
            }
            Uri u;
            if (!Uri.TryCreate(prefix, UriKind.Absolute, out u) || string.IsNullOrEmpty(u.Host))
            {
                _err.Text = "地址格式不对，例如：https://gh.example.com";
                return;
            }
            if (prefix.IndexOf("github.com", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _err.Text = "这里要填镜像站的前缀，不是 github.com 的地址";
                return;
            }

            if (_editing != null)
            {
                _editing.Name = name;
                _editing.Prefix = prefix;
                _editing.Note = note;
                Result = _editing;
            }
            else
            {
                Result = new MirrorDef(name, prefix, note);
                Result.Builtin = false;
                Result.Enabled = true;
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(Theme.Border))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }
}
