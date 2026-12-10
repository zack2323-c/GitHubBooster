using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace GhBooster
{
    public sealed class PageSettings : PageBase
    {
        readonly MainForm _main;
        WheelScrollFilter _wheel;
        FlatButton _openLog, _openData;
        Toggle _tAutoStart, _tTray, _tClipboard, _tAutoRefreshHosts;
        string _mirrorTab = "dl";   // 从设置恢复，见构造
        FlatButton _tabDl, _tabGit, _addMirrorBtn, _btnTestMirrors, _btnDnsFix, _btnDnsRestore;
        Toggle _tAutoSelect;
        readonly List<Control> _mirrorRowCtrls = new List<Control>();
        Panel _card2, _card3, _body;
        int _bodyOffset;
        int _bodyContentH;
        const int RowStart = 148;
        const int RowStep = 50;
        Label _secMirror;
        readonly List<DarkCheck> _mirrorChecks = new List<DarkCheck>();

        FlatButton MakeModeBtn(string text, int x, int y, int w, EventHandler onClick)
        {
            FlatButton b = new FlatButton();
            b.Text = text;
            b.Width = Theme.S(w);
            b.Height = Theme.S(34);
            b.Location = new Point(Theme.S(x), Theme.S(y));
            b.Click += onClick;
            return b;
        }

        public PageSettings(MainForm main)
        {
            _main = main;
            Title = "设置";
            Subtitle = "托盘 / 开机启动 / 定时更换 IP / 镜像节点管理";

            // 标题固定，标题以下放可滚动内容；不挂 AutoScroll，滚轮滚动时不会出现白色滚动条。
            _body = new Panel();
            _body.BackColor = Theme.Bg;
            _body.Location = new Point(0, Theme.S(ContentTop));
            Controls.Add(_body);

            _card2 = Card(0, 252);
            _body.Controls.Add(_card2);
            _card2.Controls.Add(SectionTitle("常规", 26));

            _tTray = AddToggle(_card2, "关闭时最小化到托盘", 26, 64);
            _tAutoStart = AddToggle(_card2, "开机自动启动", 26, 110);
            _tClipboard = AddToggle(_card2, "监听剪贴板", 304, 64);
            _tAutoRefreshHosts = AddToggle(_card2, "高级：定时更换 IP（每 5 分钟）", 26, 156);

            _tTray.Changed += delegate { _main.Settings.MinimizeToTray = _tTray.On; SettingsStore.Save(_main.Settings); };
            _tAutoStart.Changed += delegate { _main.Settings.AutoStart = _tAutoStart.On; _main.ApplySettings(); };
            _tClipboard.Changed += delegate { _main.Settings.WatchClipboard = _tClipboard.On; SettingsStore.Save(_main.Settings); };
            _tAutoRefreshHosts.Changed += delegate
            {
                _main.Settings.AutoRefreshHosts = _tAutoRefreshHosts.On;
                SettingsStore.Save(_main.Settings);
                _main.OnAutoRefreshHostsChanged();
                _main.Toast(_tAutoRefreshHosts.On ? "已开启定时更换 IP" : "已关闭定时更换 IP（只手动刷新）");
            };

            _card3 = Card(0, 272);
            _body.Controls.Add(_card3);
            _secMirror = SectionTitle("镜像节点管理中心", 26);
            _card3.Controls.Add(_secMirror);

            _openLog = new FlatButton();
            _openLog.Text = "打开日志";
            _openLog.Width = Theme.S(112);
            _openLog.Height = Theme.S(32);
            _openLog.Click += delegate { OpenLogSafe(); };
            _card3.Controls.Add(_openLog);

            _openData = new FlatButton();
            _openData.Text = "数据目录";
            _openData.Width = Theme.S(112);
            _openData.Height = Theme.S(32);
            _openData.Click += delegate { OpenDataSafe(); };
            _card3.Controls.Add(_openData);

            // ---- 标签页：下载镜像 / Git 镜像 ----
            _tabDl = MakeModeBtn("下载镜像", 26, 60, 108, delegate { SetMirrorTab("dl"); });
            _tabGit = MakeModeBtn("Git 镜像", 144, 60, 100, delegate { SetMirrorTab("git"); });
            _card3.Controls.Add(_tabDl);
            _card3.Controls.Add(_tabGit);

            _tAutoSelect = AddToggle(_card3, "自动优选（延迟最低）", 26, 104);
            _tAutoSelect.Changed += delegate
            {
                _main.Settings.MirrorAutoSelect = _tAutoSelect.On;
                SettingsStore.Save(_main.Settings);
                _main.Toast(_tAutoSelect.On ? "已开启镜像自动优选" : "已关闭镜像自动优选");
            };

            _addMirrorBtn = new FlatButton();
            _addMirrorBtn.Text = "+ 添加节点";
            _addMirrorBtn.Width = Theme.S(132);
            _addMirrorBtn.Height = Theme.S(34);
            _addMirrorBtn.Location = new Point(0, Theme.S(60));
            _btnTestMirrors = new FlatButton();
            _btnTestMirrors.Text = "测速";
            _btnTestMirrors.Width = Theme.S(76);
            _btnTestMirrors.Height = Theme.S(32);
            _btnTestMirrors.Location = new Point(0, Theme.S(16));
            _btnDnsFix = new FlatButton();
            _btnDnsFix.Text = "检查并修复 DNS";
            _btnDnsFix.Width = Theme.S(132);
            _btnDnsFix.Height = Theme.S(28);
            _btnDnsFix.Location = new Point(Theme.S(36), Theme.S(204));
            _btnDnsFix.Click += delegate { FixDns(); };
            _card2.Controls.Add(_btnDnsFix);

            _btnDnsRestore = new FlatButton();
            _btnDnsRestore.Text = "还原 DNS";
            _btnDnsRestore.Width = Theme.S(96);
            _btnDnsRestore.Height = Theme.S(28);
            _btnDnsRestore.Location = new Point(Theme.S(180), Theme.S(204));
            _btnDnsRestore.Click += delegate { RestoreDns(); };
            _card2.Controls.Add(_btnDnsRestore);
            _btnTestMirrors.Click += delegate { ProbeMirrors(); };
            _card3.Controls.Add(_btnTestMirrors);

            _addMirrorBtn.Click += delegate { AddMirror(); };
            _card3.Controls.Add(_addMirrorBtn);

            // 透明 Label 的控件框比文字宽，窄窗口下可能压住右侧按钮并吃掉点击；
            // 交互控件统一提到最上层，保证任何时候都点得到。
            _openLog.BringToFront();
            _openData.BringToFront();
            _btnTestMirrors.BringToFront();
            _addMirrorBtn.BringToFront();
            _tabDl.BringToFront();
            _tabGit.BringToFront();

            // 恢复上次选中的镜像标签（按钮记忆）
            _mirrorTab = _main.Settings.MirrorTab == "git" ? "git" : "dl";

            RefreshTabButtons();
            Resize += delegate { DoLayout(); };
            DoLayout();
            LoadValues();
        }

        void OpenLogSafe() { PageAbout.OpenLogAction(this); }

        void OpenDataSafe() { PageAbout.OpenDataAction(this); }

        void ShowError(string title, Exception ex)
        {
            MessageBox.Show(this, title + "：\r\n\r\n" + ex.Message, "出错了",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        Panel Card(int top, int height)
        {
            Panel p = new Panel();
            p.BackColor = Theme.Card;
            p.Location = new Point(Theme.S(36), Theme.S(top));
            p.Height = Theme.S(height);
            p.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.CardBox(e.Graphics, p.ClientRectangle, Theme.S(12));
                using (Pen pen = new Pen(ColorTranslator.FromHtml("#21262D")))
                    e.Graphics.DrawLine(pen, Theme.S(26), Theme.S(56), p.Width - Theme.S(26), Theme.S(56));
            };
            return p;
        }

        Label SectionTitle(string text, int x)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = Theme.F(13f, FontStyle.Bold);
            l.ForeColor = Theme.Text;
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Location = new Point(Theme.S(x), Theme.S(16));
            l.Size = Theme.S(400, 32);
            return l;
        }

        Label Hint(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Theme.TextDim;
            l.Font = Theme.F(9.5f);
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Location = new Point(Theme.S(x), Theme.S(y));
            l.Size = Theme.S(400, 24);
            return l;
        }

        Toggle AddToggle(Panel card, string text, int x, int y)
        {
            Toggle t = new Toggle();
            t.Size = Theme.S(50, 28);
            t.Location = new Point(Theme.S(x), Theme.S(y));
            card.Controls.Add(t);
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Theme.Text;
            l.Font = Theme.F(10f);
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Location = new Point(Theme.S(x + 64), Theme.S(y - 1));
            l.Size = Theme.S(400, 30);
            card.Controls.Add(l);
            t.Tag = l;
            // Label 的透明控件框比文字宽，先加的文字可能压住开关；
            // 开关永远置于顶层，保证任何缩放比例下都看得见、点得到。
            l.BringToFront();
            t.BringToFront();
            return t;
        }

        void DoLayout()
        {
            if (_card2 == null || _card3 == null || _body == null) return;

            int bodyTop = Theme.S(ContentTop);
            _body.Bounds = new Rectangle(0, bodyTop, Math.Max(1, Width),
                Math.Max(Theme.S(120), Height - bodyTop - Theme.S(18)));

            int cw = Math.Max(Theme.S(320), Width - Theme.S(72));
            _card2.Width = cw;
            _card3.Width = cw;
            _card2.Left = Theme.S(36);
            _card3.Left = Theme.S(36);

            // 第二列开关固定在 x=304，窄窗口时自动换成短文案。
            if (_tClipboard != null && _tClipboard.Tag is Label)
            {
                Label lb = (Label)_tClipboard.Tag;
                string full = "监听剪贴板：复制 GitHub 链接后自动填入";
                string shortText = "监听剪贴板：复制链接自动填入";
                _tClipboard.Left = Theme.S(304);
                lb.Left = Theme.S(368);
                lb.Width = Math.Max(Theme.S(120), _card2.Width - lb.Left - Theme.S(16));
                lb.Text = Theme.TextW(full, 10f, FontStyle.Regular) <= lb.Width ? full : shortText;
                _tClipboard.BringToFront();
                lb.BringToFront();
            }

            if (_tTray != null && _tTray.Tag is Label && _tClipboard != null)
            {
                Label trayLabel = (Label)_tTray.Tag;
                trayLabel.Width = Math.Max(Theme.S(120),
                    _tClipboard.Left - trayLabel.Left - Theme.S(12));
            }
            if (_tAutoRefreshHosts != null && _tAutoRefreshHosts.Tag is Label)
            {
                Label ar = (Label)_tAutoRefreshHosts.Tag;
                ar.Width = Math.Max(Theme.S(200), _card2.Width - ar.Left - Theme.S(16));
            }

            // 按钮分区：顶部只放测速 / 打开日志 / 数据目录，第二行放标签页和添加节点，
            // 自动优选单独一行，避免几组按钮挤在同一行互相遮挡。
            _openData.Top = Theme.S(16);
            _openData.Left = _card3.Width - Theme.S(26) - _openData.Width;
            _openLog.Top = Theme.S(16);
            _openLog.Left = _openData.Left - Theme.S(10) - _openLog.Width;
            _btnTestMirrors.Top = Theme.S(16);
            _btnTestMirrors.Left = _openLog.Left - Theme.S(10) - _btnTestMirrors.Width;
            if (_secMirror != null)
                _secMirror.Width = Math.Max(Theme.S(150), _btnTestMirrors.Left - Theme.S(38));

            _addMirrorBtn.Top = Theme.S(60);
            _addMirrorBtn.Left = _card3.Width - Theme.S(26) - _addMirrorBtn.Width;

            if (_tAutoSelect != null && _tAutoSelect.Tag is Label)
            {
                Label al = (Label)_tAutoSelect.Tag;
                int avail = _card3.Width - al.Left - Theme.S(26);
                al.Width = Math.Max(Theme.S(120), avail);
                string fullAuto = "自动优选（延迟最低）";
                al.Text = Theme.TextW(fullAuto, 10f, FontStyle.Regular) <= avail ? fullAuto : "自动优选";
            }

            int rows = Math.Max(1, _mirrorChecks.Count);
            _card3.Height = Math.Max(Theme.S(220), Theme.S(RowStart + rows * RowStep + 18));
            int card2Top = 0;
            int card3Top = _card2.Height + Theme.S(16);
            _bodyContentH = card3Top + _card3.Height + Theme.S(18);
            ClampBodyOffset();
            _card2.Top = card2Top - _bodyOffset;
            _card3.Top = card3Top - _bodyOffset;

            foreach (DarkCheck c in _mirrorChecks)
                c.Width = Math.Max(Theme.S(200), _card3.Width - Theme.S(240));
            foreach (Control c in _mirrorRowCtrls)
            {
                if (c is FlatButton && ((FlatButton)c).Text == "编辑")
                    c.Left = (string)c.Tag == "builtin"
                        ? _card3.Width - Theme.S(26) - c.Width
                        : _card3.Width - Theme.S(186);
                else if (c is FlatButton && ((FlatButton)c).Text == "删除") c.Left = _card3.Width - Theme.S(104);
                else if (c is Label && (string)c.Tag == "mirror-detail")
                    c.Width = Math.Max(Theme.S(180), _card3.Width - Theme.S(260));
            }
        }

        int BodyScrollMax()
        {
            return Math.Max(0, _bodyContentH - _body.ClientSize.Height);
        }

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
            _card2.Top = -_bodyOffset;
            _card3.Top = (_card2.Height + Theme.S(16)) - _bodyOffset;
            _body.Invalidate();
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

        void LoadValues()
        {
            _tTray.On = _main.Settings.MinimizeToTray;
            _tAutoStart.On = _main.Settings.AutoStart;
            _tClipboard.On = _main.Settings.WatchClipboard;
            if (_tAutoSelect != null) _tAutoSelect.On = _main.Settings.MirrorAutoSelect;
            if (_tAutoRefreshHosts != null) _tAutoRefreshHosts.On = _main.Settings.AutoRefreshHosts;
        }

        public void RebuildMirrors()
        {
            foreach (DarkCheck c in _mirrorChecks) { _card3.Controls.Remove(c); c.Dispose(); }
            _mirrorChecks.Clear();
            foreach (Control c in _mirrorRowCtrls) { _card3.Controls.Remove(c); c.Dispose(); }
            _mirrorRowCtrls.Clear();

            int y = RowStart;
            int count = 0;
            foreach (MirrorDef m in _main.Settings.Mirrors)
            {
                if ((m.Kind ?? "dl") != _mirrorTab) continue;
                count++;

                DarkCheck cb = new DarkCheck();
                // 第一行只放节点名和地址；测速详情放到下一行，避免长地址把延迟信息挤掉。
                cb.Text = m.Name + "    " + m.Prefix;
                cb.Checked = m.Enabled;
                cb.Location = new Point(Theme.S(26), Theme.S(y));
                cb.Height = Theme.S(28);
                cb.Width = Math.Max(Theme.S(200), _card3.Width - Theme.S(240));
                DarkCheck cc = cb;
                MirrorDef mm = m;
                cb.Changed += delegate
                {
                    mm.Enabled = cc.Checked;
                    SettingsStore.Save(_main.Settings);
                };
                _card3.Controls.Add(cb);
                _mirrorChecks.Add(cb);

                Label detail = new Label();
                string note = string.IsNullOrEmpty(m.Note) ? "" : m.Note + " · ";
                string status = m.LatencyMs >= 0
                    ? "测速：" + m.LatencyMs + " ms"
                    : (m.LastProbe != DateTime.MinValue ? "测速：不可用" : "尚未测速");
                string when = m.LastProbe != DateTime.MinValue
                    ? " · 上次 " + m.LastProbe.ToString("HH:mm:ss") : "";
                detail.Text = note + status + when;
                detail.ForeColor = m.LatencyMs >= 0 ? Theme.TextDim : Theme.TextFaint;
                detail.Font = Theme.F(9f);
                detail.AutoSize = false;
                detail.TextAlign = ContentAlignment.MiddleLeft;
                detail.Tag = "mirror-detail";
                detail.Location = new Point(Theme.S(54), Theme.S(y + 30));
                detail.Size = new Size(Math.Max(Theme.S(180), _card3.Width - Theme.S(260)), Theme.S(16));
                _card3.Controls.Add(detail);
                _mirrorRowCtrls.Add(detail);

                FlatButton edit = new FlatButton();
                edit.Text = "编辑";
                edit.Tag = m.Builtin ? "builtin" : "normal";
                edit.Width = Theme.S(72);
                edit.Height = Theme.S(28);
                edit.Location = new Point(_card3.Width - Theme.S(186), Theme.S(y));
                edit.Click += delegate { EditMirror(mm); };
                _card3.Controls.Add(edit);
                _mirrorRowCtrls.Add(edit);

                if (!m.Builtin)
                {
                    FlatButton del = new FlatButton();
                    del.Text = "删除";
                    del.Width = Theme.S(72);
                    del.Height = Theme.S(28);
                    del.Location = new Point(_card3.Width - Theme.S(104), Theme.S(y));
                    del.Click += delegate { DeleteMirror(mm); };
                    _card3.Controls.Add(del);
                    _mirrorRowCtrls.Add(del);
                }
                y += RowStep;
            }

            if (count == 0)
            {
                Label empty = new Label();
                empty.Text = "这个分类还没有节点，点「+ 添加节点」新增";
                empty.ForeColor = Theme.TextFaint;
                empty.Font = Theme.F(9.5f);
                empty.AutoSize = false;
                empty.Location = new Point(Theme.S(26), Theme.S(RowStart));
                empty.Size = Theme.S(400, 26);
                _card3.Controls.Add(empty);
                _mirrorRowCtrls.Add(empty);
            }

            // 行数变化会改变卡片需要的高度，必须重新排版，否则最后一行的按钮会被卡片下沿裁掉。
            DoLayout();
        }

        void SetMirrorTab(string kind)
        {
            _mirrorTab = kind;
            _main.Settings.MirrorTab = kind;   // 记住用户选的镜像标签
            SettingsStore.Save(_main.Settings);
            RefreshTabButtons();
            RebuildMirrors();
        }

        void RefreshTabButtons()
        {
            if (_tabDl != null) { _tabDl.Primary = _mirrorTab == "dl"; _tabDl.Invalidate(); }
            if (_tabGit != null) { _tabGit.Primary = _mirrorTab == "git"; _tabGit.Invalidate(); }
        }

        /// <summary>对当前分类的启用镜像逐个测速，结果显示在每行后面</summary>
        /// <summary>检测 DNS 污染，确认后把本机 DNS 改成公共 DNS</summary>
        void FixDns()
        {
            DnsRepair.Result r = DnsRepair.Check();
            _main.Toast(r.Summary());
            if (!r.Polluted && r.SystemOk) return;
            if (!Util.IsAdmin())
            {
                _main.Toast("需要管理员权限才能修改 DNS：请右键以管理员身份运行");
                return;
            }
            bool go = ConfirmDialog.Ask(FindForm(),
                "DNS 污染修复",
                r.Summary() + "\n\n是否把网卡「" + r.Adapter + "」的 DNS 改为 223.5.5.5 / 119.29.29.29？\n原 DNS 会被记录，可用「还原 DNS」恢复。",
                "修复 DNS", "取消");
            if (!go) return;
            string detail;
            string err = DnsRepair.SetPublicDns(out detail);
            if (string.IsNullOrEmpty(err)) _main.Toast("DNS 已修复：" + detail);
            else _main.Toast(err);
        }

        void RestoreDns()
        {
            if (!Util.IsAdmin()) { _main.Toast("需要管理员权限：请右键以管理员身份运行"); return; }
            string detail;
            string err = DnsRepair.RestoreDns(out detail);
            if (string.IsNullOrEmpty(err)) _main.Toast("DNS 已还原（" + detail + "）");
            else _main.Toast(err);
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
                SettingsStore.Save(_main.Settings);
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
                SettingsStore.Save(_main.Settings);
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
                SettingsStore.Save(_main.Settings);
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
            SettingsStore.Save(_main.Settings);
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
