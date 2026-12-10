using System;
using System.Net.Http;

namespace GhBooster
{
    /// <summary>
    /// P2 接缝：HTTP 传输。默认实现直接复用 HttpEngine 的全局 HttpClient，
    /// 行为与改动前一致；测试可注入假传输（预设响应、超时、连接重置）。
    /// </summary>
    public interface IHttpTransport
    {
        HttpClient GetClient();
        void Reset();
    }

    /// <summary>默认实现：委托给 HttpEngine（保持原行为）。</summary>
    public sealed class DefaultHttpTransport : IHttpTransport
    {
        public static readonly DefaultHttpTransport Instance = new DefaultHttpTransport();
        public HttpClient GetClient() { return HttpEngine.Client; }
        public void Reset() { HttpEngine.Reset(); }
    }

    /// <summary>传输入口：默认 HttpEngine，测试可替换。</summary>
    public static class HttpTransport
    {
        static IHttpTransport _current = DefaultHttpTransport.Instance;

        public static IHttpTransport Current
        {
            get { return _current; }
            set { _current = value ?? DefaultHttpTransport.Instance; }
        }

        public static HttpClient Client { get { return _current.GetClient(); } }
        public static void Reset() { _current.Reset(); }

        /// <summary>测试用：恢复默认传输。</summary>
        public static void ResetToDefault() { _current = DefaultHttpTransport.Instance; }
    }
}
