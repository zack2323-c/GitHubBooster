using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>
    /// P3-6：hosts 优选控制器（从 MainForm 迁出）。
    /// 负责自动 IP 优选的开关、定时刷新、健康检查与写入前校验；
    /// MainForm 只保留薄转发。
    /// </summary>
    internal sealed class HostsHost
    {
        readonly MainForm _main;
        System.Threading.Timer _hostsTimer;
        /// <summary>hosts 优选的在飞任务令牌；关闭时取消它，防止"关掉之后又被写回来"</summary>
        System.Threading.CancellationTokenSource _hostsCts;
        /// <summary>P3：hosts 流水线（取消语义由它统一管理；默认实现委托 HostsManager）</summary>
        readonly DefaultHostsPipeline _hostsPipeline = new DefaultHostsPipeline();
        const int REFRESH_MINUTES = 5;   // 与 MainForm.REFRESH_MINUTES 一致
        System.Threading.Timer _healthTimer;
        DateTime _lastHealthRetry = DateTime.MinValue;

        public HostsHost(MainForm main) { _main = main; }
        /// <summary>退出清理：停掉 hosts 定时器与健康检查定时器。</summary>
        public void CleanupTimers()
        {
            try { if (_hostsTimer != null) { _hostsTimer.Dispose(); _hostsTimer = null; } } catch { }
            try { if (_healthTimer != null) { _healthTimer.Dispose(); _healthTimer = null; } } catch { }
        }

        /// <summary>取消在飞的 hosts 测速任务（不碰 hosts 文件）。</summary>
        public void CancelInFlight()
        {
            try { if (_hostsCts != null) { _hostsCts.Cancel(); } } catch { }
            try { _hostsPipeline.Cancel(); } catch { }
        }

public void SetAutoHosts(bool on, Action onDone = null, bool forceReProbe = false)
{
    try
    {
        // 无论开还是关，先取消上一轮在飞的任务、停掉旧定时器
        try { if (_hostsCts != null) { _hostsCts.Cancel(); _hostsCts.Dispose(); } } catch { }
        _hostsCts = null;
    try { _hostsPipeline.Cancel(); } catch { }   // P3：统一取消语义
        if (_hostsTimer != null) { _hostsTimer.Dispose(); _hostsTimer = null; }

        // onDone 由后台线程的 finally 调用，必须切回 UI 线程再执行，
        // 否则里面的 RefreshAll/BuildRows 全是跨线程操作控件。
        Action done = delegate
        {
            if (onDone == null) return;
            try
            {
                if (_main.IsHandleCreated && _main.InvokeRequired) _main.BeginInvoke(onDone);
                else onDone();
            }
            catch { try { onDone(); } catch { } }
        };

        // 两者互斥：只有真正处在「系统代理」接管（WebExitMode=1）时才拒绝写 hosts。
        // 「IP 直连」时允许代理进程继续运行（系统代理已关，hosts 生效）。
        if (on && _main.Proxy != null && _main.Proxy.Running && _main.Settings.WebExitMode == 1)
        {
            Util.Log("hosts 优选：当前是系统代理模式，本次不写 hosts");
            _main.Toast("当前是「系统代理」模式，hosts 不写入");
            done();
            return;
        }

        if (!on)
        {
            // 【P1-15 补完】关闭也要异步。
            //
            // HostsManager.Remove 内部会启动提权进程（UAC），
            // 如果直接在 UI 线程调，用户看到的就是"程序未响应"——
            // Windows 会把整个窗口变灰，直到用户点掉 UAC。
            // 没有托管块时 Remove 会立刻返回（这条已经做了），
            // 有托管块的情况必须放到后台线程。
            _main.Settings.AutoHosts = false;
            SettingsService.Save(_main.Settings);

            string msg;
            if (!HostsManager.IsApplied())
            {
                // 本来就没有：不用提权，直接完成
                _main.Toast("已移除 hosts 优选条目");
                done();
                return;
            }

            _main.Toast("正在移除 hosts 条目…（会请求管理员权限）");
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    bool ok = HostsManager.Remove(out msg);
                    _main.Toast(ok ? "已移除 hosts 优选条目" : "移除 hosts 条目失败：" + msg);
                }
                catch (Exception ex) { Util.Log("移除 hosts 异常: " + ex.Message); }
                finally
                {
                    if (onDone != null) { try { done(); } catch { } }
                }
            });
            return;
        }

        _main.Settings.AutoHosts = true;
        SettingsService.Save(_main.Settings);
        try { _hostsPipeline.Reset(); } catch { }   // P3：重新开启时清除取消标记
        _main.Toast("正在测速并写入 hosts…（需要管理员权限）");

        System.Threading.CancellationTokenSource cts = new System.Threading.CancellationTokenSource();
        _hostsCts = cts;
        System.Threading.CancellationToken token = cts.Token;

        System.Threading.Tasks.Task.Run(delegate
        {
            try
            {
                if (token.IsCancellationRequested) return;

                // hosts 优选与本地代理**可以同时开**：两者不冲突。
                //   - 走系统代理的程序（浏览器等）：代理自己 DoH 解析，不读 hosts；
                //   - 不走代理的程序：仍然读 hosts。
                // 所以这里不再停代理，只记一条日志。
                if (_main.Proxy != null && _main.Proxy.Running)
                    Util.Log("启用 hosts 优选：代理正在运行（走代理的程序不读 hosts，其它程序会读）");

                ApplyHostsNow(true, token, forceReProbe);

                // 写完之后再检查一次：这期间用户可能已经关掉了
                if (token.IsCancellationRequested || !_main.Settings.AutoHosts) return;

                // 定期更换 IP：计时从**这次写入结束**开始算（见 RestartHostsTimer），
                // 不是固定周期——写入本身耗时、失败还要重试，固定周期会让间隔忽长忽短。
                RestartHostsTimer();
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

public void RestartHostsTimer()
{
    try
    {
        if (!_main.Settings.AutoHosts) return;
        // 规格：定时更换收归「高级设置」，关掉后只手动刷新
        if (!_main.Settings.AutoRefreshHosts)
        {
            Util.Log("hosts 定时更换已关闭（高级设置），仅手动刷新");
            return;
        }
        TimeSpan due = TimeSpan.FromMinutes(REFRESH_MINUTES);
        if (_hostsTimer == null)
            _hostsTimer = new System.Threading.Timer(HostsTimerTick, null, due,
                System.Threading.Timeout.InfiniteTimeSpan);
        else
            _hostsTimer.Change(due, System.Threading.Timeout.InfiniteTimeSpan);
    }
    catch (Exception ex) { Util.Log("重置 hosts 定时器失败: " + ex.Message); }
}

public void OnAutoRefreshHostsChanged()
{
    try
    {
        if (!_main.Settings.AutoRefreshHosts)
        {
            if (_hostsTimer != null) { _hostsTimer.Dispose(); _hostsTimer = null; }
            Util.Log("已关闭 hosts 定时更换（只手动刷新）");
        }
        else
        {
            RestartHostsTimer();
            Util.Log("已开启 hosts 定时更换");
        }
    }
    catch (Exception ex) { Util.Log("切换定时更换失败: " + ex.Message); }
}

public void HostsTimerTick(object state)
{
    try
    {
        if (!_main.Settings.AutoHosts) return;
        // 先停表：等这一轮写入结束（成功/失败）再重新开始计时
        try { if (_hostsTimer != null) _hostsTimer.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite); } catch { }
        Util.Log("hosts 定期更换：开始新一轮优选（间隔 " + REFRESH_MINUTES + " 分钟）");
        // notifyUi=true：这一轮结束后原地替换列表内容（5 分钟才更新一次）
        ApplyHostsNow(false, _hostsCts != null ? _hostsCts.Token : System.Threading.CancellationToken.None, true, true);
    }
    catch (Exception ex) { Util.Log("hosts 定期更换异常: " + ex.Message); }
}

public void StartHostsHealthCheck()
{
    _healthTimer = new System.Threading.Timer(delegate
    {
        try
        {
            if (!_main.Settings.AutoHosts) return;
            if (_main.Proxy != null && _main.Proxy.Running) return;   // 走代理时不依赖 hosts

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
                ApplyHostsNow(false, _hostsCts != null ? _hostsCts.Token : System.Threading.CancellationToken.None, true, true);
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
            string badDomain = null;
            int badMs = -1;
            foreach (HostsManager.Entry e in entries)
            {
                int ms;
                bool ok = IpProbe.TcpProbe(e.Ip, 443, 2500, out ms);
                if (!ok)
                {
                    unhealthy = true; badIp = e.Ip; badDomain = e.Domain; badMs = -1;
                    break;
                }
                if (ms > SLOW_MS)
                {
                    unhealthy = true; badIp = e.Ip; badDomain = e.Domain; badMs = ms;
                    break;
                }
            }
            if (!unhealthy) return;
            // 坏 IP 先从池里删掉，再强制重测——否则 ProbeBest 会沿用同一个坏 IP 回写
            if (!string.IsNullOrEmpty(badDomain))
            {
                try { IpHealthTracker.Ban(badIp, "健康检查失败", TimeSpan.FromMinutes(10)); } catch { }
                try { IpPool.Remove(badDomain, badIp); } catch { }
                try { IpPicker.Invalidate(badDomain); } catch { }   // 同上：缓存里的坏 IP 也要作废
            }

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
            // 静默写入 + 原地更新列表（不清空重建，不闪空白）
            ApplyHostsNow(false, _hostsCts != null ? _hostsCts.Token : System.Threading.CancellationToken.None, true, true);
        }
        catch (Exception ex) { Util.Log("hosts 健康检查异常: " + ex.Message); }
    }, null, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60));
}

public void ApplyHostsNow(bool interactive, System.Threading.CancellationToken token = default(System.Threading.CancellationToken), bool forceReProbe = false, bool notifyUi = false)
{
    try
    {
        if (token.IsCancellationRequested) return;

        // forceReProbe=true 时忽略"沿用现有 IP"，全部重测（用户点"刷新 IP"的语义）
        // 进度回调只在用户主动操作时接，后台静默写入不打扰界面
        // 非强制重测时优先用 IP 池：池里记录的就是上次选出的 IP，直接写 hosts，不测速。
        if (!forceReProbe)
        {
            Dictionary<string, string> pooled = IpPool.BestMapping(IpPool.DefaultMaxAgeHours, true, true);
            if (pooled.Count > 0)
            {
                ValidateHostsMappingImpl(pooled);   // 与启动段同一复检：坏 IP 不写 hosts
                if (pooled.Count == 0) { Util.Log("hosts：池内 IP 复检全部失败，改为重新测速"); }
                else
                {
                int total = HostsManager.WebDomains.Length;
                bool fullCoverage = CoversAllWebDomainsImpl(pooled);
                string poolMsg;
                bool poolOk = HostsManager.Apply(pooled, out poolMsg, !fullCoverage,
                delegate (HostsManager.Entry e) { return !IpPool.IsKnownSlow(e.Domain, e.Ip) && !IpPool.IsKnownStale(e.Domain, e.Ip, IpPool.HostsFreshHours); });
                Util.Log("hosts：使用 IP 池（" + pooled.Count + "/" + total + " 个域名" + (fullCoverage ? "" : "，缺失保留旧条目") + "），写入 " + (poolOk ? "成功" : "失败 " + poolMsg));
                if (interactive) _main.Toast(poolOk ? "hosts 已写入（来自 IP 池）：" + poolMsg : "写入 hosts 失败：" + poolMsg);
                // 全覆盖：跳过测速；缺域名：继续走 ProbeBest，只补测缺失/失效域名
                if (fullCoverage) return;
                }
            }
        }

        Dictionary<string, string> best = HostsManager.ProbeBest(!forceReProbe,
            interactive ? _main.OnProbeProgress : null);
        if (token.IsCancellationRequested || !_main.Settings.AutoHosts)
        {
            Util.Log("hosts 写入被取消（用户已关闭优选）");
            return;
        }

        // 写入前二次验证（两级）：
        //
        //   ① TCP 快速筛（2.5 秒，失败重试一次）：不通的直接剔除
        //   ② TLS 握手验证（4 秒，失败重试一次）：这一步是关键
        //
        // 只做 ① 是不够的。用户实测遇到过：
        //   hosts 选了 140.82.116.3 —— TCP 214ms 能连、但 TLS 校验 FAIL、
        //   延迟抖动 1004ms、质量 D 级；
        //   而同一时刻 DNS 给的 20.205.243.166 是 A 级（113ms、抖动 4ms）。
        // 原因就是复检只看 TCP 通不通，一个"能连但握手不稳"的节点也能通过。
        // 这里补上 TLS 握手：证书不匹配或握手失败的，一律不写进 hosts。
        //
        // 复检必须并行：串行跑 6 个域名 × 每个最多 8 秒（TLS 失败重试一次）= 最坏 48 秒，
        // 用户看到的就是"正在测速并写入 hosts…"卡半天。
        // 并行后总耗时 ≈ 最慢的那一个（8 秒封顶）。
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
                // 并发复检 6 个域名时偶发建连超过 2.5 秒，直接剔除会误杀可用节点；
                // 给一次重试，仍不通才判定不可用。
                if (!TcpAliveWithRetryImpl(ip, 2500))
                {
                    okFlags[i] = false;
                    reasons[i] = "TCP 不通（重试后仍失败）";
                    return;
                }

                // ② TLS 握手验证（失败重试一次）
                // 瞬时抖动会让一次握手失败；若直接剔除，域名会回落到公网 DNS，
                // 而公网 DNS 给的 IP 可能更差（实测 TLS FAIL / D 级）。
                try
                {
                    System.Net.Security.SslStream ssl = TlsHandshakeWithRetryImpl(ip, domain, 4000);
                    if (ssl != null)
                    {
                        okFlags[i] = true;
                        try { ssl.Dispose(); } catch { }
                    }
                    else reasons[i] = "TLS 握手失败（重试后仍失败）";
                }
                catch { reasons[i] = "TLS 异常（重试后仍失败）"; }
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
                if (interactive) _main.Toast("当前网络没有可用 IP，已还原 hosts 交还系统 DNS");
            }
            else
            {
                Util.Log("hosts 优选：没有任何域名测出可用 IP，未写入");
                if (interactive) _main.Toast("测速失败，未写入 hosts（网络可能不通）");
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
                if (interactive) _main.Toast("IP 没有变化，未改动 hosts");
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
        // 只有**用户主动触发**（点开关 / 刷新 IP）才走
        // 「先显示 IP → 再测速（延迟）→ 最后写入」。
        //
        // 后台健康检查 / 5 分钟定时器也会调用这里，但它们必须静默：
        // 不能清空/重建列表，只能在写入成功后**原地替换**行内容。
        // ============================================================
        List<HostsManager.Entry> preview = new List<HostsManager.Entry>();
        foreach (string d in HostsManager.WebDomains)
        {
            string ip;
            if (!best.TryGetValue(d, out ip) || string.IsNullOrEmpty(ip)) continue;
            HostsManager.Entry e = new HostsManager.Entry();
            e.Domain = d;
            e.Ip = ip;
            preview.Add(e);
        }

        if (interactive)
        {
            // ① 先显示 IP
            if (_main.OnProbeFinished != null) { try { _main.OnProbeFinished(preview); } catch { } }

            // ② 再测速（并行，5 秒封顶）
            try { HostsManager.MeasureEntries(preview, 5000); } catch { }
            if (_main.OnProbeMeasured != null) { try { _main.OnProbeMeasured(preview); } catch { } }

            // 给 UI 时间把 IP + 延迟画出来，再去弹 UAC
            try { System.Threading.Thread.Sleep(800); } catch { }
        }
        else
        {
            // 静默写入：也测一次延迟，但只用于写入后原地更新列表，不提前展示
            try { HostsManager.MeasureEntries(preview, 5000); } catch { }
        }

        if (token.IsCancellationRequested || !_main.Settings.AutoHosts) return;

        string msg;
        // forceReProbe=true（用户刷新/健康检查）时不要合并旧条目，避免把坏 IP 写回
        bool ok = HostsManager.Apply(best, out msg, !forceReProbe,
            delegate (HostsManager.Entry e) { return !IpPool.IsKnownSlow(e.Domain, e.Ip) && !IpPool.IsKnownStale(e.Domain, e.Ip, IpPool.HostsFreshHours); });
        Util.Log("hosts 优选：" + (ok ? msg : "失败 " + msg));
        if (ok) IpPool.SaveFrom(best);   // 记录「域名 → 最优 IP」，下次启动直接应用
        if (interactive)
        {
            _main.Toast(ok ? "hosts 已写入：" + msg : "写入 hosts 失败：" + msg);
            // 需要管理员时不自动提权，只弹提示框说明
            if (!ok && msg != null && msg.IndexOf("管理员", StringComparison.Ordinal) >= 0)
                _main.ShowHostsNeedsAdmin(msg);
        }
        else if (ok && notifyUi && _main.OnHostsSilentUpdate != null)
        {
            // 定时更换 / 健康检查：写入成功后**原地替换**列表内容，
            // 不清空、不重建，用户看不到空白。
            try
            {
                if (_main.IpPage != null && _main.IpPage.Visible)
                    _main.BeginInvoke(new Action(delegate
                    {
                        try { _main.OnHostsSilentUpdate(preview); } catch { }
                    }));
            }
            catch { }
        }
    }
    catch (Exception ex) { Util.Log("ApplyHostsNow 异常: " + ex); }
    finally
    {
        // 计时从这一轮结束开始：成功 → 5 分钟后换一批；
        // 失败 / 跳过（IP 没变）→ 5 分钟后重试，避免密集弹 UAC。
        RestartHostsTimer();
    }
}

public static bool TcpAliveWithRetryImpl(string ip, int timeoutMs)
{
    if (IpProbeService.TcpAlive(ip, 443, timeoutMs)) return true;
    System.Threading.Thread.Sleep(300);
    return IpProbeService.TcpAlive(ip, 443, timeoutMs);
}

/// <summary>
/// TLS 复检也重试一次：瞬时抖动会让一次握手失败，直接剔除域名会让浏览器
/// 回落到公网 DNS，而公网 DNS 给的 IP 可能更差（实测 TLS FAIL / D 级）。
/// </summary>
public static System.Net.Security.SslStream TlsHandshakeWithRetryImpl(string ip, string domain, int timeoutMs)
{
    for (int attempt = 0; attempt < 2; attempt++)
    {
        try
        {
            System.Net.Security.SslStream ssl =
                IpProbeService.TlsHandshakeAsync(ip, domain, timeoutMs).GetAwaiter().GetResult();
            if (ssl != null && ssl.IsAuthenticated) return ssl;
            if (ssl != null) { try { ssl.Dispose(); } catch { } }
        }
        catch { }
        if (attempt == 0)
        {
            Util.Log("TLS 复检首次失败，重试：" + domain + " → " + ip);
            System.Threading.Thread.Sleep(300);
        }
    }
    return null;
}

public static void ValidateHostsMappingImpl(Dictionary<string, string> map)
{
    if (map == null || map.Count == 0) return;
    List<KeyValuePair<string, string>> bad = new List<KeyValuePair<string, string>>();
    List<KeyValuePair<string, string>> items = new List<KeyValuePair<string, string>>(map);
    System.Threading.Tasks.Parallel.ForEach(items, delegate (KeyValuePair<string, string> kv)
    {
        bool ok = false;
        try { ok = TcpAliveWithRetryImpl(kv.Value, 2500); } catch { }   // 与 best 路径同一套重试门槛
        if (ok)
        {
            try
            {
                using (System.Net.Security.SslStream ssl = TlsHandshakeWithRetryImpl(kv.Value, kv.Key, 4000))
                    ok = ssl != null && ssl.IsAuthenticated;
            }
            catch { ok = false; }
        }
        if (!ok) lock (bad) bad.Add(kv);
    });
    foreach (KeyValuePair<string, string> kv in bad)
    {
        map.Remove(kv.Key);
        try { IpHealthTracker.Ban(kv.Value, "hosts 复检失败(TCP+TLS)", TimeSpan.FromMinutes(10)); } catch { }
        try { IpPool.Remove(kv.Key, kv.Value); } catch { }
        try { IpPicker.Invalidate(kv.Key); } catch { }
        Util.Log("hosts 复检：剔除 " + kv.Key + " → " + kv.Value + "（TCP/TLS 未通过）");
    }
}

public static bool CoversAllWebDomainsImpl(Dictionary<string, string> m)
{
    if (m == null) return false;
    foreach (string d in HostsManager.WebDomains) if (!m.ContainsKey(d)) return false;
    return true;
}

public void CancelHostsPipeline()
{
    try { if (_hostsCts != null) { _hostsCts.Cancel(); _hostsCts.Dispose(); } } catch { }
    _hostsCts = null;
    try { _hostsPipeline.Cancel(); } catch { }   // P3：统一取消语义
    if (_hostsTimer != null) { _hostsTimer.Dispose(); _hostsTimer = null; }
    _main.Settings.AutoHosts = false;
    SettingsService.Save(_main.Settings);
    Util.Log("hosts 优选：已取消在飞任务（不修改 hosts）");
}

    }
}