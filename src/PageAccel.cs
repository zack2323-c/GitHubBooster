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
        Label _lblState, _lblInfo, _lblHint, _lblEnv, _lblEnvHint;
        Panel _card;
        FlatButton _btnTestPage;
        FlatButton _btnExitIp, _btnExitProxy;
        Label _lblLineHint;
        System.Windows.Forms.Timer _timer;
        Label _lblIssue;
        List<EnvIssue> _envIssues = new List<EnvIssue>();

        public PageAccel(MainForm main)
        {
            _main = main;
            Title = "网页加速";
            Subtitle = "开启本地智能代理：GitHub 域名自动优选最快 IP，打不开时自动换线路重试";

            // ---- 网页加速页不再滚动：标题固定，卡片直接铺在页面里 ----
            _card = new Panel();
            _card.BackColor = Theme.Card;
            _card.Location = new Point(Theme.S(36), Theme.S(ContentTop));
            _card.Height = Theme.S(278);
            _card.Paint += delegate (object s, PaintEventArgs e)
            {
                Rectangle r = new Rectangle(0, 0, _card.Width - 1, _card.Height - 1);
                Theme.FillRound(e.Graphics, r, Theme.S(12), Theme.Card);
                Theme.DrawRound(e.Graphics, r, Theme.S(12), Theme.Border, 1);
            };
            Controls.Add(_card);

            _sw = new Toggle();
            _sw.Size = Theme.S(56, 32);
            _sw.Location = new Point(Theme.S(26), Theme.S(26));
            _sw.Changed += delegate { ToggleProxy(_sw.On); };
            _card.Controls.Add(_sw);

            _lblState = new Label();
            _lblState.Text = "未开启";
            _lblState.Font = Theme.F(14f, FontStyle.Bold);
            _lblState.ForeColor = Theme.Text;
            _lblState.AutoSize = false;
            _lblState.TextAlign = ContentAlignment.MiddleLeft;
            _lblState.Location = new Point(Theme.S(100), Theme.S(16));
            _lblState.Size = Theme.S(220, 40);
            _card.Controls.Add(_lblState);

            _lblInfo = new Label();
            _lblInfo.Text = "";
            _lblInfo.Font = Theme.F(9.5f);
            _lblInfo.ForeColor = Theme.TextDim;
            _lblInfo.AutoSize = false;
            _lblInfo.TextAlign = ContentAlignment.MiddleLeft;
            _lblInfo.Location = new Point(Theme.S(100), Theme.S(56));
            _lblInfo.Size = Theme.S(600, 22);
            _card.Controls.Add(_lblInfo);

            _lblHint = new Label();
            _lblHint.Text = "开启后自动设置 Windows 系统代理，只接管 GitHub 域名；关闭即还原。";
            _lblHint.Font = Theme.F(9.5f);
            _lblHint.ForeColor = Theme.TextFaint;
            _lblHint.AutoSize = false;
            _lblHint.Location = new Point(Theme.S(26), Theme.S(82));
            _lblHint.Size = Theme.S(820, 20);
            _card.Controls.Add(_lblHint);

            _btnTestPage = new FlatButton();
            _btnTestPage.Text = "连通性检测";
            _btnTestPage.Width = Theme.S(132);
            _btnTestPage.Height = Theme.S(36);
            _btnTestPage.Location = new Point(0, Theme.S(20));
            _btnTestPage.Click += delegate { TestConnectivity(); };
            _card.Controls.Add(_btnTestPage);

            // ---- 全局加速（环境变量）：让命令行 / VSCode 扩展也走代理 ----
            _swEnv = new Toggle();
            _swEnv.Size = Theme.S(50, 28);
            _swEnv.Location = new Point(Theme.S(26), Theme.S(114));
            _swEnv.Changed += delegate { ToggleEnvProxy(_swEnv.On); };
            _card.Controls.Add(_swEnv);

            _lblEnv = new Label();
            _lblEnv.Text = "全局加速：让命令行工具、VSCode 扩展、git、npm 也走代理";
            _lblEnv.Font = Theme.F(10f);
            _lblEnv.ForeColor = Theme.Text;
            _lblEnv.AutoSize = false;
            _lblEnv.TextAlign = ContentAlignment.MiddleLeft;
            _lblEnv.Location = new Point(Theme.S(88), Theme.S(110));
            _lblEnv.Size = Theme.S(600, 30);
            _card.Controls.Add(_lblEnv);

            Label lblEnvHint = new Label();
            lblEnvHint.Text = "原理：写入 HTTP_PROXY / HTTPS_PROXY；重启 VSCode / 终端后生效。";
            lblEnvHint.Font = Theme.F(9.5f);
            lblEnvHint.ForeColor = Theme.TextFaint;
            lblEnvHint.AutoSize = false;
            lblEnvHint.Location = new Point(Theme.S(88), Theme.S(138));
            lblEnvHint.Size = Theme.S(820, 20);
            _card.Controls.Add(lblEnvHint);
            _lblEnvHint = lblEnvHint;

            // ---- 环境自检结果 ----
            _lblIssue = new Label();
            _lblIssue.Text = "";
            _lblIssue.Font = Theme.F(9.5f, FontStyle.Bold);
            _lblIssue.ForeColor = Theme.Red;
            _lblIssue.AutoSize = false;
            _lblIssue.TextAlign = ContentAlignment.MiddleLeft;
            _lblIssue.Cursor = Cursors.Hand;
            _lblIssue.Location = new Point(Theme.S(26), Theme.S(160));
            _lblIssue.Size = Theme.S(820, 24);
            _lblIssue.Click += delegate { FixEnvIssues(); };
            _card.Controls.Add(_lblIssue);

            // ---- 加速方式：IP 直连（hosts 优选） / 系统代理 ----
            // 网页访问无法走镜像，所以本页只保留这两种加速方式。
            Label lblExit = new Label();
            lblExit.Text = "加速方式";
            lblExit.Font = Theme.F(9.5f);
            lblExit.ForeColor = Theme.TextDim;
            lblExit.AutoSize = false;
            lblExit.TextAlign = ContentAlignment.MiddleLeft;
            lblExit.Location = new Point(Theme.S(26), Theme.S(188));
            lblExit.Size = Theme.S(96, 32);
            _card.Controls.Add(lblExit);

            _btnExitIp = new FlatButton();
            _btnExitIp.Text = "IP 直连";
            _btnExitIp.Width = Theme.S(96);
            _btnExitIp.Height = Theme.S(32);
            _btnExitIp.Location = new Point(Theme.S(126), Theme.S(188));
            _btnExitIp.Click += delegate { SetWebExit(0); };
            _card.Controls.Add(_btnExitIp);

            _btnExitProxy = new FlatButton();
            _btnExitProxy.Text = "系统代理";
            _btnExitProxy.Width = Theme.S(112);
            _btnExitProxy.Height = Theme.S(32);
            _btnExitProxy.Location = new Point(Theme.S(230), Theme.S(188));
            _btnExitProxy.Click += delegate { SetWebExit(1); };
            _card.Controls.Add(_btnExitProxy);

            _lblLineHint = new Label();
            _lblLineHint.Text = "";
            _lblLineHint.Font = Theme.F(9.5f);
            _lblLineHint.ForeColor = Theme.TextFaint;
            _lblLineHint.AutoSize = false;
            _lblLineHint.TextAlign = ContentAlignment.MiddleLeft;
            _lblLineHint.Location = new Point(Theme.S(26), Theme.S(226));
            _lblLineHint.Size = Theme.S(800, 20);
            _card.Controls.Add(_lblLineHint);

            RefreshWebModeButtons();

            Resize += delegate { DoLayout(); };
            DoLayout();

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 800;
            _timer.Tick += delegate { UpdateState(); };
            _timer.Start();
        }

        void DoLayout()
        {
            if (_card == null) return;

            int content = Math.Max(Theme.S(320), ClientSize.Width - Theme.S(72));
            _card.Width = content;
            _card.Left = Theme.S(36);
            _card.Top = Theme.S(ContentTop);

            _btnTestPage.Left = _card.Width - Theme.S(26) - _btnTestPage.Width;
            _lblHint.Width = Math.Max(Theme.S(300), _card.Width - Theme.S(52));
            _lblEnv.Width = Math.Max(Theme.S(300), _card.Width - Theme.S(114));
            if (_lblEnvHint != null) _lblEnvHint.Width = Math.Max(Theme.S(300), _card.Width - Theme.S(114));
            _lblInfo.Width = Math.Max(Theme.S(200), _btnTestPage.Left - Theme.S(100) - Theme.S(16));
            _lblIssue.Width = _card.Width - Theme.S(52);
            _lblLineHint.Width = _card.Width - Theme.S(52);
        }

        /// <summary>
        /// 只停代理、还原系统代理/环境变量，**不动 hosts**。
        /// 给"切换到 hosts 优选"用：优选会自己覆盖 hosts 块，
        /// 这里再走一遍 SetAutoHosts(false) 只会多弹一次 UAC、还可能和写入打架。
        ///
        /// 这个方法会在**后台线程**被调用（停代理 + 环境变量广播很慢，不能占 UI 线程），
        /// 所以界面控件一律切回 UI 线程更新。
        /// </summary>
        public void StopProxyOnly(bool silent = true)
        {
            try
            {
                if (_main.Proxy != null) _main.Proxy.Stop();
                MainForm.SetSystemProxy(false);
                _main.Settings.ProxyEnabled = false;
                _main.Settings.SetSystemProxy = false;
                if (ProxyEnv.IsEnabled) ProxyEnv.Disable();
                _main.Settings.GlobalEnv = false;
                SettingsStore.Save(_main.Settings);
                Util.Log("本地代理已停止（切换到 hosts 优选）");

                // 界面更新切回 UI 线程
                Action ui = delegate
                {
                    try
                    {
                        _swEnv.On = false;
                        _sw.On = false;
                        _lblState.Text = "未开启";
                        _lblState.ForeColor = Theme.Text;
                        _lblInfo.Text = "代理未运行";
                    }
                    catch { }
                };
                try { if (IsHandleCreated && InvokeRequired) BeginInvoke(ui); else ui(); } catch { }
            }
            catch (Exception ex) { Util.Log("停止代理失败: " + ex.Message); }
        }

        public void SyncFromSettings()
        {
            // 镜像管理已统一到设置页，本页无需刷新列表。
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

        /// <summary>镜像测速已迁移到设置页，本页不再触发测速。</summary>
        public void ProbeAllMirrors()
        {
        }

        /// <summary>切换网络出口：0=IP 直连（hosts 优选） 1=系统代理。</summary>
        bool _webBusy;


        void SetWebExit(int mode)
        {
            if (_webBusy) return;
            _webBusy = true;
            try
            {
                bool proxyOn = _main.Proxy != null && _main.Proxy.Running;
                bool changed = _main.Settings.WebExitMode != mode;

                // 代理已打开且要切换方式时，先弹提示框让用户确认；
                // 弹框期间不改任何状态，点取消就完全保持原样。
                if (proxyOn && changed)
                {
                    bool go = ConfirmDialog.Ask(FindForm(),
                        "切换加速方式",
                        mode == 0
                            ? "当前本地代理正在运行，加速方式是「系统代理」。\n\n" +
                              "切换为「IP 直连」会：\n" +
                              "· 关闭系统代理（浏览器不再走本地代理）\n" +
                              "· 把最快 IP 写入 hosts，浏览器直连该 IP\n\n" +
                              "是否继续？（取消则保持「系统代理」不变）"
                            : "当前本地代理正在运行，加速方式是「IP 直连」。\n\n" +
                              "切换为「系统代理」会：\n" +
                              "· 清除 hosts 里的 IP 直连条目\n" +
                              "· 让浏览器改走本地代理 127.0.0.1:" + _main.Settings.ProxyPort + "\n\n" +
                              "是否继续？（取消则保持「IP 直连」不变）",
                        mode == 0 ? "切换为 IP 直连" : "切换为系统代理",
                        "取消");
                    if (!go) return;   // 取消：不改加速方式、不改任何状态
                }

                _main.Settings.WebExitMode = mode;
                SettingsStore.Save(_main.Settings);
                RefreshWebModeButtons();

                if (mode == 0)
                {
                    // IP 直连：代理进程保持运行，只关系统代理并写 hosts
                    MainForm.SetSystemProxy(false);
                    _main.Toast("加速方式：IP 直连，正在写入 hosts…");
                    _main.SetAutoHosts(true, delegate
                    {
                        try
                        {
                            _main.RefreshIpPage();   // 让 IP 优选页的「待写入」变成延迟/已写入
                            if (HostsManager.IsApplied())
                                _main.Toast("IP 直连：hosts 已写入（系统代理已关闭）");
                            else
                                _main.Toast("IP 直连：hosts 未写入，请到「IP 优选」页查看原因");
                        }
                        catch { }
                    });
                }
                else
                {
                    // 系统代理：清 hosts，确保代理运行，开系统代理
                    _main.CancelHostsPipeline();
                    _main.SetAutoHosts(false);
                    if (!proxyOn)
                    {
                        _sw.On = true;
                        ToggleProxy(true, true);
                    }
                    MainForm.SetSystemProxy(true, _main.Settings.ProxyPort);
                    _main.Toast("加速方式：系统代理（hosts 条目已清除）");
                }
            }
            finally { _webBusy = false; }
        }
        void RefreshWebModeButtons()
        {
            int exit = _main.Settings.WebExitMode;
            if (_btnExitIp != null) { _btnExitIp.Primary = exit == 0; _btnExitIp.Invalidate(); }
            if (_btnExitProxy != null) { _btnExitProxy.Primary = exit == 1; _btnExitProxy.Invalidate(); }
            if (_lblLineHint != null)
                _lblLineHint.Text = exit == 0
                    ? "IP 直连：浏览器走 hosts 优选 IP，不经过本地代理"
                    : "系统代理：浏览器走本地代理，hosts 优选规则暂不生效";
        }

                public void ToggleProxy(bool on, bool silent = false)
        {
            try
            {
                if (on)
                {
                    // 两者互斥（用户要求）：优选开着时先弹软件内确认框，由用户决定。
                    // 启动静默恢复（silent=true）不弹窗，直接跳过优选恢复。
                    if (!silent && (HostsManager.IsApplied() || _main.Settings.AutoHosts))
                    {
                        bool go = ConfirmDialog.Ask(FindForm(),
                            "切换加速方式",
                            "「网页加速」有两种加速方式：\n\n" +
                            "· IP 直连：把最快 IP 写进 hosts，浏览器不经过本地代理\n" +
                            "· 系统代理：浏览器走本地代理 127.0.0.1:" + _main.Settings.ProxyPort + "\n\n" +
                            "同一个请求只能由其中一种接管。是否关闭「IP 直连（hosts）」并改用「系统代理」？",
                            "关闭 IP 直连，改用系统代理",
                            "取消");
                        if (!go)
                        {
                            _sw.On = false;   // 用户取消：开关回弹
                            // 按钮/加速方式也要回退到「IP 直连」，否则界面显示系统代理但实际没开
                            _main.Settings.WebExitMode = 0;
                            SettingsStore.Save(_main.Settings);
                            RefreshWebModeButtons();
                            return;
                        }

                        _main.CancelHostsPipeline();
                        if (HostsManager.IsApplied())
                        {
                            System.Threading.Tasks.Task.Run(delegate
                            {
                                try { string rm; HostsManager.Remove(out rm); } catch { }
                            });
                        }
                        _main.Toast("已关闭 IP 优选，改用网页加速");
                    }

                    if (_main.Proxy == null) _main.Proxy = new ProxyServer(_main.Settings.ProxyPort);
                    _main.Proxy.Start();
                    MainForm.SetSystemProxy(true, _main.Proxy.Port);
                    _main.Settings.ProxyPort = _main.Proxy.Port;
                    _main.Settings.ProxyEnabled = true;
                    _main.Settings.SetSystemProxy = true;
                    _main.Settings.GlobalEnv = _swEnv.On;
                    if (!silent) _main.Settings.WebExitMode = 1;   // 只有用户手动开代理才切加速方式；开机恢复不覆盖
                    SettingsStore.Save(_main.Settings);
                    RefreshWebModeButtons();
                    _lblState.Text = "正在加速";
                    _lblState.ForeColor = Theme.Green;

                    // hosts 优选已在上面按用户选择关闭（或启动静默路径跳过）。
                    // 两者只能开一个：开代理时不保留 hosts 条目。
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
                    // 关代理 → 加速方式回到「IP 直连」（hosts 优选若开着仍生效）
                    if (_main.Settings.WebExitMode == 1) _main.Settings.WebExitMode = 0;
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
                DoLayout();
                return;
            }
            string first = _envIssues[0].Title;
            _lblIssue.Text = "⚠ 环境问题 " + _envIssues.Count + " 项：" + first + "   点这里一键修复";
            _lblIssue.Visible = true;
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
            // 统一走 SetAutoHosts(false)：取消在飞任务、关定时器、异步 Remove，
            // 并正确处理"本来就没有托管块"的情况（不弹无谓的 UAC）。
            // 之前这里自己写 Settings + Task.Run(Remove)，绕过了取消逻辑，
            // 在飞的测速任务可能在删除后又把 hosts 写回去（BUG-18）。
            _main.SetAutoHosts(false, delegate
            {
                try { _main.Toast("hosts 已还原"); } catch { }
            });
        }

    }
}
