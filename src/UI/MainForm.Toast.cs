using System;
using System.Windows.Forms;

namespace GhBooster
{
    // P3-6：Toast 相关（MainForm 的 partial 文件）。
    public sealed partial class MainForm
    {
        public void Toast(string msg)
        {
            // 后台线程（写入完成、代理回调等）也会调这里。
            // 直接改控件是跨线程操作，轻则异常被吞、重则界面卡住，所以统一切回 UI 线程。
            try
            {
                if (IsHandleCreated && InvokeRequired)
                {
                    BeginInvoke(new Action(delegate
                    {
                        Action<string> hh = OnToast;
                        if (hh != null) hh(msg);
                    }));
                    Util.Log("提示: " + msg);
                    return;
                }
            }
            catch { }
            Action<string> h = OnToast;
            if (h != null) h(msg);
            Util.Log("提示: " + msg);
        }

        void ToastUi(string msg)
        {
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(new Action(delegate { Toast(msg); }));
                else Toast(msg);
            }
            catch { }
        }
    }
}
