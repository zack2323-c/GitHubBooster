using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>P3-6：网页加速状态机的落地实现（从 PageAccel 拆出，行为不变）。</summary>
        internal sealed class PageAccelWebEffects : IWebAccelEffects
        {
            readonly PageAccel _page;
            public bool SwitchOn;

            public PageAccelWebEffects(PageAccel page) { _page = page; }

            public void ClearHosts()
            {
                try { _page._main.CancelHostsPipeline(); } catch { }
                try { _page._main.SetAutoHosts(false, delegate { try { _page._main.RefreshIpPage(); } catch { } }); } catch { }
            }

            public void ApplyHosts()
            {
                try
                {
                    _page._main.SetAutoHosts(true, delegate
                    {
                        try
                        {
                            _page._main.RefreshIpPage();
                            if (HostsManager.IsApplied())
                                _page._main.Toast("IP 直连：hosts 已写入（系统代理已关闭）");
                            else
                                _page._main.Toast("IP 直连：hosts 未写入，请到「IP 优选」页查看原因");
                        }
                        catch { }
                    }, true);
                }
                catch { }
            }

            public void EnsureProxy()
            {
                if (!SwitchOn) return;
                try
                {
                    if (_page._main.Proxy != null && _page._main.Proxy.Running) return;
                    if (_page._sw != null) _page._sw.On = true;
                    _page.ToggleProxy(true, true);
                }
                catch { }
            }

            public void StopProxy()
            {
                // IP 直连时本地代理进程继续运行（不再接管浏览器），与改造前一致
            }

            public void SetSystemProxyOn()
            {
                try
                {
                    int port = (_page._main.Proxy != null && _page._main.Proxy.Running) ? _page._main.Proxy.Port : _page._main.Settings.ProxyPort;
                    SystemProxyService.Set(true, port);
                    _page._main.Settings.SetSystemProxy = true;
                    SettingsService.Save(_page._main.Settings);
                }
                catch { }
            }

            public void SetSystemProxyOff()
            {
                try
                {
                    SystemProxyService.Set(false, AppSettings.DefaultProxyPort);
                    _page._main.Settings.SetSystemProxy = false;
                    SettingsService.Save(_page._main.Settings);
                }
                catch { }
            }

            /// <summary>
            /// 空实现：环境变量由开关旁边的「全局环境变量」开关单独负责
            /// （`_swEnv.Changed → ToggleEnvProxy`），状态机不再重复写一遍，避免两处互相覆盖。
            /// </summary>
            public void EnvOn() { }
            /// <summary>空实现：原因同 EnvOn（由 ToggleEnvProxy 负责）。</summary>
            public void EnvOff() { }
            public void SaveSettings() { try { SettingsService.Save(_page._main.Settings); } catch { } }
        }
}
