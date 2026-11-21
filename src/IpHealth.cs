using System;
using System.Collections.Generic;
using System.Linq;

namespace GhBooster
{
    /// <summary>单个 IP 的健康记录</summary>
    public sealed class IpHealth
    {
        public string Ip = "";
        /// <summary>连续失败次数（成功一次就清零）</summary>
        public int FailStreak;
        /// <summary>累计失败 / 成功，用于观察长期稳定性</summary>
        public int TotalFail;
        public int TotalOk;
        /// <summary>最近一次评估分数（0~100）</summary>
        public double LastScore = -1;
        /// <summary>历史最好分数，用于判断"跌了多少"</summary>
        public double BestScore = -1;
        /// <summary>最近一次测得的吞吐（KB/s）</summary>
        public double LastSpeedKBps = -1;
        /// <summary>拉黑到期时间（UTC tick）</summary>
        public long BanUntilTicks;
        public DateTime LastFailTime = DateTime.MinValue;
        public string LastFailReason = "";

        public bool IsBanned()
        {
            return BanUntilTicks > DateTime.UtcNow.Ticks;
        }

        public override string ToString()
        {
            return string.Format("{0}: 失败{1}/成功{2} 连败{3} 分数{4:0.0}(最好{5:0.0}) {6:0.0}KB/s{7}",
                Ip, TotalFail, TotalOk, FailStreak, LastScore, BestScore, LastSpeedKBps,
                IsBanned() ? ("  拉黑至 " + new DateTime(BanUntilTicks, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm:ss")) : "");
        }
    }

    /// <summary>
    /// IP 健康度管理（对应开发清单 T-2 / T-4）。
    ///
    /// 解决的问题：优选出来的 IP 不是永久有效。某个 IP 可能上午好用、下午被限速，
    /// 如果每次都只按"上次测速结果"选它，用户会反复卡在同一个坏 IP 上。
    ///
    /// 策略：
    ///   - 连续失败 3 次 → 拉黑 10 分钟，期间不再作为候选
    ///   - 评估分数相对历史最好值跌幅超过 60% → 标记为"退化"，降低优先级
    ///   - 任何一次成功 → 连败计数清零，解除退化标记
    ///   - 拉黑到期后自动放出来，重新参与测速（不能永久封，网络是会恢复的）
    /// </summary>
    public static class IpHealthTracker
    {
        /// <summary>连续失败多少次拉黑</summary>
        public const int BanAfterFails = 2;

        /// <summary>拉黑时长</summary>
        public static readonly TimeSpan BanDuration = TimeSpan.FromMinutes(2);

        /// <summary>分数相对历史最好值跌幅超过这个比例算退化</summary>
        public const double DegradeRatio = 0.6;

        static readonly object Lock = new object();
        static readonly Dictionary<string, IpHealth> Map = new Dictionary<string, IpHealth>(StringComparer.OrdinalIgnoreCase);

        static IpHealth Get(string ip)
        {
            IpHealth h;
            if (!Map.TryGetValue(ip, out h))
            {
                h = new IpHealth();
                h.Ip = ip;
                Map[ip] = h;
            }
            return h;
        }

        /// <summary>报告一次成功（连接建立、探测通过、下载正常）</summary>
        public static void ReportSuccess(string ip, double score = -1, double speedKBps = -1)
        {
            if (string.IsNullOrEmpty(ip)) return;
            try
            {
                lock (Lock)
                {
                    IpHealth h = Get(ip);
                    h.FailStreak = 0;
                    h.TotalOk++;
                    h.BanUntilTicks = 0;          // 成功即解封
                    if (score >= 0)
                    {
                        h.LastScore = score;
                        if (score > h.BestScore) h.BestScore = score;
                    }
                    if (speedKBps >= 0) h.LastSpeedKBps = speedKBps;
                }
            }
            catch { }
        }

        /// <summary>报告一次失败（握手超时、403、连接被重置等）</summary>
        public static void ReportFailure(string ip, string reason = "")
        {
            if (string.IsNullOrEmpty(ip)) return;
            try
            {
                lock (Lock)
                {
                    IpHealth h = Get(ip);
                    h.FailStreak++;
                    h.TotalFail++;
                    h.LastFailTime = DateTime.Now;
                    h.LastFailReason = reason ?? "";

                    if (h.FailStreak >= BanAfterFails)
                    {
                        h.BanUntilTicks = DateTime.UtcNow.Add(BanDuration).Ticks;
                        Util.Log("IP 健康：{0} 连续失败 {1} 次，拉黑 {2} 分钟（{3}）",
                            ip, h.FailStreak, BanDuration.TotalMinutes, reason);
                    }
                }
            }
            catch { }
        }

        /// <summary>该 IP 现在能不能用（没被拉黑）</summary>
        public static bool IsUsable(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return false;
            try
            {
                lock (Lock)
                {
                    IpHealth h;
                    if (!Map.TryGetValue(ip, out h)) return true;   // 没记录 = 没用过 = 可用
                    if (h.BanUntilTicks > DateTime.UtcNow.Ticks) return false;

                    // 分数大幅退化：仍然可用，但排到后面（这里只返回"能不能用"，排序交给 Sort）
                    return true;
                }
            }
            catch { return true; }
        }

        /// <summary>是否处于"分数明显退化"状态（排序时往后放）</summary>
        public static bool IsDegraded(string ip)
        {
            try
            {
                lock (Lock)
                {
                    IpHealth h;
                    if (!Map.TryGetValue(ip, out h)) return false;
                    if (h.BestScore <= 0 || h.LastScore < 0) return false;
                    return h.LastScore < h.BestScore * (1.0 - DegradeRatio);
                }
            }
            catch { return false; }
        }

        /// <summary>
        /// 过滤候选：去掉被拉黑的，把退化的排到后面。
        /// 返回值可能为空（全部被拉黑），调用方要能处理。
        /// </summary>
        public static List<string> Filter(List<string> ips)
        {
            if (ips == null) return new List<string>();
            try
            {
                lock (Lock)
                {
                    List<string> usable = new List<string>();
                    List<string> degraded = new List<string>();
                    foreach (string ip in ips)
                    {
                        if (string.IsNullOrEmpty(ip)) continue;
                        IpHealth h;
                        if (Map.TryGetValue(ip, out h))
                        {
                            if (h.BanUntilTicks > DateTime.UtcNow.Ticks)
                            {
                                Util.Log("IP 健康：跳过 {0}（拉黑中，原因 {1}）", ip, h.LastFailReason);
                                continue;
                            }
                            if (h.BestScore > 0 && h.LastScore >= 0 && h.LastScore < h.BestScore * (1.0 - DegradeRatio))
                            {
                                degraded.Add(ip);
                                continue;
                            }
                        }
                        usable.Add(ip);
                    }
                    usable.AddRange(degraded);
                    return usable;
                }
            }
            catch { return ips; }
        }

        /// <summary>导出可读快照，便于日志/排查</summary>
        public static List<string> Snapshot()
        {
            try
            {
                lock (Lock)
                {
                    return Map.Values
                              .OrderByDescending(x => x.LastScore)
                              .Select(x => x.ToString())
                              .ToList();
                }
            }
            catch { return new List<string>(); }
        }

        /// <summary>清空全部记录（测试或"全部重置"时用）</summary>

        // ---------------------------------------------------------------- 历史高分 IP 记忆

        /// <summary>每个域名曾测出的最好 IP（按分数排序），用于"DNS 不再返回但历史证明好用"的情况</summary>
        static readonly Dictionary<string, List<KeyValuePair<string, double>>> TopByHost =
            new Dictionary<string, List<KeyValuePair<string, double>>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>记住某个域名下的高分 IP（分数 > 60 才记，避免把烂 IP 也存进去）</summary>
        public static void Remember(string host, string ip, double score)
        {
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(ip)) return;
            if (score < 60) return;
            try
            {
                lock (Lock)
                {
                    List<KeyValuePair<string, double>> list;
                    if (!TopByHost.TryGetValue(host, out list))
                    {
                        list = new List<KeyValuePair<string, double>>();
                        TopByHost[host] = list;
                    }
                    // 已经有更低的分数就更新
                    int idx = list.FindIndex(x => x.Key == ip);
                    if (idx >= 0) list[idx] = new KeyValuePair<string, double>(ip, Math.Max(list[idx].Value, score));
                    else list.Add(new KeyValuePair<string, double>(ip, score));

                    list.Sort(delegate (KeyValuePair<string, double> a, KeyValuePair<string, double> b)
                    { return b.Value.CompareTo(a.Value); });
                    while (list.Count > 6) list.RemoveAt(list.Count - 1);   // 每个域名最多记 6 个
                }
            }
            catch { }
        }

        /// <summary>取该域名历史最好用的一批 IP（供候选池使用）</summary>
        public static List<string> Recall(string host)
        {
            try
            {
                lock (Lock)
                {
                    List<KeyValuePair<string, double>> list;
                    if (!TopByHost.TryGetValue(host, out list)) return new List<string>();
                    List<string> r = new List<string>();
                    foreach (KeyValuePair<string, double> kv in list) r.Add(kv.Key);
                    return r;
                }
            }
            catch { return new List<string>(); }
        }
        public static void Clear()
        {
            try
            {
                lock (Lock)
                {
                    Map.Clear();
                    // BUG-34：只清 Map 不够，TopByHost 里的历史高分仍会被 Recall 召回
                    TopByHost.Clear();
                }
            }
            catch { }
        }
    }
}
