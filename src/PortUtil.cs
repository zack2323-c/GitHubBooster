using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace GhBooster
{
    /// <summary>查端口被哪个进程占用；必要时清理"自己"留下的残留进程</summary>
    public static class PortUtil
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MIB_TCPROW_OWNER_PID
        {
            public uint state;
            public uint localAddr;
            public uint localPort;
            public uint remoteAddr;
            public uint remotePort;
            public uint owningPid;
        }

        [DllImport("iphlpapi.dll", SetLastError = true)]
        static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int dwOutBufLen, bool sort,
                                               int ipVersion, int tblClass, uint reserved);

        /// <summary>返回监听指定端口的进程 PID，找不到返回 -1</summary>
        public static int GetListenerPid(int port)
        {
            int size = 0;
            const int AF_INET = 2;
            const int TCP_TABLE_OWNER_PID_LISTENER = 3;
            try
            {
                GetExtendedTcpTable(IntPtr.Zero, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
                if (size <= 0) return -1;
                IntPtr buf = Marshal.AllocHGlobal(size);
                try
                {
                    if (GetExtendedTcpTable(buf, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0) != 0)
                        return -1;
                    int count = Marshal.ReadInt32(buf);
                    int rowSize = Marshal.SizeOf(typeof(MIB_TCPROW_OWNER_PID));
                    IntPtr rowPtr = (IntPtr)((long)buf + 4);
                    for (int i = 0; i < count; i++)
                    {
                        MIB_TCPROW_OWNER_PID row =
                            (MIB_TCPROW_OWNER_PID)Marshal.PtrToStructure(rowPtr, typeof(MIB_TCPROW_OWNER_PID));
                        int p = (int)(((row.localPort & 0xFF) << 8) | ((row.localPort >> 8) & 0xFF));
                        if (p == port) return (int)row.owningPid;
                        rowPtr = (IntPtr)((long)rowPtr + rowSize);
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch (Exception ex) { Util.Log("查询端口占用失败: " + ex.Message); }
            return -1;
        }

        static bool IsOurOwn(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return false;
            string n = processName.ToLowerInvariant();
            return n == "github加速器" || n == "githubbooster" || n == "ghbproxy" || n == "githubbooster.exe";
        }

        /// <summary>
        /// 尝试释放属于"本软件自己"的端口占用（残留的旧实例）。
        /// 绝不碰别的程序占的端口。返回是否释放成功。
        /// </summary>
        public static bool TryReleaseOwnPort(int port)
        {
            int pid = GetListenerPid(port);
            if (pid <= 0) { Util.Log("端口 {0} 未查到占用进程", port); return false; }
            int self = Process.GetCurrentProcess().Id;
            if (pid == self) return false;   // 自己正占着，不能动

            string name;
            try { name = Process.GetProcessById(pid).ProcessName; }
            catch { return false; }

            Util.Log("端口 {0} 被 pid={1} 进程名={2} 占用", port, pid, name);
            if (!IsOurOwn(name)) return false;   // 别的程序：不碰

            Util.Log("端口 {0} 被本程序的旧进程占用（{1}, pid={2}），自动结束它", port, name, pid);
            try
            {
                Process p = Process.GetProcessById(pid);
                p.Kill();
                if (!p.WaitForExit(3000))
                {
                    Util.Log("结束进程超时：pid=" + pid);
                    return false;
                }
            }
            catch (Exception ex)
            {
                Util.Log("结束旧进程失败: " + ex.Message);
                return false;
            }

            // 等系统回收端口
            for (int i = 0; i < 20; i++)
            {
                System.Threading.Thread.Sleep(100);
                if (!CanBind(port)) continue;
                return true;
            }
            return false;
        }

        static bool CanBind(int port)
        {
            try
            {
                TcpListener l = new TcpListener(IPAddress.Loopback, port);
                l.Start();
                l.Stop();
                return true;
            }
            catch { return false; }
        }

        public static string DescribeOwner(int port)
        {
            int pid = GetListenerPid(port);
            if (pid <= 0) return "";
            try
            {
                Process p = Process.GetProcessById(pid);
                return p.ProcessName + " (PID " + pid + ")";
            }
            catch { return "PID " + pid; }
        }
    }
}
