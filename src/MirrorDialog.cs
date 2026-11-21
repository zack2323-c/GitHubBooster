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
            BackColor = Theme.Bg;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            ClientSize = Theme.S(540, 440);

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
                TextRenderer.DrawText(e.Graphics, editing == null ? "添加自定义镜像" : "编辑镜像",
                    Theme.F(11f, FontStyle.Bold), new Rectangle(Theme.S(24), 0, Width - Theme.S(90), cap.Height), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            Controls.Add(cap);

            CaptionButton close = new CaptionButton();
            close.ButtonKind = CaptionButton.Kind.Close;
            close.Dock = DockStyle.Right;
            close.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            cap.Controls.Add(close);

            _name = Field("名称", 72);
            _prefix = Field("地址前缀", 160);
            _note = Field("说明（可空）", 248);

            _err = new Label();
            _err.ForeColor = Theme.Red;
            _err.Font = Theme.F(9.5f);
            _err.AutoSize = false;
            _err.Location = new Point(Theme.S(32), Theme.S(336));
            _err.Size = Theme.S(476, 22);
            Controls.Add(_err);

            FlatButton cancel = new FlatButton();
            cancel.Text = "取消";
            cancel.Width = Theme.S(100);
            cancel.Height = Theme.S(40);
            cancel.Location = new Point(Theme.S(288), Theme.S(372));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            FlatButton ok = new FlatButton();
            ok.Text = editing == null ? "添加" : "保存";
            ok.Primary = true;
            ok.Width = Theme.S(100);
            ok.Height = Theme.S(40);
            ok.Location = new Point(Theme.S(400), Theme.S(372));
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
            l.Font = Theme.F(9.5f);
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Location = new Point(Theme.S(32), Theme.S(top));
            l.Size = Theme.S(200, 24);
            Controls.Add(l);

            FlatTextBox t = new FlatTextBox();
            t.Location = new Point(Theme.S(32), Theme.S(top + 26));
            t.Width = Theme.S(476);
            t.Height = Theme.S(46);
            t.Font = Theme.F(10f);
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
