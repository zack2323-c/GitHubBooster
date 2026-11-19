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

            if (args.Length >= 2 && args[0] == "--shot")
            {
                try
                {
                    MainForm f = new MainForm();
                    f.Settings.WatchClipboard = false;
                    if (args.Length >= 3)
                    {
                        int pg;
                        if (int.TryParse(args[2], out pg)) f.NavigateTo(pg);
                    }
                    f.Show();
                    Application.DoEvents();
                    if (args.Length >= 5 && args[4] == "envcheck")
                    {
                        f.ShowEnvIssues(EnvCheck.Run());
                        Application.DoEvents();
                    }
                    if (args.Length >= 5 && args[4] == "browser")
                    {
                        bool okFolder = Util.OpenFolder(Util.DataDir);
                        bool okFile = Util.OpenFile(Util.LogFile);
                        bool admin = Util.IsAdmin();
                        Util.Log("打开测试：admin=" + admin + " folder=" + okFolder + " file=" + okFile);
                        f.Close();
                        return;
                    }
                    if (args.Length >= 4 && args[3].StartsWith("http"))
                    {
                        f.NavigateTo(0);
                        f.AutoDownload(args[3]);
                        for (int i = 0; i < 30; i++)
                        {
                            Application.DoEvents();
                            Thread.Sleep(300);
                        }
                    }
                    else
                    {
                        Thread.Sleep(900);
                        Application.DoEvents();
                    }
                    using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                        bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                    Util.Log("截图已保存 " + args[1]);
                }
                catch (Exception ex) { Util.Log("截图失败: " + ex); }
                return;
            }

            // ---- 正常启动：单实例 ----
            // 提权重启时带 --restart：旧进程可能还没退完，
            // 这时不能把它当"已有实例"去唤醒（那样新进程会自己退出，看起来像没反应），
            // 而是等它释放 Mutex 再接管。
            bool restartMode = false;
            foreach (string a in args) if (a == "--restart") { restartMode = true; break; }

            Mutex mutex = null;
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
                    // 已经有实例在跑：把它的窗口叫出来，而不是干瞪眼弹个提示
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

            Util.Log("===== 启动 =====");
            Application.Run(new MainForm());
            GC.KeepAlive(mutex);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();
    }
}
