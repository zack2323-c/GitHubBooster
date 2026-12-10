using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GhBooster
{
    // P3-6：MainForm 按职责拆成多个 partial 文件，主文件控制在 800 行以内。
    public sealed partial class MainForm
    {
        public void RestoreSwitchesInBackground()
        {
            _statusHost.RestoreSwitchesInBackground();
        }

        public void ApplySettings()
        {
            _lifeHost.ApplySettings();
        }

        public static void NotifyProxyChanged()
        {
            AppLifecycleHost.NotifyProxyChangedImpl();
        }

    }
}
