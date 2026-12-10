using System;
using System.Collections.Generic;

namespace GhBooster
{
    /// <summary>网页加速的三个状态（P3 状态机）。</summary>
    public enum WebAccelState
    {
        Off,          // 未开启加速
        HostsDirect,  // IP 直连（hosts 优选）
        SystemProxy   // 系统代理（本地代理接管）
    }

    /// <summary>六种输入：用户开关/选择加速方式，以及代理生命周期事件。</summary>
    public enum WebAccelInput
    {
        SwitchOn,          // 用户打开加速开关
        SwitchOff,         // 用户关闭加速开关
        SelectIpDirect,    // 用户选择「IP 直连」
        SelectSystemProxy, // 用户选择「系统代理」
        ProxyConfirmed,    // 代理已确认启动（内部事件）
        ProxyExited        // 代理进程退出/启动失败（内部事件）
    }

    /// <summary>状态转移要执行的效果（由 IWebAccelEffects 落地）。</summary>
    public enum WebAccelEffect
    {
        ClearHosts,        // 清除 hosts 托管块
        ApplyHosts,        // 应用 hosts 优选
        EnsureProxy,       // 启动本地代理
        StopProxy,         // 停止本地代理
        SetSystemProxyOn,  // 设置 Windows 系统代理
        SetSystemProxyOff, // 关闭 Windows 系统代理
        EnvOn,             // 写 HTTP(S)_PROXY 环境变量
        EnvOff,            // 清环境变量
        SaveSettings       // 持久化设置
    }

    public sealed class WebAccelResult
    {
        public WebAccelState State;
        public bool Allowed = true;
        public string Reason = "";
        public List<WebAccelEffect> Effects = new List<WebAccelEffect>();
    }

    /// <summary>
    /// P3：纯函数状态转移（3 状态 × 6 输入）。
    /// 非法组合返回 Allowed=false + Reason，由 UI 弹提示，不再在转移里弹框。
    /// </summary>
    public static class WebAccelTransition
    {
        public static WebAccelResult Transition(WebAccelState state, WebAccelInput input)
        {
            WebAccelResult r = new WebAccelResult();
            r.State = state;

            switch (input)
            {
                case WebAccelInput.SwitchOn:
                    // 从 Off 打开：默认走 IP 直连（清单/产品的默认口径）
                    if (state == WebAccelState.Off)
                    {
                        r.State = WebAccelState.HostsDirect;
                        r.Effects.Add(WebAccelEffect.ApplyHosts);
                        r.Effects.Add(WebAccelEffect.SaveSettings);
                    }
                    break;

                case WebAccelInput.SwitchOff:
                    if (state != WebAccelState.Off)
                    {
                        r.State = WebAccelState.Off;
                        if (state == WebAccelState.HostsDirect)
                        {
                            r.Effects.Add(WebAccelEffect.ClearHosts);
                        }
                        else
                        {
                            r.Effects.Add(WebAccelEffect.StopProxy);
                            r.Effects.Add(WebAccelEffect.SetSystemProxyOff);
                            r.Effects.Add(WebAccelEffect.EnvOff);
                        }
                        r.Effects.Add(WebAccelEffect.SaveSettings);
                    }
                    break;

                case WebAccelInput.SelectIpDirect:
                    if (state == WebAccelState.Off)
                    {
                        // 未开加速：只记录偏好，不产生副作用
                        r.Effects.Add(WebAccelEffect.SaveSettings);
                    }
                    else if (state == WebAccelState.SystemProxy)
                    {
                        r.State = WebAccelState.HostsDirect;
                        r.Effects.Add(WebAccelEffect.StopProxy);
                        r.Effects.Add(WebAccelEffect.SetSystemProxyOff);
                        r.Effects.Add(WebAccelEffect.EnvOff);
                        r.Effects.Add(WebAccelEffect.ApplyHosts);
                        r.Effects.Add(WebAccelEffect.SaveSettings);
                    }
                    break;

                case WebAccelInput.SelectSystemProxy:
                    if (state == WebAccelState.Off)
                    {
                        r.Effects.Add(WebAccelEffect.SaveSettings);
                    }
                    else if (state == WebAccelState.HostsDirect)
                    {
                        r.State = WebAccelState.SystemProxy;
                        r.Effects.Add(WebAccelEffect.ClearHosts);
                        r.Effects.Add(WebAccelEffect.EnsureProxy);
                        r.Effects.Add(WebAccelEffect.SetSystemProxyOn);
                        r.Effects.Add(WebAccelEffect.EnvOn);
                        r.Effects.Add(WebAccelEffect.SaveSettings);
                    }
                    break;

                case WebAccelInput.ProxyConfirmed:
                    if (state == WebAccelState.SystemProxy)
                    {
                        r.Effects.Add(WebAccelEffect.SetSystemProxyOn);
                    }
                    else
                    {
                        r.Allowed = false;
                        r.Reason = "当前不是系统代理模式，代理确认事件被忽略";
                    }
                    break;

                case WebAccelInput.ProxyExited:
                    if (state == WebAccelState.SystemProxy)
                    {
                        r.State = WebAccelState.Off;
                        r.Effects.Add(WebAccelEffect.SetSystemProxyOff);
                        r.Effects.Add(WebAccelEffect.EnvOff);
                        r.Effects.Add(WebAccelEffect.SaveSettings);
                    }
                    break;
            }

            return r;
        }
    }

    /// <summary>状态转移效果的落地接口：默认实现操作真实代理/hosts/设置，测试用 Fake 记录调用。</summary>
    public interface IWebAccelEffects
    {
        void ClearHosts();
        void ApplyHosts();
        void EnsureProxy();
        void StopProxy();
        void SetSystemProxyOn();
        void SetSystemProxyOff();
        void EnvOn();
        void EnvOff();
        void SaveSettings();
    }

    /// <summary>按转移结果依次执行效果（顺序稳定，便于测试断言）。</summary>
    public static class WebAccelEngine
    {
        public static void Dispatch(WebAccelResult r, IWebAccelEffects fx)
        {
            if (r == null || fx == null) return;
            if (!r.Allowed) return;
            foreach (WebAccelEffect e in r.Effects)
            {
                switch (e)
                {
                    case WebAccelEffect.ClearHosts: fx.ClearHosts(); break;
                    case WebAccelEffect.ApplyHosts: fx.ApplyHosts(); break;
                    case WebAccelEffect.EnsureProxy: fx.EnsureProxy(); break;
                    case WebAccelEffect.StopProxy: fx.StopProxy(); break;
                    case WebAccelEffect.SetSystemProxyOn: fx.SetSystemProxyOn(); break;
                    case WebAccelEffect.SetSystemProxyOff: fx.SetSystemProxyOff(); break;
                    case WebAccelEffect.EnvOn: fx.EnvOn(); break;
                    case WebAccelEffect.EnvOff: fx.EnvOff(); break;
                    case WebAccelEffect.SaveSettings: fx.SaveSettings(); break;
                }
            }
        }
    }

    /// <summary>默认效果实现：委托现有 UI/代理/hosts 逻辑（保持旧行为；P3 后续把调用点接过来）。</summary>
    // 复核结论：当前生产未实例化本类（页面侧用 PageAccel.PageAccelWebEffects）。
    // 保留原因：状态机在无 UI 场景（测试/命令行）需要默认落地实现；若确认不再需要可整类删除。
    public sealed class DefaultWebAccelEffects : IWebAccelEffects
    {
        public static readonly DefaultWebAccelEffects Instance = new DefaultWebAccelEffects();

        public void ClearHosts()
        {
            try { string msg; HostsManager.Remove(out msg); } catch { }
        }
        public void ApplyHosts()
        {
            try { if (MainForm.Instance != null) MainForm.Instance.SetAutoHosts(true); } catch { }
        }
        public void EnsureProxy()
        {
            // P3-01：代理启动逻辑目前仍在 PageAccel.ToggleProxy（涉及确认框），
            // 接入状态机时在这里调用统一的代理启动入口；在此之前保持无副作用。
        }
        public void StopProxy()
        {
            try { if (MainForm.Instance != null) MainForm.Instance.ProxyShutdown(); } catch { }
        }
        public void SetSystemProxyOn()
        {
            try { if (MainForm.Instance != null) SystemProxyService.Set(true, MainForm.CurrentSettings.ProxyPort); } catch { }
        }
        public void SetSystemProxyOff()
        {
            try { SystemProxyService.Set(false, AppSettings.DefaultProxyPort); } catch { }
        }
        public void EnvOn()
        {
            try { if (MainForm.Instance != null) EnvProxyService.Enable(MainForm.CurrentSettings.ProxyPort); } catch { }
        }
        public void EnvOff()
        {
            try { EnvProxyService.Disable(); } catch { }
        }
        public void SaveSettings()
        {
            try { if (MainForm.CurrentSettings != null) SettingsService.Save(MainForm.CurrentSettings); } catch { }
        }
    }
}
