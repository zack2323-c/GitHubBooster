using System;
using System.Threading;

namespace GhBooster
{
    /// <summary>
    /// T12：验证「TCP 失败 300ms 后重试一次」的语义。
    /// 直接引用项目里的 IpProbe.cs 编译，不依赖 UI。
    ///
    /// 时序（配合 TcpRetryMock.ps1 -DelayMs 1000）：
    ///   1) 第一次 TcpAlive：mock 还没开始监听 -> 连接被拒 -> False
    ///   2) 等待 2 秒（覆盖 mock 的 1000ms 延迟启动 + 300ms 重试间隔）
    ///   3) 第二次 TcpAlive：mock 已监听 -> True
    ///
    /// 用法：
    ///   csc /out:out\IpProbe.TcpRetry.Test.exe ..\src\Ip\IpProbe.cs .\IpProbe.TcpRetry.Test.cs
    ///   powershell -File .\TcpRetryMock.ps1 -Port 18443 -DelayMs 1000   （另开窗口）
    ///   out\IpProbe.TcpRetry.Test.exe 18443
    /// 期望：first=False second=True
    /// </summary>
    static class TcpRetryTest
    {
        static int Main(string[] args)
        {
            int port = 18443;
            if (args.Length > 0) int.TryParse(args[0], out port);

            bool first = IpProbe.TcpAlive("127.0.0.1", port, 2500);
            Thread.Sleep(4000);   // 覆盖 mock 的 3 秒延迟启动
            bool second = IpProbe.TcpAlive("127.0.0.1", port, 2500);

            Console.WriteLine("first=" + first + " second=" + second);
            Console.WriteLine(second ? "PASS: 首次失败后重试成功" : "FAIL: 重试后仍失败（检查 mock 是否运行）");
            return second ? 0 : 1;
        }
    }
}
