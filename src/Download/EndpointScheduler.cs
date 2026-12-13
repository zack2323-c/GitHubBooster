using System;
using System.Collections.Generic;

namespace GhBooster
{
    /// <summary>
    /// 下载线路（端点）：并发计数、冷却时间、健康统计。
    /// 从 DownloadEngine 移出，供 EndpointScheduler 使用。
    /// </summary>
    public sealed class Endpoint
    {
        public Candidate Cand;
        public int CooldownUntil;      // Environment.TickCount
        public int Active;
        public int MaxConcurrency;
        public int InitialMax;
        public long Bytes;
        /// <summary>【吞吐】两段式测速的实测吞吐（字节/秒），0=没测出来。</summary>
        public double SampleBps;
        /// <summary>【吞吐】实际读到的采样字节数。</summary>
        public int SampleBytes;
        public int Ok;
        public int Fail;
        public bool Bad;

        public bool Available(int now)
        {
            if (Bad) return false;
            // 【小问题】用有符号差值比较冷却时间，避免 Environment.TickCount 49.7 天回绕后
            // 「now >= CooldownUntil」长时间为假、端点永远不可用。
            if (unchecked((int)(now - CooldownUntil)) < 0) return false;
            // 【P3】MaxConcurrency=0 = 备用线路：正常调度不可用，只在 Pick() 的兜底分支里
            // 各挂 1 路（否则「自动模式只走最快一条」会变成「副线各挂 1 路」）。
            return MaxConcurrency > 0 && Active < MaxConcurrency;
        }
    }

    /// <summary>
    /// P3：端点调度——从 DownloadEngine 的分片循环里抽出「选哪条线路」：
    ///   1) 优先轮询可用端点（未冷却、未跑满并发）；
    ///   2) 都不可用时兜底：取未标记 Bad、且并发未满优先、冷却结束最早的那条。
    /// 线程安全（内部锁）；Active 的增减仍由调用方在自身锁内完成。
    /// </summary>
    public sealed class EndpointScheduler
    {
        readonly List<Endpoint> _eps;
        readonly object _lock = new object();
        int _rr;

        public EndpointScheduler(List<Endpoint> eps)
        {
            _eps = eps ?? new List<Endpoint>();
        }

        public int Count { get { return _eps.Count; } }

        /// <summary>选一条线路；列表为空返回 null。</summary>
        public Endpoint Pick()
        {
            lock (_lock)
            {
                if (_eps.Count == 0) return null;
                int now = Environment.TickCount;
                int n = _eps.Count;
                for (int k = 0; k < n; k++)
                {
                    int idx = (_rr + k) % n;
                    Endpoint e = _eps[idx];
                    if (e.Available(now)) { _rr = (idx + 1) % n; return e; }
                }
                // 兜底也不能无视并发上限：优先并发未满的，其次冷却结束最早的
                Endpoint best = null;
                foreach (Endpoint e in _eps)
                {
                    if (e.Bad) continue;
                    if (best == null) { best = e; continue; }
                    bool eFree = e.Active < Math.Max(1, e.MaxConcurrency);
                    bool bFree = best.Active < Math.Max(1, best.MaxConcurrency);
                    if (eFree && !bFree) best = e;
                    else if (eFree == bFree && e.CooldownUntil < best.CooldownUntil) best = e;
                }
                if (best == null) best = _eps[0];
                return best;
            }
        }
    }
}
