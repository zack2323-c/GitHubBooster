using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace GhBooster
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { SetProcessDPIAware(); }
            catch { }
            if (!Util.TestGuard()) { Environment.Exit(2); }   // P0：测试环境守卫（DataDir 必须在临时目录）

            // 先定 UI 缩放，再创建任何控件。
            // 不看 Form.DeviceDpi（这台机器上它报 96，实际 GDI 是 144），
            // 直接问屏幕 DC，拿到真实的 DPI。
            float scale = 1f;
            try
            {
                uint sysDpi = GetDpiForSystem();
                if (sysDpi >= 72 && sysDpi <= 480) scale = sysDpi / 96f;
            }
            catch
            {
                // Win7/8 没有 GetDpiForSystem，退回 GDI 的 LOGPIXELSX。
                try
                {
                    IntPtr dc = GetDC(IntPtr.Zero);
                    if (dc != IntPtr.Zero)
                    {
                        int dpi = GetDeviceCaps(dc, 88);
                        ReleaseDC(IntPtr.Zero, dc);
                        if (dpi >= 72 && dpi <= 480) scale = dpi / 96f;
                    }
                }
                catch { }
            }
            string envScale = Environment.GetEnvironmentVariable("GHB_UI_SCALE");
            float tmp;
            if (!string.IsNullOrEmpty(envScale) && float.TryParse(envScale, out tmp)) scale = tmp;
            foreach (string a in args)
            {
                if (a.StartsWith("--scale="))
                {
                    if (float.TryParse(a.Substring(8), out tmp)) scale = tmp;
                }
            }
            if (scale < 0.8f) scale = 0.8f;
            if (scale > 3f) scale = 3f;
            Theme.UiScale = scale;

            // ---- 基准测试模式：--proxy <port> 只启动本地代理（headless），不开 GUI ----
            // 供测试记录\工具\ab_proxy_bench.ps1 之类的 A/B 脚本使用
            for (int ai = 0; ai < args.Length - 1; ai++)
            {
                if (args[ai] == "--proxy")
                {
                    int benchPort;
                    if (int.TryParse(args[ai + 1], out benchPort))
                    {
                        try
                        {
                            ProxyServer ps = new ProxyServer(benchPort);
                            ps.Start();
                            System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);
                        }
                        catch (Exception ex) { Util.Log("基准模式启动失败: " + ex.Message); }
                        return;
                    }
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e)
            {
                Util.Log("UI 异常: " + e.Exception);
                MessageBox.Show(e.Exception.Message, "出错了", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e)
            {
                Util.Log("未处理异常: " + e.ExceptionObject);
            };

            // ---- 开发用截图模式（不参与单实例限制）----
            if (args.Length >= 2 && args[0] == "--shots")
            {
                ShotAll(args[1]);
                return;
            }
            if (args.Length >= 2 && args[0] == "--shot")
            {
                ShotOne(args[1], args.Length >= 3 ? args[2] : "0");
                return;
            }
            if (args.Length >= 2 && args[0] == "--mirror-shot")
            {
                try
                {
                    using (MirrorDialog d = new MirrorDialog(null))
                    {
                        d.Show();
                        Application.DoEvents();
                        Thread.Sleep(600);
                        Application.DoEvents();
                        using (Bitmap bmp = new Bitmap(d.Width, d.Height))
                        {
                            d.DrawToBitmap(bmp, new Rectangle(0, 0, d.Width, d.Height));
                            bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    Util.Log("镜像对话框截图已保存");
                }
                catch (Exception ex) { Util.Log("截图失败: " + ex); }
                return;
            }

            // ---- 正常启动：单实例 ----
            bool restartMode = false;
            foreach (string a in args) if (a == "--restart") { restartMode = true; break; }

            Mutex mutex = null;
            if (!Util.TestMode)   // P0：测试模式跳过单实例限制
            {
            if (restartMode)
            {
                Util.Log("以管理员重启模式，等待旧实例退出…");
                for (int i = 0; i < 50 && mutex == null; i++)
                {
                    bool created;
                    Mutex m = new Mutex(true, "GitHubBooster_SingleInstance_v1", out created);
                    if (created) { mutex = m; break; }
                    m.Dispose();
                    Thread.Sleep(150);
                }
                if (mutex == null)
                {
                    MessageBox.Show("旧实例没有在预期时间内退出，请手动关闭后重试。", "提示",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            else
            {
                bool createdNew;
                mutex = new Mutex(true, "GitHubBooster_SingleInstance_v1", out createdNew);
                if (!createdNew)
                {
                    IntPtr h = FindWindow(null, "GitHub 加速器");
                    if (h != IntPtr.Zero)
                    {
                        PostMessage(h, MainForm.WM_BOOSTER_RESTORE, IntPtr.Zero, IntPtr.Zero);
                    }
                    else
                    {
                        MessageBox.Show("GitHub 加速器已经在后台运行。\n请在任务栏右下角的托盘区域找到蓝色图标，单击即可打开。",
                            "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return;
                }
            }
            }

            Util.Log("===== 启动 =====");
            Application.Run(new MainForm());
            GC.KeepAlive(mutex);
        }

        static MainForm MakeShotForm(int page)
        {
            MainForm f = new MainForm();
            f.Settings.WatchClipboard = false;
            f.Show();
            Application.DoEvents();
            f.NavigateTo(page);
            Application.DoEvents();
            Thread.Sleep(700);
            Application.DoEvents();
            return f;
        }

        static void ShotOne(string path, string pageText)
        {
            try
            {
                int page = 0;
                int.TryParse(pageText, out page);
                using (MainForm f = MakeShotForm(page))
                {
                    using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                Util.Log("截图已保存 " + path);
            }
            catch (Exception ex) { Util.Log("截图失败: " + ex); }
            Application.Exit();
            Environment.Exit(0);
        }

        static void ShotAll(string dir)
        {
            try
            {
                System.IO.Directory.CreateDirectory(dir);
                string[] names = { "download", "clone", "accel", "settings", "ip", "about" };
                for (int i = 0; i < names.Length; i++)
                {
                    using (MainForm f = MakeShotForm(i))
                    {
                        using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                            bmp.Save(System.IO.Path.Combine(dir, (i + 1) + "-" + names[i] + ".png"),
                                System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    Application.DoEvents();
                }
                Util.Log("全部页面截图已保存 " + dir);
            }
            catch (Exception ex) { Util.Log("批量截图失败: " + ex); }
            Application.Exit();
            Environment.Exit(0);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern uint GetDpiForSystem();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        static extern int GetDeviceCaps(IntPtr hDC, int index);
    }
}
