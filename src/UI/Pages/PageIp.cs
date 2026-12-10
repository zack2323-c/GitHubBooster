using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// IP 优选：hosts 里生效的域名 + 实测 TCP 443 握手延迟。
    /// 用表格而不是卡片堆叠：域名 / IP / 延迟条 / 数值四列，行间只有 1px 分隔线，
    /// 延迟条共用 0–800ms 的轴，横向长短直接可比。
    /// </summary>
    public sealed class PageIp : PageBase
    {
        readonly MainForm _main;
        Panel _head;
        Panel _list;
        FlatButton _btnRefresh;
        FlatButton _btnEditHosts;
        FlatButton _btnResetHosts;
        const int MaxMs = 800;
        const string EmptyHint = "hosts 中没有本程序写入的条目\r\n在「网页加速」选择 IP 直连后，会自动测速并写入";
        string _emptyText;
        readonly List<Row> _rows = new List<Row>();
        List<HostsManager.Entry> _entries = new List<HostsManager.Entry>();
        bool _measuring;

        sealed class Row : Control
        {
            public string Domain = "";
            public string Ip = "";
            public int LatencyMs = -1;
            public bool Alive;
            public bool Pending;
            public bool Waiting;
            bool _hover;

            public Row()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                Height = Theme.S(40);
                BackColor = Theme.Bg;
            }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

            public static void Columns(int w, out Rectangle dom, out Rectangle ip, out Rectangle lat, out Rectangle val)
            {
                int pad = Theme.S(12);
                int valW = Theme.S(74);
                int latW = Theme.S(120);
                int ipW = Theme.S(142);
                int x = pad + Theme.S(18);
                int right = w - pad;
                val = new Rectangle(right - valW, 0, valW, 0);
                lat = new Rectangle(val.X - Theme.S(Theme.Tight) - latW, 0, latW, 0);
                ip = new Rectangle(lat.X - Theme.S(Theme.Gutter) - ipW, 0, ipW, 0);
                dom = new Rectangle(x, 0, Math.Max(Theme.S(100), ip.X - Theme.S(Theme.Tight) - x), 0);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.Bg);
                if (_hover) Theme.FillRound(g, new Rectangle(0, 1, Width - 1, Height - 2), Theme.S(4), Theme.Alpha(Theme.Hover, 120));

                Rectangle dom, ip, lat, val;
                Columns(Width, out dom, out ip, out lat, out val);

                // 可达性点
                Color status = Pending ? Theme.TextMute : (Alive ? Theme.Ok : Theme.Bad);
                Ui.Dot(g, Theme.S(12) + Theme.S(3), Height / 2, status, Theme.S(6));

                Ui.Text(g, Domain, new Rectangle(dom.X, 0, dom.Width, Height), Theme.Text, UiRole.Small);
                Ui.Text(g, Ip, new Rectangle(ip.X, 0, ip.Width, Height), Theme.TextMute, UiRole.Mono);

                int ms = LatencyMs;
                Color lc = Theme.TextMute;
                string txt;
                if (Pending)
                {
                    txt = Waiting ? "待写入" : "测速中";
                    lc = Waiting ? Theme.TextMute : Theme.Accent;
                }
                else if (!Alive) { txt = "不可达"; lc = Theme.Bad; }
                else if (ms < 0) { txt = "—"; }
                else
                {
                    txt = ms + " ms";
                    lc = ms < 200 ? Theme.Ok : (ms < MaxMs * 0.85 ? Theme.Warn : Theme.Bad);
                }

                // 延迟条 + 数值（等宽，右对齐）
                if (!Pending && Alive && ms > 0)
                {
                    Rectangle tr = new Rectangle(lat.X, (Height - Theme.S(10)) / 2, lat.Width, Theme.S(10));
                    Chart.Latency(g, tr, ms, MaxMs, lc);
                }
                Ui.Text(g, txt, new Rectangle(val.X, 0, val.Width, Height), lc, UiRole.MonoSmall, Ui.Right);

                Theme.Hair(g, Theme.S(12), Height - 1, Width - Theme.S(12));
            }
        }

        public PageIp(MainForm main)
        {
            _main = main;
            Title = "IP 优选";
            Subtitle = "hosts 中生效的 GitHub 域名，与实时 TCP 443 握手延迟（0–" + MaxMs + " ms 轴）";

            _main.OnProbeProgress = delegate (string domain, string ip)
            {
                try { BeginInvoke(new Action(delegate { ApplyProgress(domain, ip); })); } catch { }
            };
            _main.OnProbeFinished = delegate (System.Collections.Generic.List<HostsManager.Entry> list)
            {
                try { BeginInvoke(new Action(delegate { ApplyPreview(list); })); } catch { }
            };
            _main.OnProbeMeasured = delegate (System.Collections.Generic.List<HostsManager.Entry> list)
            {
                try { BeginInvoke(new Action(delegate { ApplyMeasured(list); })); } catch { }
            };
            _main.OnHostsSilentUpdate = delegate (System.Collections.Generic.List<HostsManager.Entry> list)
            {
                try { BeginInvoke(new Action(delegate { UpdateRowsInPlace(list); })); } catch { }
            };

            // ---- 顶部卡片 ----
            _head = new Panel();
            _head.BackColor = Theme.Card;
            _head.Paint += delegate (object s, PaintEventArgs e) { PaintHead(e.Graphics, _head.Width); };
            Controls.Add(_head);

            _btnRefresh = new FlatButton();
            _btnRefresh.Text = "刷新 IP";
            _btnRefresh.Primary = true;
            _btnRefresh.Click += delegate { RefreshIpNow(); };
            _head.Controls.Add(_btnRefresh);

            _btnEditHosts = new FlatButton();
            _btnEditHosts.Text = "编辑 hosts";
            _head.Controls.Add(_btnEditHosts);
            _btnEditHosts.Click += delegate
            {
                string msg;
                if (!HostsManager.OpenInEditor(out msg))
                    MessageBox.Show(this, "打开失败：\r\n\r\n" + msg, "打开 hosts",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            _btnResetHosts = new FlatButton();
            _btnResetHosts.Text = "还原 hosts";
            _btnResetHosts.Danger = true;
            _head.Controls.Add(_btnResetHosts);
            _btnResetHosts.Click += delegate
            {
                if (MessageBox.Show(this,
                    "这会把 hosts 文件恢复成 Windows 初始状态：\r\n\r\n" +
                    "· 本程序写入的 GitHub 优选条目会被清掉\r\n" +
                    "· 你自己加的其他条目也会被清掉\r\n" +
                    "· 原文件会先备份为 hosts.bak-时间戳\r\n\r\n" +
                    "确定要继续吗？",
                    "还原 hosts", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

                _main.Toast("正在还原 hosts…（会请求管理员权限）");
                _main.CancelHostsPipeline();

                System.Threading.Tasks.Task.Run(delegate
                {
                    string msg = "";
                    bool ok = false;
                    try { ok = HostsManager.RestoreDefault(out msg); }
                    catch (Exception ex) { msg = ex.Message; }

                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (ok)
                            {
                                RefreshAll();
                                _main.Toast("hosts 已还原为默认");
                            }
                            else
                            {
                                MessageBox.Show(this, "还原失败：\r\n\r\n" + msg, "还原 hosts",
                                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                        }));
                    }
                    catch { }
                });
            };

            // ---- 表格 ----
            _list = new Panel();
            _list.BackColor = Theme.Bg;
            _list.AutoScroll = true;
            _list.Paint += delegate (object s, PaintEventArgs e)
            {
                if (_rows != null && _rows.Count > 0)
                {
                    DrawHeadRow(e.Graphics, _list.ClientSize.Width);
                    return;
                }
                string msg = string.IsNullOrEmpty(_emptyText) ? EmptyHint : _emptyText;
                Ui.Text(e.Graphics, msg, new Rectangle(Theme.S(16), Theme.S(24), _list.ClientSize.Width - Theme.S(32), Theme.S(60)),
                    Theme.TextMute, UiRole.Small,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
            };
            Controls.Add(_list);

            Resize += delegate { DoLayout(); };
            VisibleChanged += delegate { if (Visible) RefreshAll(); };
        }

        // ---------------------------------------------------------------- 顶部卡片

        void PaintHead(Graphics g, int w)
        {
            Theme.CardBox(g, new Rectangle(0, 0, w, _head.Height), Theme.S(10));

            bool on = HostsManager.IsApplied() || _main.Settings.AutoHosts;
            string title = "自动 IP 优选";
            Ui.Text(g, title, new Rectangle(Theme.S(Theme.CardPad), Theme.S(16), Theme.S(200), Theme.S(26)), Theme.Text, UiRole.H2);
            int tw = Ui.Measure(title, UiRole.H2);
            string pillText = on ? "已开启" : "已关闭";
            int pillW = Ui.Measure(pillText, UiRole.Caption) + Theme.S(40);
            Ui.Pill(g, new Rectangle(Theme.S(Theme.CardPad) + tw + Theme.S(12), Theme.S(19), pillW, Theme.S(20)),
                pillText, on ? Theme.Ok : Theme.TextMute);

            // 两行元数据：更新时间 / 池覆盖 / 可达情况（全部是实测值）
            string line1 = BuildStatusLine();
            Ui.Text(g, line1, new Rectangle(Theme.S(Theme.CardPad), Theme.S(52), w - Theme.S(Theme.CardPad * 2), Theme.S(18)),
                Theme.TextMute, UiRole.MonoSmall);

            string line2 = BuildSummaryLine();
            if (!string.IsNullOrEmpty(line2))
                Ui.Text(g, line2, new Rectangle(Theme.S(Theme.CardPad), Theme.S(70), w - Theme.S(Theme.CardPad * 2), Theme.S(18)),
                    Theme.TextDim, UiRole.MonoSmall);
        }

        string BuildStatusLine()
        {
            DateTime? upd = HostsManager.LastUpdated();
            string s = upd.HasValue
                ? "上次更新 " + upd.Value.ToString("MM-dd HH:mm") + " · 每 " + MainForm.REFRESH_MINUTES + " 分钟更换"
                : "尚未写入";
            try
            {
                int poolCount = IpPool.DomainCount(IpPool.DefaultMaxAgeHours);
                double poolOldest = IpPool.OldestAgeHours();
                if (poolCount > 0)
                    s += " · 池 " + poolCount + "/" + HostsManager.WebDomains.Length +
                         (poolOldest > 0 ? "（最老 " + (int)poolOldest + "h）" : "");
            }
            catch { }
            return s;
        }

        /// <summary>数据对比：中位延迟 + 可达数，直接给结论，不写形容词。</summary>
        string BuildSummaryLine()
        {
            if (_rows.Count == 0) return "";
            int alive = 0;
            List<int> vals = new List<int>();
            foreach (Row r in _rows)
            {
                if (r.Pending) continue;
                if (r.Alive && r.LatencyMs >= 0) { alive++; vals.Add(r.LatencyMs); }
            }
            if (vals.Count == 0) return _rows.Count + " 个域名 · 尚无可用延迟数据";
            vals.Sort();
            int median = vals[vals.Count / 2];
            return _rows.Count + " 个域名 · 可达 " + alive + " · 中位 " + median + " ms · 最慢 " + vals[vals.Count - 1] + " ms";
        }

        void DrawHeadRow(Graphics g, int w)
        {
            Rectangle dom, ip, lat, val;
            Row.Columns(w, out dom, out ip, out lat, out val);
            int y = 0;
            Ui.Text(g, "域名", new Rectangle(dom.X, y, dom.Width, Theme.S(28)), Theme.TextMute, UiRole.Caption);
            Ui.Text(g, "IP", new Rectangle(ip.X, y, ip.Width, Theme.S(28)), Theme.TextMute, UiRole.Caption);
            Ui.Text(g, "延迟 0–" + MaxMs + " ms", new Rectangle(lat.X, y, lat.Width + val.Width + Theme.S(8), Theme.S(28)),
                Theme.TextMute, UiRole.Caption);
            Theme.Hair(g, Theme.S(12), Theme.S(28), w - Theme.S(12));
        }

        void DoLayout()
        {
            if (_head == null) return;
            int cw = Math.Max(Theme.S(320), Width - Theme.S(Theme.Gutter * 2));
            _head.Bounds = new Rectangle(Theme.S(Theme.Gutter), Theme.S(ContentTop), cw, Theme.S(96));

            int pad = Theme.S(Theme.CardPad);
            int y = Theme.S(14);
            int h = Theme.S(28);
            _btnRefresh.Width = Theme.S(88); _btnRefresh.Height = h;
            _btnRefresh.Location = new Point(cw - pad - _btnRefresh.Width, y);
            _btnEditHosts.Width = Theme.S(100); _btnEditHosts.Height = h;
            _btnEditHosts.Location = new Point(_btnRefresh.Left - Theme.S(Theme.Tight) - _btnEditHosts.Width, y);
            _btnResetHosts.Width = Theme.S(100); _btnResetHosts.Height = h;
            _btnResetHosts.Location = new Point(_btnEditHosts.Left - Theme.S(Theme.Tight) - _btnResetHosts.Width, y);

            _list.Location = new Point(Theme.S(Theme.Gutter), _head.Bottom + Theme.S(Theme.Gap));
            _list.Size = new Size(cw, Math.Max(Theme.S(120), Height - _list.Top - Theme.S(Theme.CardPad)));
            LayoutRows();
        }

        void LayoutRows()
        {
            int y = Theme.S(28);
            int w = Math.Max(Theme.S(200), _list.ClientSize.Width - Theme.S(4));
            foreach (Row r in _rows)
            {
                r.Left = 0; r.Top = y; r.Width = w;
                y += r.Height;
            }
            _list.AutoScrollMinSize = new Size(0, y);
        }

        void RefreshIpNow()
        {
            try
            {
                if (!_main.Settings.AutoHosts)
                {
                    IpPicker.ClearAll();
                    IpPool.Clear();
                    _main.RefreshPoolNowIfProxy();
                    HttpEngine.Reset();
                    FlushDns();
                    _main.Toast("已清空线路缓存和 DNS，新连接会重新选 IP（hosts 优选未开启）");
                    RefreshAll(true);
                    return;
                }

                IpPicker.ClearAll();
                IpPool.Clear();
                HttpEngine.Reset();
                Task.Run(delegate { FlushDns(); });
                _writing = true;
                _preview = null;
                RefreshAll();
                _main.SetAutoHosts(true, delegate
                {
                    try
                    {
                        _writing = false;
                        if (HostsManager.IsApplied()) _preview = null;
                        RefreshAll();
                    }
                    catch { }
                }, true);
            }
            catch (Exception ex) { Util.Log("刷新 IP 失败: " + ex.Message); }
        }

        public static void FlushDns()
        {
            DnsRepair.FlushDns();   // 统一实现：ipconfig /flushdns
        }

        bool _writing;
        List<HostsManager.Entry> _preview;

        void ShowInitialRows()
        {
            try
            {
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (HostsManager.Entry e in HostsManager.ReadEntries()) map[e.Domain] = e.Ip;

                List<HostsManager.Entry> list = new List<HostsManager.Entry>();
                foreach (string d in HostsManager.WebDomains)
                {
                    HostsManager.Entry e = new HostsManager.Entry();
                    e.Domain = d;
                    string ip;
                    if (map.TryGetValue(d, out ip)) e.Ip = ip;
                    list.Add(e);
                }
                _preview = list;
                _entries = list;
                BuildRows();
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Pending = true;
                    _rows[i].Waiting = false;
                    _rows[i].Invalidate();
                }
                _emptyText = null;
                _list.Invalidate();
            }
            catch { }
        }

        void ApplyProgress(string domain, string ip)
        {
            try
            {
                foreach (Row r in _rows)
                {
                    if (!string.Equals(r.Domain, domain, StringComparison.OrdinalIgnoreCase)) continue;
                    r.Ip = ip;
                    r.Pending = true;
                    r.Waiting = false;
                    r.Invalidate();
                    break;
                }
                if (_head != null) _head.Invalidate();
            }
            catch { }
        }

        void ApplyPreview(List<HostsManager.Entry> list)
        {
            try
            {
                if (list == null || list.Count == 0) return;
                _preview = list;
                _entries = list;
                BuildRows();
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Pending = true;
                    _rows[i].Waiting = false;
                    _rows[i].Invalidate();
                }
                _emptyText = null;
                _list.Invalidate();
                if (_head != null) _head.Invalidate();
            }
            catch { }
        }

        void ApplyMeasured(List<HostsManager.Entry> list)
        {
            try
            {
                if (list == null) return;
                for (int i = 0; i < _rows.Count; i++)
                {
                    foreach (HostsManager.Entry e in list)
                    {
                        if (!string.Equals(_rows[i].Domain, e.Domain, StringComparison.OrdinalIgnoreCase)) continue;
                        _rows[i].Ip = e.Ip;
                        _rows[i].Alive = e.Alive;
                        _rows[i].LatencyMs = e.LatencyMs;
                        _rows[i].Pending = false;
                        _rows[i].Invalidate();
                        break;
                    }
                }
                if (_head != null) _head.Invalidate();
            }
            catch { }
        }

        /// <summary>定时更换 / 健康检查写入成功后原地更新，不重建控件（避免闪白）。</summary>
        void UpdateRowsInPlace(List<HostsManager.Entry> list)
        {
            try
            {
                if (list == null) return;

                for (int i = _rows.Count - 1; i >= 0; i--)
                {
                    bool found = false;
                    foreach (HostsManager.Entry e in list)
                        if (string.Equals(_rows[i].Domain, e.Domain, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                    if (found) continue;
                    _list.Controls.Remove(_rows[i]);
                    _rows[i].Dispose();
                    _rows.RemoveAt(i);
                }

                foreach (HostsManager.Entry e in list)
                {
                    Row row = null;
                    foreach (Row r in _rows)
                        if (string.Equals(r.Domain, e.Domain, StringComparison.OrdinalIgnoreCase)) { row = r; break; }

                    if (row == null)
                    {
                        row = new Row();
                        row.Domain = e.Domain;
                        _list.Controls.Add(row);
                        _rows.Add(row);
                    }
                    row.Ip = e.Ip;
                    row.Alive = e.Alive;
                    row.LatencyMs = e.LatencyMs;
                    row.Pending = false;
                    row.Waiting = false;
                    row.Invalidate();
                }

                LayoutRows();
                _list.Invalidate();
                _emptyText = null;
                _entries = list;
                if (_head != null) _head.Invalidate();
            }
            catch (Exception ex) { Util.Log("原地更新 IP 列表失败: " + ex.Message); }
        }

        DateTime _lastMeasureStart = DateTime.MinValue;
        const int MEASURE_THROTTLE_SECONDS = 10;

        public void RefreshAll(bool forceMeasure = false)
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(delegate { RefreshAll(forceMeasure); })); }
                catch (Exception ex) { Util.Log("刷新 IP 列表失败（切回 UI 线程异常）: " + ex.Message); }
                return;
            }
            bool applied = HostsManager.IsApplied();
            if (applied && _preview != null) _preview = null;

            if (_head != null) _head.Invalidate();

            // 【预览优先】有"测速结果但还没确认写入"的预览时，以它为准
            if (_preview != null && _preview.Count > 0)
            {
                _entries = _preview;
                BuildRows();
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Pending = true;
                    _rows[i].Waiting = !_writing;
                    _rows[i].Invalidate();
                }
                _emptyText = null;
                _list.Invalidate();
                return;
            }

            _entries = HostsManager.ReadEntries();
            BuildRows();

            if (_entries.Count == 0)
            {
                _emptyText = _writing
                    ? "正在测速…\r\n逐个探测候选 IP，完成后自动写入 hosts（约 5–15 秒）"
                    : EmptyHint;
                _list.Invalidate();
                _head.Invalidate();
                return;
            }
            _emptyText = null;
            _list.Invalidate();
            _head.Invalidate();
            if (!_measuring &&
                (forceMeasure || (DateTime.Now - _lastMeasureStart).TotalSeconds >= MEASURE_THROTTLE_SECONDS))
                MeasureAsync();
        }

        void BuildRows()
        {
            List<Row> fresh = new List<Row>();
            try
            {
                if (_entries != null)
                {
                    foreach (HostsManager.Entry e in _entries)
                    {
                        Row r = new Row();
                        r.Domain = e.Domain;
                        r.Ip = e.Ip;
                        r.Pending = true;
                        fresh.Add(r);
                    }
                }
                foreach (Row r in _rows) { _list.Controls.Remove(r); r.Dispose(); }
                _rows.Clear();
                foreach (Row r in fresh) { _list.Controls.Add(r); _rows.Add(r); }
                fresh.Clear();
                LayoutRows();
            }
            catch (Exception ex)
            {
                Util.Log("重建 IP 列表失败: " + ex.Message);
                foreach (Row r in _rows) { try { _list.Controls.Remove(r); r.Dispose(); } catch { } }
                _rows.Clear();
                foreach (Row r in fresh) { try { r.Dispose(); } catch { } }
                _emptyText = "IP 列表刷新失败，请点右上角「刷新 IP」重试";
                _list.Invalidate();
            }
        }

        async void MeasureAsync()
        {
            if (_measuring) return;
            _lastMeasureStart = DateTime.Now;
            _measuring = true;
            try
            {
                List<HostsManager.Entry> snapshot = new List<HostsManager.Entry>(_entries);
                try
                {
                    // 超时 5 秒：链路抖动时慢 IP 常 1~3 秒才连上，3 秒会误判不可达
                    await Task.Run(delegate { HostsManager.MeasureEntries(snapshot, 5000); });
                }
                catch { }

                if (!IsHandleCreated || IsDisposed) return;
                try
                {
                    if (InvokeRequired) { BeginInvoke(new Action(delegate { ApplyMeasureResult(snapshot); })); return; }
                }
                catch { }
                ApplyMeasureResult(snapshot);
            }
            finally
            {
                _measuring = false;
            }
        }

        void ApplyMeasureResult(List<HostsManager.Entry> snapshot)
        {
            try
            {
                if (snapshot == null) return;
                for (int i = 0; i < _rows.Count && i < snapshot.Count; i++)
                {
                    _rows[i].Ip = snapshot[i].Ip;
                    _rows[i].Alive = snapshot[i].Alive;
                    _rows[i].LatencyMs = snapshot[i].LatencyMs;
                    _rows[i].Pending = false;
                    _rows[i].Waiting = false;
                    _rows[i].Invalidate();
                }
                if (_head != null) _head.Invalidate();
            }
            catch { }
        }
    }
}
