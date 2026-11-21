using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// IP 优选状态页：把 hosts 里正在生效的每条记录列出来，逐个测 TCP 443。
    /// </summary>
    public sealed class PageIp : PageBase
    {
        readonly MainForm _main;
        Panel _head;
        Panel _list;
        Toggle _sw;
        FlatButton _btnRefresh;
        FlatButton _btnEditHosts;
        FlatButton _btnResetHosts;
        Label _lblUpdated;
        Label _lblBusy;
        const string EmptyHint = "还没有写入 hosts。\r\n打开上面的开关，软件会先测速、再把最快的 IP 写进去。";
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

            public Row()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                Height = Theme.S(46);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.Bg);
                Theme.FillRound(g, new Rectangle(0, Theme.S(2), Width - 1, Height - Theme.S(6)),
                    Theme.S(8), Theme.Card);

                int w = Width;
                TextRenderer.DrawText(g, Domain, Theme.F(10f),
                    new Rectangle(Theme.S(18), 0, Math.Max(Theme.S(120), w - Theme.S(430)), Height), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

                TextRenderer.DrawText(g, Ip, Theme.F(9.5f),
                    new Rectangle(w - Theme.S(390), 0, Theme.S(190), Height), Theme.TextDim,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

                string lat;
                Color latColor;
                if (Pending) { lat = Waiting ? (LatencyMs >= 0 ? LatencyMs + " ms" : "待写入") : "测速中…"; latColor = Waiting ? (LatencyMs >= 0 ? Theme.TextDim : Theme.Accent) : Theme.TextFaint; }
                else if (!Alive) { lat = "不可达"; latColor = Theme.Red; }
                else if (LatencyMs < 0) { lat = "—"; latColor = Theme.TextFaint; }
                else
                {
                    lat = LatencyMs + " ms";
                    latColor = LatencyMs < 200 ? Theme.Green
                             : LatencyMs < 600 ? Theme.Yellow : Theme.Red;
                }
                TextRenderer.DrawText(g, lat, Theme.F(9.5f),
                    new Rectangle(w - Theme.S(180), 0, Theme.S(120), Height), latColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);

                Color dot = Pending ? Theme.TextFaint : (Alive ? Theme.Green : Theme.Red);
                using (SolidBrush b = new SolidBrush(dot))
                    g.FillEllipse(b, w - Theme.S(42), (Height - Theme.S(9)) / 2, Theme.S(9), Theme.S(9));
            }
        }

        public PageIp(MainForm main)
        {
            _main = main;
            Title = "IP 优选";
            Subtitle = "当前 hosts 里生效的 GitHub 节点，以及它们的实时连通性";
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
            _head.Location = new Point(Theme.S(36), Theme.S(ContentTop));
            _head.Height = Theme.S(172);
            _head.Paint += delegate (object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Rectangle r = new Rectangle(0, 0, _head.Width - 1, _head.Height - 1);
                Theme.FillRound(g, r, Theme.S(12), Theme.Card);
                Theme.DrawRound(g, r, Theme.S(12), Theme.Border, 1);

                TextRenderer.DrawText(g, "自动 IP 优选", Theme.F(13f, FontStyle.Bold),
                    new Rectangle(Theme.S(26), Theme.S(20), Theme.S(220), Theme.S(30)), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                bool on = _sw != null && _sw.On;
                string badge = on ? "已开启" : "已关闭";
                Color bc = on ? Theme.Green : Theme.TextFaint;
                Font bf = Theme.F(9f);
                int bw = TextRenderer.MeasureText(badge, bf).Width + Theme.S(24);
                int titleW = TextRenderer.MeasureText("自动 IP 优选", Theme.F(13f, FontStyle.Bold)).Width;
                Rectangle br = new Rectangle(Theme.S(26) + titleW + Theme.S(14), Theme.S(24), bw, Theme.S(24));
                Theme.FillRound(g, br, br.Height / 2,
                    on ? ColorTranslator.FromHtml("#12261A") : ColorTranslator.FromHtml("#1C2129"));
                Theme.DrawRound(g, br, br.Height / 2, bc, 1);
                TextRenderer.DrawText(g, badge, bf, br, bc,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g,
                    "测速后把最快 IP 写进 hosts；每 " + MainForm.REFRESH_MINUTES +
                    " 分钟自动更换一次。",
                    Theme.F(9.5f), new Rectangle(Theme.S(26), Theme.S(136), _head.Width - Theme.S(52), Theme.S(24)),
                    Theme.TextFaint, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);
            };
            Controls.Add(_head);

            _sw = new Toggle();
            _sw.Size = Theme.S(50, 28);
            _sw.Location = new Point(Theme.S(26), Theme.S(64));
            _sw.Changed += delegate
            {
                if (_sw.On)
                {
                    if (_main.Proxy != null && _main.Proxy.Running)
                    {
                        bool go = ConfirmDialog.Ask(FindForm(),
                            "切换加速方式",
                            "「网页加速」（本地代理）和「IP 优选」（hosts）\n" +
                            "都会接管 GitHub 流量，两者只能开一个。\n\n" +
                            "要关闭「网页加速」，改用 IP 优选吗？",
                            "关闭网页加速，改用优选",
                            "取消");
                        if (!go)
                        {
                            _sw.On = false;
                            RefreshAll();
                            return;
                        }
                        _main.BeginSwitchToHosts(delegate
                        {
                            StartHostsProbe();
                        });
                        return;
                    }
                    StartHostsProbe();
                }
                else
                {
                    if (HostsManager.IsApplied())
                    {
                        bool go = ConfirmDialog.Ask(FindForm(),
                            "关闭 IP 优选",
                            "关闭后所有业务的「IP 加速」模式将失效。\n" +
                            "各页卡的 IP 加速选项仍可保留，但实际会走普通网络链路。\n\n是否确认关闭？",
                            "确认关闭",
                            "取消");
                        if (!go)
                        {
                            _sw.On = true;
                            RefreshAll();
                            return;
                        }
                    }
                    _writing = false;
                    _preview = null;
                    _main.SetAutoHosts(false);
                    RefreshAll();
                }
            };
            _head.Controls.Add(_sw);

            _lblUpdated = new Label();
            _lblUpdated.AutoSize = false;
            _lblUpdated.Font = Theme.F(9.5f);
            _lblUpdated.ForeColor = Theme.TextDim;
            _lblUpdated.TextAlign = ContentAlignment.MiddleLeft;
            _lblUpdated.Location = new Point(Theme.S(88), Theme.S(62));
            _lblUpdated.Size = Theme.S(360, 30);
            _head.Controls.Add(_lblUpdated);

            _btnRefresh = new FlatButton();
            _btnRefresh.Text = "刷新 IP";
            _btnRefresh.Primary = true;
            _btnRefresh.Width = Theme.S(132);
            _btnRefresh.Height = Theme.S(40);
            _btnRefresh.Location = new Point(0, Theme.S(24));
            _btnRefresh.Click += delegate { RefreshIpNow(); };
            _head.Controls.Add(_btnRefresh);

            _btnEditHosts = new FlatButton();
            _btnEditHosts.Text = "编辑 hosts";
            _btnEditHosts.Width = Theme.S(120);
            _btnEditHosts.Height = Theme.S(40);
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
            _btnResetHosts.Width = Theme.S(124);
            _btnResetHosts.Height = Theme.S(40);
            _head.Controls.Add(_btnResetHosts);
            _btnResetHosts.Click += delegate
            {
                if (MessageBox.Show(this,
                    "这会把 hosts 文件整体恢复成 Windows 初始状态：\r\n\r\n" +
                    "· 本程序写入的 GitHub 优选条目会被清掉\r\n" +
                    "· 你自己加的其他条目也会被清掉\r\n" +
                    "· 原文件会自动备份成 hosts.bak-时间戳\r\n\r\n" +
                    "确定要继续吗？",
                    "还原 hosts", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

                _main.Toast("正在还原 hosts…（会请求管理员权限）");
                _main.CancelHostsPipeline();
                if (_sw != null) _sw.On = false;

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

            _lblBusy = new Label();
            _lblBusy.AutoSize = false;
            _lblBusy.Font = Theme.F(9.5f);
            _lblBusy.ForeColor = Theme.Accent;
            _lblBusy.Location = new Point(Theme.S(88), Theme.S(94));
            _lblBusy.Size = Theme.S(200, 24);
            _lblBusy.Text = "";
            _lblBusy.Visible = false;
            _head.Controls.Add(_lblBusy);

            // ---- 列表 ----
            _list = new Panel();
            _list.BackColor = Theme.Bg;
            _list.AutoScroll = true;
            Controls.Add(_list);

            _list.Paint += delegate (object s, PaintEventArgs e)
            {
                if (_entries != null && _entries.Count > 0) return;
                string msg = string.IsNullOrEmpty(_emptyText) ? EmptyHint : _emptyText;
                TextRenderer.DrawText(e.Graphics, msg, Theme.F(10.5f), _list.ClientRectangle,
                    Theme.TextDim,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
            };

            Resize += delegate { DoLayout(); };
            VisibleChanged += delegate { if (Visible) RefreshAll(); };
        }

        void DoLayout()
        {
            if (_head == null) return;
            _head.Width = Width - Theme.S(72);
            int right = _head.Width - Theme.S(26);
            if (_btnRefresh != null)
            {
                _btnRefresh.Left = right - _btnRefresh.Width;
                _btnRefresh.Top = Theme.S(24);
            }
            if (_btnResetHosts != null)
            {
                _btnResetHosts.Left = _btnRefresh.Left - Theme.S(10) - _btnResetHosts.Width;
                _btnResetHosts.Top = Theme.S(24);
            }
            if (_btnEditHosts != null)
            {
                _btnEditHosts.Left = _btnResetHosts.Left - Theme.S(10) - _btnEditHosts.Width;
                _btnEditHosts.Top = Theme.S(24);
            }
            if (_lblUpdated != null)
                _lblUpdated.Width = Math.Max(Theme.S(160), _btnEditHosts.Left - Theme.S(88) - Theme.S(16));
            _list.Location = new Point(Theme.S(36), _head.Bottom + Theme.S(16));
            _list.Size = new Size(Width - Theme.S(72),
                Math.Max(Theme.S(120), Height - _list.Top - Theme.S(26)));
            LayoutRows();
        }

        void LayoutRows()
        {
            int y = 0;
            int w = Math.Max(Theme.S(200), _list.ClientSize.Width - Theme.S(4));
            foreach (Row r in _rows)
            {
                r.Left = 0; r.Top = y; r.Width = w;
                y += r.Height + Theme.S(3);
            }
            _list.AutoScrollMinSize = new Size(0, y);
        }

        void RefreshIpNow()
        {
            try
            {
                // 刷新 IP 不应该偷偷把"优选开关"打开：
                // 用户可能只是想让代理重新选一次线路，并不想把 hosts 改掉。
                if (!_main.Settings.AutoHosts)
                {
                    // 优选关着：只清代理缓存 + 刷系统 DNS，不碰 hosts
                    IpPicker.ClearAll();
                    HttpEngine.Reset();   // T-6：清空连接池，丢弃指向旧 IP 的连接
                    FlushDns();
                    _main.Toast("已清空线路缓存和 DNS 缓存，新连接会重新选 IP（hosts 优选未开启）");
                    RefreshAll(true);   // 用户主动点刷新：无视节流
                    return;
                }

                // 优选开着：清缓存 + 刷 DNS + 强制全部重测（不沿用现有 IP）
                //
                // BUG-35：之前这个分支没有 ClearAll，IpPicker 里还留着上一次验证过的
                // 候选，所谓"刷新 IP"只是把同一批 IP 又写一遍，按钮语义不成立。
                IpPicker.ClearAll();
                HttpEngine.Reset();   // T-6：清空连接池，丢弃指向旧 IP 的连接
                Task.Run(delegate { FlushDns(); });   // 后台刷 DNS，避免"刷新 IP"时窗口未响应
                _writing = true;
                _preview = null;      // 重新刷新 = 丢掉上次的预览
                RefreshAll();         // 立刻刷新：让"正在测速…"提示显示出来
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

        /// <summary>
        /// 刷新系统 DNS 缓存。
        /// 改了 hosts / 换了 IP 之后，Windows DNS Client 的缓存还在用旧解析，
        /// 表现就是"IP 明明换了但速度没变"，所以必须主动刷一次。
        /// </summary>
        public static void FlushDns()
        {
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(
                    "ipconfig", "/flushdns");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.StandardOutput.ReadToEnd();
                        p.WaitForExit(5000);
                    }
                }
                Util.Log("已刷新系统 DNS 缓存");
            }
            catch (Exception ex) { Util.Log("刷新 DNS 失败: " + ex.Message); }
        }

        /// <summary>正在写入 hosts（测速 + 提权都还没回来）</summary>
        bool _writing;


        /// <summary>测速结果（还没写进 hosts）——先展示，让用户看到选出了什么</summary>
        List<HostsManager.Entry> _preview;

        /// <summary>开始一轮优选：先摆 6 行 → 测速 → 写 hosts → 刷新。</summary>
        void StartHostsProbe()
        {
            _writing = true;
            ShowInitialRows();   // 先摆出 6 行（带 hosts 里现有 IP），再开始测速
            if (_lblUpdated != null)
                _lblUpdated.Text = "正在测速并写入 hosts…（会请求管理员权限）";
            if (_head != null) _head.Invalidate();
            _main.SetAutoHosts(true, delegate
            {
                try
                {
                    _writing = false;
                    if (HostsManager.IsApplied()) _preview = null;
                    RefreshAll();
                }
                catch { }
            });
        }

        /// <summary>
        /// 点开优选时立刻把 6 个域名摆出来（带 hosts 里现有的 IP），
        /// 然后才开始测速——用户先看到列表，再看速度，最后才写入。
        /// </summary>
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
                    _rows[i].Waiting = false;   // "测速中…"
                    _rows[i].Invalidate();
                }
                _emptyText = null;
                _list.Invalidate();
            }
            catch { }
        }

        /// <summary>单个域名测速完成：填上 IP，状态保持"测速中"</summary>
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
            }
            catch { }
        }

        /// <summary>
        /// 把优选出的 IP 渲染到列表（还没测延迟、没写 hosts）。
        /// 这一步就是"先显示 IP"。
        /// </summary>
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
                    _rows[i].Waiting = false;   // "测速中…"（正在测延迟）
                    _rows[i].Invalidate();
                }
                _emptyText = null;
                _list.Invalidate();
                if (_lblUpdated != null)
                    _lblUpdated.Text = "已选出 " + list.Count + " 个 IP，正在测速…";
                if (_head != null) _head.Invalidate();
            }
            catch { }
        }

        /// <summary>延迟测完：把速度填进列表（这一步是"再测速"）</summary>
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
                        _rows[i].Pending = false;   // 显示实测延迟
                        _rows[i].Invalidate();
                        break;
                    }
                }
                if (_lblUpdated != null)
                    _lblUpdated.Text = "测速完成，正在写入 hosts…";
            }
            catch { }
        }

        /// <summary>
        /// 定时更换 / 健康检查写入成功后调用：**原地替换**列表内容。
        ///
        /// 不删光所有行再重建（`BuildRows` 会闪一下空白），只按域名改 IP 和延迟：
        /// 已有的行直接更新，新域名补行，hosts 里没有的行移除。
        /// </summary>
        void UpdateRowsInPlace(List<HostsManager.Entry> list)
        {
            try
            {
                if (list == null) return;

                // 1) 移除新列表里没有的行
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

                // 2) 逐行更新（缺的补上）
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

                DateTime? upd = HostsManager.LastUpdated();
                if (_lblUpdated != null && upd.HasValue)
                    _lblUpdated.Text = "上次更新 " + upd.Value.ToString("MM-dd HH:mm") +
                        "  ·  每 " + MainForm.REFRESH_MINUTES + " 分钟更换";
                if (_head != null) _head.Invalidate();
            }
            catch (Exception ex) { Util.Log("原地更新 IP 列表失败: " + ex.Message); }
        }
        /// <summary>上次开始测速的时间（用于切页节流）</summary>
        DateTime _lastMeasureStart = DateTime.MinValue;
        /// <summary>两次自动测速之间至少间隔多少秒。切页频繁时避免反复测速把系统拖卡。</summary>
        const int MEASURE_THROTTLE_SECONDS = 10;

        /// <summary>重新读 hosts + 测速 + 刷新界面。forceMeasure=true 时无视节流（用户点"刷新 IP"）。</summary>
        public void RefreshAll(bool forceMeasure = false)
        {
            bool applied = HostsManager.IsApplied();
            // 写入已成功：预览（"待写入"那批）必须作废，否则 RefreshAll 会一直渲染预览，
            // 列表永远停在"待写入"、看不到延迟（这就是上一版只是表面修的原因）。
            if (applied && _preview != null) _preview = null;
            bool wanted = _main.Settings.AutoHosts;

            // 三种状态要区分开，不能一律"以 hosts 为准"：
            //   applied=true              → 已生效，开
            //   applied=false && _writing  → 正在写，先保持用户点开的那个状态
            //   applied=false && !_writing → 确实没生效（写失败 / 被手动删了），关
            //
            // 代理和 hosts 可以同时开：走代理的程序不读 hosts，但其它程序会读。
            // 所以开关只按"hosts 里有没有本程序的条目"显示，不再因为代理运行而显示成关。
            if (_sw != null)
                _sw.On = applied || (_writing && wanted);
            // 卡片上的"已开启/已关闭"胶囊读的是 _sw.On，必须跟着重绘，
            // 否则会出现"开关已经变了、文字还是旧的"。
            if (_head != null) _head.Invalidate();

            DateTime? upd = HostsManager.LastUpdated();
            bool proxyRunning = _main.Proxy != null && _main.Proxy.Running;
            if (_writing)
            {
                _lblUpdated.Text = "正在测速并写入 hosts…（会请求管理员权限）";
            }
            else if (!applied)
            {
                _lblUpdated.Text = wanted
                    ? "写入失败：无管理员权限"
                    : "hosts 未生效";
            }
            else if (proxyRunning && applied)
            {
                // 两者同时开是允许的：说清楚生效范围，而不是把开关关掉。
                _lblUpdated.Text = "hosts 已写入：浏览器直连 hosts 里的 IP";
            }
            else
            {
                _lblUpdated.Text = upd.HasValue
                    ? ("上次更新 " + upd.Value.ToString("MM-dd HH:mm") + "  ·  每 " + MainForm.REFRESH_MINUTES + " 分钟更换")
                    : "已写入，但读不到时间戳";
            }
            // 【预览优先】如果手里有"测速结果但还没确认写入"的预览，
            // 就以它为准，不要用 hosts 的实际内容覆盖。
            //
            // 之前这里无条件 ReadEntries()，导致：
            //   ① ApplyPreview 刚把 6 行"待写入"画出来
            //   ② 紧接着某个 RefreshAll（切页/定时器）读到 hosts 还是空的
            //   ③ BuildRows 清掉行 → 列表"跳出来一下又消失"
            if (_preview != null && _preview.Count > 0)
            {
                _entries = _preview;
                BuildRows();
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Pending = true;
                    _rows[i].Waiting = !_writing;   // 还在写 → 待写入；写完了没成功 → 也是待写入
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
                // 区分两种"空"：
                //   正在测速  → 告诉用户在测，别以为卡住/列表丢了
                //   确实没有  → 引导用户开开关
                _emptyText = _writing
                    ? "正在测速…\r\n" +
                      "会对 6 个域名逐个探测候选 IP，完成后自动写入 hosts（约 5～15 秒）。\r\n" +
                      "测速期间列表为空是正常的。"
                    : EmptyHint;
                _list.Invalidate();
                _head.Invalidate();      // 胶囊状态也跟着刷新
                return;
            }
            _emptyText = null;
            _list.Invalidate();
            _head.Invalidate();
            // 切页 / 可见性变化都会走到这里。频繁切换时不要每次都完整测一遍，
            // 否则 6 个域名 × 5 秒的探测会被反复触发，界面和网络都卡。
            if (!_measuring &&
                (forceMeasure || (DateTime.Now - _lastMeasureStart).TotalSeconds >= MEASURE_THROTTLE_SECONDS))
                MeasureAsync();
        }

        void BuildRows()
        {
            foreach (Row r in _rows) { _list.Controls.Remove(r); r.Dispose(); }
            _rows.Clear();
            foreach (HostsManager.Entry e in _entries)
            {
                Row r = new Row();
                r.Domain = e.Domain;
                r.Ip = e.Ip;
                r.Pending = true;
                _list.Controls.Add(r);
                _rows.Add(r);
            }
            LayoutRows();
        }

        async void MeasureAsync()
        {
            if (_measuring) return;          // 防重入
            _lastMeasureStart = DateTime.Now;
            _measuring = true;
            try
            {
                if (_lblBusy != null) _lblBusy.Text = "测速中…";

                // 【关键修复】把本次要测的那一份列表固定下来，测完也用它回填。
                // 之前 ApplyMeasureResult 里重新取 _entries —— 如果测速期间
                // RefreshAll 被触发（健康检查/定时器），_entries 会被替换成新对象，
                // 那些新对象的 Alive 全是默认 false，于是列表整片显示"不可达"。
                List<HostsManager.Entry> snapshot = new List<HostsManager.Entry>(_entries);

                try
                {
                    // 超时从 3 秒放宽到 5 秒：链路抖动时慢 IP 经常 1~3 秒才连上，
                    // 3 秒会把它们误判成不可达。
                    await Task.Run(delegate { HostsManager.MeasureEntries(snapshot, 5000); });
                }
                catch { }

                // 【P1-18】回到 UI 线程再改控件。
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
                try
                {
                    if (IsHandleCreated && !IsDisposed && _lblBusy != null) _lblBusy.Text = "";
                }
                catch { }
            }
        }

        /// <summary>把测速结果写回行（必须在 UI 线程）</summary>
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
            }
            catch { }
        }
    }
}
