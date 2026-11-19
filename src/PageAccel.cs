using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GhBooster
{
    public sealed class PageAccel : PageBase
    {
        readonly MainForm _main;
        Toggle _sw, _swEnv;
        // hosts 优选开关统一在「IP 优选」页，这里不再重复
        Label _lblState, _lblInfo, _lblHint, _lblEnv;
        Panel _card, _card2;
        FlatButton _btnSpeed, _btnTestPage, _btnAdd;
        Panel _mirrorList;
        System.Windows.Forms.Timer _timer;
        readonly List<MirrorRow> _rows = new List<MirrorRow>();
        Label _lblIssue;
        List<EnvIssue> _envIssues = new List<EnvIssue>();

        sealed class MirrorRow : Control
        {
            public MirrorDef Mirror;
            public string Result = "";
            public Color ResultColor = Theme.TextDim;
            public bool Testing;
            public bool AllowDelete;
            public event EventHandler DeleteRequested;
            Rectangle _del = Rectangle.Empty;
            bool _delHover;

            public MirrorRow(MirrorDef m)
            {
                Mirror = m;
                AllowDelete = !m.Builtin;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                Height = 40;
                BackColor = Theme.Card;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                bool h = AllowDelete && _del.Contains(e.Location);
                if (h != _delHover) { _delHover = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _delHover = false; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e);
            }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                if (AllowDelete && _del.Contains(e.Location))
                {
                    EventHandler h = DeleteRequested;
                    if (h != null) h(this, EventArgs.Empty);
                }
                base.OnMouseClick(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.Card);
                int rightPad = AllowDelete ? 196 : 170;
                TextRenderer.DrawText(g, Mirror.Name, Theme.F(9.5f, FontStyle.Bold),
                    new Rectangle(12, 0, 140, Height), Mirror.Enabled ? Theme.Text : Theme.TextFaint,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, Mirror.Prefix, Theme.F(8.5f),
                    new Rectangle(146, 0, Math.Max(40, Width - 146 - rightPad), Height), Theme.TextFaint,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                string txt = Testing ? "测速中…" : Result;
                Color c = Testing ? Theme.Yellow : ResultColor;
                TextRenderer.DrawText(g, txt, Theme.F(9f),
                    new Rectangle(Width - rightPad + 10, 0, 150, Height), c,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);

                if (AllowDelete)
                {
                    _del = new Rectangle(Width - 30, (Height - 22) / 2, 22, 22);
                    if (_delHover) Theme.FillRound(g, _del, 4, ColorTranslator.FromHtml("#21262D"));
                    using (Pen p = new Pen(_delHover ? Theme.Red : Theme.TextFaint, 1.2f))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        int cx = _del.X + 11, cy = _del.Y + 11;
                        g.DrawLine(p, cx - 4, cy - 4, cx + 4, cy + 4);
                        g.DrawLine(p, cx + 4, cy - 4, cx - 4, cy + 4);
                    }
                }
                else _del = Rectangle.Empty;
            }
        }

        public PageAccel(MainForm main)
        {
            _main = main;
            Title = "网页加速";
            Subtitle = "开启本地智能代理：GitHub 域名自动优选最快 IP，打不开时自动换线路重试";

            _card = new Panel();
            _card.BackColor = Theme.Card;
            _card.Location = new Point(32, 92);
            _card.Height = 296;
            _card.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.FillRound(e.Graphics, new Rectangle(0, 0, _card.Width - 1, _card.Height - 1), 10, Theme.Card);
                Theme.DrawRound(e.Graphics, new Rectangle(0, 0, _card.Width - 1, _card.Height - 1), 10, Theme.Border, 1);
            };
            Controls.Add(_card);

            _sw = new Toggle();
            _sw.Size = new Size(56, 30);
            _sw.Location = new Point(24, 22);
            _sw.Changed += delegate { ToggleProxy(_sw.On); };
            _card.Controls.Add(_sw);

            _lblState = new Label();
            _lblState.Text = "未开启";
            _lblState.Font = Theme.F(13f, FontStyle.Bold);
            _lblState.ForeColor = Theme.Text;
            _lblState.AutoSize = true;
            _lblState.Location = new Point(96, 18);
            _card.Controls.Add(_lblState);

            _lblInfo = new Label();
            _lblInfo.Text = "";
            _lblInfo.Font = Theme.F(9f);
            _lblInfo.ForeColor = Theme.TextDim;
            _lblInfo.AutoSize = false;
            _lblInfo.Location = new Point(96, 50);
            _lblInfo.Size = new Size(700, 20);
            _card.Controls.Add(_lblInfo);

            _lblHint = new Label();
            _lblHint.Text = "开启后自动设置 Windows 系统代理，Edge / Chrome 立即生效；关闭即还原。\r\n只接管 GitHub 相关域名，其他网站照常直连，不影响上网。";
            _lblHint.Font = Theme.F(8.5f);
            _lblHint.ForeColor = Theme.TextFaint;
            _lblHint.AutoSize = true;
            _lblHint.MaximumSize = new Size(820, 0);
            _lblHint.Location = new Point(96, 76);
            _card.Controls.Add(_lblHint);

            _btnTestPage = new FlatButton();
            _btnTestPage.Text = "连通性检测";
            _btnTestPage.Width = 96;
            _btnTestPage.Height = 30;
            _btnTestPage.Location = new Point(600, 18);
            _btnTestPage.Click += delegate { TestConnectivity(); };
            _card.Controls.Add(_btnTestPage);

            // ---- 全局加速（环境变量）：让命令行 / VSCode 扩展也走代理 ----
            _swEnv = new Toggle();
            _swEnv.Size = new Size(44, 24);
            _swEnv.Location = new Point(24, 134);
            _swEnv.Changed += delegate { ToggleEnvProxy(_swEnv.On); };
            _card.Controls.Add(_swEnv);

            _lblEnv = new Label();
            _lblEnv.Text = "全局加速：让命令行工具、VSCode 扩展、git、npm 也走代理";
            _lblEnv.Font = Theme.F(9.5f);
            _lblEnv.ForeColor = Theme.Text;
            _lblEnv.AutoSize = true;
            _lblEnv.Location = new Point(80, 130);
            _card.Controls.Add(_lblEnv);

            Label lblEnvHint = new Label();
            lblEnvHint.Text = "原理：写入用户环境变量 HTTP_PROXY / HTTPS_PROXY（系统代理对 Node.js 程序无效）。\r\n" +
                              "开启后需要重启 VSCode / 终端才能生效；关闭时会自动清除。";
            lblEnvHint.Font = Theme.F(8.5f);
            lblEnvHint.ForeColor = Theme.TextFaint;
            lblEnvHint.AutoSize = true;
            lblEnvHint.MaximumSize = new Size(760, 0);
            lblEnvHint.Location = new Point(80, 155);
            _card.Controls.Add(lblEnvHint);

            // ---- 环境自检结果（启动时自动检测）----
            _lblIssue = new Label();
            _lblIssue.Text = "";
            _lblIssue.Font = Theme.F(9f, FontStyle.Bold);
            _lblIssue.ForeColor = Theme.Red;
            _lblIssue.AutoSize = true;
            _lblIssue.Cursor = Cursors.Hand;
            _lblIssue.Location = new Point(24, 196);
            _lblIssue.Click += delegate { FixEnvIssues(); };
            _card.Controls.Add(_lblIssue);

            // ---- hosts 优选：这里只放一个入口，开关本身统一在「IP 优选」页 ----
            //
            // 之前这个页面也有一个「自动 IP 优选」开关，和 IP 优选页的开关是同一个设置，
            // 两处都能改，容易让人困惑"到底以哪个为准"。现在这里只做跳转。
            Label lblHostsEntry = new Label();
            lblHostsEntry.Text = "自动 IP 优选（hosts）：在「IP 优选」页管理 →";
            lblHostsEntry.Font = Theme.F(9f);
            lblHostsEntry.ForeColor = Theme.Accent;
            lblHostsEntry.AutoSize = true;
            lblHostsEntry.Cursor = Cursors.Hand;
            lblHostsEntry.Location = new Point(24, 234);
            lblHostsEntry.Click += delegate { _main.NavigateTo(4); };   // 4 = IP 优选页
            _card.Controls.Add(lblHostsEntry);

            _card2 = new Panel();
            _card2.BackColor = Theme.Card;
            _card2.Location = new Point(32, 400);
            _card2.Height = 300;
            _card2.Paint += delegate (object s, PaintEventArgs e)
            {
                Theme.FillRound(e.Graphics, new Rectangle(0, 0, _card2.Width - 1, _card2.Height - 1), 10, Theme.Card);
                Theme.DrawRound(e.Graphics, new Rectangle(0, 0, _card2.Width - 1, _card2.Height - 1), 10, Theme.Border, 1);
            };
            Controls.Add(_card2);

            Label lt = new Label();
            lt.Text = "下载镜像测速";
            lt.Font = Theme.F(10.5f, FontStyle.Bold);
            lt.ForeColor = Theme.Text;
            lt.AutoSize = true;
            lt.Location = new Point(20, 8);
            _card2.Controls.Add(lt);

            Label lt2 = new Label();
            lt2.Text = "按实测延迟排序，最快的会优先用于下载";
            lt2.Font = Theme.F(8.5f);
            lt2.ForeColor = Theme.TextFaint;
            lt2.AutoSize = true;
            lt2.Location = new Point(20, 37);
            _card2.Controls.Add(lt2);

            _btnSpeed = new FlatButton();
            _btnSpeed.Text = "开始测速";
            _btnSpeed.Width = 96;
            _btnSpeed.Height = 28;
            _btnSpeed.Location = new Point(_card2.Width - 112, 16);
            _btnSpeed.Click += delegate { MeasureAsync(); };
            _card2.Controls.Add(_btnSpeed);

            _btnAdd = new FlatButton();
            _btnAdd.Text = "+ 添加镜像";
            _btnAdd.Width = 100;
            _btnAdd.Height = 28;
            _btnAdd.Location = new Point(_card2.Width - 220, 16);
            _btnAdd.Click += delegate { AddMirror(); };
            _card2.Controls.Add(_btnAdd);

            _mirrorList = new Panel();
            _mirrorList.BackColor = Theme.Card;
            _mirrorList.Location = new Point(12, 72);
            _mirrorList.AutoScroll = true;
            _card2.Controls.Add(_mirrorList);

            _card2.Resize += delegate
            {
                _btnSpeed.Left = _card2.Width - 112;
                _btnAdd.Left = _card2.Width - 220;
                _mirrorList.Size = new Size(_card2.Width - 24, _card2.Height - 84);
                foreach (MirrorRow r in _rows) { r.Width = _mirrorList.ClientSize.Width - 2; }
            };

            Resize += delegate { DoLayout(); };
            DoLayout();
            BuildRows();

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 800;
            _timer.Tick += delegate { UpdateState(); };
            _timer.Start();
        }

        void DoLayout()
        {
            if (_card == null) return;
            _card.Width = Width - 64;
            _card2.Width = Width - 64;
            _card2.Top = 404;
            _card2.Height = Math.Max(160, Height - 404 - 20);
            _btnSpeed.Left = _card2.Width - 112;
            _btnAdd.Left = _card2.Width - 220;
            _btnTestPage.Left = _card.Width - 112;
            _lblHint.MaximumSize = new Size(_card.Width - 130, 0);
            _lblInfo.Width = _card.Width - 140;
            foreach (MirrorRow r in _rows) r.Width = _mirrorList.ClientSize.Width - 2;
        }

        public void BuildRows()
        {
            foreach (MirrorRow r in _rows) { _mirrorList.Controls.Remove(r); r.Dispose(); }
            _rows.Clear();
            int y = 0;
            foreach (MirrorDef m in _main.Settings.Mirrors)
            {
                MirrorRow row = new MirrorRow(m);
                row.Left = 0;
                row.Top = y;
                row.Width = _mirrorList.ClientSize.Width - 2;
                MirrorRow rr = row;
                row.DeleteRequested += delegate { DeleteMirror(rr.Mirror); };
                _mirrorList.Controls.Add(row);
                _rows.Add(row);
                y += 40;
            }
            _mirrorList.AutoScrollMinSize = new Size(0, y);
        }

        void AddMirror()
        {
            using (MirrorDialog d = new MirrorDialog(null))
            {
                if (d.ShowDialog(this) != DialogResult.OK || d.Result == null) return;
                string prefix = d.Result.Prefix;
                if (_main.Settings.Mirrors.Exists(delegate (MirrorDef m) { return m.Prefix.Equals(prefix, StringComparison.OrdinalIgnoreCase); }))
                {
                    MessageBox.Show(this, "这个镜像已经添加过了", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                _main.Settings.Mirrors.Add(d.Result);
                SettingsStore.Save(_main.Settings);
                BuildRows();
                _main.Toast("已添加镜像 " + d.Result.Name);
                // 加完马上测一下，能不能用当场就知道
                MirrorRow row = _rows.Find(delegate (MirrorRow r) { return r.Mirror == d.Result; });
                if (row != null)
                {
                    Task t = MeasureRowAsync(row);
                    t.ContinueWith(delegate
                    {
                        try
                        {
                            BeginInvoke(new Action(delegate
                            {
                                if (row.ResultColor == Theme.Red)
                                    MessageBox.Show(this,
                                        "这个镜像没通过测速（" + row.Result + "）。\n\n" +
                                        "请确认：\n" +
                                        "1. 地址是不是「前缀 + 完整 GitHub 地址」这种格式；\n" +
                                        "2. 站点本身是否可访问。",
                                        "镜像不可用", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }));
                        }
                        catch { }
                    });
                }
            }
        }

        void DeleteMirror(MirrorDef m)
        {
            if (m.Builtin) return;
            if (MessageBox.Show(this, "删除镜像「" + m.Name + "」？", "确认",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _main.Settings.Mirrors.Remove(m);
            SettingsStore.Save(_main.Settings);
            BuildRows();
        }

        public void SyncFromSettings()
        {
            BuildRows();
        }

        /// <summary>看门狗发现代理意外停止时调用：把界面开关拨回"未开启"</summary>
        public void OnProxyDied()
        {
            try
            {
                _sw.On = false;
                _lblState.Text = "已停止";
                _lblState.ForeColor = Theme.Red;
                _lblInfo.Text = "代理意外停止，系统代理已自动还原";
                UpdateState();
            }
            catch { }
        }

        public void ToggleProxy(bool on, bool silent = false)
        {
            try
            {
                if (on)
                {
                    if (_main.Proxy == null) _main.Proxy = new ProxyServer(_main.Settings.ProxyPort);
                    _main.Proxy.Start();
                    MainForm.SetSystemProxy(true, _main.Proxy.Port);
                    _main.Settings.ProxyPort = _main.Proxy.Port;
                    _main.Settings.ProxyEnabled = true;
                    _main.Settings.SetSystemProxy = true;
                    _main.Settings.GlobalEnv = _swEnv.On;
                    SettingsStore.Save(_main.Settings);
                    _lblState.Text = "正在加速";
                    _lblState.ForeColor = Theme.Green;

                    // 【重复开关清理】
                    //
                    // hosts 优选和本地代理是两套并行方案，但同时开只有代理生效：
                    // 代理收到的是 CONNECT 里的域名，由代理自己解析，不读本地 hosts。
                    // 留着 hosts 的结果是 IP 优选页显示一堆"不可达"的过期条目，
                    // 开关还写着"已开启"，看起来像坏了。
                    //
                    // 所以开代理时把 hosts 优选关掉，保持状态诚实。
                    try
                    {
                        if (HostsManager.IsApplied())
                        {
                            Util.Log("开启本地代理：hosts 优选在代理模式下不生效，已自动关闭");
                            _main.SetAutoHosts(false);
                            _main.Toast("已开启代理，hosts 优选已自动关闭（代理会自己解析域名）");
                        }
                    }
                    catch { }
                }
                else
                {
                    if (_main.Proxy != null) _main.Proxy.Stop();
                    MainForm.SetSystemProxy(false);
                    _main.Settings.ProxyEnabled = false;
                    _main.Settings.SetSystemProxy = false;
                    // 代理停了，环境变量也必须撤掉，否则命令行工具会指向一个死端口
                    if (ProxyEnv.IsEnabled) ProxyEnv.Disable();
                    _swEnv.On = false;
                    _main.Settings.GlobalEnv = false;

                    // 关掉网页加速 = 不再加速，hosts 里我们写的条目也应该一起撤掉。
                    //
                    // 必须走 _main.SetAutoHosts(false)，不能只删一次 hosts：
                    // SetAutoHosts 会同时取消在飞的测速任务、Dispose 30 分钟定时器。
                    // 否则用户看到"未开启"，hosts 却每 30 分钟被后台定时器重新写一遍。
                    try
                    {
                        _main.SetAutoHosts(false);
                        Util.Log("关闭网页加速 → 已停止 hosts 优选（含定时器）");
                    }
                    catch (Exception hex) { Util.Log("关闭加速时停止 hosts 优选异常: " + hex.Message); }

                    SettingsStore.Save(_main.Settings);
                    _lblState.Text = "未开启";
                    _lblState.ForeColor = Theme.Text;
                }
            }
            catch (Exception ex)
            {
                // 启动失败必须把开关拨回去，否则界面显示"已开启"但其实没跑起来
                _sw.On = false;
                _lblState.Text = "启动失败";
                _lblState.ForeColor = Theme.Red;
                _lblInfo.Text = ex.Message;
                Util.Log("代理启动失败: " + ex);
                if (!silent)
                    MessageBox.Show(this, "本地代理启动失败：\n\n" + ex.Message, "启动失败",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdateState();
        }

        /// <summary>启动时恢复上次的开关状态（静默，不打扰）</summary>
        public void RestoreSavedState()
        {
            try
            {
                if (_main.Settings.ProxyEnabled && !(_main.Proxy != null && _main.Proxy.Running))
                {
                    _sw.On = true;
                    ToggleProxy(true, true);
                }
                if (_main.Settings.GlobalEnv && _main.Proxy != null && _main.Proxy.Running)
                {
                    ProxyEnv.Enable(_main.Proxy.Port);
                    _swEnv.On = true;
                    Util.Log("已恢复全局加速（环境变量）");
                }
            }
            catch (Exception ex) { Util.Log("恢复开关状态失败: " + ex.Message); }
            UpdateState();
        }

        /// <summary>全局加速：写 HTTP(S)_PROXY 环境变量，让 Node.js / git / npm / VSCode 扩展也走代理</summary>
        public void ToggleEnvProxy(bool on)
        {
            try
            {
                if (on)
                {
                    if (_main.Proxy == null || !_main.Proxy.Running)
                    {
                        _swEnv.On = false;
                        MessageBox.Show(this,
                            "请先打开上面的「本地代理」开关，再开启全局加速。\n\n" +
                            "全局加速只是把代理地址写进环境变量，本身不启动代理。",
                            "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    ProxyEnv.Enable(_main.Proxy.Port);
                    _main.Settings.GlobalEnv = true;
                    SettingsStore.Save(_main.Settings);
                    MessageBox.Show(this,
                        "已写入用户环境变量：\n" +
                        "  HTTP_PROXY  = http://127.0.0.1:" + _main.Proxy.Port + "\n" +
                        "  HTTPS_PROXY = http://127.0.0.1:" + _main.Proxy.Port + "\n\n" +
                        "⚠ 已经打开的程序读不到新变量，请重启 VSCode / 终端后再登录 GitHub。\n" +
                        "（VSCode 里也可以手动设 http.proxy = http://127.0.0.1:" + _main.Proxy.Port + "）",
                        "全局加速已开启", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    ProxyEnv.Disable();
                    _main.Settings.GlobalEnv = false;
                    SettingsStore.Save(_main.Settings);
                }
            }
            catch (Exception ex)
            {
                _swEnv.On = false;
                Util.Log("全局加速设置失败: " + ex.Message);
                MessageBox.Show(this, "写入环境变量失败：\n\n" + ex.Message, "失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdateState();
        }

        /// <summary>连通性检测：GitHub 登录链路用到的几个端点</summary>
        async void TestConnectivity()
        {
            _btnTestPage.Enabled = false;
            _btnTestPage.Text = "检测中…";
            int port = _main.Proxy != null && _main.Proxy.Running ? _main.Proxy.Port : 0;
            string[] urls =
            {
                "https://github.com/login/device",
                "https://api.github.com/user",
                "https://github.com/login/oauth/access_token",
                "https://raw.githubusercontent.com/torvalds/linux/master/README"
            };
            List<Task<string>> tasks = new List<Task<string>>();
            foreach (string u in urls)
            {
                string url = u;
                tasks.Add(Task.Run(async delegate
                {
                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        using (HttpClientHandler h = new HttpClientHandler())
                        {
                            if (port > 0) { h.Proxy = new System.Net.WebProxy("http://127.0.0.1:" + port); h.UseProxy = true; }
                            else h.UseProxy = false;
                            using (HttpClient c = new HttpClient(h))
                            {
                                c.Timeout = TimeSpan.FromSeconds(15);
                                using (HttpResponseMessage r = await c.GetAsync(url).ConfigureAwait(false))
                                {
                                    sw.Stop();
                                    return string.Format("{0}  ->  HTTP {1}  ({2} ms)", url, (int)r.StatusCode, sw.ElapsedMilliseconds);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        sw.Stop();
                        string msg = ex is TaskCanceledException ? "超时" : ex.Message;
                        if (msg.Length > 60) msg = msg.Substring(0, 60);
                        return string.Format("{0}  ->  X {1}  ({2} ms)", url, msg, sw.ElapsedMilliseconds);
                    }
                }));
            }
            string[] result = await Task.WhenAll(tasks);
            _btnTestPage.Enabled = true;
            _btnTestPage.Text = "连通性检测";

            // hosts 检查：很多"GitHub 加速教程"会让人往 hosts 写死 IP，
            // 换网络之后那个 IP 不通，浏览器和 VSCode 就全部超时。
            HostsUtil.HostsReport hr = null;
            string hostsText;
            try
            {
                hr = HostsUtil.Inspect();
                if (hr.EntryCount == 0) hostsText = "hosts: 没有 GitHub 条目，正常";
                else if (hr.DeadIps.Count == 0) hostsText = "hosts: 有 " + hr.EntryCount + " 条 GitHub 记录，IP 可达";
                else hostsText = "hosts: ! 有 " + hr.EntryCount + " 条记录，其中 " + hr.DeadIps.Count + " 个 IP 不可达（就是它们导致超时）";
            }
            catch { hostsText = "hosts: 读取失败"; }

            string body = (port > 0 ? "经由本地代理 127.0.0.1:" + port : "直连（代理未开启）") + "\r\n\r\n"
                        + string.Join("\r\n", result)
                        + "\r\n\r\n" + hostsText
                        + "\r\n\r\nGitHub 账号登录需要前三条。";
            MessageBox.Show(this, body, "连通性检测", MessageBoxButtons.OK, MessageBoxIcon.Information);

            if (hr != null && hr.DeadIps.Count > 0)
            {
                string detail = string.Join("\r\n", hr.Lines.ToArray());
                string ask = "检测到 hosts 文件里写死了 GitHub 的 IP，但当前网络连不上：\r\n\r\n"
                           + detail + "\r\n\r\n"
                           + "这就是 git / VSCode / 浏览器一直超时的原因。\r\n"
                           + "要不要清理？（会先备份成 hosts.bak-时间戳，需要管理员权限）";
                if (MessageBox.Show(this, ask, "清理 hosts", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    string msg;
                    bool ok = HostsUtil.CleanupAsAdmin(out msg);
                    MessageBox.Show(this, msg, ok ? "已清理" : "清理失败",
                        MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
            }
        }

        /// <summary>启动时的环境自检结果（由 MainForm 后台检测后回填）</summary>
        public void SetEnvIssues(List<EnvIssue> issues)
        {
            _envIssues = issues != null ? issues : new List<EnvIssue>();
            if (_lblIssue == null) return;
            if (_envIssues.Count == 0)
            {
                _lblIssue.Text = "";
                _lblIssue.Visible = false;
                _card.Height = 296;
                _card2.Top = 404;
                return;
            }
            string first = _envIssues[0].Title;
            _lblIssue.Text = "⚠ 环境问题 " + _envIssues.Count + " 项：" + first + "   点这里一键修复";
            _lblIssue.Visible = true;
            _card.Height = 326;
            _card2.Top = 434;
            DoLayout();
        }

        void FixEnvIssues()
        {
            if (_envIssues.Count == 0) return;
            string detail = "";
            bool hasForeignDeadProxy = false;
            foreach (EnvIssue e in _envIssues)
            {
                detail += "· " + e.Title + "\r\n  " + e.Detail + "\r\n\r\n";
                if (e.Kind == EnvIssueKind.SystemProxyDead) hasForeignDeadProxy = true;
            }

            // 【豆包断网根因】系统代理指向一个没人监听的端口时，
            // 所有走系统代理的程序（豆包、Chrome、Electron 应用）都会卡在 SYN_SENT。
            // 这种代理往往不是本程序设的（是别的加速器退出时没恢复），
            // 所以必须明确告诉用户"要关的是不是本程序设的代理"，让他确认。
            string extra = hasForeignDeadProxy
                ? "\r\n⚠ 检测到系统代理指向一个无人监听的端口。\r\n" +
                  "   这种情况会让所有走系统代理的程序（豆包、Chrome 等）全部上不了网。\r\n" +
                  "   这个代理不是本程序设置的，但修复时会一并关闭它（可随时在系统设置里重开）。\r\n"
                : "";

            if (MessageBox.Show(this,
                "检测到以下环境问题：\r\n\r\n" + detail + extra +
                "\r\n修复会：清理 hosts 里的失效 GitHub IP（先备份）、关闭失效的代理配置。\r\n" +
                "其中清理 hosts 需要管理员权限（会弹一次 UAC）。\r\n\r\n现在修复吗？",
                "一键修复", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            int port = _main.Proxy != null && _main.Proxy.Running ? _main.Proxy.Port : 0;
            List<EnvIssue> todo = new List<EnvIssue>(_envIssues);
            bool allowForeign = hasForeignDeadProxy;   // 用户已确认，允许关掉外来的死代理

            // 【P1-16】修复动作会读写 hosts（提权）和注册表，全是阻塞调用。
            // 放在 UI 线程会直接卡死窗口（"未响应"）。改成后台执行 + 完成后回 UI。
            string oldText = _lblIssue.Text;
            _lblIssue.Enabled = false;
            _lblIssue.Text = "修复中…";

            System.Threading.Tasks.Task.Run(delegate
            {
                string result = "";
                try { result = EnvCheck.FixAll(todo, port, allowForeign); }
                catch (Exception ex) { result = "修复失败：" + ex.Message; }

                List<EnvIssue> remain = null;
                try { remain = EnvCheck.Run(); } catch { }

                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            if (remain != null) SetEnvIssues(remain);
                            MessageBox.Show(this, result, "修复结果",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        catch { }
                        finally
                        {
                            _lblIssue.Enabled = true;
                            if (_envIssues.Count == 0) _lblIssue.Text = oldText;
                        }
                    }));
                }
                catch { }
            });
        }

        void UpdateState()        {
            if (_main.Proxy != null && _main.Proxy.Running)
            {
                _sw.On = true;
                _lblInfo.Text = "127.0.0.1:" + _main.Proxy.Port + "   活跃连接 " + _main.Proxy.ActiveConnections +
                                "   已传输 " + Util.HumanSize(System.Threading.Interlocked.Read(ref _main.Proxy.TotalBytes));
            }
            else
            {
                _sw.On = false;
                if (_lblState.Text != "启动失败")
                {
                    _lblState.Text = "未开启";
                    _lblState.ForeColor = Theme.Text;
                }
                _lblInfo.Text = "代理未运行";
            }
            try { _swEnv.On = ProxyEnv.IsEnabled; } catch { }

        }

        /// <summary>自动 IP 优选开关</summary>
        void ToggleAutoHosts(bool on)
        {
            _main.Settings.AutoHosts = on;
            SettingsStore.Save(_main.Settings);
            _main.SetAutoHosts(on);
        }

        /// <summary>还原 hosts：把本程序写入的那一段删掉，并刷新 DNS</summary>
        void RestoreHosts()
        {
            // 【P1-15 补完】Remove 会启动提权进程，必须在后台跑，否则窗口变灰"未响应"
            if (!HostsManager.IsApplied())
            {
                _main.Settings.AutoHosts = false;
                SettingsStore.Save(_main.Settings);
                _main.Toast("hosts 里没有本程序的条目，无需还原");
                return;
            }

            _main.Settings.AutoHosts = false;
            SettingsStore.Save(_main.Settings);
            _main.Toast("正在还原 hosts…（会请求管理员权限）");

            System.Threading.Tasks.Task.Run(delegate
            {
                string msg = "";
                bool ok = false;
                try { ok = HostsManager.Remove(out msg); }
                catch (Exception ex) { msg = ex.Message; }

                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (ok) _main.Toast("hosts 已还原：" + msg);
                        else MessageBox.Show(this, "还原 hosts 失败：\r\n\r\n" + msg,
                                 "还原失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }));
                }
                catch { }
            });
        }

        async void MeasureAsync()
        {
            _btnSpeed.Enabled = false;
            _btnSpeed.Text = "测速中…";
            List<Task> tasks = new List<Task>();
            foreach (MirrorRow row in _rows) tasks.Add(MeasureRowAsync(row));
            await Task.WhenAll(tasks);
            _btnSpeed.Enabled = true;
            _btnSpeed.Text = "重新测速";
        }

        /// <summary>测一条镜像：能不能连通、快不快</summary>
        async Task MeasureRowAsync(MirrorRow r)
        {
            string sample = "https://raw.githubusercontent.com/torvalds/linux/master/README";
            r.Testing = true;
            r.Result = "";
            r.Invalidate();
            Stopwatch sw = Stopwatch.StartNew();
            string result;
            Color c;
            try
            {
                using (HttpClient cl = HttpEngine.NewClient(15))
                {
                    string u = r.Mirror.Build(sample);
                    using (HttpResponseMessage resp = await cl.GetAsync(u).ConfigureAwait(false))
                    {
                        sw.Stop();
                        if (resp.IsSuccessStatusCode)
                        {
                            long len = resp.Content.Headers.ContentLength ?? 0;
                            if (len > 0)
                            {
                                result = sw.ElapsedMilliseconds + " ms";
                                c = sw.ElapsedMilliseconds < 1500 ? Theme.Green
                                  : sw.ElapsedMilliseconds < 4000 ? Theme.Yellow : Theme.Red;
                            }
                            else
                            {
                                result = "返回空";
                                c = Theme.Red;
                            }
                        }
                        else
                        {
                            result = "HTTP " + (int)resp.StatusCode;
                            c = Theme.Red;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                result = ex is TaskCanceledException ? "超时" : "不可用";
                c = Theme.Red;
            }
            try
            {
                BeginInvoke(new Action(delegate
                {
                    r.Testing = false;
                    r.Result = result;
                    r.ResultColor = c;
                    r.Invalidate();
                }));
            }
            catch { }
        }
    }
}
