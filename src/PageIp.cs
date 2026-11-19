using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// IP 优选状态页。
    ///
    /// 解决"我不知道现在用的什么 IP、它到底通不通"这个问题：
    /// 把 hosts 里正在生效的每条记录列出来，逐个测 TCP 443，
    /// 延迟和健康状态直接摆在面上。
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
        Label _lblEmpty;
        Label _lblBusy;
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
            /// <summary>测速已完成、等待写入 hosts</summary>
            public bool Waiting;

            public Row()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                Height = 38;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.Bg);
                Theme.FillRound(g, new Rectangle(0, 2, Width - 1, Height - 5), 6, Theme.Card);

                int w = Width;
                TextRenderer.DrawText(g, Domain, Theme.F(9.5f),
                    new Rectangle(16, 0, Math.Max(120, w - 340), Height), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

                TextRenderer.DrawText(g, Ip, Theme.F(9f),
                    new Rectangle(w - 310, 0, 160, Height), Theme.TextDim,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                string lat;
                Color latColor;
                if (Pending) { lat = Waiting ? "待写入" : "测速中…"; latColor = Waiting ? Theme.Accent : Theme.TextFaint; }
                else if (!Alive) { lat = "不可达"; latColor = Theme.Red; }
                else if (LatencyMs < 0) { lat = "—"; latColor = Theme.TextFaint; }
                else
                {
                    lat = LatencyMs + " ms";
                    latColor = LatencyMs < 200 ? Theme.Green
                             : LatencyMs < 600 ? Theme.Yellow : Theme.Red;
                }
                TextRenderer.DrawText(g, lat, Theme.F(9f),
                    new Rectangle(w - 140, 0, 100, Height), latColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);

                // 状态圆点
                Color dot = Pending ? Theme.TextFaint : (Alive ? Theme.Green : Theme.Red);
                using (SolidBrush b = new SolidBrush(dot))
                    g.FillEllipse(b, w - 32, (Height - 8) / 2, 8, 8);
            }
        }

        public PageIp(MainForm main)
        {
            _main = main;
            Title = "IP 优选";
            Subtitle = "当前 hosts 里生效的 GitHub 节点，以及它们的实时连通性";
            // 【先测速再写入】订阅"测速完成"回调：结果先显示到列表，再去写 hosts。
            _main.OnProbeFinished = delegate (System.Collections.Generic.Dictionary<string, string> best)
            {
                try
                {
                    BeginInvoke(new Action(delegate { ApplyPreview(best); }));
                }
                catch { }
            };

            // ---- 顶部卡片 ----
            _head = new Panel();
            _head.BackColor = Theme.Card;
            _head.Location = new Point(32, 92);
            _head.Height = 112;
            _head.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.FillRound(e.Graphics, new Rectangle(0, 0, _head.Width - 1, _head.Height - 1), 10, Theme.Card);
                Theme.DrawRound(e.Graphics, new Rectangle(0, 0, _head.Width - 1, _head.Height - 1), 10, Theme.Border, 1);
                TextRenderer.DrawText(e.Graphics, "自动 IP 优选", Theme.F(11f, FontStyle.Bold),
                    new Rectangle(16, 12, 200, 24), Theme.Text, TextFormatFlags.NoPrefix);

                // 状态胶囊：开启 / 关闭
                bool on = _sw != null && _sw.On;
                string badge = on ? "已开启" : "已关闭";
                Color bc = on ? Theme.Green : Theme.TextFaint;
                int bw = TextRenderer.MeasureText(badge, Theme.F(8.5f)).Width + 18;
                int titleW = TextRenderer.MeasureText("自动 IP 优选", Theme.F(11f, FontStyle.Bold)).Width;
                Rectangle br = new Rectangle(16 + titleW + 12, 14, bw, 20);
                Theme.FillRound(e.Graphics, br, 10, on ? ColorTranslator.FromHtml("#12261A") : ColorTranslator.FromHtml("#1C2129"));
                Theme.DrawRound(e.Graphics, br, 10, bc, 1);
                TextRenderer.DrawText(e.Graphics, badge, Theme.F(8.5f), br, bc,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(e.Graphics,
                    "测速后把最快 IP 写进 hosts，所有程序都生效；每 30 分钟自动重新优选。",
                    Theme.F(8.5f), new Rectangle(16, 78, _head.Width - 200, 18), Theme.TextFaint,
                    TextFormatFlags.NoPrefix);
            };
            Controls.Add(_head);

            _sw = new Toggle();
            _sw.Size = new Size(44, 24);
            _sw.Location = new Point(16, 44);
            _sw.Changed += delegate
            {
                if (_sw.On)
                {
                    // 打开：写入是异步的（要测速 + 提权），先置"正在写"标志，
                    // 等真正写完再刷新。否则立刻刷新会读到旧 hosts，把开关又拨回去。
                    _writing = true;
                    RefreshAll();   // 立刻刷新：让"正在测速…"提示显示出来
                    _main.SetAutoHosts(true, delegate
                    {
                        try
                        {
                            _writing = false;
                            // 写入已结束：如果 hosts 里确实有内容，就丢掉预览按真实状态显示；
                            // 如果写入失败（UAC 拒绝等），保留预览让用户看到"本来要写什么"。
                            if (HostsManager.IsApplied()) _preview = null;
                            RefreshAll();
                        }
                        catch { }
                    });
                }
                else
                {
                    // 关闭：删除是同步的，直接刷新
                    _writing = false;
                    _preview = null;   // 关闭优选：预览也一起丢掉
                    _main.SetAutoHosts(false);
                    RefreshAll();
                }
            };
            _head.Controls.Add(_sw);

            _lblUpdated = new Label();
            _lblUpdated.AutoSize = false;
            _lblUpdated.Font = Theme.F(8.5f);
            _lblUpdated.ForeColor = Theme.TextDim;
            _lblUpdated.Location = new Point(72, 48);
            _lblUpdated.Height = 18;
            _head.Controls.Add(_lblUpdated);

            _btnRefresh = new FlatButton();
            _btnRefresh.Text = "刷新 IP";
            _btnRefresh.Primary = true;          // 主操作，蓝色更醒目
            _btnRefresh.Width = 96;
            _btnRefresh.Height = 30;
            _btnRefresh.Location = new Point(0, 14);   // 由 DoLayout 定位到右侧
            _btnRefresh.Click += delegate { RefreshIpNow(); };
            _head.Controls.Add(_btnRefresh);

            // 编辑 hosts：用提权记事本打开，改完 Ctrl+S 即可
            _btnEditHosts = new FlatButton();
            _btnEditHosts.Text = "编辑 hosts";
            _btnEditHosts.Width = 92;
            _btnEditHosts.Height = 30;
            _head.Controls.Add(_btnEditHosts);
            _btnEditHosts.Click += delegate
            {
                string msg;
                if (!HostsManager.OpenInEditor(out msg))
                    MessageBox.Show(this, "打开失败：\r\n\r\n" + msg, "打开 hosts",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            // 还原 hosts：整体重置为 Windows 默认（只剩注释）
            _btnResetHosts = new FlatButton();
            _btnResetHosts.Text = "还原 hosts";
            _btnResetHosts.Danger = true;        // 破坏性操作，红色提示
            _btnResetHosts.Width = 100;
            _btnResetHosts.Height = 30;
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

                // 【P1-15 补完】RestoreDefault 会提权写 hosts，放后台，别卡 UI
                _main.Toast("正在还原 hosts…（会请求管理员权限）");
                _main.Settings.AutoHosts = false;
                SettingsStore.Save(_main.Settings);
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
            _lblBusy.Font = Theme.F(8.5f);
            _lblBusy.ForeColor = Theme.Accent;
            _lblBusy.Location = new Point(150, 50);
            _lblBusy.Width = 120;
            _lblBusy.Height = 18;
            _lblBusy.Text = "";
            _lblBusy.Visible = false;   // 测速状态靠列表行显示，避免和更新文字抢位置
            _head.Controls.Add(_lblBusy);

            // ---- 列表卡片 ----
            _list = new Panel();
            _list.BackColor = Theme.Bg;
            _list.AutoScroll = true;
            Controls.Add(_list);

            _lblEmpty = new Label();
            _lblEmpty.AutoSize = false;
            _lblEmpty.TextAlign = ContentAlignment.MiddleCenter;
            _lblEmpty.ForeColor = Theme.TextFaint;
            _lblEmpty.Font = Theme.F(9.5f);
            _lblEmpty.BackColor = Theme.Bg;   // 不透明：避免被列表区的重绘糊掉
            _lblEmpty.Text = "还没有写入 hosts。\r\n打开上面的开关，软件会先测速、再把最快的 IP 写进去。";
            Controls.Add(_lblEmpty);
            _lblEmpty.BringToFront();         // 必须在最上层，否则空的检测列表会盖住提示

            Resize += delegate { DoLayout(); };
            VisibleChanged += delegate { if (Visible) RefreshAll(); };
        }

        void DoLayout()
        {
            if (_head == null) return;
            _head.Width = Width - 64;
            // 按钮靠右对齐：刷新 IP(96) | 还原 hosts(100) | 编辑 hosts(92)，间距 8
            int right = _head.Width - 16;
            if (_btnRefresh != null)
            {
                _btnRefresh.Left = right - 96;
                _btnRefresh.Top = 14;
            }
            if (_btnResetHosts != null)
            {
                _btnResetHosts.Left = right - 96 - 8 - 100;
                _btnResetHosts.Top = 14;
            }
            if (_btnEditHosts != null)
            {
                _btnEditHosts.Left = right - 96 - 8 - 100 - 8 - 92;
                _btnEditHosts.Top = 14;
            }
            if (_lblUpdated != null) _lblUpdated.Width = Math.Max(120, _head.Width - 72 - 400);
            if (_lblBusy != null) _lblBusy.Width = 120;
            _list.Location = new Point(32, _head.Bottom + 12);
            _list.Size = new Size(Width - 64, Math.Max(120, Height - _list.Top - 20));
            _lblEmpty.Location = _list.Location;
            _lblEmpty.Size = _list.Size;
            LayoutRows();
        }

        void LayoutRows()
        {
            int y = 0;
            int w = Math.Max(200, _list.ClientSize.Width - 4);
            foreach (Row r in _rows)
            {
                r.Left = 0; r.Top = y; r.Width = w;
                y += r.Height + 3;
            }
            _list.AutoScrollMinSize = new Size(0, y);
        }

        /// <summary>
        /// 手动刷新 IP：
        ///   1. 清空代理的 IP 优选缓存（让新连接重新选，而不是继续用旧的）
        ///   2. 重新测速并把结果写进 hosts
        ///   3. 重读并重新测当前状态
        /// 三步做完，新开的连接就会走新 IP。
        /// </summary>
        void RefreshIpNow()
        {
            try
            {
                // 刷新 IP 不应该偷偷把"优选开关"打开：
                // 用户可能只是想让代理重新选一次线路，并不想把 hosts 改掉。
                // 所以按当前开关状态分流。
                if (!_main.Settings.AutoHosts)
                {
                    // 优选关着：只清代理缓存 + 刷系统 DNS，不碰 hosts
                    IpPicker.ClearAll();
                    HttpEngine.Reset();   // T-6：清空连接池，丢弃指向旧 IP 的连接
                    FlushDns();
                    _main.Toast("已清空线路缓存和 DNS 缓存，新连接会重新选 IP（hosts 优选未开启）");
                    RefreshAll();
                    return;
                }

                // 优选开着：清缓存 + 刷 DNS + 强制全部重测（不沿用现有 IP）
                HttpEngine.Reset();   // T-6：清空连接池，丢弃指向旧 IP 的连接
                FlushDns();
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

        /// <summary>
        /// 把"测速结果"渲染到列表（不写 hosts）。
        /// 状态列显示"待写入"，写完 hosts 之后 RefreshAll 会换成实测延迟。
        /// </summary>
        void ApplyPreview(System.Collections.Generic.Dictionary<string, string> best)
        {
            try
            {
                if (best == null || best.Count == 0) return;
                List<HostsManager.Entry> list = new List<HostsManager.Entry>();
                foreach (string d in HostsManager.WebDomains)
                {
                    string ip;
                    if (!best.TryGetValue(d, out ip) || string.IsNullOrEmpty(ip)) continue;
                    HostsManager.Entry e = new HostsManager.Entry();
                    e.Domain = d;
                    e.Ip = ip;
                    e.IsCurrent = false;
                    list.Add(e);
                }
                if (list.Count == 0) return;

                _preview = list;
                _entries = list;
                BuildRows();
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Pending = true;
                    _rows[i].Waiting = true;     // 显示"待写入"
                    _rows[i].Invalidate();
                }
                _lblEmpty.Visible = false;
                if (_lblUpdated != null)
                    _lblUpdated.Text = "已测出 " + list.Count + " 个域名的最优 IP，正在写入 hosts…";
            }
            catch { }
        }
        /// <summary>重新读 hosts + 测速 + 刷新界面</summary>
        public void RefreshAll()
        {
            bool applied = HostsManager.IsApplied();
            bool wanted = _main.Settings.AutoHosts;

            // 三种状态要区分开，不能一律"以 hosts 为准"：
            //   applied=true              → 已生效，开
            //   applied=false && _writing  → 正在写，先保持用户点开的那个状态
            //   applied=false && !_writing → 确实没生效（写失败 / 被手动删了），关
            if (_sw != null)
                _sw.On = applied || (_writing && wanted);

            DateTime? upd = HostsManager.LastUpdated();
            if (_writing)
            {
                _lblUpdated.Text = "正在测速并写入 hosts…（会请求管理员权限）";
            }
            else if (!applied)
            {
                _lblUpdated.Text = wanted
                    ? "写入未成功：hosts 里没有本程序的条目（可能是管理员权限被拒绝）"
                    : "hosts 里没有本程序的条目（未生效）";
            }
            else
            {
                _lblUpdated.Text = upd.HasValue
                    ? ("上次更新 " + upd.Value.ToString("MM-dd HH:mm") + "  ·  每 30 分钟自动刷新")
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
                _lblEmpty.Visible = false;
                return;
            }

            _entries = HostsManager.ReadEntries();
            BuildRows();

            if (_entries.Count == 0)
            {
                // 区分两种"空"：
                //   正在测速  → 告诉用户在测，别以为卡住/列表丢了
                //   确实没有  → 引导用户开开关
                if (_writing)
                {
                    _lblEmpty.Text = "正在测速…\r\n" +
                                     "会对 6 个域名逐个探测候选 IP，完成后自动写入 hosts（约 5～15 秒）。\r\n" +
                                     "测速期间列表为空是正常的。";
                }
                else
                {
                    _lblEmpty.Text = "还没有写入 hosts。\r\n" +
                                     "打开上面的开关，软件会先测速、再把最快的 IP 写进去。";
                }
                _lblEmpty.Visible = true;
                try { _lblEmpty.BringToFront(); } catch { }
                return;
            }
            _lblEmpty.Visible = false;
            if (!_measuring) MeasureAsync();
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
