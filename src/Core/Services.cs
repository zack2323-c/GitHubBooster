using System;
using System.Collections.Generic;
using System.Net.Security;
using System.Threading;
using System.Threading.Tasks;

namespace GhBooster
{
    /// <summary>
    /// P2 接缝：设置存储。默认实现委托 SettingsStore（读写 data\settings.json），
    /// 测试可注入内存实现（两份设置互不串扰，不落盘）。
    /// </summary>
    public interface ISettingsStore
    {
        AppSettings Load();
        void Save(AppSettings s);
    }

    public sealed class DefaultSettingsStore : ISettingsStore
    {
        public static readonly DefaultSettingsStore Instance = new DefaultSettingsStore();
        public AppSettings Load() { return SettingsStore.Load(); }
        public void Save(AppSettings s) { SettingsStore.Save(s); }
    }

    public static class SettingsService
    {
        static ISettingsStore _current = DefaultSettingsStore.Instance;

        public static ISettingsStore Current
        {
            get { return _current; }
            set { _current = value ?? DefaultSettingsStore.Instance; }
        }

        public static AppSettings Load() { return _current.Load(); }
        public static void Save(AppSettings s) { _current.Save(s); }
        public static void ResetToDefault() { _current = DefaultSettingsStore.Instance; }
    }

    /// <summary>
    /// P2 接缝：IP 探测。默认实现委托 IpProbe（TCP/TLS 实测），
    /// 测试可注入预设结果（优选可预测、TLS 失败可模拟）。
    /// </summary>
    public interface IIpProbe
    {
        bool TcpAlive(string ip, int port, int timeoutMs);
        Task<SslStream> TlsHandshakeAsync(string ip, string host, int timeoutMs, CancellationToken ct = default(CancellationToken));
    }

    public sealed class DefaultIpProbe : IIpProbe
    {
        public static readonly DefaultIpProbe Instance = new DefaultIpProbe();
        public bool TcpAlive(string ip, int port, int timeoutMs) { return IpProbe.TcpAlive(ip, port, timeoutMs); }
        public Task<SslStream> TlsHandshakeAsync(string ip, string host, int timeoutMs, CancellationToken ct = default(CancellationToken))
        {
            return IpProbe.TlsHandshakeAsync(ip, host, timeoutMs, ct);
        }
    }

    public static class IpProbeService
    {
        static IIpProbe _current = DefaultIpProbe.Instance;

        public static IIpProbe Current
        {
            get { return _current; }
            set { _current = value ?? DefaultIpProbe.Instance; }
        }

        public static bool TcpAlive(string ip, int port, int timeoutMs) { return _current.TcpAlive(ip, port, timeoutMs); }
        public static Task<SslStream> TlsHandshakeAsync(string ip, string host, int timeoutMs, CancellationToken ct = default(CancellationToken))
        {
            return _current.TlsHandshakeAsync(ip, host, timeoutMs, ct);
        }
        public static void ResetToDefault() { _current = DefaultIpProbe.Instance; }
    }
}

namespace GhBooster
{
    /// <summary>P2 接缝：hosts 存储。默认委托 HostsFile（真实 hosts），测试可注入内存 hosts。</summary>
    public interface IHostsStore
    {
        string Path { get; }
        bool IsApplied();
        bool WriteAtomic(System.Collections.Generic.IList<string> lines, out string message);
    }

    public sealed class DefaultHostsStore : IHostsStore
    {
        public static readonly DefaultHostsStore Instance = new DefaultHostsStore();
        public string Path { get { return HostsFile.Path; } }
        public bool IsApplied() { return HostsFile.IsApplied(); }
        public bool WriteAtomic(System.Collections.Generic.IList<string> lines, out string message)
        {
            return HostsFile.WriteAtomic(lines, out message);
        }
    }

    public static class HostsService
    {
        static IHostsStore _current = DefaultHostsStore.Instance;
        public static IHostsStore Current { get { return _current; } set { _current = value ?? DefaultHostsStore.Instance; } }
        public static bool IsApplied() { return _current.IsApplied(); }
        public static bool WriteAtomic(System.Collections.Generic.IList<string> lines, out string message) { return _current.WriteAtomic(lines, out message); }
        public static void ResetToDefault() { _current = DefaultHostsStore.Instance; }
    }

    /// <summary>P2 接缝：提权与 DNS 刷写。默认委托 Util.IsAdmin / DnsRepair.FlushDns。</summary>
    public interface IElevation
    {
        bool IsAdmin();
        void FlushDns();
    }

    public sealed class DefaultElevation : IElevation
    {
        public static readonly DefaultElevation Instance = new DefaultElevation();
        public bool IsAdmin() { return Util.IsAdmin(); }
        public void FlushDns() { DnsRepair.FlushDns(); }
    }

    public static class ElevationService
    {
        static IElevation _current = DefaultElevation.Instance;
        public static IElevation Current { get { return _current; } set { _current = value ?? DefaultElevation.Instance; } }
        public static bool IsAdmin() { return _current.IsAdmin(); }
        public static void FlushDns() { _current.FlushDns(); }
        public static void ResetToDefault() { _current = DefaultElevation.Instance; }
    }

    /// <summary>P2 接缝：系统代理。默认委托 MainForm.SetSystemProxy（真实注册表），测试可注入假实现。</summary>
    public interface ISystemProxy
    {
        void Set(bool on, int port);
    }

    public sealed class DefaultSystemProxy : ISystemProxy
    {
        public static readonly DefaultSystemProxy Instance = new DefaultSystemProxy();
        public void Set(bool on, int port) { MainForm.SetSystemProxy(on, port); }
    }

    public static class SystemProxyService
    {
        static ISystemProxy _current = DefaultSystemProxy.Instance;
        public static ISystemProxy Current { get { return _current; } set { _current = value ?? DefaultSystemProxy.Instance; } }
        public static void Set(bool on, int port) { _current.Set(on, port); }
        public static void ResetToDefault() { _current = DefaultSystemProxy.Instance; }
    }

    /// <summary>P2 接缝：环境变量代理。默认委托 ProxyEnv。</summary>
    public interface IEnvProxy
    {
        bool IsEnabled { get; }
        void Enable(int port);
        void Disable();
    }

    public sealed class DefaultEnvProxy : IEnvProxy
    {
        public static readonly DefaultEnvProxy Instance = new DefaultEnvProxy();
        public bool IsEnabled { get { return ProxyEnv.IsEnabled; } }
        public void Enable(int port) { ProxyEnv.Enable(port); }
        public void Disable() { ProxyEnv.Disable(); }
    }

    public static class EnvProxyService
    {
        static IEnvProxy _current = DefaultEnvProxy.Instance;
        public static IEnvProxy Current { get { return _current; } set { _current = value ?? DefaultEnvProxy.Instance; } }
        public static bool IsEnabled { get { return _current.IsEnabled; } }
        public static void Enable(int port) { _current.Enable(port); }
        public static void Disable() { _current.Disable(); }
        public static void ResetToDefault() { _current = DefaultEnvProxy.Instance; }
    }
}
namespace GhBooster
{
    /// <summary>P2 接缝：DoH 解析。默认委托 IpPicker.DohAsync，测试可预设 IP 序列。</summary>
    public interface IIpResolver
    {
        System.Threading.Tasks.Task<System.Collections.Generic.List<string>> ResolveAsync(string host, System.Threading.CancellationToken ct);
    }

    public sealed class DefaultIpResolver : IIpResolver
    {
        public static readonly DefaultIpResolver Instance = new DefaultIpResolver();
        public System.Threading.Tasks.Task<System.Collections.Generic.List<string>> ResolveAsync(string host, System.Threading.CancellationToken ct)
        {
            return IpPicker.DohAsync(host, ct);
        }
    }

    public static class IpResolverService
    {
        static IIpResolver _current = DefaultIpResolver.Instance;
        public static IIpResolver Current { get { return _current; } set { _current = value ?? DefaultIpResolver.Instance; } }
        public static System.Threading.Tasks.Task<System.Collections.Generic.List<string>> ResolveAsync(string host, System.Threading.CancellationToken ct)
        {
            return _current.ResolveAsync(host, ct);
        }
        public static void ResetToDefault() { _current = DefaultIpResolver.Instance; }
    }
}