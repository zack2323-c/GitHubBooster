using System;
using System.IO;

namespace GhBooster.Tests
{
    /// <summary>
    /// P0 冒烟测试（轻量 runner，不依赖 xUnit；本环境没有 .NET SDK）。
    /// 用法：P0.Tests.exe &lt;ProgramData 测试目录&gt; &lt;Temp 测试目录&gt;（两个目录需由外部预先创建）
    /// 编译：csc /out:..\out\P0.Tests.exe ..\..\src\Core\Util.cs ..\..\src\Core\LogSink.cs P0.Tests.cs
    /// </summary>
    static class P0Tests
    {
        static int _fail;

        static void Check(string name, bool ok)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
            if (!ok) _fail++;
        }

        // ---------- P0 复核修复：启动副作用必须在 TestMode 下短路（源码级断言） ----------
        static void SourceGuardTest()
        {
            string srcDir = Environment.GetEnvironmentVariable("GHB_SRC_DIR");
            if (string.IsNullOrEmpty(srcDir))
            {
                Check("P0：GHB_SRC_DIR 未设置（跳过源码断言）", true);
                return;
            }
            string path = Path.Combine(srcDir, "UI", "AppLifecycleHost.cs");
            if (!File.Exists(path))
            {
                Check("P0：AppLifecycleHost.cs 可读", false);
                return;
            }
            string text = File.ReadAllText(path);
            int idx = text.IndexOf("public void ApplyAutoStart(bool on)");
            bool guarded = idx >= 0 && text.IndexOf("if (Util.TestMode) return;", idx) >= 0 &&
                           text.IndexOf("if (Util.TestMode) return;", idx) - idx < 200;
            Check("P0：ApplyAutoStart 含 TestMode 守卫", guarded);
        }

        static int Main(string[] args)
        {
            try { return Run(args); }
            catch (Exception ex) { Console.WriteLine("EXCEPTION: " + ex.GetType().Name + ": " + ex.Message); return 2; }
        }

        static int Run(string[] args)
        {
            // 两个路径都由外部脚本预创建，测试程序本身不创建目录（避免沙箱环境差异）
            string outside = args.Length > 0 ? args[0] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ghb_p0_out");
            string tempDir = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "ghb_p0_temp");

            // 0) 清掉测试目录里的历史残留（上一次运行的 log.txt 会让「不写文件」误判）
            try
            {
                if (Directory.Exists(outside))
                    foreach (string f in Directory.GetFiles(outside)) File.Delete(f);
            }
            catch { }

            // 1) GHB_DATA_DIR 覆盖 DataDir（非 Temp 目录）
            Environment.SetEnvironmentVariable("GHB_DATA_DIR", outside);
            Check("GHB_DATA_DIR 覆盖 DataDir", Util.DataDir == outside);
            Check("数据目录保持存在", Directory.Exists(outside));

            // 2) ILogSink 内存实现：能断言错误被记录，且不落盘
            MemoryLogSink mem = new MemoryLogSink();
            Util.SetLogSink(mem);
            Util.Log("测试消息 {0}", 42);
            string[] lines = mem.Snapshot();
            Check("内存日志有记录", lines.Length == 1 && lines[0].Contains("测试消息 42"));
            Check("内存日志不写文件", !File.Exists(Path.Combine(outside, "log.txt")));
            Util.SetLogSink(null);

            // 3) TestMode + 非 Temp DataDir -> TestGuard 拒绝
            Environment.SetEnvironmentVariable("GHB_TEST_MODE", "1");
            Check("TestMode 生效", Util.TestMode);
            Check("TestGuard 非临时目录拒绝", !Util.TestGuard());

            // 4) TestMode + Temp DataDir -> TestGuard 通过
            Environment.SetEnvironmentVariable("GHB_DATA_DIR", tempDir);
            Check("TestGuard 临时目录通过", Util.TestGuard());

            Environment.SetEnvironmentVariable("GHB_DATA_DIR", null);
            Environment.SetEnvironmentVariable("GHB_TEST_MODE", null);

            SourceGuardTest();
            Console.WriteLine(_fail == 0 ? "ALL PASS" : (_fail + " FAILED"));
            return _fail == 0 ? 0 : 1;
        }
    }
}
