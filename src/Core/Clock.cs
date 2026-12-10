using System;

namespace GhBooster
{
    /// <summary>
    /// P2 接缝：时钟。默认实现等价于 DateTime.Now/UtcNow 与 Environment.TickCount，
    /// 测试可替换为 FakeClock 来推进时间（冷却、拉黑、缓存过期等无需真等待）。
    /// </summary>
    public interface IClock
    {
        DateTime Now { get; }
        DateTime UtcNow { get; }
        long TickCount { get; }
    }

    /// <summary>默认实现：系统时钟（行为与改动前一致）。</summary>
    public sealed class SystemClock : IClock
    {
        public static readonly SystemClock Instance = new SystemClock();
        public DateTime Now { get { return DateTime.Now; } }
        public DateTime UtcNow { get { return DateTime.UtcNow; } }
        public long TickCount { get { return Environment.TickCount; } }
    }

    /// <summary>时钟入口：默认系统时钟，测试可注入假时钟。</summary>
    public static class Clock
    {
        static IClock _current = SystemClock.Instance;

        public static IClock Current
        {
            get { return _current; }
            set { _current = value ?? SystemClock.Instance; }
        }

        public static DateTime Now { get { return _current.Now; } }
        public static DateTime UtcNow { get { return _current.UtcNow; } }
        public static long TickCount { get { return _current.TickCount; } }

        /// <summary>测试用：恢复系统时钟。</summary>
        public static void Reset() { _current = SystemClock.Instance; }
    }

    /// <summary>
    /// 测试用假时钟：Now 从固定起点开始，可手动推进（Advance），
    /// UtcNow 与 Now 保持同一偏移。
    /// </summary>
    public sealed class FakeClock : IClock
    {
        DateTime _now;

        public FakeClock(DateTime? start = null)
        {
            _now = start ?? new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Local);
        }

        public DateTime Now { get { return _now; } }
        public DateTime UtcNow { get { return _now.ToUniversalTime(); } }
        public long TickCount { get { return (long)(_now - new DateTime(2026, 1, 1)).TotalMilliseconds; } }

        public void Advance(TimeSpan span) { _now = _now.Add(span); }
        public void AdvanceMinutes(double minutes) { _now = _now.AddMinutes(minutes); }
        public void Set(DateTime t) { _now = t; }
    }
}
