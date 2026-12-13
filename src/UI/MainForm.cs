using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>页面基类：统一的标题 / 副标题 / 右上角线路标识</summary>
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

        /// <summary>内容区起始 Y（设计像素），所有页面卡片都从这里往下排</summary>
        public static int ContentTop { get { return 114; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Bg);
            if (!string.IsNullOrEmpty(Title))
            {
                int left = Theme.S(36);
                int x = left;
                if (TitleIcon != null)
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    e.Graphics.DrawImage(TitleIcon, new Rectangle(left, Theme.S(24), Theme.S(36), Theme.S(36)));
                    x = left + Theme.S(50);
                }
                TextRenderer.DrawText(e.Graphics, Title, Theme.F(21f, FontStyle.Bold),
                    new Rectangle(x, Theme.S(20), Width - x - Theme.S(220), Theme.S(42)), Theme.Text,
                    TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(e.Graphics, Subtitle, Theme.F(11.5f),
                    new Rectangle(left, Theme.S(64), Width - left - Theme.S(60), Theme.S(26)), Theme.TextDim,
                    TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis);

                // 右上角：当前下载线路策略
                if (!string.IsNullOrEmpty(LineBadge))
                {
                    Font bf = Theme.F(9.5f);
                    int bw = TextRenderer.MeasureText(LineBadge, bf).Width + Theme.S(28);
                    int bh = Theme.S(30);
                    Rectangle br = new Rectangle(Width - bw - Theme.S(36), Theme.S(34), bw, bh);
                    Theme.FillRound(e.Graphics, br, bh / 2, ColorTranslator.FromHtml("#161B22"));
                    Theme.DrawRound(e.Graphics, br, bh / 2, Theme.Border, 1);
                    TextRenderer.DrawText(e.Graphics, LineBadge, bf, br,
                        Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                      TextFormatFlags.NoPrefix);
                }
            }
            base.OnPaint(e);
        }
    }

    /// <summary>轻量提示条（3 秒后自动消失）</summary>
    public sealed class ToastBox : Control
    {
        string _msg = "";
        public ToastBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Visible = false;
        }

        public void ShowText(string msg, int maxWidth)
        {
            string m = msg ?? "";
            Font f = Theme.F(10f);
            int padX = Theme.S(22);
            int w = TextRenderer.MeasureText(m, f).Width + padX * 2;
            int max = Math.Max(Theme.S(200), maxWidth - Theme.S(120));
            if (w > max) w = max;
            Width = w;
            Height = Theme.S(44);
            _msg = m;
            Visible = true;
            BringToFront();
            Invalidate();
        }

        public void HideBox() { Visible = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, r, Theme.S(10), ColorTranslator.FromHtml("#1F2630"));
            Theme.DrawRound(g, r, Theme.S(10), Theme.Accent, 1);
            using (SolidBrush b = new SolidBrush(Theme.Accent))
                g.FillEllipse(b, Theme.S(12), (Height - Theme.S(7)) / 2, Theme.S(7), Theme.S(7));
            TextRenderer.DrawText(g, _msg, Theme.F(10f),
                new Rectangle(Theme.S(26), 0, Width - Theme.S(38), Height), Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    public sealed partial class MainForm : Form
    {
        public static MainForm Instance;
        // ---- P3-6：供 ChromeBuilder 使用的内部入口 ----
        internal void SetSide(Panel p) { _side = p; }
        internal Panel ContentPanel { get { return _content; } }
        internal ToastBox ToastBox { get { return _toast; } }
        internal System.Windows.Forms.Timer ToastTimer { get { return _toastTimer; } }
        internal string StatusText { get { return _statusText; } }
        internal NavItem CreateNavEx(string text, string glyph, int index)
        {
            NavItem n = new NavItem();
            n.Text = text;
            n.IconGlyph = glyph;
            n.IconKind = index - 1;
            n.Dock = DockStyle.Top;
            n.Height = Theme.S(46);
            n.Tag = index;
            return n;
        }
        internal void SetNavs(NavItem d, NavItem c, NavItem a, NavItem s, NavItem i, NavItem ab)
        {
            _navDownload = d; _navClone = c; _navAccel = a; _navSettings = s; _navIp = i; _navAbout = ab;
        }
        internal void SetPages(PageDownload d, PageClone c, PageAccel a, PageSettings s, PageIp i, PageAbout ab)
        {
            _pDownload = d; _pClone = c; _pAccel = a; _pSettings = s; _pIp = i; _pAbout = ab;
        }

        /// <summary>P3-6：IP 优选页（hosts 控制器需要读它的可见性）</summary>
        public PageIp IpPage { get { return _pIp; } }
        public PageAccel AccelPage { get { return _pAccel; } }
        public PageDownload DownloadPage { get { return _pDownload; } }
        public PageClone ClonePage { get { return _pClone; } }
        public PageSettings SettingsPage { get { return _pSettings; } }
        public PageAbout AboutPage { get { return _pAbout; } }
        internal bool ReallyExitFlagValue { get { return ReallyExitFlag; } set { ReallyExitFlag = value; } }
        public System.Windows.Forms.NotifyIcon Tray { get { return _tray; } }
        internal bool ExitCleanupDone { get { return _exitCleanupDone; } }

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
        public ProxyServer Proxy;
        public System.Windows.Forms.Timer StatusTimer;
        public event Action<string> OnToast;
        public Action<System.Collections.Generic.List<HostsManager.Entry>> OnProbeFinished;
        public Action<System.Collections.Generic.List<HostsManager.Entry>> OnProbeMeasured;
        public Action<string, string> OnProbeProgress;
        public Action<System.Collections.Generic.List<HostsManager.Entry>> OnHostsSilentUpdate;

        ToastBox _toast;
        System.Windows.Forms.Timer _toastTimer;

        public MainForm()
        {
            Instance = this;
            _hostsHost = new HostsHost(this);
            _statusHost = new StatusHost(this);
            _lifeHost = new AppLifecycleHost(this);
            Settings = SettingsService.Load();
            CurrentSettings = Settings;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            // 自绘界面：不使用 WinForms 的自动缩放，全部由 Theme.S() 控制
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = Theme.S(1000, 700);
            Size = Theme.S(1000, 700);
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            Text = "GitHub 加速器";
            try { Icon = IconFactory.AppIcon(); } catch { }
            KeyPreview = true;

            // ---- 界面骨架（P3-6：迁到 ChromeBuilder）----
            ChromeBuilder.BuildSidebar(this, ShowPage);
            ChromeBuilder.BuildCaption(this, DragWindow);
            _content = ChromeBuilder.BuildContent(this);
            ChromeBuilder.BuildPages(this, _content);
            ShowPage(0);

            // ---- 轻提示条 ----
            _toast = new ToastBox();
            _toast.Location = new Point(0, 0);
            Controls.Add(_toast);
            _toast.BringToFront();
            _toastTimer = new System.Windows.Forms.Timer();
            _toastTimer.Interval = 3200;
            _toastTimer.Tick += delegate { _toastTimer.Stop(); if (_toast != null) _toast.HideBox(); };
            OnToast += delegate (string msg) { ShowToast(msg); };
            Resize += delegate { PositionToast(); };

            StatusTimer = new System.Windows.Forms.Timer();
            StatusTimer.Interval = 800;
            StatusTimer.Tick += delegate { RefreshStatus(); };
            StatusTimer.Start();

            KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.V) _pDownload.FocusInput();
            };

            InitTray();
            SettingsService.Save(Settings);
            ApplyAutoStart(Settings.AutoStart);
            CleanupLeftoverProxy();
            CleanupOrphanHosts();
            RunEnvCheckInBackground();
            RestoreSwitchesInBackground();

            // 非管理员启动：写不了 hosts，自动改用系统代理并提示
            if (!Util.TestMode && Settings.WebExitMode == 0 && !ElevationService.IsAdmin())
            {
                Settings.WebExitMode = 1;
                SettingsService.Save(Settings);
                Util.Log("启动：非管理员，hosts 不可写，已自动切换为系统代理");
                if (HostsManager.IsApplied()) { try { SetAutoHosts(false); } catch { } }
                Toast("当前不是管理员启动，无法写入 hosts：已自动切换为「系统代理」（需要 IP 直连请以管理员身份运行）");
            }

            if (!Util.TestMode)
            {
                bool webIp = Settings.WebLineMode == 1;
                bool webDirect = Settings.WebExitMode == 0;

                if (!webIp)
                {
                    Util.Log("启动：网页加速为镜像模式，不接管网页流量");
                    if (Settings.AutoHosts) { Settings.AutoHosts = false; SettingsService.Save(Settings); }
                }
                else if (webDirect)
                {
                    if (Settings.ProxyEnabled)
                        Util.Log("启动：网络出口为 IP 直连，跳过代理恢复");
                    if (Settings.AutoHosts)
                    {
                        // 池覆盖度策略：
                        //   全覆盖 → 直接应用池并确保定时器在跑；
                        //   缺部分 → 已覆盖用池、缺失保留 hosts 旧条目，再补测缺失；
                        //   全缺   → 全量测速。
                        Dictionary<string, string> pooled = IpPool.BestMapping(IpPool.DefaultMaxAgeHours, true, true);
                        int domainTotal = HostsManager.WebDomains.Length;
                        bool appliedFromPool = false;
                        if (pooled.Count > 0 && !HostsManager.IsApplied())
                        {
                            // 应用池前统一复检（TCP + TLS）：坏 IP 不写进 hosts，失败会拉黑并清池
                            ValidateHostsMapping(pooled);

                            bool fullCoverage = CoversAllWebDomains(pooled);
                            string poolMsg;
                            appliedFromPool = HostsManager.Apply(pooled, out poolMsg, !fullCoverage,
                            delegate (HostsManager.Entry e) { return !IpPool.IsKnownSlow(e.Domain, e.Ip) && !IpPool.IsKnownStale(e.Domain, e.Ip, IpPool.HostsFreshHours); });
                            if (appliedFromPool)
                            {
                                Util.Log("启动：应用 IP 池（" + pooled.Count + "/" + domainTotal + " 个域名" + (fullCoverage ? "" : "，缺失域名保留旧条目") + "）");
                                Toast("已应用上次优选的 IP（" + pooled.Count + " 个域名）");
                                if (Settings.AutoRefreshHosts) RestartHostsTimer();
                            }
                            else Util.Log("启动：应用 IP 池失败（" + poolMsg + "），改为重新测速");
                        }
                        if (pooled.Count > 0 && HostsManager.IsApplied()) appliedFromPool = true;
                        // 校正：hosts 里的 IP 与池不一致或块过旧时不能只信 IsApplied()
                        if (appliedFromPool)
                        {
                            try
                            {
                                Dictionary<string, string> cur = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                foreach (HostsManager.Entry he in HostsManager.ReadEntries()) if (he != null && !string.IsNullOrEmpty(he.Domain)) cur[he.Domain] = he.Ip;
                                bool mismatch = false;
                                foreach (KeyValuePair<string, string> pk in pooled)
                                {
                                    string hip;
                                    if (!cur.TryGetValue(pk.Key, out hip) || !string.Equals(hip, pk.Value, StringComparison.OrdinalIgnoreCase)) { mismatch = true; break; }
                                }
                                DateTime? hupd = HostsManager.LastUpdated();
                                bool tooOld = !hupd.HasValue || (DateTime.Now - hupd.Value).TotalHours > IpPool.HostsFreshHours;
                                if (mismatch || tooOld)
                                {
                                    Util.Log("启动：hosts 与池不一致或块过旧，重新校正");
                                    appliedFromPool = false;
                                    if (!mismatch && hupd.HasValue) { try { IpPool.SaveFrom(pooled); } catch { } }
                                }
                            }
                            catch { }
                        }
                        // hosts 已经是上次写入的状态：本次不走 SetAutoHosts，但定时刷新仍要启动
                        if (appliedFromPool && Settings.AutoRefreshHosts) { try { RestartHostsTimer(); } catch { } }
                        // 二选一：要么 SetAutoHosts 自己补测（会刷新池），要么单独后台刷新池，避免启动时跑两轮 Full
                        if (!appliedFromPool || !CoversAllWebDomains(pooled)) SetAutoHosts(true);
                        else if (IpPool.OldestAgeHours(true) > IpPool.HostsFreshHours) RefreshPoolNow();
                    }
                }
                else
                {
                    Util.Log("启动：网络出口为系统代理，hosts 优选不启动");
                    // 系统代理模式下 hosts 里不该有 GitHub 条目（那是 IP 直连写入的）。
                    if (Settings.AutoHosts || HostsManager.IsApplied()) SetAutoHosts(false);
                    // 代理模式也要保持池有效：启动刷新一次，之后每 45 分钟刷新
                    RefreshPoolNow();
                    StartPoolTimer();
                }
            }
            // 启动自动 DNS 检查：发现污染时，管理员下直接改成公共 DNS；非管理员只提示。
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    DnsRepair.Result dr = DnsRepair.Check();
                    if (!dr.Polluted) return;
                    if (ElevationService.IsAdmin())
                    {
                        string dnsDetail;
                        string dnsErr = DnsRepair.SetPublicDns(out dnsDetail);
                        if (string.IsNullOrEmpty(dnsErr))
                        {
                            Util.Log("启动：检测到 DNS 污染（" + dr.SystemIp + " 不通），已自动改为公共 DNS：" + dnsDetail);
                            try { BeginInvoke(new Action(delegate { Toast("检测到 DNS 污染，已自动改为公共 DNS（" + dnsDetail + "）"); })); } catch { }
                        }
                        else Util.Log("启动：DNS 自动修复失败：" + dnsErr);
                    }
                    else
                    {
                        Util.Log("启动：检测到 DNS 污染（" + dr.SystemIp + "），但非管理员，无法自动修复");
                        try { BeginInvoke(new Action(delegate { Toast("检测到 DNS 污染：以管理员身份运行可自动修复"); })); } catch { }
                    }
                }
                catch { }
            });
            // 启动预热：后台把常用域名的 IP 缓存填好（缓存有效时秒回），
            // 首次网页请求不必再等完整测速
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    string[] warmHosts = new string[] { "github.com", "api.github.com", "raw.githubusercontent.com" };
                    foreach (string wh in warmHosts)
                    {
                        try { IpPicker.PickAsync(wh, 443, System.Threading.CancellationToken.None, true).GetAwaiter().GetResult(); } catch { }
                    }
                    Util.Log("启动预热完成：常用域名 IP 缓存已就绪");
                }
                catch { }
            });
            StartProxyWatchdog();
            StartHostsHealthCheck();

            if (!Settings.FirstRunProbeDone)
            {
                Settings.FirstRunProbeDone = true;
                SettingsService.Save(Settings);
                System.Threading.Tasks.Task.Run(delegate
                {
                    try
                    {
                        System.Threading.Thread.Sleep(2500);
                        BeginInvoke(new Action(delegate
                        {
                                        }));
                    }
                    catch { }
                });
            }
        }

        void ShowToast(string msg)
        {
            _statusHost.ShowToast(msg);
        }

        void PositionToast()
        {
            _statusHost.PositionToast();
        }

        // ---------------------------------------------------------------- 代理健康看门狗

        internal System.Windows.Forms.Timer _proxyWatchdog;
        internal System.Windows.Forms.Timer ProxyWatchdogTimer { get { return _proxyWatchdog; } set { _proxyWatchdog = value; } }

        /// <summary>
        /// 每 5 秒检查一次：配置上"代理应该开着"，但 Proxy 实际已经停了
        /// （崩溃、端口被抢、内部异常），就把系统代理 / WinHTTP 一起还原。
        /// </summary>
        void StartProxyWatchdog()
        {
            _lifeHost.StartProxyWatchdog();
        }

        // ---------------------------------------------------------------- 自动 IP 优选（hosts）

        System.Threading.Timer _hostsTimer;

        /// <summary>hosts 优选的在飞任务令牌；关闭时取消它，防止"关掉之后又被写回来"</summary>
        System.Threading.CancellationTokenSource _hostsCts;

        /// <summary>P3：hosts 流水线（取消语义由它统一管理；默认实现委托 HostsManager）</summary>
        readonly DefaultHostsPipeline _hostsPipeline = new DefaultHostsPipeline();
        readonly HostsHost _hostsHost;
        readonly StatusHost _statusHost;
        readonly AppLifecycleHost _lifeHost;

        /// <summary>
        /// 只取消 hosts 在飞任务、关掉定时器、把设置置为关，**不碰 hosts 文件**。
        /// 给"还原 hosts"这类自己会做提权写入的入口用：先取消在飞任务，
        /// 防止它把托管块又写回去；再由调用方做那一次提权写入，
        /// 避免 Remove + RestoreDefault 连弹两次 UAC。
        /// </summary>
        public void CancelHostsPipeline()
        {
            _hostsHost.CancelHostsPipeline();
        }

        /// <summary>
        /// 用户确认"关闭网页加速、改用 hosts 优选"后调用：
        /// 在后台停代理（还原系统代理 / 清环境变量，这些都会阻塞），
        /// 停完再回到 UI 线程执行 then。
        /// </summary>
        System.Windows.Forms.Timer _poolTimer;
        static int _poolRefreshing;

        /// <summary>后台刷新 IP 池（系统代理 / 池过期时用）：测速并写回池，不阻塞界面。</summary>
        public void RefreshPoolNow()
        {
            // P3-6：实现已迁到 ProxyHostPool
                        ProxyHostPool.RefreshPoolNow(this);
        }

        /// <summary>代理在跑时刷新池（PageIp 的“刷新 IP”用）</summary>
        public void RefreshPoolNowIfProxy()
        {
            ProxyHostPool.RefreshPoolNowIfProxy(this);
        }

        /// <summary>确保池定时刷新在跑（代理已启动时；只启动定时器，不立即刷新）</summary>
        public void EnsurePoolTimer()
        {
            ProxyHostPool.EnsurePoolTimer(this);
        }

        /// <summary>切走（IP 直连）时停掉池定时刷新</summary>
        public void StopPoolTimer()
        {
            ProxyHostPool.StopPoolTimer();
        }

        void StartPoolTimer()
        {
            ProxyHostPool.StartPoolTimer(this);
        }

        /// <summary>停代理的统一收尾：停进程 + 关系统代理 + 清环境变量 + 清设置。</summary>
        public void ProxyShutdown()
        {
            ProxyHostPool.ProxyShutdown(this);
        }

        /// <summary>
        /// 打开/关闭 hosts 自动优选。
        /// onDone 在**真正完成**后回调（写入或删除都算），UI 应该在这个回调里刷新，
        /// 而不是调用完立刻刷新——后者读到的是旧的 hosts 内容，会把开关又拨回去。
        ///
        /// 关闭时必须取消在飞的测速任务：
        /// 否则用户点了关闭、界面也提示"已移除"，几秒后后台任务跑完又把 hosts 写回去，
        /// 并重新创建定时器——用户以为关了，实际一直在被改。
        /// </summary>
        public void SetAutoHosts(bool on, Action onDone = null, bool forceReProbe = false)
        {
            _hostsHost.SetAutoHosts(on, onDone, forceReProbe);
        }

        /// <summary>测速并写 hosts。interactive=true 时失败会提示，false 只记日志。</summary>
        /// <summary>hosts 重测间隔（分钟）。IP 失效很快，5 分钟较合适</summary>
        internal const int REFRESH_MINUTES = 5;

        /// <summary>
        /// 重置「定期更换 IP」的计时：从**本次写入结束**开始算 5 分钟。
        /// 写入成功 → 5 分钟后换一批；写入失败/跳过 → 5 分钟后重试（避免密集弹 UAC）。
        /// </summary>
        void RestartHostsTimer()
        {
            _hostsHost.RestartHostsTimer();
        }

        /// <summary>高级设置里切换「定时更换 IP」后立即生效。</summary>
        public void OnAutoRefreshHostsChanged()
        {
            _hostsHost.OnAutoRefreshHostsChanged();
        }

        /// <summary>定期更换 IP 的定时回调：强制全量重测，再写 hosts。</summary>
        void HostsTimerTick(object state)
        {
            _hostsHost.HostsTimerTick(state);
        }

        System.Threading.Timer _healthTimer;
        /// <summary>上次健康检查触发的重测时间，用于冷却，避免每分钟弹一次 UAC</summary>
        DateTime _lastHealthRetry = DateTime.MinValue;

        /// <summary>
        /// hosts 健康检查（每 60 秒）。
        ///
        /// 为什么必须有：
        ///   hosts 是静态映射，一旦写进去，浏览器就一直用那个 IP。
        ///   但优选 IP 可能几分钟内就失效（被限速、路由变化、节点下线），
        ///   如果只靠每 5 分钟一次的定时重测，中间这段时间用户会完全打不开 GitHub，
        ///   而且界面上还显示"正常"，根本不知道该去点"刷新 IP"。
        ///
        /// 这里每分钟检查一次当前 hosts 里的 IP，发现不通就立刻重测替换。
        /// </summary>
        void StartHostsHealthCheck()
        {
            _hostsHost.StartHostsHealthCheck();
        }

        void ApplyHostsNow(bool interactive, System.Threading.CancellationToken token = default(System.Threading.CancellationToken), bool forceReProbe = false, bool notifyUi = false)
        {
            _hostsHost.ApplyHostsNow(interactive, token, forceReProbe, notifyUi);
        }

        /// <summary>TCP 复检（失败 300ms 后重试一次）：ValidateHostsMapping 与 best 路径共用同一套门槛。</summary>
        static bool TcpAliveWithRetry(string ip, int timeoutMs)
        {
            return HostsHost.TcpAliveWithRetryImpl(ip, timeoutMs);
        }

        /// <summary>写 hosts 前统一复检：TCP + TLS 并行。失败的 IP 从 mapping 删除并拉黑/清池/清缓存。</summary>
        static void ValidateHostsMapping(Dictionary<string, string> map)
        {
            HostsHost.ValidateHostsMappingImpl(map);
        }

        /// <summary>池是否覆盖了全部网页域名（按集合判断，不能只看数量：池里可能有非网页域名）</summary>
        static bool CoversAllWebDomains(Dictionary<string, string> m)
        {
            return HostsHost.CoversAllWebDomainsImpl(m);
        }

        /// <summary>从后台线程弹提示</summary>

        /// <summary>
        /// 恢复上次的开关状态：代理 / 全局加速。
        /// 用户上次开着，这次启动就自动回到开着，不用每次手点。
        /// 静默执行——启动阶段失败不弹窗，只记日志。
        /// </summary>

        /// <summary>
        /// 启动后后台自检：hosts 里失效的 GitHub IP、指向死端口的代理配置。
        /// 这些是通用坑（教程会让人写 hosts、代理软件被强杀会留死配置），
        /// 所以每次启动都查，查到就提示，不指望用户自己去发现。
        /// </summary>
        void RunEnvCheckInBackground()
        {
            _lifeHost.RunEnvCheckInBackground();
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
            // P3-6：清理逻辑已迁到 ProxyHost（系统代理接管/还原、环境变量、WinHTTP）
            ProxyHost.CleanupLeftover(Settings, Proxy != null && Proxy.Running);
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
            _lifeHost.CleanupOrphanHosts();
        }
        /// <summary>读 WinHTTP 里指向本机的端口（委托 EnvCheck，统一一份实现）</summary>

        /// <summary>重置 WinHTTP 代理（委托 EnvCheck）</summary>


        /// <summary>写 hosts 需要管理员权限时弹提示（不自动弹 UAC）</summary>
        internal void ShowHostsNeedsAdmin(string msg)
        {
            _lifeHost.ShowHostsNeedsAdmin(msg);
        }

        /// <summary>刷新各页面右上角的"线路"标识（每页显示自己的加速方式）</summary>

        /// <summary>设置页改了线路策略后由它调用</summary>
        /// <summary>写入 hosts 完成后刷新 IP 优选页（状态/延迟）</summary>

        public void OnLineModeChanged() { RefreshLineBadge(); }


        public void NavigateTo(int index) { ShowPage(index); }

        string _statusText = "";
        Panel _side;
        string _lastClip = "";
        DateTime _lastClipCheck = DateTime.MinValue;
        bool _trayRunning;




        // ---------- 窗口拖动/调整 ----------

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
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


        public bool ReallyExitFlag;
        /// <summary>
        /// 托盘"退出" / 真正退出。
        ///
        /// 【P0-02】这里**不再做任何清理**，只设标志并关闭窗口。
        /// 所有还原动作（代理 / 环境变量 / hosts）统一由 OnFormClosing 执行一次。
        /// 之前这里和 OnFormClosing 各清理一遍，导致"恢复系统代理"被执行两次，
        /// 而且第一次执行完所有权标记就清了，第二次只能走"按没有代理处理"清注册表。
        /// </summary>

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

                    // 0. 先取消 hosts 在飞任务：否则下面的 Remove 执行完，
                    //    跑完的测速任务又会把托管块写回去（BUG-18）。
                    try { if (_hostsCts != null) { _hostsCts.Cancel(); } } catch { }

                    // 0.5 取消下载并等最多 2 秒收尾（【P1-4】否则 .ghdl/.part 可能停在半写状态）
                    try { if (DownloadPage != null) DownloadPage.CancelAllAndWait(5000); } catch { }

                    // 1. 停代理（不依赖 Proxy 是否存在——上次可能接管了但这次没启动）
                    try { if (Proxy != null) Proxy.Stop(); } catch { }

                    // 2. 还原系统代理（内部有所有权判断，没接管过就是 no-op）
                    SetSystemProxy(false);

                    // 3. 还原环境变量（同样有所有权判断）
                    EnvProxyService.Disable();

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
                    SettingsService.Save(Settings);
                    Util.Log("========== 退出清理完成 ==========");
                }
                catch (Exception ex) { Util.Log("退出清理异常: " + ex); }
            }

            base.OnFormClosing(e);
        }



        /// <summary>只在用户真的改了这个开关时写注册表，不在每次启动时无谓地碰 Run 键</summary>
        public void ApplyAutoStart(bool on)
        {
            _lifeHost.ApplyAutoStart(on);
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
        public static void SetSystemProxy(bool on, int port = AppSettings.DefaultProxyPort)
        {
            // P3-6：实现已迁到 ProxyHost（保留此静态入口，旧调用点不变）
            ProxyHost.SetSystemProxy(on, port);
        }
        static int ToInt(object v)
        {
            try { return v == null ? 0 : Convert.ToInt32(v); }
            catch { return 0; }
        }

        [DllImport("wininet.dll", SetLastError = true)]
        static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);


        /// <summary>通知系统代理设置已变更（让浏览器/应用立即重新读取）</summary>
        static class Interlocked
        {
            internal static long Read(ref long v) { return System.Threading.Interlocked.Read(ref v); }
        }
    }
}
