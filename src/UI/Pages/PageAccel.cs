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
        Label _lblState, _lblInfo;
        Panel _card;
        FlatButton _btnTestPage;
        Segmented _seg;
        Panel _issue;
        Label _lblIssueText;
        List<EnvIssue> _envIssues = new List<EnvIssue>();

        readonly List<float> _spark = new List<float>();
        long _lastBytes;
        DateTime _lastAt = DateTime.MinValue;

        public PageAccel(MainForm main)
        {
            _webEffects = new PageAccelWebEffects(this);
            _main = main;
            Title = "网页加速";
            Subtitle = "本地代理 127.0.0.1:" + main.Settings.ProxyPort + " · 只接管 6 个 GitHub 域名 · 关闭即还原";

            _card = new Panel();
            _card.BackColor = Theme.Card;
            _card.Paint += delegate (object s, PaintEventArgs e) { PaintCard(e.Graphics, _card.Width); };
            Controls.Add(_card);

            // ---- 主开关 ----
            _sw = new Toggle();
            _sw.Changed += delegate { ToggleProxy(_sw.On); };
            _card.Controls.Add(_sw);

            _lblState = new Label();
            _lblState.Text = "未开启";
            _lblState.Font = Theme.F(13f, FontStyle.Bold);
            _lblState.ForeColor = Theme.Text;
            _lblState.AutoSize = false;
            _lblState.TextAlign = ContentAlignment.MiddleLeft;
            _lblState.BackColor = Theme.Card;
            _card.Controls.Add(_lblState);

            _lblInfo = new Label();
            _lblInfo.Text = "代理未运行";
            _lblInfo.Font = Theme.F(8.75f);
            _lblInfo.ForeColor = Theme.TextMute;
            _lblInfo.AutoSize = false;
            _lblInfo.TextAlign = ContentAlignment.MiddleLeft;
            _lblInfo.BackColor = Theme.Card;
            _card.Controls.Add(_lblInfo);

            _btnTestPage = new FlatButton();
            _btnTestPage.Text = "连通性检测";
            _btnTestPage.Width = Theme.S(104);
            _btnTestPage.Height = Theme.S(36);
            _btnTestPage.Click += delegate { TestConnectivity(); };
            _card.Controls.Add(_btnTestPage);

            // ---- 全局加速（环境变量）----
            _swEnv = new Toggle();
            _swEnv.Changed += delegate { ToggleEnvProxy(_swEnv.On); };
            _card.Controls.Add(_swEnv);

            Label lblEnv = new Label();
            lblEnv.Text = "全局加速";
            lblEnv.Font = Theme.F(10f);
            lblEnv.ForeColor = Theme.Text;
            lblEnv.AutoSize = false;
            lblEnv.TextAlign = ContentAlignment.MiddleLeft;
            lblEnv.BackColor = Theme.Card;
            _card.Controls.Add(lblEnv);

            Label lblEnvHint = new Label();
            lblEnvHint.Text = "写入 HTTP_PROXY / HTTPS_PROXY 用户环境变量，重启终端与 VS Code 后生效";
            lblEnvHint.Font = Theme.F(8.75f);
            lblEnvHint.ForeColor = Theme.TextMute;
            lblEnvHint.AutoSize = false;
            lblEnvHint.TextAlign = ContentAlignment.MiddleLeft;
            lblEnvHint.BackColor = Theme.Card;
            _card.Controls.Add(lblEnvHint);
            _lblEnvHint = lblEnvHint;
            _lblEnv = lblEnv;

            // ---- 加速方式 ----
            Label lblMode = new Label();
            lblMode.Text = "加速方式";
            lblMode.Font = Theme.F(9.5f);
            lblMode.ForeColor = Theme.TextMute;
            lblMode.AutoSize = false;
            lblMode.TextAlign = ContentAlignment.MiddleLeft;
            lblMode.BackColor = Theme.Card;
            _card.Controls.Add(lblMode);
            _lblMode = lblMode;

            _seg = new Segmented();
            _seg.SetItems("IP 直连", "系统代理");
            _seg.Changed += delegate { SetWebExit(_seg.Selected == 0 ? 0 : 1); };
            _card.Controls.Add(_seg);

            _lblLineHint = new Label();
            _lblLineHint.Text = "";
            _lblLineHint.Font = Theme.F(8.75f);
            _lblLineHint.ForeColor = Theme.TextMute;
            _lblLineHint.AutoSize = false;
            _lblLineHint.TextAlign = ContentAlignment.MiddleLeft;
            _lblLineHint.BackColor = Theme.Card;
            _card.Controls.Add(_lblLineHint);

            RefreshWebModeButtons();

            // ---- 环境自检 ----
            _issue = new Panel();
            _issue.BackColor = Theme.Card;
            _issue.Cursor = Cursors.Hand;
            _issue.Visible = false;
            _issue.Click += delegate { FixEnvIssues(); };
            _issue.Paint += delegate (object s, PaintEventArgs e)
            {
                int box = Theme.S(14);
                Icons.Draw(e.Graphics, Icons.Kind.Alert, new Rectangle(0, (_issue.Height - box) / 2, box, box), Theme.Warn, Theme.SF(1.4f));
            };
            _card.Controls.Add(_issue);

            _lblIssueText = new Label();
            _lblIssueText.AutoSize = false;
            _lblIssueText.Font = Theme.F(8.75f);
            _lblIssueText.ForeColor = Theme.Warn;
            _lblIssueText.TextAlign = ContentAlignment.MiddleLeft;
            _lblIssueText.BackColor = Theme.Card;
            _lblIssueText.Cursor = Cursors.Hand;
            _lblIssueText.Click += delegate { FixEnvIssues(); };
            _issue.Controls.Add(_lblIssueText);

            Resize += delegate { DoLayout(); };
            DoLayout();

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 800;
            _timer.Tick += delegate { UpdateState(); };
            _timer.Start();
        }

        Label _lblEnvHint, _lblEnv, _lblMode, _lblLineHint;
        System.Windows.Forms.Timer _timer;   // 状态轮询（UpdateState）

        void PaintCard(Graphics g, int w)
        {
            Theme.CardBox(g, _card.ClientRectangle, Theme.S(10));
            int pad = Theme.S(Theme.CardPad);

            // ---- 运行数据条（凹槽）----
            Rectangle strip = new Rectangle(pad, Theme.S(80), w - pad * 2, Theme.S(52));
            Theme.FillRound(g, strip, Theme.S(8), Theme.Sunken);

            bool running = _main.Proxy != null && _main.Proxy.Running;
            int port = _main.Proxy != null ? _main.Proxy.Port : _main.Settings.ProxyPort;
            long bytes = running ? System.Threading.Interlocked.Read(ref _main.Proxy.TotalBytes) : 0;
            int conns = running ? _main.Proxy.ActiveConnections : 0;

            int x = strip.X + Theme.S(16);
            Stat(g, x, strip.Y, Theme.S(150), "监听", running ? "127.0.0.1:" + port : "—");
            Stat(g, x + Theme.S(168), strip.Y, Theme.S(90), "活跃连接", running ? conns.ToString() : "0");
            Stat(g, x + Theme.S(276), strip.Y, Theme.S(110), "累计流量", Util.HumanSize(bytes));

            // ---- 吞吐曲线 ----
            int sparkW = Theme.S(150);
            Rectangle sr = new Rectangle(strip.Right - sparkW - Theme.S(16), strip.Y + Theme.S(22), sparkW, Theme.S(21));
            Ui.Text(g, "近 60 秒吞吐", new Rectangle(sr.X, strip.Y + Theme.S(5), sparkW, Theme.S(14)), Theme.TextMute, UiRole.Caption);
            if (_spark.Count > 1) Chart.Spark(g, sr, _spark, Theme.Alpha(Theme.Accent, 200));
        }

        void Stat(Graphics g, int x, int y, int w, string label, string value)
        {
            Ui.Text(g, label, new Rectangle(x, y + Theme.S(6), w, Theme.S(14)), Theme.TextMute, UiRole.Caption);
            Ui.Text(g, value, new Rectangle(x, y + Theme.S(22), w, Theme.S(20)), Theme.TextDim, UiRole.Mono);
        }

        void DoLayout()
        {
            if (_card == null) return;

            int content = Math.Max(Theme.S(320), Width - Theme.S(Theme.Gutter * 2));
            _card.Bounds = new Rectangle(Theme.S(Theme.Gutter), Theme.S(ContentTop), content,
                Theme.S(_issue != null && _issue.Visible ? 300 : 272));

            int pad = Theme.S(Theme.CardPad);
            _sw.Location = new Point(pad, Theme.S(35));
            _lblState.Bounds = new Rectangle(pad + Theme.S(52), Theme.S(20), Theme.S(240), Theme.S(26));
            _lblInfo.Bounds = new Rectangle(pad + Theme.S(52), Theme.S(46), _card.Width - pad * 2 - Theme.S(180), Theme.S(18));
            _btnTestPage.Location = new Point(_card.Width - pad - _btnTestPage.Width, Theme.S(24));

            _swEnv.Location = new Point(pad, Theme.S(152));
            _lblEnv.Bounds = new Rectangle(pad + Theme.S(52), Theme.S(142), Theme.S(120), Theme.S(20));
            _lblEnvHint.Bounds = new Rectangle(pad + Theme.S(52), Theme.S(162), _card.Width - pad * 2 - Theme.S(52), Theme.S(18));

            _lblMode.Bounds = new Rectangle(pad, Theme.S(196), Theme.S(84), Theme.S(32));
            _seg.Height = Theme.S(32);
            _seg.Width = _seg.AutoWidth();
            _seg.Location = new Point(pad + Theme.S(92), Theme.S(196));

            _lblLineHint.Bounds = new Rectangle(pad, Theme.S(236), _card.Width - pad * 2, Theme.S(18));

            _issue.Bounds = new Rectangle(pad, Theme.S(262), _card.Width - pad * 2, Theme.S(20));
            _lblIssueText.Bounds = new Rectangle(Theme.S(22), 0, _issue.Width - Theme.S(22), Theme.S(20));
        }

        /// <summary>看门狗发现代理意外停止时调用：把界面开关拨回"未开启"</summary>
        public void OnProxyDied()
        {
            try
            {
                _sw.On = false;
                _lblState.Text = "已停止";
                _lblState.ForeColor = Theme.Bad;
                _lblInfo.Text = "代理意外停止，系统代理已自动还原";
                UpdateState();
            }
            catch { }
        }

        readonly PageAccelWebEffects _webEffects;

        bool _webBusy;

        void SetWebExit(int mode)
        {
            if (_webBusy) return;
            _webBusy = true;
            try
            {
                WebAccelInput input = mode == 0 ? WebAccelInput.SelectIpDirect : WebAccelInput.SelectSystemProxy;
                WebAccelState state = CurrentWebState();
                bool switchOn = _sw != null && _sw.On;
                bool hostsActive = HostsManager.IsApplied() || _main.Settings.AutoHosts;

                WebAccelResult r = WebAccelTransition.Transition(state, input);
                if (!ConfirmWebAccelSwitch(mode, state, switchOn, hostsActive)) return;

                _main.Settings.WebExitMode = mode;
                if (mode == 1)
                {
                    System.Threading.Tasks.Task.Run(delegate
                    {
                        System.Threading.Thread.Sleep(1500);   // 等代理真正启动
                        try { _main.EnsurePoolTimer(); } catch { }
                    });
                }
                else _main.StopPoolTimer();
                SettingsStore.Save(_main.Settings);
                RefreshWebModeButtons();

                _webEffects.SwitchOn = switchOn;
                WebAccelEngine.Dispatch(r, _webEffects);

                AfterWebSwitch(mode, switchOn);
            }
            finally { _webBusy = false; }
        }

        WebAccelState CurrentWebState()
        {
            if (_main.Proxy != null && _main.Proxy.Running && _main.Settings.WebExitMode == 1)
                return WebAccelState.SystemProxy;
            if (HostsManager.IsApplied() || _main.Settings.AutoHosts)
                return WebAccelState.HostsDirect;
            return WebAccelState.Off;
        }

        bool ConfirmWebAccelSwitch(int mode, WebAccelState state, bool switchOn, bool hostsActive)
        {
            bool proxyOn = _main.Proxy != null && _main.Proxy.Running;
            bool changed = _main.Settings.WebExitMode != mode;
            bool needConfirm = changed || (mode == 1 && hostsActive && !switchOn);

            if (!needConfirm)
            {
                if (!switchOn)
                {
                    _main.Toast("当前已是「" + (mode == 0 ? "IP 直连" : "系统代理") + "」，打开上方开关后生效");
                }
                return false;
            }

            string msg;
            if (!switchOn)
            {
                msg = mode == 0
                    ? "切换为「IP 直连」会：\n" +
                      "· 关闭系统代理（如果开着）\n" +
                      "· 启用 IP 优选，把最快 IP 写入 hosts\n" +
                      "· 不会自动启动网页加速代理（开关保持关闭）\n" +
                      "\n是否继续？（取消则保持「系统代理」不变）"
                    : "切换为「系统代理」会：\n" +
                      "· 清除 hosts 里的 IP 直连条目\n" +
                      (hostsActive ? "· 「自动 IP 优选」会同时关闭\n" : "") +
                      "· 不会自动启动网页加速代理（开关保持关闭）\n" +
                      "\n是否继续？（取消则保持「IP 直连」不变）";
            }
            else
            {
                msg = mode == 0
                    ? "切换为「IP 直连」会：\n" +
                      "· 关闭系统代理（浏览器不再走本地代理）\n" +
                      "· 把最快 IP 写入 hosts，浏览器直连该 IP\n" +
                      (proxyOn ? "\n本地代理进程会继续运行，但不再接管浏览器。\n" : "") +
                      "\n是否继续？（取消则保持「系统代理」不变）"
                    : "切换为「系统代理」会：\n" +
                      "· 清除 hosts 里的 IP 直连条目\n" +
                      (hostsActive ? "· 「自动 IP 优选」会同时关闭\n" : "") +
                      (proxyOn
                          ? "· 让浏览器改走本地代理 127.0.0.1:" + _main.Settings.ProxyPort + "\n"
                          : "· 启动本地代理，并设置 Windows 系统代理（127.0.0.1:" + _main.Settings.ProxyPort + "）\n") +
                      "\n是否继续？（取消则保持「IP 直连」不变）";
            }

            return ConfirmDialog.Ask(FindForm(),
                "切换加速方式", msg,
                mode == 0 ? "切换为 IP 直连" : "切换为系统代理",
                "取消");
        }

        void AfterWebSwitch(int mode, bool switchOn)
        {
            if (mode == 0)
            {
                _main.Toast("加速方式：IP 直连，正在写入 hosts…");
                _main.RefreshIpPage();
            }
            else
            {
                _main.Toast(switchOn
                    ? "加速方式：系统代理（hosts 条目已清除）"
                    : "加速方式：系统代理（hosts 已清除，网页加速未开启）");
                RefreshPoolForProxy();
            }
        }

        sealed class PageAccelWebEffects : IWebAccelEffects
        {
            readonly PageAccel _page;
            public bool SwitchOn;

            public PageAccelWebEffects(PageAccel page) { _page = page; }

            public void ClearHosts()
            {
                try { _page._main.CancelHostsPipeline(); } catch { }
                try { _page._main.SetAutoHosts(false, delegate { try { _page._main.RefreshIpPage(); } catch { } }); } catch { }
            }

            public void ApplyHosts()
            {
                try
                {
                    _page._main.SetAutoHosts(true, delegate
                    {
                        try
                        {
                            _page._main.RefreshIpPage();
                            if (HostsManager.IsApplied())
                                _page._main.Toast("IP 直连：hosts 已写入（系统代理已关闭）");
                            else
                                _page._main.Toast("IP 直连：hosts 未写入，请到「IP 优选」页查看原因");
                        }
                        catch { }
                    }, true);
                }
                catch { }
            }

            public void EnsureProxy()
            {
                if (!SwitchOn) return;
                try
                {
                    if (_page._main.Proxy != null && _page._main.Proxy.Running) return;
                    if (_page._sw != null) _page._sw.On = true;
                    _page.ToggleProxy(true, true);
                }
                catch { }
            }

            public void StopProxy()
            {
                // IP 直连时本地代理进程继续运行（不再接管浏览器），与改造前一致
            }

            public void SetSystemProxyOn()
            {
                try
                {
                    MainForm.SetSystemProxy(true, _page._main.Settings.ProxyPort);
                    _page._main.Settings.SetSystemProxy = true;
                    SettingsStore.Save(_page._main.Settings);
                }
                catch { }
            }

            public void SetSystemProxyOff()
            {
                try
                {
                    MainForm.SetSystemProxy(false);
                    _page._main.Settings.SetSystemProxy = false;
                    SettingsStore.Save(_page._main.Settings);
                }
                catch { }
            }

            /// <summary>
            /// 空实现：环境变量由开关旁边的「全局环境变量」开关单独负责
            /// （`_swEnv.Changed → ToggleEnvProxy`），状态机不再重复写一遍，避免两处互相覆盖。
            /// </summary>
            public void EnvOn() { }
            /// <summary>空实现：原因同 EnvOn（由 ToggleEnvProxy 负责）。</summary>
            public void EnvOff() { }
            public void SaveSettings() { try { SettingsStore.Save(_page._main.Settings); } catch { } }
        }

        void RefreshPoolForProxy()
        {
            _main.RefreshPoolNow();   // 只保留 MainForm 一套刷新实现（带并发门）
        }

        public void RefreshWebModeButtons()
        {
            int exit = _main.Settings.WebExitMode;
            if (_seg != null) { _seg.Selected = exit == 0 ? 0 : 1; _seg.Invalidate(); }
            if (_lblLineHint != null)
            {
                _lblLineHint.Text = exit == 0
                    ? "IP 直连：hosts 写入 6 个域名的优选 IP，浏览器直连，不经过本地代理"
                    : "系统代理：系统代理指向 127.0.0.1:" + _main.Settings.ProxyPort + "，按域名分流到优选 IP";
            }
        }

        public void ToggleProxy(bool on, bool silent = false)
        {
            _webEffects.SwitchOn = on;
            try
            {
                if (on)
                {
                    bool ipDirect = _main.Settings.WebExitMode == 0;

                    // 反方向也要问：IP 优选（hosts）正开着，用户又去开系统代理，
                    // 这一步会清掉 hosts，先让用户确认，别默默把优选关了。
                    if (!ipDirect && !silent &&
                        (HostsManager.IsApplied() || _main.Settings.AutoHosts))
                    {
                        bool go = ConfirmDialog.Ask(FindForm(),
                            "切换加速方式",
                            "切换为「系统代理」会：\n" +
                            "· 清除 hosts 里的 IP 直连条目\n" +
                            "· 「自动 IP 优选」会同时关闭\n" +
                            (_main.Proxy != null && _main.Proxy.Running
                                ? "· 让浏览器改走本地代理 127.0.0.1:" + _main.Settings.ProxyPort + "\n"
                                : "· 启动本地代理，并设置 Windows 系统代理（127.0.0.1:" + _main.Settings.ProxyPort + "）\n") +
                            "\n是否继续？（取消则保持「IP 直连」不变）",
                            "切换为系统代理",
                            "取消");
                        if (!go)
                        {
                            _sw.On = false;
                            UpdateState();
                            return;
                        }
                    }

                    if (_main.Proxy == null) _main.Proxy = new ProxyServer(_main.Settings.ProxyPort);
                    _main.Proxy.Start();

                    // 开关跟随「加速方式」：
                    //   系统代理 → 代理接管浏览器，hosts 让位；
                    //   IP 直连  → 代理只启动待命，不设系统代理，hosts 负责加速。
                    if (!ipDirect)
                    {
                        if (HostsManager.IsApplied() || _main.Settings.AutoHosts)
                        {
                            _main.CancelHostsPipeline();
                            _main.SetAutoHosts(false, delegate
                            {
                                try { _main.RefreshIpPage(); } catch { }
                            });
                            if (!silent) _main.Toast("系统代理已接管，hosts 优选已停止");
                        }
                        MainForm.SetSystemProxy(true, _main.Proxy.Port);
                        _main.Settings.SetSystemProxy = true;
                    }
                    else
                    {
                        MainForm.SetSystemProxy(false);
                        _main.Settings.SetSystemProxy = false;
                        if (!HostsManager.IsApplied())
                            _main.SetAutoHosts(true);
                    }

                    _main.Settings.ProxyPort = _main.Proxy.Port;
                    _main.Settings.ProxyEnabled = true;
                    _main.Settings.GlobalEnv = _swEnv.On;
                    SettingsStore.Save(_main.Settings);
                    RefreshWebModeButtons();
                    _lblState.Text = "正在加速";
                    _lblState.ForeColor = Theme.Ok;
                    RefreshPoolForProxy();
                    _main.EnsurePoolTimer();
                }
                else
                {
                    _main.ProxyShutdown();   // 统一收尾（停进程/关系统代理/清环境变量/清设置）
                    if (ProxyEnv.IsEnabled) ProxyEnv.Disable();
                    _swEnv.On = false;
                    _main.Settings.GlobalEnv = false;

                    try { _main.SetAutoHosts(false); } catch { }

                    SettingsStore.Save(_main.Settings);
                    RefreshWebModeButtons();
                    _lblState.Text = "未开启";
                    _lblState.ForeColor = Theme.Text;
                }
            }
            catch (Exception ex)
            {
                // 启动失败必须把开关拨回去，否则界面显示"已开启"但其实没跑起来
                _sw.On = false;
                _lblState.Text = "启动失败";
                _lblState.ForeColor = Theme.Bad;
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
                            "请先打开「网页加速」主开关，再开启全局加速。\n\n" +
                            "全局加速只负责把代理地址写进环境变量，本身不启动代理。",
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
                        "已运行的进程读不到新变量，请重启 VS Code / 终端后再登录 GitHub。\n" +
                        "（VS Code 也可手动设置 http.proxy = http://127.0.0.1:" + _main.Proxy.Port + "）",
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

            HostsUtil.HostsReport hr = null;
            string hostsText;
            try
            {
                hr = HostsUtil.Inspect();
                if (hr.EntryCount == 0) hostsText = "hosts：没有 GitHub 条目";
                else if (hr.DeadIps.Count == 0) hostsText = "hosts：" + hr.EntryCount + " 条 GitHub 记录，IP 可达";
                else hostsText = "hosts：" + hr.EntryCount + " 条记录，其中 " + hr.DeadIps.Count + " 个 IP 不可达（超时原因）";
            }
            catch { hostsText = "hosts：读取失败"; }

            string body = (port > 0 ? "经由本地代理 127.0.0.1:" + port : "直连（代理未开启）") + "\r\n\r\n"
                        + string.Join("\r\n", result)
                        + "\r\n\r\n" + hostsText
                        + "\r\n\r\nGitHub 账号登录依赖前三条。";
            MessageBox.Show(this, body, "连通性检测", MessageBoxButtons.OK, MessageBoxIcon.Information);

            if (hr != null && hr.DeadIps.Count > 0)
            {
                string detail = string.Join("\r\n", hr.Lines.ToArray());
                string ask = "hosts 里写死了 GitHub 的 IP，但当前网络连不上：\r\n\r\n"
                           + detail + "\r\n\r\n"
                           + "git / VS Code / 浏览器超时多由此引起。\r\n"
                           + "是否清理？（会先备份为 hosts.bak-时间戳，需要管理员权限）";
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
            if (_issue == null) return;
            if (_envIssues.Count == 0)
            {
                _issue.Visible = false;
                DoLayout();
                return;
            }
            _lblIssueText.Text = "环境问题 " + _envIssues.Count + " 项 · " + _envIssues[0].Title + " · 点此修复";
            _issue.Visible = true;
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
            string extra = hasForeignDeadProxy
                ? "\r\n检测到系统代理指向无人监听的端口。\r\n" +
                  "   这会让所有走系统代理的程序（豆包、Chrome 等）一起断网。\r\n" +
                  "   该代理不是本程序设置的，修复时会一并关闭（可随时在系统设置里重开）。\r\n"
                : "";

            if (MessageBox.Show(this,
                "检测到以下环境问题：\r\n\r\n" + detail + extra +
                "\r\n修复会：清理 hosts 里的失效 GitHub IP（先备份）、关闭失效的代理配置。\r\n" +
                "其中清理 hosts 需要管理员权限（会弹一次 UAC）。\r\n\r\n现在修复吗？",
                "一键修复", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            int port = _main.Proxy != null && _main.Proxy.Running ? _main.Proxy.Port : 0;
            List<EnvIssue> todo = new List<EnvIssue>(_envIssues);
            bool allowForeign = hasForeignDeadProxy;

            string oldText = _lblIssueText.Text;
            _issue.Enabled = false;
            _lblIssueText.Text = "修复中…";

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
                            _issue.Enabled = true;
                            if (_envIssues.Count == 0) _lblIssueText.Text = oldText;
                        }
                    }));
                }
                catch { }
            });
        }

        void UpdateState()
        {
            bool running = _main.Proxy != null && _main.Proxy.Running;
            if (running)
            {
                _sw.On = true;
                long bytes = System.Threading.Interlocked.Read(ref _main.Proxy.TotalBytes);
                DateTime now = DateTime.Now;
                if (_lastAt != DateTime.MinValue)
                {
                    double sec = (now - _lastAt).TotalSeconds;
                    if (sec > 0.2)
                    {
                        double bps = Math.Max(0, (bytes - _lastBytes) / sec);
                        _spark.Add((float)bps);
                        if (_spark.Count > 40) _spark.RemoveAt(0);
                    }
                }
                _lastBytes = bytes;
                _lastAt = now;
                _lblInfo.Text = "已接管系统代理 · 端口 " + _main.Proxy.Port;
            }
            else
            {
                _sw.On = false;
                _lastAt = DateTime.MinValue;
                if (_spark.Count > 0) { _spark.Clear(); }
                if (_lblState.Text != "启动失败")
                {
                    _lblState.Text = "未开启";
                    _lblState.ForeColor = Theme.Text;
                }
                _lblInfo.Text = "代理未运行";
            }
            try { _swEnv.On = ProxyEnv.IsEnabled; } catch { }
            if (_card != null) _card.Invalidate();
        }
    }
}
