using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GhBooster
{
    /// <summary>
    /// IP 池：把测速选出的「域名 → 最优 IP」持久化到 data\ip_pool.txt。
    ///
    /// 目的：第一次启动时完整测速并记录；之后启动直接应用池里的 IP，
    /// 不必每次开机都重新测速（池过期或缺失时才重新测）。
    ///
    /// 文件格式（一行一条，只保留每域名的最新一条）：
    ///   domain|ip|latencyMs|updated|verifiedAt|source|score（旧 4 段文件仍可读）
    ///
    /// 并发：定时刷新、代理刷新、启动应用可能同时读写，所以所有读写都加锁，
    /// 写入走「临时文件 + 原子替换」，避免读到写了一半的文件。
    /// </summary>
    internal static class IpPool
    {
        /// <summary>
        /// 池的有效期（小时），三态策略：
        ///   &lt; 24h       直接使用；
        ///   24–72h      仅保留（hosts 不再直接使用），启动时后台刷新；
        ///   &gt; 72h      不再使用，启动时重新测速。
        /// </summary>
        public const int DefaultMaxAgeHours = 72;

        /// <summary>代理复用池 IP 的新鲜度上限（分钟）：过期交给 PickAllAsync 重新验证</summary>
        public const int ProxyFreshMinutes = 45;
        /// <summary>hosts 直接应用池 IP 的新鲜度上限（小时）：超过则重新测速</summary>
        public const int HostsFreshHours = 24;
        /// <summary>“慢 IP”门槛（毫秒）：池读取、缓存过滤、新测速共用这一套规则</summary>
        public const int SlowLatencyMs = 2500;

        static readonly string FilePath = Path.Combine(Util.DataDir, "ip_pool.txt");
        static readonly object Lock = new object();

        // 内存缓存：TryGet/BestMapping 每次读整文件太浪费；用文件 mtime 判断是否失效
        static List<Item> _cache;
        static DateTime _cacheMtime = DateTime.MinValue;
        static string _cachePath = "";

        public sealed class Item
        {
            public string Domain;
            public string Ip;
            public int LatencyMs = -1;
            public DateTime Updated = DateTime.MinValue;
            /// <summary>最近一次 TLS/首字节验证时间（旧文件没有该字段时为 MinValue）</summary>
            public DateTime VerifiedAt = DateTime.MinValue;
            /// <summary>来源：Known / DoH / DNS / Recall / pick</summary>
            public string Source = "";
            /// <summary>质量分（-1 = 未知）</summary>
            public double Score = -1;
        }

        public static List<Item> Load()
        {
            lock (Lock) { return LoadUnlocked(); }
        }

        static List<Item> LoadUnlocked()
        {
            List<Item> list = new List<Item>();
            try
            {
                if (!File.Exists(FilePath)) { _cache = null; _cacheMtime = DateTime.MinValue; return list; }
                DateTime mtime = File.GetLastWriteTimeUtc(FilePath);
                if (_cache != null && _cachePath == FilePath && mtime == _cacheMtime)
                    return new List<Item>(_cache);   // 命中内存缓存
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string[] p = line.Split('|');
                    if (p.Length < 4) continue;
                    int ms;
                    if (!int.TryParse(p[2], out ms)) ms = -1;
                    DateTime t;
                    if (!DateTime.TryParse(p[3], out t)) t = DateTime.MinValue;
                    if (string.IsNullOrEmpty(p[0]) || string.IsNullOrEmpty(p[1])) continue;
                    string dom = p[0].Trim().ToLowerInvariant();
                    Item it = new Item { Domain = dom, Ip = p[1].Trim(), LatencyMs = ms, Updated = t };
                    // 旧格式只有 4 段；新格式追加 verifiedAt|source|score
                    if (p.Length >= 5) DateTime.TryParse(p[4], out it.VerifiedAt);
                    if (p.Length >= 6) it.Source = p[5].Trim();
                    if (p.Length >= 7) { double sc; if (double.TryParse(p[6], out sc)) it.Score = sc; }
                    Item prev = null;
                    foreach (Item ex in list) if (string.Equals(ex.Domain, it.Domain, StringComparison.OrdinalIgnoreCase)) { prev = ex; break; }
                    if (prev == null) list.Add(it);
                    else if (it.Updated >= prev.Updated) { list.Remove(prev); list.Add(it); }
                }
                _cache = new List<Item>(list);
                _cacheMtime = mtime;   // 用文件真实 mtime 命中，而不是 UtcNow
            }
            catch { }
            return list;
        }


        static void SaveUnlocked(List<Item> list)
        {
            bool saved = false;
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (Item it in list)
                    sb.AppendLine(it.Domain + "|" + it.Ip + "|" + it.LatencyMs + "|" + it.Updated.ToString("yyyy-MM-dd HH:mm:ss")
                        + "|" + (it.VerifiedAt == DateTime.MinValue ? "" : it.VerifiedAt.ToString("yyyy-MM-dd HH:mm:ss"))
                        + "|" + (it.Source ?? "")
                        + "|" + it.Score.ToString("0.0"));

                Directory.CreateDirectory(Util.DataDir);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                // 原子替换：避免其它线程读到写了一半的池
                try
                {
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                    else File.Move(tmp, FilePath);
                    saved = true;
                }
                catch
                {
                    // File.Replace 失败：先备份再覆盖；绝不先删正式文件（删成功但移动失败会丢池）
                    string bak = FilePath + ".bak";
                    try
                    {
                        if (File.Exists(FilePath)) File.Copy(FilePath, bak, true);
                        File.Copy(tmp, FilePath, true);
                        saved = true;
                    }
                    catch
                    {
                        try { if (File.Exists(bak)) File.Copy(bak, FilePath, true); } catch { }
                        Util.Log("IP 池保存失败：Replace 与 Copy 均失败（旧文件已保留）");
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }   // 清理临时文件，避免累积
                    }
                }
                if (saved)
                {
                    // 只有真正写盘成功才更新内存缓存，否则磁盘/内存会不一致
                    _cache = new List<Item>(list);
                    _cachePath = FilePath;
                    try { _cacheMtime = File.GetLastWriteTimeUtc(FilePath); } catch { }
                }
            }
            catch (Exception ex) { Util.Log("IP 池保存失败：" + ex.Message); }
        }
        /// <summary>
        /// 取池里每域名的最新 IP。
        ///   maxAgeHours      记录年龄上限（默认 72 小时）；
        ///   onlyHealthy      过滤健康档案拉黑的 IP；
        ///   onlyWebDomains   只返回 WebDomains 里的域名（池里可能混入其它域名）；
        ///   maxLatencyMs     延迟门槛（>0 生效；0/-1 视为未知并拒绝）；
        ///   maxVerifiedHours 新鲜度上限：VerifiedAt 超时视为陈旧（旧格式按 Updated 判断）。
        /// </summary>
        public static Dictionary<string, string> BestMapping(int maxAgeHours, bool onlyHealthy = false, bool onlyWebDomains = false,
            int maxLatencyMs = 2500, double maxVerifiedHours = HostsFreshHours)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            DateTime cutoff = Clock.Now.AddHours(-maxAgeHours);
            DateTime freshCutoff = Clock.Now.AddHours(-maxVerifiedHours);
            foreach (Item it in Load())
            {
                if (it.Updated < cutoff) continue;
                if (string.IsNullOrEmpty(it.Ip)) continue;
                if (onlyWebDomains && !IsWebDomain(it.Domain)) continue;
                if (onlyHealthy && !IpHealthTracker.IsUsable(it.Ip)) continue;
                // 慢 IP 不写 hosts：未知延迟（<=0）与超标延迟都拒绝，交给后面的 ProbeBest 重新测速
                // 未知延迟（<=0）同样拒绝，避免绕过 2500ms 门槛
                if (it.LatencyMs <= 0) continue;
                if (maxLatencyMs > 0 && it.LatencyMs > maxLatencyMs) continue;
                if (it.Score >= 0 && it.Score < 40) continue;
                // 新鲜度：hosts 和代理要一致，不能拿两天前的记录直接写
                if (it.VerifiedAt != DateTime.MinValue)
                {
                    if (it.VerifiedAt < freshCutoff) continue;
                }
                else if (it.Updated < freshCutoff) continue;
                map[it.Domain] = it.Ip;
            }
            return map;
        }

        /// <summary>池记录是否“慢/低分”（>2500ms 或 Score&lt;40）。BestMapping 和 TryGet 共用，避免规则漂移。</summary>
        static bool IsSlow(Item it)
        {
            if (it == null) return true;
            if (it.LatencyMs > SlowLatencyMs) return true;
            if (it.Score >= 0 && it.Score < 40) return true;
            return false;
        }

        /// <summary>域名是否属于 WebDomains（池里可能混入下载/其它域名）</summary>
        static bool IsWebDomain(string d)
        {
            if (string.IsNullOrEmpty(d)) return false;
            foreach (string w in HostsManager.WebDomains) if (string.Equals(w, d, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>取单个域名在池里的 IP（没有、过期或被拉黑返回空）</summary>
        public static string TryGet(string domain)
        {
            if (string.IsNullOrEmpty(domain)) return "";
            DateTime cutoff = Clock.Now.AddHours(-DefaultMaxAgeHours);
            foreach (Item it in Load())
            {
                if (!string.Equals(it.Domain, domain, StringComparison.OrdinalIgnoreCase) || it.Updated < cutoff || string.IsNullOrEmpty(it.Ip)) continue;
                if (!IpHealthTracker.IsUsable(it.Ip)) return "";   // 池里的坏 IP 不再优先
                if (it.LatencyMs <= 0) return "";                   // 未知延迟不放行，避免绕过门槛
                if (IsSlow(it)) return "";                          // 慢 IP / 低分 IP 代理也不用（与 BestMapping 同一套规则）
                // 验证时间过久（>45 分钟，与 StartPoolTimer 对齐）视为 stale，交给 PickAllAsync 重新验证
                // 旧格式记录没有 VerifiedAt（MinValue）：按 Updated 判断 24 小时内，避免升级后仍优先用很旧的 IP
                if (it.VerifiedAt != DateTime.MinValue) { if (it.VerifiedAt < Clock.Now.AddMinutes(-ProxyFreshMinutes)) return ""; }
                else if (it.Updated < Clock.Now.AddHours(-HostsFreshHours)) return "";
                return it.Ip;
            }
            return "";
        }

        /// <summary>该域名+IP 在池里是否被标记为慢/低分（供 keepMissing 过滤）</summary>
        public static bool IsKnownSlow(string domain, string ip)
        {
            if (string.IsNullOrEmpty(domain) || string.IsNullOrEmpty(ip)) return false;
            foreach (Item it in Load())
            {
                if (!string.Equals(it.Domain, domain, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(it.Ip, ip, StringComparison.OrdinalIgnoreCase)) continue;
                return IsSlow(it);
            }
            return false;
        }

        /// <summary>该域名+IP 在池里是否已过期（超 maxAgeHours 或不在池里）。keepMissing 年龄过滤用。</summary>
        public static bool IsKnownStale(string domain, string ip, int maxAgeHours)
        {
            if (string.IsNullOrEmpty(domain) || string.IsNullOrEmpty(ip)) return true;
            DateTime cutoff = Clock.Now.AddHours(-maxAgeHours);
            foreach (Item it in Load())
            {
                if (!string.Equals(it.Domain, domain, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(it.Ip, ip, StringComparison.OrdinalIgnoreCase)) continue;
                if (it.LatencyMs <= 0) return true;   // 未知延迟：无法证明可用，按 stale 处理
                // 优先用 VerifiedAt：SaveFrom 会把 Updated 刷成 now，不能让它掩盖旧验证时间
                DateTime refT = it.VerifiedAt != DateTime.MinValue ? it.VerifiedAt : it.Updated;
                return refT < cutoff;
            }
            return true;   // 不在池里：无法证明有效，按 stale 处理，避免主机永远保留旧 IP
        }

        /// <summary>移除某个域名的池记录（下次会重新优选）</summary>
        public static void Remove(string domain)
        {
            if (string.IsNullOrEmpty(domain)) return;
            lock (Lock)
            {
                List<Item> list = LoadUnlocked();
                int removed = list.RemoveAll(delegate (Item it) { return string.Equals(it.Domain, domain, StringComparison.OrdinalIgnoreCase); });
                if (removed > 0) SaveUnlocked(list);
            }
        }

        /// <summary>移除某个域名下指定的 IP（该 IP 失败时调用，避免下次还优先用它）</summary>
        public static void Remove(string domain, string ip)
        {
            if (string.IsNullOrEmpty(domain) || string.IsNullOrEmpty(ip)) return;
            lock (Lock)
            {
                List<Item> list = LoadUnlocked();
                int removed = list.RemoveAll(delegate (Item it) { return string.Equals(it.Domain, domain, StringComparison.OrdinalIgnoreCase) && it.Ip == ip; });
                if (removed > 0) SaveUnlocked(list);
            }
        }

        /// <summary>清空整个池（“刷新 IP”时用）</summary>
        public static void Clear()
        {
            lock (Lock) { SaveUnlocked(new List<Item>()); }
        }

        /// <summary>池里最老一条记录的年龄（小时）；空池返回 0。</summary>
        public static double OldestAgeHours(bool onlyWebDomains = false)
        {
            DateTime oldest = DateTime.MinValue;
            foreach (Item it in Load())
            {
                if (onlyWebDomains && !IsWebDomain(it.Domain)) continue;
                if (it.Updated < oldest || oldest == DateTime.MinValue) oldest = it.Updated;
            }
            if (oldest == DateTime.MinValue) return 0;
            return Math.Max(0, (Clock.Now - oldest).TotalHours);
        }

        /// <summary>按延迟换算质量分（0-100，未知 -1）。参与 BestMapping 的 Score&lt;40 过滤。</summary>
        static double ScoreOf(int latencyMs)
        {
            if (latencyMs <= 0) return -1;
            double s = 1000.0 / (latencyMs + 100.0) * 100.0;
            return Math.Round(Math.Min(100.0, s), 1);
        }

        /// <summary>池里已覆盖的域名数量（用于判断完整性）</summary>
        public static int DomainCount(int maxAgeHours)
        {
            // 只统计网页域名，避免混入下载域名后 UI 显示超过 6
            return BestMapping(maxAgeHours, true, true).Count;
        }

        /// <summary>
        /// 测速完成后写池：mapping 是"域名 → 选中 IP"，延迟只用 TTFB。
        /// 每次整体覆盖对应域名的记录，保留其它域名。
        /// </summary>
        public static void SaveFrom(Dictionary<string, string> mapping)
        {
            if (mapping == null || mapping.Count == 0) return;

            lock (Lock)
            {
                List<Item> list = LoadUnlocked();
                DateTime now = Clock.Now;
                foreach (KeyValuePair<string, string> kv in mapping)
                {
                    if (string.IsNullOrEmpty(kv.Key) || string.IsNullOrEmpty(kv.Value)) continue;
                    // 只用 TTFB（首字节）；拿不到就记未知 -1
                    string dom = kv.Key.Trim().ToLowerInvariant();
                    int fb = IpPicker.LatencyOf(dom, kv.Value);
                    int ms = fb > 0 ? fb : -1;

                    // 先删除同域名的旧记录，避免重复行导致 TryGet / BestMapping 分裂
                    list.RemoveAll(delegate (Item it) { return string.Equals(it.Domain, dom, StringComparison.OrdinalIgnoreCase); });
                    DateTime verified = ms > 0 ? now : DateTime.MinValue;   // 未知延迟不要伪装成“刚验证”
                    list.Add(new Item { Domain = dom, Ip = kv.Value, LatencyMs = ms, Updated = now, VerifiedAt = verified, Source = "pick", Score = ScoreOf(ms) });
                }
                // 清理超过 7 天的旧记录，避免文件无限增长
                List<Item> keep = new List<Item>();
                foreach (Item it in list) if (it.Updated >= now.AddDays(-7)) keep.Add(it);
                SaveUnlocked(keep);
            }
        }
    }
}
