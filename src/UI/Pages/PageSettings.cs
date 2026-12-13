using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>镜像表格的一行：勾选 / 名称+前缀 / 延迟条 / 编辑·删除。</summary>
    public sealed class MirrorRowView : Control
    {
        public MirrorDef Mirror;
        public event EventHandler EditRequested;
        public event EventHandler DeleteRequested;
        public event EventHandler ToggleRequested;

        bool _hover;
        int _hot = -1;
        Rectangle _rCheck, _rEdit, _rDel;
        const int MaxMs = 800;

        public MirrorRowView(MirrorDef m)
        {
            Mirror = m;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = Theme.S(44);
            BackColor = Theme.Card;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != _hot) { _hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _hot = -1; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }

        int Hit(Point p)
        {
            if (_rCheck.Contains(p)) return 0;
            if (_rEdit.Contains(p)) return 1;
            if (_rDel.Contains(p)) return 2;
            return -1;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h == 0) { EventHandler x = ToggleRequested; if (x != null) x(this, EventArgs.Empty); }
            else if (h == 1) { EventHandler x = EditRequested; if (x != null) x(this, EventArgs.Empty); }
            else if (h == 2) { EventHandler x = DeleteRequested; if (x != null) x(this, EventArgs.Empty); }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Card);
            if (_hover) Theme.FillRound(g, new Rectangle(0, 1, Width, Height - 2), Theme.S(6), Theme.Alpha(Theme.Hover, 140));

            int pad = Theme.S(4);

            // 勾选
            _rCheck = new Rectangle(pad, (Height - Theme.S(16)) / 2, Theme.S(16), Theme.S(16));
            if (Mirror.Enabled)
            {
                Theme.FillRound(g, _rCheck, Theme.S(4), Theme.Accent);
                using (Pen p = new Pen(Color.White, Theme.SF(1.6f)))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.DrawLines(p, new Point[] {
                        new Point(_rCheck.X + Theme.S(4), _rCheck.Y + Theme.S(8)),
                        new Point(_rCheck.X + Theme.S(7), _rCheck.Y + Theme.S(11)),
                        new Point(_rCheck.X + Theme.S(12), _rCheck.Y + Theme.S(5)) });
                }
            }
            else Theme.FillRound(g, _rCheck, Theme.S(4), Theme.Sunken);

            // 操作按钮（hover 才显现，避免静态噪音）
            _rEdit = new Rectangle(Width - Theme.S(56), (Height - Theme.S(26)) / 2, Theme.S(26), Theme.S(26));
            _rDel = new Rectangle(Width - Theme.S(28), (Height - Theme.S(26)) / 2, Theme.S(26), Theme.S(26));
            if (_hover)
            {
                if (_hot == 1) Theme.FillRound(g, _rEdit, Theme.S(5), Theme.Hover);
                if (_hot == 2) Theme.FillRound(g, _rDel, Theme.S(5), Theme.Alpha(Theme.Bad, 34));
                Icons.Draw(g, Icons.Kind.Sliders, new Rectangle(_rEdit.X + Theme.S(5), _rEdit.Y + Theme.S(5), Theme.S(16), Theme.S(16)), Theme.TextMute, Theme.SF(1.4f));
                if (!Mirror.Builtin)
                    Icons.Draw(g, Icons.Kind.Trash, new Rectangle(_rDel.X + Theme.S(5), _rDel.Y + Theme.S(5), Theme.S(16), Theme.S(16)),
                        _hot == 2 ? Theme.Bad : Theme.TextMute, Theme.SF(1.4f));
            }
            else
            {
                _rDel = Mirror.Builtin ? Rectangle.Empty : _rDel;
            }

            // 延迟条与数值（0–800ms 轴）：与名称同一行，不压住下面的前缀行
            int valW = Theme.S(62);
            int valX = Width - Theme.S(20) - valW;
            int barW = Theme.S(80);
            int barX = valX - Theme.S(16) - barW;
            Color lc = Theme.TextMute;
            string lat;
            if (Mirror.LatencyMs >= 0)
            {
                lat = Mirror.LatencyMs + " ms";
                lc = Mirror.LatencyMs >= MaxMs * 0.85 ? Theme.Bad : (Mirror.LatencyMs >= 400 ? Theme.Warn : Theme.TextDim);
                Chart.Latency(g, new Rectangle(barX, Theme.S(4), barW, Theme.S(12)), Mirror.LatencyMs, MaxMs, lc);
            }
            else
            {
                lat = Mirror.LastProbe != DateTime.MinValue ? "超时" : "—";
                if (Mirror.LastProbe != DateTime.MinValue) lc = Theme.Bad;
            }
            Ui.Text(g, lat, new Rectangle(valX, 0, valW, Theme.S(24)), lc, UiRole.MonoSmall, Ui.Right);

            // 名称 + 地址（两行都要给足行高，否则 g/y 的下缘会被切）
            Color nameC = Mirror.Enabled ? Theme.Text : Theme.TextMute;
            Ui.Text(g, Mirror.Name, new Rectangle(pad + Theme.S(26), Theme.S(4), barX - pad - Theme.S(36), Theme.S(21)), nameC, UiRole.Body);
            Ui.Text(g, Mirror.Prefix, new Rectangle(pad + Theme.S(26), Theme.S(25), barX - pad - Theme.S(36), Theme.S(17)), Theme.TextMute, UiRole.MonoSmall);

            Theme.Hair(g, Theme.S(8), Height - 1, Width - Theme.S(8));
        }
    }

    public sealed class PageSettings : PageBase
    {
        readonly MainForm _main;
        WheelScrollFilter _wheel;
        Panel _body;
        Panel _card1, _card2;
        Toggle _tAutoStart, _tTray, _tClipboard, _tAutoRefreshHosts, _tAutoSelect;
        Segmented _seg;
        FlatButton _btnAdd, _btnProbe, _btnLog, _btnData, _btnDnsFix, _btnDnsRestore;
        Label _lblCard2Caption;
        string _mirrorTab = "dl";
        readonly List<MirrorRowView> _rowViews = new List<MirrorRowView>();
        int _bodyOffset;
        int _bodyContentH;

        const int Card1H = 232;
        const int TableTop = 150;      // 卡片 2 内表格起始 Y
        const int RowH = 46;

        public PageSettings(MainForm main)
        {
            _main = main;
            Title = "设置";
            Subtitle = "启动项 · 剪贴板监听 · hosts 定时刷新 · 镜像节点";

            _body = new Panel();
            _body.BackColor = Theme.Bg;
            _body.Paint += delegate (object s, PaintEventArgs e) { PaintScrollBar(e.Graphics); };
            Controls.Add(_body);

            // ---------------- 常规 ----------------
            _card1 = new Panel();
            _card1.BackColor = Theme.Card;
            _card1.Paint += delegate (object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Theme.CardBox(g, _card1.ClientRectangle, Theme.S(10));
                Ui.Text(g, "常规", Theme.R(24, 20, 200, 24), Theme.Text, UiRole.H2);
                Ui.Text(g, "开机与系统集成", Theme.R(24, 48, 240, 16), Theme.TextMute, UiRole.Caption);
            };
            _body.Controls.Add(_card1);

            _tTray = AddToggle("关闭时最小化到托盘");
            _tAutoStart = AddToggle("开机自动启动");
            _tClipboard = AddToggle("监听剪贴板（复制链接自动填入）");
            _tAutoRefreshHosts = AddToggle("定时更换 IP（每 " + MainForm.REFRESH_MINUTES + " 分钟）");

            _tTray.Changed += delegate { _main.Settings.MinimizeToTray = _tTray.On; SettingsService.Save(_main.Settings); };
            _tAutoStart.Changed += delegate { _main.Settings.AutoStart = _tAutoStart.On; _main.ApplySettings(); };
            _tClipboard.Changed += delegate { _main.Settings.WatchClipboard = _tClipboard.On; SettingsService.Save(_main.Settings); };
            _tAutoRefreshHosts.Changed += delegate
            {
                _main.Settings.AutoRefreshHosts = _tAutoRefreshHosts.On;
                SettingsService.Save(_main.Settings);
                _main.OnAutoRefreshHostsChanged();
                _main.Toast(_tAutoRefreshHosts.On ? "已开启定时更换 IP" : "已关闭定时更换 IP（仅手动刷新）");
            };

            _btnDnsFix = new FlatButton();
            _btnDnsFix.Text = "检查 DNS";
            _btnDnsFix.Click += delegate { FixDns(); };
            _card1.Controls.Add(_btnDnsFix);

            _btnDnsRestore = new FlatButton();
            _btnDnsRestore.Text = "还原 DNS";
            _btnDnsRestore.Click += delegate { RestoreDns(); };
            _card1.Controls.Add(_btnDnsRestore);

            // ---------------- 镜像节点 ----------------
            _card2 = new Panel();
            _card2.BackColor = Theme.Card;
            _card2.Paint += delegate (object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Theme.CardBox(g, _card2.ClientRectangle, Theme.S(10));
                Ui.Text(g, "镜像节点", Theme.R(24, 20, 200, 24), Theme.Text, UiRole.H2);
                DrawTableHead(g);
            };
            _body.Controls.Add(_card2);

            _lblCard2Caption = new Label();
            _lblCard2Caption.AutoSize = false;
            _lblCard2Caption.Font = Theme.F(8.75f);
            _lblCard2Caption.ForeColor = Theme.TextMute;
            _lblCard2Caption.BackColor = Theme.Card;
            _lblCard2Caption.TextAlign = ContentAlignment.MiddleLeft;
            _card2.Controls.Add(_lblCard2Caption);

            _btnProbe = new FlatButton();
            _btnProbe.Text = "测速";
            _btnProbe.Click += delegate { ProbeMirrors(); };
            _card2.Controls.Add(_btnProbe);

            _btnLog = new FlatButton();
            _btnLog.Text = "打开日志";
            _btnLog.Click += delegate { PageAbout.OpenLogAction(this); };
            _card2.Controls.Add(_btnLog);

            _btnData = new FlatButton();
            _btnData.Text = "数据目录";
            _btnData.Click += delegate { PageAbout.OpenDataAction(this); };
            _card2.Controls.Add(_btnData);

            _seg = new Segmented();
            _seg.SetItems("下载镜像", "Git 镜像");
            _seg.Changed += delegate { SetMirrorTab(_seg.Selected == 0 ? "dl" : "git"); };
            _card2.Controls.Add(_seg);

            _btnAdd = new FlatButton();
            _btnAdd.Text = "添加节点";
            _btnAdd.Click += delegate { AddMirror(); };
            _card2.Controls.Add(_btnAdd);

            _tAutoSelect = AddToggleOnCard("自动优选（延迟最低）", _card2);
            _tAutoSelect.Changed += delegate
            {
                _main.Settings.MirrorAutoSelect = _tAutoSelect.On;
                SettingsService.Save(_main.Settings);
                _main.Toast(_tAutoSelect.On ? "已开启镜像自动优选" : "已关闭镜像自动优选");
            };

            _mirrorTab = _main.Settings.MirrorTab == "git" ? "git" : "dl";
            _seg.Selected = _mirrorTab == "git" ? 1 : 0;

            Resize += delegate { DoLayout(); };
            DoLayout();
            LoadValues();
        }

        Toggle AddToggle(string text)
        {
            Toggle t = new Toggle();
            _card1.Controls.Add(t);
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Theme.Text;
            l.Font = Theme.F(10f);
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.BackColor = Theme.Card;
            l.Tag = t;
            _card1.Controls.Add(l);
            t.Tag = l;
            return t;
        }

        Toggle AddToggleOnCard(string text, Panel card)
        {
            Toggle t = new Toggle();
            card.Controls.Add(t);
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Theme.TextDim;
            l.Font = Theme.F(9.5f);
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.BackColor = Theme.Card;
            card.Controls.Add(l);
            t.Tag = new[] { l };
            return t;
        }

        void DrawTableHead(Graphics g)
        {
            int w = _card2.Width;
            int y = Theme.S(126);
            Rectangle dom, ip, lat;
            Columns(w, out dom, out ip, out lat);
            Ui.Text(g, "节点 / 前缀", new Rectangle(dom.X, y, dom.Width, Theme.S(24)), Theme.TextMute, UiRole.Caption);
            // 刻度说明贴着数值列右端，和下面的"– / 12 ms"同一竖直轴
            int hdrRight = w - Theme.S(40);
            Ui.Text(g, "延迟 0–800 ms", new Rectangle(hdrRight - Theme.S(180), y, Theme.S(180), Theme.S(24)),
                Theme.TextMute, UiRole.Caption, Ui.Right);
            Theme.Hair(g, Theme.S(24), y + Theme.S(24), w - Theme.S(24));
        }

        static void Columns(int w, out Rectangle dom, out Rectangle ip, out Rectangle lat)
        {
            int pad = Theme.S(24);
            int barW = Theme.S(84);
            int valW = Theme.S(72);
            lat = new Rectangle(w - pad - Theme.S(76) - barW, 0, barW + valW + Theme.S(76), 0);
            ip = Rectangle.Empty;
            dom = new Rectangle(pad + Theme.S(4), 0, Math.Max(Theme.S(160), lat.X - pad - Theme.S(20)), 0);
        }

        void LoadValues()
        {
            _tTray.On = _main.Settings.MinimizeToTray;
            _tAutoStart.On = _main.Settings.AutoStart;
            _tClipboard.On = _main.Settings.WatchClipboard;
            _tAutoSelect.On = _main.Settings.MirrorAutoSelect;
            _tAutoRefreshHosts.On = _main.Settings.AutoRefreshHosts;
        }

        // ---------------------------------------------------------------- 布局

        void DoLayout()
        {
            if (_body == null || _card1 == null) return;

            int bodyTop = Theme.S(ContentTop);
            _body.Bounds = new Rectangle(0, bodyTop, Math.Max(1, Width),
                Math.Max(Theme.S(120), Height - bodyTop - Theme.S(Theme.CardPad)));

            int cw = Math.Max(Theme.S(360), Width - Theme.S(Theme.Gutter * 2));
            _card1.Width = cw;
            _card1.Height = Theme.S(Card1H);
            _card2.Width = cw;

            // --- 常规卡片 ---
            int colW = (cw - Theme.S(Theme.CardPad * 2) - Theme.S(Theme.Gap)) / 2;
            PlaceToggle(_tTray, Theme.S(Theme.CardPad), Theme.S(84), colW);
            PlaceToggle(_tClipboard, Theme.S(Theme.CardPad) + colW + Theme.S(Theme.Gap), Theme.S(84), colW);
            PlaceToggle(_tAutoStart, Theme.S(Theme.CardPad), Theme.S(132), colW);
            PlaceToggle(_tAutoRefreshHosts, Theme.S(Theme.CardPad) + colW + Theme.S(Theme.Gap), Theme.S(132), colW);

            _btnDnsFix.Width = Theme.S(104); _btnDnsFix.Height = Theme.S(30);
            _btnDnsFix.Location = new Point(Theme.S(Theme.CardPad), Theme.S(180));
            _btnDnsRestore.Width = Theme.S(92); _btnDnsRestore.Height = Theme.S(30);
            _btnDnsRestore.Location = new Point(_btnDnsFix.Right + Theme.S(Theme.Tight), Theme.S(180));

            // --- 镜像卡片头部 ---
            int pad24 = Theme.S(Theme.CardPad);
            int right = cw - pad24;
            int hy = Theme.S(18);
            _btnData.Width = Theme.S(80); _btnData.Height = Theme.S(26);
            _btnData.Location = new Point(right - _btnData.Width, hy);
            _btnLog.Width = Theme.S(80); _btnLog.Height = Theme.S(26);
            _btnLog.Location = new Point(_btnData.Left - Theme.S(Theme.Tight) - _btnLog.Width, hy);
            _btnProbe.Width = Theme.S(56); _btnProbe.Height = Theme.S(26);
            _btnProbe.Location = new Point(_btnLog.Left - Theme.S(Theme.Tight) - _btnProbe.Width, hy);

            _lblCard2Caption.Bounds = new Rectangle(pad24, Theme.S(52), Math.Max(Theme.S(160), _btnProbe.Left - pad24 - Theme.S(16)), Theme.S(16));

            _seg.Height = Theme.S(32);
            _seg.Width = _seg.AutoWidth();
            _seg.Location = new Point(pad24, Theme.S(84));

            int autoX = _seg.Right + Theme.S(28);
            _tAutoSelect.Location = new Point(autoX, Theme.S(93));
            Control[] al = _tAutoSelect.Tag as Control[];
            if (al != null && al.Length > 0)
                al[0].Bounds = new Rectangle(autoX + Theme.S(52), Theme.S(84), Theme.S(170), Theme.S(32));

            _btnAdd.Width = Theme.S(96); _btnAdd.Height = Theme.S(32);
            _btnAdd.Location = new Point(cw - pad24 - _btnAdd.Width, Theme.S(84));

            // --- 行 ---
            int count = _rowViews.Count;
            _card2.Height = Theme.S(TableTop + Math.Max(1, count) * RowH + 16);
            int y = Theme.S(TableTop);
            foreach (MirrorRowView r in _rowViews)
            {
                r.Bounds = new Rectangle(pad24 - Theme.S(4), y, cw - (pad24 - Theme.S(4)) * 2, Theme.S(RowH));
                y += Theme.S(RowH);
            }

            int card2Top = Card1H + Theme.Gap;
            _bodyContentH = Theme.S(card2Top) + _card2.Height + Theme.S(Theme.CardPad);
            ClampBodyOffset();
            _card1.Top = -_bodyOffset;
            _card2.Top = Theme.S(card2Top) - _bodyOffset;
            _card1.Left = Theme.S(Theme.Gutter);
            _card2.Left = Theme.S(Theme.Gutter);
            UpdateScrollBar();
        }

        /// <summary>右侧细条：不占布局宽度，直接画在 body 上（卡片留了 32 栅格，不会盖住）。</summary>
        void PaintScrollBar(Graphics g)
        {
            if (_body == null) return;
            int max = BodyScrollMax();
            if (max <= 0) return;
            int viewH = _body.ClientSize.Height;
            if (viewH <= 0) return;
            int barH = Math.Max(Theme.S(28), (int)(viewH * (viewH / (double)(viewH + max))));
            int travel = viewH - barH;
            int top = _bodyOffset <= 0 ? 0 : (int)(travel * (_bodyOffset / (double)max));
            int w = Theme.S(4);
            Theme.FillRound(g, new Rectangle(_body.ClientSize.Width - Theme.S(10) - w, top, w, barH), w / 2, Theme.Alpha(Theme.TextMute, 150));
        }

        void UpdateScrollBar()
        {
            if (_body == null) return;
            _body.Invalidate();
        }

        void PlaceToggle(Toggle t, int x, int y, int w)
        {
            if (t == null) return;
            t.Location = new Point(x, y + Theme.S(5));
            Label l = t.Tag as Label;
            if (l != null) l.Bounds = new Rectangle(x + Theme.S(52), y, w - Theme.S(52), Theme.S(30));
        }

        int BodyScrollMax() { return Math.Max(0, _bodyContentH - _body.ClientSize.Height); }

        void ClampBodyOffset()
        {
            int max = BodyScrollMax();
            if (max <= 0) _bodyOffset = 0;
            else if (_bodyOffset > max) _bodyOffset = max;
            else if (_bodyOffset < 0) _bodyOffset = 0;
        }

        bool ScrollBody(int delta)
        {
            int max = BodyScrollMax();
            if (max <= 0) { _bodyOffset = 0; return false; }
            int next = _bodyOffset + delta;
            if (next < 0) next = 0;
            if (next > max) next = max;
            if (next == _bodyOffset) return false;
            _bodyOffset = next;
            _card1.Top = -_bodyOffset;
            _card2.Top = Theme.S(Card1H + Theme.Gap) - _bodyOffset;
            _body.Invalidate();
            UpdateScrollBar();
            return true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_wheel == null) _wheel = new WheelScrollFilter(this, _body, delegate { return _body != null && BodyScrollMax() > 0; }, ScrollBody);
            Application.AddMessageFilter(_wheel);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_wheel != null) Application.RemoveMessageFilter(_wheel);
            base.OnHandleDestroyed(e);
        }

        // ---------------------------------------------------------------- 镜像列表

        public void RebuildMirrors()
        {
            foreach (MirrorRowView r in _rowViews) { _card2.Controls.Remove(r); r.Dispose(); }
            _rowViews.Clear();

            int enabled = 0, total = 0;
            foreach (MirrorDef m in _main.Settings.Mirrors)
            {
                if ((m.Kind ?? "dl") != _mirrorTab) continue;
                total++;
                if (m.Enabled) enabled++;
                MirrorRowView row = new MirrorRowView(m);
                MirrorDef mm = m;
                row.ToggleRequested += delegate
                {
                    mm.Enabled = !mm.Enabled;
                    SettingsService.Save(_main.Settings);
                    UpdateCaption();
                    row.Invalidate();
                    _main.OnLineModeChanged();
                };
                row.EditRequested += delegate { EditMirror(mm); };
                row.DeleteRequested += delegate { DeleteMirror(mm); };
                _card2.Controls.Add(row);
                _rowViews.Add(row);
            }

            UpdateCaption();
            DoLayout();
            _card2.Invalidate();
            _card1.Invalidate();
        }

        void UpdateCaption()
        {
            if (_lblCard2Caption == null) return;
            int enabled = 0, total = 0;
            foreach (MirrorDef m in _main.Settings.Mirrors)
            {
                if ((m.Kind ?? "dl") != _mirrorTab) continue;
                total++;
                if (m.Enabled) enabled++;
            }
            string kind = _mirrorTab == "git" ? "Git 镜像" : "下载镜像";
            _lblCard2Caption.Text = kind + " · 启用 " + enabled + " / " + total + " · 请求按前缀重写";
        }

        void SetMirrorTab(string kind)
        {
            _mirrorTab = kind;
            _main.Settings.MirrorTab = kind;
            SettingsService.Save(_main.Settings);
            _seg.Selected = kind == "git" ? 1 : 0;
            _seg.Invalidate();
            RebuildMirrors();
        }

        // ---------------------------------------------------------------- 动作
        //
        // 注意：DNS 这几个动作背后是 netsh / nslookup / ipconfig，每个都要起一个子进程
        // 并等它退出（超时 5–8 秒）。以前全部同步跑在 UI 线程上，点一下整个窗口会
        // 几秒钟不响应、不重绘（用户感受就是"卡死"）。统一改成后台线程执行 + 按钮置灰，
        // 结果再 BeginInvoke 回 UI 线程提示。

        void FixDns()
        {
            if (!_btnDnsFix.Enabled) return;
            _btnDnsFix.Enabled = false;
            _btnDnsRestore.Enabled = false;
            _btnDnsFix.Text = "检查中…";

            System.Threading.Tasks.Task.Run(delegate
            {
                DnsRepair.Result r = DnsRepair.Check();
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        _btnDnsFix.Enabled = true;
                        _btnDnsRestore.Enabled = true;
                        _btnDnsFix.Text = "检查 DNS";
                        _main.Toast(r.Summary());
                        if (!r.Polluted && r.SystemOk) return;
                        if (!ElevationService.IsAdmin())
                        {
                            _main.Toast("修改 DNS 需要管理员权限：请右键以管理员身份运行");
                            return;
                        }
                        bool go = ConfirmDialog.Ask(FindForm(),
                            "DNS 污染修复",
                            r.Summary() + "\n\n是否把网卡「" + r.Adapter + "」的 DNS 改为 223.5.5.5 / 119.29.29.29？\n原 DNS 会被记录，可用「还原 DNS」恢复。",
                            "修复 DNS", "取消");
                        if (!go) return;
                        ApplyPublicDns();
                    }));
                }
                catch { }
            });
        }

        void ApplyPublicDns()
        {
            _btnDnsFix.Enabled = false;
            _btnDnsRestore.Enabled = false;
            _btnDnsFix.Text = "修复中…";

            System.Threading.Tasks.Task.Run(delegate
            {
                string detail;
                string err = DnsRepair.SetPublicDns(out detail);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        _btnDnsFix.Enabled = true;
                        _btnDnsRestore.Enabled = true;
                        _btnDnsFix.Text = "检查 DNS";
                        _main.Toast(string.IsNullOrEmpty(err) ? "DNS 已修复：" + detail : err);
                    }));
                }
                catch { }
            });
        }

        void RestoreDns()
        {
            if (!ElevationService.IsAdmin()) { _main.Toast("需要管理员权限：请右键以管理员身份运行"); return; }
            if (!_btnDnsRestore.Enabled) return;
            _btnDnsRestore.Enabled = false;
            _btnDnsFix.Enabled = false;
            _btnDnsRestore.Text = "还原中…";

            System.Threading.Tasks.Task.Run(delegate
            {
                string detail;
                string err = DnsRepair.RestoreDns(out detail);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        _btnDnsRestore.Enabled = true;
                        _btnDnsFix.Enabled = true;
                        _btnDnsRestore.Text = "还原 DNS";
                        if (!string.IsNullOrEmpty(err)) _main.Toast(err);
                        else _main.Toast(string.IsNullOrEmpty(detail) ? "DNS 已还原" : "DNS 已还原（" + detail + "）");
                    }));
                }
                catch { }
            });
        }

        void ProbeMirrors()
        {
            List<MirrorDef> list = new List<MirrorDef>();
            foreach (MirrorDef m in _main.Settings.Mirrors)
                if ((m.Kind ?? "dl") == _mirrorTab && m.Enabled) list.Add(m);
            if (list.Count == 0) { _main.Toast("当前分类没有启用的镜像节点"); return; }
            _main.Toast("开始测速 " + list.Count + " 个镜像…");
            System.Threading.Tasks.Task.Run(delegate
            {
                foreach (MirrorDef m in list)
                {
                    int ms = -1;
                    try
                    {
                        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                        using (System.Net.Http.HttpClient c = new System.Net.Http.HttpClient())
                        {
                            c.Timeout = TimeSpan.FromSeconds(6);
                            string u = m.Build("https://raw.githubusercontent.com/torvalds/linux/master/README");
                            System.Net.Http.HttpResponseMessage resp = c.GetAsync(u).GetAwaiter().GetResult();
                            if (resp.IsSuccessStatusCode) ms = (int)sw.ElapsedMilliseconds;
                        }
                    }
                    catch { }
                    m.LatencyMs = ms;
                    m.LastProbe = DateTime.Now;
                }
                SettingsService.Save(_main.Settings);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        RebuildMirrors();
                        _main.Toast("镜像测速完成");
                    }));
                }
                catch { }
            });
        }

        void AddMirror()
        {
            using (MirrorDialog d = new MirrorDialog(null))
            {
                if (d.ShowDialog(this) != DialogResult.OK || d.Result == null) return;
                d.Result.Kind = _mirrorTab;
                _main.Settings.Mirrors.Add(d.Result);
                SettingsService.Save(_main.Settings);
                RebuildMirrors();
                _main.OnLineModeChanged();
                _main.Toast("已添加镜像：" + d.Result.Name);
            }
        }

        void EditMirror(MirrorDef m)
        {
            if (m == null) return;
            using (MirrorDialog d = new MirrorDialog(m))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                SettingsService.Save(_main.Settings);
                RebuildMirrors();
                _main.OnLineModeChanged();
                _main.Toast("已保存镜像：" + m.Name);
            }
        }

        void DeleteMirror(MirrorDef m)
        {
            if (m == null || m.Builtin) return;
            if (!ConfirmDialog.Ask(this, "删除镜像节点",
                "确定删除「" + m.Name + "」吗？\r\n\r\n内置节点不能删除，只能禁用。",
                "删除", "取消")) return;
            _main.Settings.Mirrors.Remove(m);
            SettingsService.Save(_main.Settings);
            RebuildMirrors();
            _main.OnLineModeChanged();
            _main.Toast("已删除镜像：" + m.Name);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) RebuildMirrors();
        }
    }
}
