using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace GhBooster.Tests
{
    /// <summary>
    /// P4：本地假镜像服务器——用 TcpListener 手写 HTTP/1.1，支持按请求编程响应。
    /// 不用 HttpListener：非管理员有 URL ACL 的坑，且需要故意返回畸形响应时它反而挡着。
    /// </summary>
    public sealed class FakeMirrorServer : IDisposable
    {
        public sealed class Resp
        {
            public int Status = 200;
            public string ContentRange;    // 例 "bytes 0-0/1000"
            public string AcceptRanges;    // 例 "bytes" / "none"
            public byte[] Body = new byte[0];
            public int WriteBytes = -1;    // -1=全写；否则只写这么多（模拟截断）
            public int DelayMs = 0;        // 写响应前先等这么久（模拟挂死/慢端点）
        }

        readonly TcpListener _listener;
        readonly Thread _thread;
        volatile bool _running = true;

        public readonly int Port;
        public Func<string, Resp> Handler;
        /// <summary>收到的请求数（采样/分片测试用）。</summary>
        public int Requests;

        public FakeMirrorServer(Func<string, Resp> handler)
        {
            Handler = handler;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _thread = new Thread(AcceptLoop);
            _thread.IsBackground = true;
            _thread.Start();
        }

        public string BaseUrl { get { return "http://127.0.0.1:" + Port; } }

        void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient c = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate (object o) { Serve((TcpClient)o); }, c);
                }
                catch { break; }
            }
        }

        void Serve(TcpClient c)
        {
            try
            {
                using (c)
                using (NetworkStream ns = c.GetStream())
                {
                    c.ReceiveTimeout = 3000;
                    string head = ReadHead(ns);
                    if (head == null) return;
                    Interlocked.Increment(ref Requests);
                    string first = head;   // 传完整请求头（含 Range），便于按范围返回片段
                    Resp r = Handler != null ? Handler(first) : new Resp();
                    if (r == null) return;
                    if (r.DelayMs > 0) Thread.Sleep(r.DelayMs);

                    string reason = r.Status == 206 ? "Partial Content"
                                  : r.Status == 429 ? "Too Many Requests"
                                  : r.Status == 404 ? "Not Found"
                                  : r.Status == 403 ? "Forbidden"
                                  : "OK";
                    StringBuilder sb = new StringBuilder();
                    sb.Append("HTTP/1.1 " + r.Status + " " + reason + "\r\n");
                    if (r.ContentRange != null) sb.Append("Content-Range: " + r.ContentRange + "\r\n");
                    if (r.AcceptRanges != null) sb.Append("Accept-Ranges: " + r.AcceptRanges + "\r\n");
                    sb.Append("Content-Length: " + r.Body.Length + "\r\n");
                    sb.Append("Connection: close\r\n\r\n");
                    byte[] h = Encoding.ASCII.GetBytes(sb.ToString());
                    ns.Write(h, 0, h.Length);

                    int n = r.WriteBytes < 0 ? r.Body.Length : Math.Min(r.WriteBytes, r.Body.Length);
                    if (n > 0) ns.Write(r.Body, 0, n);
                    ns.Flush();
                }
            }
            catch { }
        }

        static string ReadHead(NetworkStream ns)
        {
            byte[] buf = new byte[8192];
            int total = 0;
            while (total < buf.Length)
            {
                int n = ns.Read(buf, total, buf.Length - total);
                if (n <= 0) return total > 0 ? Encoding.ASCII.GetString(buf, 0, total) : null;
                total += n;
                string s = Encoding.ASCII.GetString(buf, 0, total);
                if (s.Contains("\r\n\r\n")) return s;
            }
            return Encoding.ASCII.GetString(buf, 0, total);
        }

        public void Dispose()
        {
            _running = false;
            try { _listener.Stop(); } catch { }
        }
    }
}
