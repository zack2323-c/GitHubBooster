using System;
using System.Collections.Generic;
using System.Threading;

namespace GhBooster
{
    /// <summary>
    /// P3：hosts 流水线——把「应用 / 刷新 / 取消 / 健康检查」从 MainForm 里抽出来，
    /// 便于测试（取消后不再有在飞写入）以及后续替换实现。
    ///
    /// 默认实现委托现有 HostsManager；取消语义：
    ///   Cancel() 后 IsCancelled=true，任何新的 Apply/Refresh 直接拒绝；
    ///   正在等待的回调不再执行（由实现方检查 IsCancelled）。
    /// </summary>
    public interface IHostsPipeline
    {
        /// <summary>应用一份「域名 → IP」映射（写 hosts 托管块）。</summary>
        bool Apply(Dictionary<string, string> mapping, out string message);

        /// <summary>后台刷新：ProbeBest 后写池/hosts；完成时回调（可空）。</summary>
        void Refresh(Action<Dictionary<string, string>> onDone);

        /// <summary>取消当前与后续操作。</summary>
        void Cancel();

        /// <summary>是否已取消。</summary>
        bool IsCancelled { get; }

        /// <summary>健康检查：当前 hosts 条目是否可用（全部坏返回 false）。</summary>
        bool HealthCheck();
    }

    /// <summary>默认实现：委托 HostsManager（保持现有行为）。</summary>
    public sealed class DefaultHostsPipeline : IHostsPipeline
    {
        public static readonly DefaultHostsPipeline Instance = new DefaultHostsPipeline();

        int _cancelled;

        public bool IsCancelled { get { return Volatile.Read(ref _cancelled) != 0; } }

        public bool Apply(Dictionary<string, string> mapping, out string message)
        {
            if (IsCancelled)
            {
                message = "已取消，拒绝写入";
                return false;
            }
            return HostsManager.Apply(mapping, out message);
        }

        public void Refresh(Action<Dictionary<string, string>> onDone)
        {
            if (IsCancelled) return;
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    if (IsCancelled) return;
                    Dictionary<string, string> best = HostsManager.ProbeBest(false, null);
                    if (IsCancelled) return;
                    IpPool.SaveFrom(best);
                    if (onDone != null) { try { onDone(best); } catch { } }
                }
                catch (Exception ex) { Util.Log("hosts 刷新失败：" + ex.Message); }
            });
        }

        public void Cancel()
        {
            Interlocked.Exchange(ref _cancelled, 1);
        }

        /// <summary>重新开启 hosts 优选时清除取消标记（Cancel 之后可再次使用）。</summary>
        public void Reset()
        {
            Interlocked.Exchange(ref _cancelled, 0);
        }

        public bool HealthCheck()
        {
            if (IsCancelled) return false;
            try
            {
                List<HostsManager.Entry> entries = HostsManager.ReadEntries();
                if (entries == null || entries.Count == 0) return false;
                foreach (HostsManager.Entry e in entries)
                {
                    if (e == null || string.IsNullOrEmpty(e.Ip)) continue;
                    if (IpProbeService.TcpAlive(e.Ip, 443, 1500)) return true;
                }
                return false;
            }
            catch { return false; }
        }
    }

    /// <summary>流水线入口：默认实现可替换，测试用 Fake。</summary>
    public static class HostsPipeline
    {
        static IHostsPipeline _current = DefaultHostsPipeline.Instance;

        public static IHostsPipeline Current
        {
            get { return _current; }
            set { _current = value ?? DefaultHostsPipeline.Instance; }
        }

        public static void ResetToDefault() { _current = DefaultHostsPipeline.Instance; }
    }
}
