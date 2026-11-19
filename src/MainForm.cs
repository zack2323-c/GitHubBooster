using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GhBooster
{
    public class PageBase : Panel
    {
        public string Title = "";
        public string Subtitle = "";
        public string LineBadge = "";     // 右上角显示"线路：自动 / IP 直连 / 仅镜像"
        public Image TitleIcon;

        public PageBase()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Dock = DockStyle.Fill;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Bg);
            if (!string.IsNullOrEmpty(Title))
            {
                int x = 32;
                if (TitleIcon != null)
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    e.Graphics.DrawImage(TitleIcon, new Rectangle(32, 20, 32, 32));
                    x = 74;
                }
                TextRenderer.DrawText(e.Graphics, Title, Theme.F(17f, FontStyle.Bold),
                    new Rectangle(x, 16, Width - x - 32, 42), Theme.Text,
                    TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(e.Graphics, Subtitle, Theme.F(9.5f),
                    new Rectangle(32, 66, Width - 64, 22), Theme.TextDim,
                    TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                // 右上角：当前下载线路策略
                if (!string.IsNullOrEmpty(LineBadge))
                {
                    int bw = TextRenderer.MeasureText(LineBadge, Theme.F(9f)).Width + 20;
                    Rectangle br = new Rectangle(Width - bw - 32, 22, bw, 24);
                    Theme.FillRound(e.Graphics, br, 12, ColorTranslator.FromHtml("#161B22"));
                    Theme.DrawRound(e.Graphics, br, 12, Theme.Border, 1);
                    TextRenderer.DrawText(e.Graphics, LineBadge, Theme.F(9f), br,
                        Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                      TextFormatFlags.NoPrefix);
                }
            }
            base.OnPaint(e);
        }
    }

    public sealed class MainForm : Form
    {
        public static MainForm Instance;

        readonly Panel _content;
        NavItem _navDownload, _navClone, _navAccel, _navSettings, _navIp, _navAbout;
        PageDownload _pDownload;
        PageClone _pClone;
        PageAccel _pAccel;
        PageSettings _pSettings;
        PageAbout _pAbout;
        PageIp _pIp;

        public AppSettings Settings;
        /// <summary>静态快捷引用：静态方法（如 SetSystemProxy）也要读写设置</summary>
        internal static AppSettings CurrentSettings;
        public DownloadEngine Engine = new DownloadEngine();
        public ProxyServer Proxy;
        public System.Windows.Forms.Timer StatusTimer;
        public event Action<string> OnToast;
        /// <summary>测速完成、还没写入 hosts 时通知 UI 先展示结果（用户要求："先测IP再写入"）</summary>
        public Action<Dictionary<string, string>> OnProbeFinished;

        public MainForm()
        {
            Instance = this;
            Settings = SettingsStore.Load();
            CurrentSettings = Settings;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(900, 600);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Size = new Size(1120, 720);
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            Text = "GitHub 加速器";
            try { Icon = IconFactory.AppIcon(); } catch { }
            KeyPreview = true;

            // 侧栏
            Panel side = new Panel();
            side.BackColor = Theme.Sidebar;
            side.Dock = DockStyle.Left;
            side.Width = 200;
            _side = side;
            Controls.Add(side);

            Panel logo = new Panel();
            logo.Height = 74;
            logo.Dock = DockStyle.Top;
            logo.BackColor = Theme.Sidebar;
            logo.Paint += delegate (object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                Image img = IconFactory.Logo();
                if (img != null) g.DrawImage(img, new Rectangle(18, 18, 38, 38));
                else Theme.FillRound(g, new Rectangle(18, 18, 38, 38), 10, Theme.Accent);
                TextRenderer.DrawText(g, "GitHub 加速器", Theme.F(9f, FontStyle.Bold),
                    new Rectangle(58, 22, 140, 20), Theme.Text,
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, "下载 · 克隆 · 加速", Theme.F(7.2f),
                    new Rectangle(58, 42, 140, 16), Theme.TextFaint,
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            };
            // 注意：Dock=Top 的控件是"后加的在上"，logo 要最后加才会待在最顶上

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 96;
            bottom.BackColor = Theme.Sidebar;
            bottom.Paint += delegate (object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                using (Pen p = new Pen(ColorTranslator.FromHtml("#161B22")))
                    g.DrawLine(p, 16, 0, bottom.Width - 16, 0);
                TextRenderer.DrawText(g, _statusText, Theme.F(8.5f), new Rectangle(20, 16, 170, 60),
                    Theme.TextFaint, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
            };
            side.Controls.Add(bottom);

            _navAbout = CreateNav("关于", "ⓘ", 6);
            _navIp = CreateNav("IP 优选", "⬡", 5);
            _navSettings = CreateNav("设置", "⚙", 4);
            _navAccel = CreateNav("网页加速", "◎", 3);
            _navClone = CreateNav("克隆仓库", "⑂", 2);
            _navDownload = CreateNav("下载", "↓", 1);
            side.Controls.Add(_navAbout);
            side.Controls.Add(_navIp);
            side.Controls.Add(_navSettings);
            side.Controls.Add(_navAccel);
            side.Controls.Add(_navClone);
            side.Controls.Add(_navDownload);

            _navDownload.Click += delegate { ShowPage(0); };
            _navClone.Click += delegate { ShowPage(1); };
            _navAccel.Click += delegate { ShowPage(2); };
            _navSettings.Click += delegate { ShowPage(3); };
            _navIp.Click += delegate { ShowPage(4); };      // 4 = IP 优选
            _navAbout.Click += delegate { ShowPage(5); };   // 5 = 关于

            side.Controls.Add(logo);   // 最后加 → 排在最上面

            // 标题栏
            Panel cap = new Panel();
            cap.Height = 44;
            cap.Dock = DockStyle.Top;
            cap.BackColor = Theme.Bg;
            Controls.Add(cap);

            CaptionButton btnClose = new CaptionButton(); btnClose.ButtonKind = CaptionButton.Kind.Close;
            CaptionButton btnMax = new CaptionButton(); btnMax.ButtonKind = CaptionButton.Kind.Maximize;
            CaptionButton btnMin = new CaptionButton(); btnMin.ButtonKind = CaptionButton.Kind.Minimize;
            btnMin.Dock = DockStyle.Right; btnMax.Dock = DockStyle.Right; btnClose.Dock = DockStyle.Right;
            btnClose.Click += delegate { Close(); };
            btnMax.Click += delegate { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; };
            btnMin.Click += delegate { WindowState = FormWindowState.Minimized; };
            cap.Controls.Add(btnMin); cap.Controls.Add(btnMax); cap.Controls.Add(btnClose);

            cap.MouseDown += DragWindow;
            cap.MouseDoubleClick += delegate { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; };
            cap.Paint += delegate (object s, PaintEventArgs e)
            {
                TextRenderer.DrawText(e.Graphics, "GitHub 加速器 · 下载 / 克隆 / 网页加速", Theme.F(9f),
                    new Rectangle(16, 0, 600, 44), Theme.TextFaint, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };

            // 内容
            _content = new Panel();
            _content.Dock = DockStyle.Fill;
            _content.BackColor = Theme.Bg;
            Controls.Add(_content);
            _content.BringToFront();

            _pDownload = new PageDownload(this);
            _pClone = new PageClone(this);
            _pAccel = new PageAccel(this);
            _pSettings = new PageSettings(this);
            _pIp = new PageIp(this);
            _pAbout = new PageAbout(this);
            _content.Controls.Add(_pIp);
            _content.Controls.Add(_pAbout);
            _content.Controls.Add(_pSettings);
            _content.Controls.Add(_pAccel);
            _content.Controls.Add(_pClone);
            _content.Controls.Add(_pDownload);

            ShowPage(0);

            StatusTimer = new System.Windows.Forms.Timer();
            StatusTimer.Interval = 800;
            StatusTimer.Tick += delegate { RefreshStatus(); };
            StatusTimer.Start();

            KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.V) _pDownload.FocusInput();
            };

            InitTray();
            SettingsStore.Save(Settings);   // 只落盘，不在启动时碰注册表
            ApplyAutoStart(Settings.AutoStart);
            CleanupLeftoverProxy();
            CleanupOrphanHosts();
            RunEnvCheckInBackground();
            RestoreSwitchesInBackground();
            // 注：退出时会把 hosts 清掉，所以启动时 AutoHosts 恒为 false，
            // 这里保留判断只是为了兼容"老版本遗留的 true 值"，正常不会触发。
            if (Settings.AutoHosts) SetAutoHosts(true);
            StartProxyWatchdog();                          // 代理意外停止时自动还原系统代理
            StartHostsHealthCheck();                       // 每分钟检查 hosts 里的 IP 还通不通
        }

        // ---------------------------------------------------------------- 代理健康看门狗

        System.Windows.Forms.Timer _proxyWatchdog;

        /// <summary>
        /// 每 5 秒检查一次：配置上"代理应该开着"，但 Proxy 实际已经停了
        /// （崩溃、端口被抢、内部异常），就把系统代理 / WinHTTP 一起还原。
        ///
        /// 这是"有网却无法上网"的根治手段：只要软件还活着，就绝不会把
        /// 系统代理留在一个没人监听的端口上。
        /// </summary>
        void StartProxyWatchdog()
        {
            _proxyWatchdog = new System.Windows.Forms.Timer();
            _proxyWatchdog.Interval = 5000;
            _proxyWatchdog.Tick += delegate
            {
                try
                {
                    bool shouldRun = Settings.ProxyEnabled;
                    bool isRunning = Proxy != null && Proxy.Running;
                    if (!shouldRun || isRunning) return;

                    Util.Log("看门狗：代理已停止但系统代理仍开着，自动还原（避免整机断网）");
                    SetSystemProxy(false);
                    Settings.ProxyEnabled = false;
                    SettingsStore.Save(Settings);
                    if (_pAccel != null) _pAccel.OnProxyDied();
                    Toast("代理意外停止，系统代理已自动还原");
                }
                catch (Exception ex) { Util.Log("看门狗异常: " + ex.Message); }
            };
            _proxyWatchdog.Start();
        }

        // ---------------------------------------------------------------- 自动 IP 优选（hosts）

        System.Threading.Timer _hostsTimer;

        /// <summary>hosts 优选的在飞任务令牌；关闭时取消它，防止"关掉之后又被写回来"</summary>
        System.Threading.CancellationTokenSource _hostsCts;

        /// <summary>
        /// 打开/关闭 hosts 自动优选。
        /// onDone 在**真正完成**后回调（写入或删除都算），UI 应该在这个回调里刷新，
        /// 而不是调用完立刻刷新——后者读到的是旧的 hosts 内容，会把开关又拨回去。
        ///
        /// 关闭时必须取消在飞的测速任务：
        /// 否则用户点了关闭、界面也提示"已移除"，几秒后后台任务跑完又把 hosts 写回去，
        /// 并重新创建 30 分钟定时器——用户以为关了，实际一直在被改。
        /// </summary>
        public void SetAutoHosts(bool on, Action onDone = null, bool forceReProbe = false)
        {
            try
            {
                // 无论开还是关，先取消上一轮在飞的任务、停掉旧定时器
                try { if (_hostsCts != null) { _hostsCts.Cancel(); _hostsCts.Dispose(); } } catch { }
                _hostsCts = null;
                if (_hostsTimer != null) { _hostsTimer.Dispose(); _hostsTimer = null; }

                if (!on)
                {
                    // 【P1-15 补完】关闭也要异步。
                    //
                    // HostsManager.Remove 内部会启动提权进程（UAC），
                    // 如果直接在 UI 线程调，用户看到的就是"程序未响应"——
                    // Windows 会把整个窗口变灰，直到用户点掉 UAC。
                    // 没有托管块时 Remove 会立刻返回（这条已经做了），
                    // 有托管块的情况必须放到后台线程。
                    Settings.AutoHosts = false;
                    SettingsStore.Save(Settings);

                    string msg;
                    if (!HostsManager.IsApplied())
                    {
                        // 本来就没有：不用提权，直接完成
                        Toast("已移除 hosts 优选条目");
                        if (onDone != null) onDone();
                        return;
                    }

                    Toast("正在移除 hosts 条目…（会请求管理员权限）");
                    System.Threading.Tasks.Task.Run(delegate
                    {
                        try
                        {
                            bool ok = HostsManager.Remove(out msg);
                            ToastUi(ok ? "已移除 hosts 优选条目" : "移除 hosts 条目失败：" + msg);
                        }
                        catch (Exception ex) { Util.Log("移除 hosts 异常: " + ex.Message); }
                        finally
                        {
                            if (onDone != null) { try { onDone(); } catch { } }
                        }
                    });
                    return;
                }

                Settings.AutoHosts = true;
                SettingsStore.Save(Settings);
                Toast("正在测速并写入 hosts…（需要管理员权限）");

                System.Threading.CancellationTokenSource cts = new System.Threading.CancellationTokenSource();
                _hostsCts = cts;
                System.Threading.CancellationToken token = cts.Token;

                System.Threading.Tasks.Task.Run(delegate
                {
                    try
                    {
                        if (token.IsCancellationRequested) return;
                        ApplyHostsNow(true, token, forceReProbe);

                        // 写完之后再检查一次：这期间用户可能已经关掉了
                        if (token.IsCancellationRequested || !Settings.AutoHosts) return;

                        // 每 30 分钟刷新一次（IP 会变）
                        _hostsTimer = new System.Threading.Timer(delegate
                        {
                            if (!Settings.AutoHosts) return;     // 已被关闭，不再写
                            ApplyHostsNow(false, token);
                        }, null, TimeSpan.FromMinutes(REFRESH_MINUTES), TimeSpan.FromMinutes(REFRESH_MINUTES));
                    }
                    finally
                    {
                        // 无论成功失败都通知 UI 刷新，让它显示真实状态
                        if (onDone != null) { try { onDone(); } catch { } }
                    }
                });
            }
            catch (Exception ex) { Util.Log("SetAutoHosts 失败: " + ex.Message); }
        }

        /// <summary>测速并写 hosts。interactive=true 时失败会提示，false 只记日志。</summary>
        /// <summary>hosts 重测间隔（分钟）。IP 失效很快，30 分钟太久</summary>
        const int REFRESH_MINUTES = 5;

        System.Threading.Timer _healthTimer;
        /// <summary>上次健康检查触发的重测时间，用于冷却，避免每分钟弹一次 UAC</summary>
        DateTime _lastHealthRetry = DateTime.MinValue;

        /// <summary>
        /// hosts 健康检查（每 60 秒）。
        ///
        /// 为什么必须有：
        ///   hosts 是静态映射，一旦写进去，浏览器就一直用那个 IP。
        ///   但优选 IP 可能几分钟内就失效（被限速、路由变化、节点下线），
        ///   如果只靠 30 分钟一次的定时重测，中间这段时间用户会完全打不开 GitHub，
        ///   而且界面上还显示"正常"，根本不知道该去点"刷新 IP"。
        ///
        /// 这里每分钟检查一次当前 hosts 里的 IP，发现不通就立刻重测替换。
        /// </summary>
        void StartHostsHealthCheck()
        {
            _healthTimer = new System.Threading.Timer(delegate
            {
                try
                {
                    if (!Settings.AutoHosts) return;
                    if (Proxy != null && Proxy.Running) return;   // 走代理时不依赖 hosts

                    // hosts 为空有两种情况，必须区分开：
                    //   ① 用户从没开过优选 → 什么都不做
                    //   ② 之前所有 IP 失效、主动回退成公网 DNS → 网络恢复后要重新写入
                    //
                    // 之前这里直接 `return`，导致第 ② 种情况永远不会恢复：
                    // 用户看到"自动 IP 优选"开关还是开着的，hosts 却一直是空的，
                    // 以为在加速，其实完全没生效。
                    if (!HostsManager.IsApplied())
                    {
                        // 和"发现坏 IP 要重测"共用同一个冷却，避免频繁提权弹窗
                        if ((DateTime.Now - _lastHealthRetry).TotalMinutes < 10) return;
                        _lastHealthRetry = DateTime.Now;
                        Util.Log("hosts 健康检查：优选开关是开着的但 hosts 为空（之前回退过 DNS），尝试重新写入");
                        ApplyHostsNow(false, _hostsCts != null ? _hostsCts.Token : System.Threading.CancellationToken.None);
                        return;
                    }

                    List<HostsManager.Entry> entries = HostsManager.ReadEntries();
                    if (entries == null || entries.Count == 0) return;

                    // 两个淘汰条件：
                    //   ① 连不上（超时/拒绝）
                    //   ② 连得上但太慢（建连 > 800ms）
                    //
                    // 第 ② 条是补的：之前只看"通不通"，结果一个 1122ms 的 IP
                    // 被判定为"健康"，用户实际体验是网页要等十几秒才出来。
                    const int SLOW_MS = 800;
                    bool unhealthy = false;
                    string badIp = "";
                    int badMs = -1;
                    foreach (HostsManager.Entry e in entries)
                    {
                        int ms;
                        bool ok = IpProbe.TcpProbe(e.Ip, 443, 2500, out ms);
                        if (!ok)
                        {
                            unhealthy = true; badIp = e.Ip; badMs = -1;
                            break;
                        }
                        if (ms > SLOW_MS)
                        {
                            unhealthy = true; badIp = e.Ip; badMs = ms;
                            break;
                        }
                    }
                    if (!unhealthy) return;

                    Util.Log(badMs < 0
                        ? string.Format("hosts 健康检查：{0} 的 443 已不通，立即重新优选", badIp)
                        : string.Format("hosts 健康检查：{0} 建连 {1}ms 过慢（>{2}ms），重新优选", badIp, badMs, SLOW_MS));
                    // 冷却：10 分钟内最多重测一次。
                    // 否则"所有 IP 都慢"时每分钟都会重测一次，每次都弹 UAC，用户会疯。
                    if ((DateTime.Now - _lastHealthRetry).TotalMinutes < 10)
                    {
                        Util.Log("hosts 健康检查：距上次重测不足 10 分钟，本次跳过");
                        return;
                    }
                    _lastHealthRetry = DateTime.Now;
                    ApplyHostsNow(false, _hostsCts != null ? _hostsCts.Token : System.Threading.CancellationToken.None);
                }
                catch (Exception ex) { Util.Log("hosts 健康检查异常: " + ex.Message); }
            }, null, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60));
        }

        void ApplyHostsNow(bool interactive, System.Threading.CancellationToken token = default(System.Threading.CancellationToken), bool forceReProbe = false)
        {
            try
            {
                if (token.IsCancellationRequested) return;

                // forceReProbe=true 时忽略"沿用现有 IP"，全部重测（用户点"刷新 IP"的语义）
                Dictionary<string, string> best = HostsManager.ProbeBest(!forceReProbe);
                if (token.IsCancellationRequested || !Settings.AutoHosts)
                {
                    Util.Log("hosts 写入被取消（用户已关闭优选）");
                    return;
                }

                // 写入前二次验证（两级）：
                //
                //   ① TCP 快速筛（1.5 秒）：不通的直接剔除
                //   ② TLS 握手验证（4 秒）：这一步是关键
                //
                // 只做 ① 是不够的。用户实测遇到过：
                //   hosts 选了 140.82.116.3 —— TCP 214ms 能连、但 TLS 校验 FAIL、
                //   延迟抖动 1004ms、质量 D 级；
                //   而同一时刻 DNS 给的 20.205.243.166 是 A 级（113ms、抖动 4ms）。
                // 原因就是复检只看 TCP 通不通，一个"能连但握手不稳"的节点也能通过。
                // 这里补上 TLS 握手：证书不匹配或握手失败的，一律不写进 hosts。
                //
                // 复检必须并行：串行跑 6 个域名 × 每个最多 4 秒 = 最坏 24 秒，
                // 用户看到的就是"正在测速并写入 hosts…"卡半天。
                // 并行后总耗时 ≈ 最慢的那一个（4 秒封顶）。
                if (best.Count > 0)
                {
                    List<string> keys = new List<string>(best.Keys);
                    bool[] okFlags = new bool[keys.Count];
                    string[] reasons = new string[keys.Count];

                    System.Threading.Tasks.Parallel.For(0, keys.Count, delegate (int i)
                    {
                        string domain = keys[i];
                        string ip = best[domain];

                        // ① TCP 快速筛
                        if (!IpProbe.TcpAlive(ip, 443, 1500))
                        {
                            okFlags[i] = false;
                            reasons[i] = "TCP 不通";
                            return;
                        }

                        // ② TLS 握手验证
                        try
                        {
                            System.Net.Security.SslStream ssl =
                                IpProbe.TlsHandshakeAsync(ip, domain, 4000).GetAwaiter().GetResult();
                            if (ssl != null)
                            {
                                okFlags[i] = true;
                                try { ssl.Dispose(); } catch { }
                            }
                            else reasons[i] = "TLS 握手失败";
                        }
                        catch { reasons[i] = "TLS 异常"; }
                    });

                    for (int i = 0; i < keys.Count; i++)
                    {
                        if (okFlags[i]) continue;
                        Util.Log("写入前复检：{0} → {1} {2}，剔除", keys[i], best[keys[i]], reasons[i]);
                        best.Remove(keys[i]);
                    }
                }

                if (best.Count == 0)
                {
                    // 一个可用 IP 都没有：把现有的 hosts 条目删掉，交还公网 DNS。
                    // 留着一条坏 IP 比没有更糟——浏览器会一直连那个死地址。
                    if (HostsManager.IsApplied())
                    {
                        string rmsg;
                        bool removed = HostsManager.Remove(out rmsg);
                        Util.Log("hosts 优选：全部 IP 不可用，已回退系统 DNS（" + (removed ? "已移除" : rmsg) + "）");
                        if (interactive) ToastUi("当前网络没有可用 IP，已还原 hosts 交还系统 DNS");
                    }
                    else
                    {
                        Util.Log("hosts 优选：没有任何域名测出可用 IP，未写入");
                        if (interactive) ToastUi("测速失败，未写入 hosts（网络可能不通）");
                    }
                    return;
                }
                // 写文件之前先比对：如果每个域名的 IP 都和 hosts 里现有的一模一样，
                // 就完全跳过写入——省掉一次 UAC 提权，也不会莫名其妙改 hosts 的时间戳。
                try
                {
                    Dictionary<string, string> nowMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (HostsManager.Entry e in HostsManager.ReadEntries()) nowMap[e.Domain] = e.Ip;

                    // 【P1-14】比较要覆盖**所有托管域名**，不能只比 best 里有的。
                    // 否则某个域名这次没测出结果（best 里没有），hosts 里的旧条目就被当成"没变化"，
                    // 实际上它可能是个已经失效的 IP，一直留在那里。
                    bool same = nowMap.Count > 0;
                    foreach (string d in HostsManager.WebDomains)
                    {
                        string oldIp, newIp;
                        bool hasOld = nowMap.TryGetValue(d, out oldIp);
                        bool hasNew = best.TryGetValue(d, out newIp);

                        if (hasOld != hasNew) { same = false; break; }          // 多一个/少一个都算变化
                        if (hasOld && hasNew &&
                            !string.Equals(oldIp, newIp, StringComparison.OrdinalIgnoreCase))
                        { same = false; break; }
                    }
                    // 托管块里还残留本程序不管的域名，也算不一致（需要重建）
                    foreach (string d in nowMap.Keys)
                    {
                        bool managed = false;
                        foreach (string w in HostsManager.WebDomains)
                            if (string.Equals(w, d, StringComparison.OrdinalIgnoreCase)) { managed = true; break; }
                        if (!managed) { same = false; break; }
                    }
                    if (same)
                    {
                        Util.Log("hosts 优选：所有域名 IP 与现有记录一致，跳过写入");
                        if (interactive) ToastUi("IP 没有变化，未改动 hosts");
                        return;
                    }
                }
                catch { }

                // 【P1-14】写入前最后过滤一次：已被健康检查拉黑的 IP 不能写进 hosts。
                try
                {
                    List<string> banned = new List<string>();
                    foreach (System.Collections.Generic.KeyValuePair<string, string> kv in best)
                        if (!IpHealthTracker.IsUsable(kv.Value)) banned.Add(kv.Key);
                    foreach (string k in banned)
                    {
                        Util.Log("hosts 写入过滤：{0} → {1} 已被拉黑，剔除", k, best[k]);
                        best.Remove(k);
                    }
                }
                catch { }

                if (best.Count == 0)
                {
                    Util.Log("hosts 优选：过滤后没有可用 IP，跳过写入");
                    return;
                }
                // ============================================================
                // 【先测速、先展示，再写入】
                //
                // 用户的要求：测速结果应该先出现在列表里，让用户看到"选出了哪些 IP"，
                // 然后再去写 hosts（那一步会弹 UAC，可能要等用户点确认）。
                //
                // 之前的顺序是先 Apply 再刷新列表，中间隔着一次 UAC 等待，
                // 用户点完开关后只能干瞪眼，不知道软件在干什么。
                // ============================================================
                if (OnProbeFinished != null)
                {
                    try { OnProbeFinished(best); } catch { }
                    // 给 UI 一点时间把结果画出来（这里是后台线程）
                    try { System.Threading.Thread.Sleep(350); } catch { }
                }

                if (token.IsCancellationRequested || !Settings.AutoHosts) return;

                string msg;
                bool ok = HostsManager.Apply(best, out msg);
                Util.Log("hosts 优选：" + (ok ? msg : "失败 " + msg));
                if (interactive) ToastUi(ok ? "hosts 已写入：" + msg : "写入 hosts 失败：" + msg);
            }
            catch (Exception ex) { Util.Log("ApplyHostsNow 异常: " + ex); }
        }

        /// <summary>从后台线程弹提示</summary>
        void ToastUi(string msg)
        {
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(new Action(delegate { Toast(msg); }));
                else Toast(msg);
            }
            catch { }
        }

        /// <summary>
        /// 恢复上次的开关状态：代理 / 全局加速。
        /// 用户上次开着，这次启动就自动回到开着，不用每次手点。
        /// 静默执行——启动阶段失败不弹窗，只记日志。
        /// </summary>
        void RestoreSwitchesInBackground()
        {
            if (!Settings.ProxyEnabled && !Settings.GlobalEnv) return;
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    System.Threading.Thread.Sleep(900);
                    BeginInvoke(new Action(delegate
                    {
                        try { if (_pAccel != null) _pAccel.RestoreSavedState(); }
                        catch (Exception ex) { Util.Log("恢复代理开关失败: " + ex.Message); }
                    }));
                }
                catch { }
            });
        }

        /// <summary>
        /// 启动后后台自检：hosts 里失效的 GitHub IP、指向死端口的代理配置。
        /// 这些是通用坑（教程会让人写 hosts、代理软件被强杀会留死配置），
        /// 所以每次启动都查，查到就提示，不指望用户自己去发现。
        /// </summary>
        void RunEnvCheckInBackground()
        {
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    System.Threading.Thread.Sleep(1500);   // 别和启动抢资源
                    System.Collections.Generic.List<EnvIssue> issues = EnvCheck.Run();
                    if (issues.Count == 0) return;
                    Util.Log("环境自检发现 " + issues.Count + " 个问题:");
                    foreach (EnvIssue e in issues) Util.Log("  - " + e.ToString());
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (_pAccel != null) _pAccel.SetEnvIssues(issues);
                            if (_tray != null && !Visible)
                                _tray.ShowBalloonTip(5000, "GitHub 加速器",
                                    "检测到 " + issues.Count + " 个环境问题（可能与 GitHub 连不上有关），打开软件可一键修复",
                                    ToolTipIcon.Warning);
                        }));
                    }
                    catch { }
                }
                catch { }

            });
        }

        /// <summary>
        /// 启动时清理上次残留的代理配置。
        ///
        /// 【P0-04】必须**只认自己**，不能泛匹配 127.0.0.1:8*：
        ///   - 用户可能自己配了 127.0.0.1:8080 / 8888，之前那种 Contains("127.0.0.1:8")
        ///     会把它们当成我们的残留直接删掉。
        ///   - 判定条件收紧为：端口 == 我们记录的端口，或 PAC 指向我们自己的 /proxy.pac。
        ///   - 没有所有权标记时，只报告、不动手。
        /// </summary>
        void CleanupLeftoverProxy()
        {
            bool proxyRunning = Proxy != null && Proxy.Running;
            if (proxyRunning) return;          // 代理正在跑，说明是在用，不清理

            int ourPort = Settings != null ? Settings.ProxyPort : 8899;

            // ============================================================
            // 【崩溃保护·优先级最高】
            //
            // 上次如果是在"已接管系统代理"的状态下被强杀 / 崩溃，
            // settings 里会留着 ProxyOwned=true + ProxyBackupValid=true，
            // 但注册表可能已经被外部改过、或者我们已经检测不到自己的痕迹。
            //
            // 这种情况下**必须先无条件还原用户配置**，否则：
            //   - 用户的原代理/PAC 一直躺在备份里，注册表却是我们的 PAC
            //   - 下次开启加速时又会重新快照"当前值"（我们的 PAC），把真备份覆盖掉
            //
            // 幂等：还原后 ProxyOwned/ProxyBackupValid 都会清掉，重复调用 no-op。
            // ============================================================
            try
            {
                if (Settings != null && Settings.ProxyOwned && Settings.ProxyBackupValid)
                {
                    Util.Log("崩溃保护：发现上次未完成的代理备份，先还原用户原有配置");
                    SetSystemProxy(false);
                }
            }
            catch (Exception ex) { Util.Log("崩溃保护还原失败: " + ex.Message); }

            string ourPac = "127.0.0.1:" + ourPort + "/proxy.pac";

            // 1) 系统代理（WinINET）
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", false))
                {
                    if (k != null)
                    {
                        object en = k.GetValue("ProxyEnable");
                        object srv = k.GetValue("ProxyServer");
                        object pac = k.GetValue("AutoConfigURL");

                        bool fixedProxyOurs = en != null && en.ToString() == "1" && srv != null &&
                                              IsOurProxyString(srv.ToString(), ourPort);

                        bool pacOurs = pac != null && pac.ToString().IndexOf(ourPac, StringComparison.OrdinalIgnoreCase) >= 0;

                        if (fixedProxyOurs)
                        {
                            Util.Log("检测到本程序残留的固定代理（" + srv + "），还原");
                            // 有所有权就还原快照，没有就当"我们没接管过"，只清掉自己的值
                            if (Settings != null && Settings.ProxyOwned) SetSystemProxy(false);
                            else ClearOwnProxyValues(k, ourPort);
                        }
                        else if (pacOurs)
                        {
                            Util.Log("检测到本程序残留的 PAC（" + pac + "），还原");
                            if (Settings != null && Settings.ProxyOwned) SetSystemProxy(false);
                            else ClearOwnProxyValues(k, ourPort);
                        }
                        else if (pac != null && pac.ToString().Length > 0)
                        {
                            // 是别人的 PAC —— 只记录，绝不删
                            Util.Log("检测到非本程序的 PAC（" + pac + "），保持不动");
                        }
                        else if (srv != null && srv.ToString().Length > 0 && en != null && en.ToString() == "1")
                        {
                            // 是别人的固定代理 —— 只记录，绝不删
                            Util.Log("检测到非本程序的系统代理（" + srv + "），保持不动");
                        }
                    }
                }
            }
            catch { }

            // 2) 环境变量 —— 只在 EnvProxyOwned 时还原
            try
            {
                if (ProxyEnv.IsEnabled)
                {
                    Util.Log("检测到本程序残留的代理环境变量（" + ProxyEnv.CurrentValue() + "），还原");
                    ProxyEnv.Disable();
                }
            }
            catch { }

            // 3) WinHTTP —— 只重置指向**我们端口**的那个
            try
            {
                int winhttpPort = QueryWinHttpPort();
                if (winhttpPort == ourPort)
                {
                    Util.Log("检测到本程序残留的 WinHTTP 代理（端口 " + winhttpPort + "），重置");
                    ResetWinHttp();
                }
                else if (winhttpPort > 0)
                {
                    Util.Log("WinHTTP 指向 127.0.0.1:" + winhttpPort + "（不是本程序端口 " + ourPort + "），保持不动");
                }
            }
            catch { }
        }

        /// <summary>这个 ProxyServer 字符串是不是指向我们的端口</summary>
        static bool IsOurProxyString(string sv, int ourPort)
        {
            if (string.IsNullOrEmpty(sv)) return false;
            string[] parts = sv.Split(new char[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string p in parts)
            {
                string s = p.Trim();
                if (s.EndsWith(":" + ourPort, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>没有所有权快照时：只清掉值等于我们自己端口的项，别的一概不动</summary>
        static void ClearOwnProxyValues(Microsoft.Win32.RegistryKey k, int ourPort)
        {
            try
            {
                object pac = k.GetValue("AutoConfigURL");
                string ourPac = "127.0.0.1:" + ourPort + "/proxy.pac";
                if (pac != null && pac.ToString().IndexOf(ourPac, StringComparison.OrdinalIgnoreCase) >= 0)
                    k.DeleteValue("AutoConfigURL", false);

                object srv = k.GetValue("ProxyServer");
                if (srv != null && IsOurProxyString(srv.ToString(), ourPort))
                {
                    k.DeleteValue("ProxyServer", false);
                    k.SetValue("ProxyEnable", 0);
                }
                Util.Log("已清除本程序写入的代理值（无所有权快照，只清自己的）");
            }
            catch (Exception ex) { Util.Log("清除自有代理值失败: " + ex.Message); }
        }


        /// <summary>
        /// 启动时清理"孤儿 hosts"。
        ///
        /// 场景：上次退出时被 UAC 挡掉 / 被强杀，hosts 里的托管块没删掉，
        /// 但设置里 AutoHosts 已经是 false。这时候不清理的话，
        /// 用户以为没在加速，实际上 DNS 还被改着。
        /// </summary>
        void CleanupOrphanHosts()
        {
            try
            {
                if (Settings.AutoHosts) return;          // 用户明确要开着，不动
                if (!HostsManager.IsApplied()) return;   // 本来就没有，不折腾

                Util.Log("检测到残留的 hosts 托管块（设置里已关闭优选），清理");
                string msg;
                bool ok = HostsManager.Remove(out msg);
                if (ok) Util.Log("孤儿 hosts 已清理");
                else Util.Log("孤儿 hosts 清理失败：" + msg);
            }
            catch (Exception ex) { Util.Log("清理孤儿 hosts 异常: " + ex.Message); }
        }
        /// <summary>读 WinHTTP 里指向本机的端口；没有则返回 0</summary>
        internal static int QueryWinHttpPort()
        {
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(
                    "netsh", "winhttp show proxy");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    if (p == null) return 0;
                    string outp = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(4000);
                    if (outp.IndexOf("127.0.0.1", StringComparison.Ordinal) < 0) return 0;
                    int i = outp.LastIndexOf("127.0.0.1", StringComparison.Ordinal);
                    int colon = outp.IndexOf(':', i);
                    if (colon < 0) return 0;
                    System.Text.StringBuilder digits = new System.Text.StringBuilder();
                    for (int k = colon + 1; k < outp.Length && k < colon + 8; k++)
                    {
                        if (char.IsDigit(outp[k])) digits.Append(outp[k]);
                        else break;
                    }
                    int port;
                    if (digits.Length > 0 && int.TryParse(digits.ToString(), out port)) return port;
                }
            }
            catch { }
            return 0;
        }

        /// <summary>重置 WinHTTP 代理（需要管理员，失败静默）</summary>
        internal static bool ResetWinHttp()
        {
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(
                    "netsh", "winhttp reset proxy");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    if (p == null) return false;
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit(5000);
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        NavItem CreateNav(string text, string glyph, int index)
        {
            NavItem n = new NavItem();
            n.Text = text;
            n.IconGlyph = glyph;
            n.Dock = DockStyle.Top;
            n.Height = 44;
            n.Tag = index;
            return n;
        }

        /// <summary>刷新三个页面右上角的"线路"标识</summary>
        void RefreshLineBadge()
        {
            string text = "线路：" + Util.DownloadModeName(Settings.DownloadLineMode);
            if (_pDownload != null)
            {
                _pDownload.LineBadge = text;
                _pDownload.RefreshModeHint(Settings.DownloadLineMode);
                _pDownload.Invalidate();
            }
            if (_pAccel != null) { _pAccel.LineBadge = text; _pAccel.Invalidate(); }
            if (_pClone != null) { _pClone.LineBadge = text; _pClone.Invalidate(); }
        }

        /// <summary>设置页改了线路策略后由它调用</summary>
        public void OnLineModeChanged() { RefreshLineBadge(); }

        void ShowPage(int index)
        {
            _pDownload.Visible = index == 0;
            _pClone.Visible = index == 1;
            _pAccel.Visible = index == 2;
            _pSettings.Visible = index == 3;
            _pAbout.Visible = index == 5;
            _pIp.Visible = index == 4;
            RefreshLineBadge();
            _navDownload.Active = index == 0;
            _navClone.Active = index == 1;
            _navAccel.Active = index == 2;
            _navSettings.Active = index == 3;
            _navIp.Active = index == 4;
            _navAbout.Active = index == 5;
            _navDownload.Invalidate(); _navClone.Invalidate(); _navAccel.Invalidate();
            _navSettings.Invalidate(); _navIp.Invalidate(); _navAbout.Invalidate();
            Panel p = index == 0 ? (Panel)_pDownload
                    : index == 1 ? (Panel)_pClone
                    : index == 2 ? (Panel)_pAccel
                    : index == 3 ? (Panel)_pSettings
                    : index == 4 ? (Panel)_pIp
                    : (Panel)_pAbout;
            p.BringToFront();
            if (index == 5) _pAbout.RefreshEnv();
            if (index == 4) _pIp.RefreshAll();
        }

        public void NavigateTo(int index) { ShowPage(index); }

        public void AutoDownload(string url)
        {
            ShowPage(0);
            _pDownload.SetUrl(url);
            _pDownload.StartDownload();
        }

        /// <summary>给网页加速页回填环境自检结果（启动自检 / 开发截图都会用）</summary>
        public void ShowEnvIssues(System.Collections.Generic.List<EnvIssue> issues)
        {
            if (_pAccel != null) _pAccel.SetEnvIssues(issues);
        }

        string _statusText = "";
        Panel _side;
        string _lastClip = "";
        DateTime _lastClipCheck = DateTime.MinValue;
        bool _trayRunning;

        void RefreshStatus()
        {
            string s = "";
            bool running = Proxy != null && Proxy.Running;
            if (running)
                s += "● 网页加速中  127.0.0.1:" + Proxy.Port + "\n连接 " + Proxy.ActiveConnections +
                     "  流量 " + Util.HumanSize(Interlocked.Read(ref Proxy.TotalBytes));
            else
                s += "○ 网页加速未开启";
            s += "\n镜像 " + Settings.Mirrors.FindAll(delegate (MirrorDef m) { return m.Enabled; }).Count + " 条";
            if (s != _statusText)
            {
                _statusText = s;
                if (_side != null) _side.Invalidate(true);
            }
            if (running != _trayRunning)
            {
                _trayRunning = running;
                if (_tray != null)
                {
                    _tray.Icon = IconFactory.TrayIcon(running);
                    _tray.Text = running ? "GitHub 加速器 · 加速中" : "GitHub 加速器 · 未加速";
                }
            }
            if (_pDownload != null) _pDownload.TickRefresh();
            CheckClipboard();
        }

        void CheckClipboard()
        {
            if (!Settings.WatchClipboard) return;
            if ((DateTime.Now - _lastClipCheck).TotalMilliseconds < 1400) return;
            _lastClipCheck = DateTime.Now;
            try
            {
                if (!Clipboard.ContainsText()) return;
                string s = Clipboard.GetText().Trim();
                if (s.Length == 0 || s.Length > 2048 || s == _lastClip) return;
                _lastClip = s;
                if (!s.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
                if (s.IndexOf("github.com", StringComparison.OrdinalIgnoreCase) < 0 &&
                    s.IndexOf("githubusercontent.com", StringComparison.OrdinalIgnoreCase) < 0) return;
                if (_pDownload.HasInput()) return;
                _pDownload.SetUrl(s);
                bool focused = Visible && ContainsFocus;
                if (focused) ShowPage(0);
                Toast("检测到 GitHub 链接，已填入下载框");
                if (_tray != null && !focused)
                    _tray.ShowBalloonTip(1600, "GitHub 加速器", "已捕获 GitHub 链接，点托盘图标去下载", ToolTipIcon.Info);
            }
            catch { }
        }

        public void Toast(string msg)
        {
            Action<string> h = OnToast;
            if (h != null) h(msg);
            Util.Log("提示: " + msg);
        }

        // ---------- 窗口拖动/调整 ----------
        void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
            }
        }

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        public void RestoreWindow()
        {
            try
            {
                if (!Visible) Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                ShowInTaskbar = true;
                Activate();
                BringToFront();
                TopMost = true;
                TopMost = false;
            }
            catch { }
        }

        public const int WM_BOOSTER_RESTORE = 0x8000 + 101;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_BOOSTER_RESTORE)
            {
                RestoreWindow();
                return;
            }
            const int WM_NCHITTEST = 0x84;
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                Point pos = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, m.LParam.ToInt32() >> 16));
                int edge = 6;
                bool left = pos.X < edge, right = pos.X > ClientSize.Width - edge;
                bool top = pos.Y < edge, bottom = pos.Y > ClientSize.Height - edge;
                if (left && top) { m.Result = (IntPtr)13; return; }
                if (right && top) { m.Result = (IntPtr)14; return; }
                if (left && bottom) { m.Result = (IntPtr)16; return; }
                if (right && bottom) { m.Result = (IntPtr)17; return; }
                if (left) { m.Result = (IntPtr)10; return; }
                if (right) { m.Result = (IntPtr)11; return; }
                if (top) { m.Result = (IntPtr)12; return; }
                if (bottom) { m.Result = (IntPtr)15; return; }
                return;
            }
            base.WndProc(ref m);
        }

        // ---------- 托盘 ----------
        NotifyIcon _tray;

        void InitTray()
        {
            _tray = new NotifyIcon();
            _tray.Icon = IconFactory.TrayIcon(false);
            _tray.Text = "GitHub 加速器 · 未加速";
            _tray.Visible = true;
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("显示主窗口", null, delegate { RestoreWindow(); });
            menu.Items.Add("下载文件…", null, delegate { RestoreWindow(); ShowPage(0); _pDownload.FocusInput(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { ReallyExit(); });
            _tray.ContextMenuStrip = menu;
            _tray.MouseClick += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) RestoreWindow();
            };
            _tray.DoubleClick += delegate { RestoreWindow(); };
        }

        public bool ReallyExitFlag;
        /// <summary>
        /// 托盘"退出" / 真正退出。
        ///
        /// 【P0-02】这里**不再做任何清理**，只设标志并关闭窗口。
        /// 所有还原动作（代理 / 环境变量 / hosts）统一由 OnFormClosing 执行一次。
        /// 之前这里和 OnFormClosing 各清理一遍，导致"恢复系统代理"被执行两次，
        /// 而且第一次执行完所有权标记就清了，第二次只能走"按没有代理处理"清注册表。
        /// </summary>
        public void ReallyExit()
        {
            ReallyExitFlag = true;
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
            if (_hostsTimer != null) { _hostsTimer.Dispose(); _hostsTimer = null; }
            if (_healthTimer != null) { _healthTimer.Dispose(); _healthTimer = null; }
            Close();   // 统一入口：OnFormClosing
        }

        /// <summary>退出清理是否已执行（保证只执行一次，P0-02）</summary>
        bool _exitCleanupDone;

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!ReallyExitFlag && Settings.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                ShowTip();
                return;
            }

            // ============================================================
            // 退出清理的**唯一入口**。
            // 托盘退出 / 标题栏关闭 / Alt+F4 / Application.Exit 全部汇到这里。
            // 用 _exitCleanupDone 保证只执行一次（幂等）。
            // ============================================================
            if (!_exitCleanupDone)
            {
                _exitCleanupDone = true;
                try
                {
                    Util.Log("========== 开始退出清理 ==========");

                    // 1. 停代理（不依赖 Proxy 是否存在——上次可能接管了但这次没启动）
                    try { if (Proxy != null) Proxy.Stop(); } catch { }

                    // 2. 还原系统代理（内部有所有权判断，没接管过就是 no-op）
                    SetSystemProxy(false);

                    // 3. 还原环境变量（同样有所有权判断）
                    ProxyEnv.Disable();

                    // 4. 删除 hosts 托管块
                    try
                    {
                        if (HostsManager.IsApplied())
                        {
                            string msg;
                            bool ok = HostsManager.Remove(out msg);
                            Util.Log("退出清理 hosts：" + (ok ? "已移除" : "失败 " + msg));
                        }
                    }
                    catch (Exception ex) { Util.Log("退出清理 hosts 异常: " + ex.Message); }

                    Settings.AutoHosts = false;
                    SettingsStore.Save(Settings);
                    Util.Log("========== 退出清理完成 ==========");
                }
                catch (Exception ex) { Util.Log("退出清理异常: " + ex); }
            }

            base.OnFormClosing(e);
        }

        void ShowTip()
        {
            if (_tray != null)
                _tray.ShowBalloonTip(3000, "GitHub 加速器", "已收进托盘，单击托盘蓝色图标即可恢复（也可以再双击程序图标）", ToolTipIcon.Info);
        }

        public void ApplySettings()
        {
            SettingsStore.Save(Settings);
            if (_pAccel != null) _pAccel.SyncFromSettings();
            ApplyAutoStart(Settings.AutoStart);
        }

        /// <summary>只在用户真的改了这个开关时写注册表，不在每次启动时无谓地碰 Run 键</summary>
        public void ApplyAutoStart(bool on)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (k == null) return;
                    object cur = k.GetValue("GitHubBooster");
                    if (on)
                    {
                        string want = "\"" + Application.ExecutablePath + "\"";
                        if (cur == null || cur.ToString() != want) k.SetValue("GitHubBooster", want);
                    }
                    else if (cur != null)
                    {
                        k.DeleteValue("GitHubBooster", false);
                    }
                }
            }
            catch { }
        }

        // ---------- 系统代理 ----------
        /// <summary>
        /// 设置系统代理 —— 用 PAC，不是全局代理。
        ///
        /// 【所有权语义·P0-01】
        /// - 开启时若尚无所有权：快照用户原配置，标记 ProxyOwned=true
        /// - 关闭时只有 ProxyOwned && ProxyBackupValid 才恢复快照，恢复后清标记
        /// - 没有所有权证明时**直接 return**，绝不按"用户没有代理"去清注册表
        ///   （之前那个 else 分支会把用户自己配的 7890 / PAC 直接删掉）
        ///
        /// 幂等：重复调用开启/关闭都不会改变最终状态。
        /// </summary>
        public static void SetSystemProxy(bool on, int port = 8899)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
                {
                    if (k == null) return;
                    AppSettings st = CurrentSettings;

                    if (on)
                    {
                        // 只在第一次接管时快照
                        if (st != null && !st.ProxyOwned)
                        {
                            st.BackupProxyEnable = ToInt(k.GetValue("ProxyEnable"));
                            st.BackupProxyServer = (k.GetValue("ProxyServer") as string) ?? "";
                            st.BackupAutoConfigURL = (k.GetValue("AutoConfigURL") as string) ?? "";
                            st.BackupProxyOverride = (k.GetValue("ProxyOverride") as string) ?? "";
                            st.ProxyBackupValid = true;
                            st.ProxyOwned = true;
                            try { SettingsStore.Save(st); } catch { }

                            Util.Log("代理所有权：接管系统代理（原 ProxyEnable=" + st.BackupProxyEnable +
                                     ", ProxyServer=" + (st.BackupProxyServer.Length > 0 ? st.BackupProxyServer : "(空)") +
                                     ", AutoConfigURL=" + (st.BackupAutoConfigURL.Length > 0 ? st.BackupAutoConfigURL : "(空)") + "）");
                        }
                        else if (st != null && !st.ProxyBackupValid)
                        {
                            // 有所有权但快照丢了（配置被外部改过）：重新快照当前值
                            st.BackupProxyEnable = ToInt(k.GetValue("ProxyEnable"));
                            st.BackupProxyServer = (k.GetValue("ProxyServer") as string) ?? "";
                            st.BackupAutoConfigURL = (k.GetValue("AutoConfigURL") as string) ?? "";
                            st.BackupProxyOverride = (k.GetValue("ProxyOverride") as string) ?? "";
                            st.ProxyBackupValid = true;
                            try { SettingsStore.Save(st); } catch { }
                        }

                        k.SetValue("ProxyEnable", 0);
                        try { k.DeleteValue("ProxyServer", false); } catch { }
                        k.SetValue("AutoConfigURL", "http://127.0.0.1:" + port + "/proxy.pac");
                    }
                    else
                    {
                        // ---- 关闭：只在我们确实接管过、且有快照时才恢复 ----
                        if (st == null || !st.ProxyOwned || !st.ProxyBackupValid)
                        {
                            Util.Log("代理所有权：当前不是本程序接管的状态，跳过还原（不改动用户配置）");
                            return;
                        }

                        k.SetValue("ProxyEnable", st.BackupProxyEnable);
                        if (!string.IsNullOrEmpty(st.BackupProxyServer)) k.SetValue("ProxyServer", st.BackupProxyServer);
                        else { try { k.DeleteValue("ProxyServer", false); } catch { } }

                        if (!string.IsNullOrEmpty(st.BackupAutoConfigURL)) k.SetValue("AutoConfigURL", st.BackupAutoConfigURL);
                        else { try { k.DeleteValue("AutoConfigURL", false); } catch { } }

                        if (!string.IsNullOrEmpty(st.BackupProxyOverride)) k.SetValue("ProxyOverride", st.BackupProxyOverride);
                        else { try { k.DeleteValue("ProxyOverride", false); } catch { } }

                        st.ProxyOwned = false;
                        st.ProxyBackupValid = false;
                        try { SettingsStore.Save(st); } catch { }
                        Util.Log("代理所有权：已还原用户原有系统代理");

                        if (!string.IsNullOrEmpty(st.BackupAutoConfigURL))
                            Util.Log("注意：用户原有 PAC 已恢复（" + st.BackupAutoConfigURL + "）");
                    }
                }
                InternetSetOption(IntPtr.Zero, 39, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, 37, IntPtr.Zero, 0);
                Util.Log(on ? ("系统代理已切换为 PAC（仅 GitHub 走代理，端口 " + port + "）")
                            : "系统代理已关闭");
            }
            catch (Exception ex) { Util.Log("设置系统代理失败: " + ex.Message); }
        }
        static int ToInt(object v)
        {
            try { return v == null ? 0 : Convert.ToInt32(v); }
            catch { return 0; }
        }

        [DllImport("wininet.dll", SetLastError = true)]
        static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);


        /// <summary>通知系统代理设置已变更（让浏览器/应用立即重新读取）</summary>
        public static void NotifyProxyChanged()
        {
            try
            {
                InternetSetOption(IntPtr.Zero, 39, IntPtr.Zero, 0);   // INTERNET_OPTION_SETTINGS_CHANGED
                InternetSetOption(IntPtr.Zero, 37, IntPtr.Zero, 0);   // INTERNET_OPTION_REFRESH
            }
            catch { }
        }
        static class Interlocked
        {
            internal static long Read(ref long v) { return System.Threading.Interlocked.Read(ref v); }
        }
    }
}
