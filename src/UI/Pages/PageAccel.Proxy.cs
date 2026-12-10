using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GhBooster
{
    public sealed partial class PageAccel
    {
        public void ToggleProxy(bool on, bool silent = false)
        {
            _webEffects.SwitchOn = on;
            try
            {
                if (on)
                {
                    bool ipDirect = _main.Settings.WebExitMode == 0;

                    // 反方向也要问：IP 优选（hosts）正开着，用户又去开系统代理，
                    // 这一步会清掉 hosts，先让用户确认，别默默把优选关了。
                    if (!ipDirect && !silent &&
                        (HostsManager.IsApplied() || _main.Settings.AutoHosts))
                    {
                        bool go = ConfirmDialog.Ask(FindForm(),
                            "切换加速方式",
                            "切换为「系统代理」会：\n" +
                            "· 清除 hosts 里的 IP 直连条目\n" +
                            "· 「自动 IP 优选」会同时关闭\n" +
                            (_main.Proxy != null && _main.Proxy.Running
                                ? "· 让浏览器改走本地代理 127.0.0.1:" + _main.Settings.ProxyPort + "\n"
                                : "· 启动本地代理，并设置 Windows 系统代理（127.0.0.1:" + _main.Settings.ProxyPort + "）\n") +
                            "\n是否继续？（取消则保持「IP 直连」不变）",
                            "切换为系统代理",
                            "取消");
                        if (!go)
                        {
                            _sw.On = false;
                            UpdateState();
                            return;
                        }
                    }

                    if (_main.Proxy == null) _main.Proxy = new ProxyServer(_main.Settings.ProxyPort);
                    _main.Proxy.Start();
                    // 【复核修复】Start() 可能顺延端口：先把实际端口写回设置，
                    // 再发 ProxyConfirmed，避免 SetSystemProxyOn 用旧端口写一次 PAC。
                    if (_main.Proxy != null) _main.Settings.ProxyPort = _main.Proxy.Port;

                    // P3：代理启动成功 → 状态机确认（仅系统代理模式下发 ProxyConfirmed，IP 直连下代理只待命）
                    if (_main.Settings.WebExitMode == 1)
                        WebAccelEngine.Dispatch(WebAccelTransition.Transition(CurrentWebState(), WebAccelInput.ProxyConfirmed), _webEffects);

                    // 开关跟随「加速方式」：
                    //   系统代理 → 代理接管浏览器，hosts 让位；
                    //   IP 直连  → 代理只启动待命，不设系统代理，hosts 负责加速。
                    if (!ipDirect)
                    {
                        if (HostsManager.IsApplied() || _main.Settings.AutoHosts)
                        {
                            _main.CancelHostsPipeline();
                            _main.SetAutoHosts(false, delegate
                            {
                                try { _main.RefreshIpPage(); } catch { }
                            });
                            if (!silent) _main.Toast("系统代理已接管，hosts 优选已停止");
                        }
                        SystemProxyService.Set(true, _main.Proxy.Port);
                        _main.Settings.SetSystemProxy = true;
                    }
                    else
                    {
                        SystemProxyService.Set(false, AppSettings.DefaultProxyPort);
                        _main.Settings.SetSystemProxy = false;
                        if (!HostsManager.IsApplied())
                            _main.SetAutoHosts(true);
                    }

                    _main.Settings.ProxyPort = _main.Proxy.Port;
                    _main.Settings.ProxyEnabled = true;
                    _main.Settings.GlobalEnv = _swEnv.On;
                    SettingsService.Save(_main.Settings);
                    RefreshWebModeButtons();
                    _lblState.Text = "正在加速";
                    _lblState.ForeColor = Theme.Ok;
                    RefreshPoolForProxy();
                    _main.EnsurePoolTimer();
                }
                else
                {
                    _main.ProxyShutdown();   // 统一收尾（停进程/关系统代理/清环境变量/清设置）
                    if (ProxyEnv.IsEnabled) EnvProxyService.Disable();
                    _swEnv.On = false;
                    _main.Settings.GlobalEnv = false;

                    try { _main.SetAutoHosts(false); } catch { }

                    SettingsService.Save(_main.Settings);
                    RefreshWebModeButtons();
                    _lblState.Text = "未开启";
                    _lblState.ForeColor = Theme.Text;
                }
            }
            catch (Exception ex)
            {
                // P3：启动失败 → 状态机按 ProxyExited 回退（关系统代理/清 env）。
                // 【复核修复】这里不能用 CurrentWebState()：Start() 失败时 Proxy.Running 仍是 false，
                // 会算出 HostsDirect/Off，ProxyExited 空转；应按用户选的出口判断。
                try
                {
                    WebAccelState died = _main.Settings.WebExitMode == 1 ? WebAccelState.SystemProxy : WebAccelState.HostsDirect;
                    WebAccelEngine.Dispatch(WebAccelTransition.Transition(died, WebAccelInput.ProxyExited), _webEffects);
                }
                catch { }
                _sw.On = false;
                _lblState.Text = "启动失败";
                _lblState.ForeColor = Theme.Bad;
                _lblInfo.Text = ex.Message;
                Util.Log("代理启动失败: " + ex);
                if (!silent)
                    MessageBox.Show(this, "本地代理启动失败：\n\n" + ex.Message, "启动失败",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdateState();
        }

        public void RestoreSavedState()
        {
            try
            {
                if (_main.Settings.ProxyEnabled && !(_main.Proxy != null && _main.Proxy.Running))
                {
                    _sw.On = true;
                    ToggleProxy(true, true);
                }
                if (_main.Settings.GlobalEnv && _main.Proxy != null && _main.Proxy.Running)
                {
                    EnvProxyService.Enable(_main.Proxy.Port);
                    _swEnv.On = true;
                    Util.Log("已恢复全局加速（环境变量）");
                }
            }
            catch (Exception ex) { Util.Log("恢复开关状态失败: " + ex.Message); }
            UpdateState();
        }

        public void ToggleEnvProxy(bool on)
        {
            try
            {
                if (on)
                {
                    if (_main.Proxy == null || !_main.Proxy.Running)
                    {
                        _swEnv.On = false;
                        MessageBox.Show(this,
                            "请先打开「网页加速」主开关，再开启全局加速。\n\n" +
                            "全局加速只负责把代理地址写进环境变量，本身不启动代理。",
                            "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    EnvProxyService.Enable(_main.Proxy.Port);
                    _main.Settings.GlobalEnv = true;
                    SettingsService.Save(_main.Settings);
                    MessageBox.Show(this,
                        "已写入用户环境变量：\n" +
                        "  HTTP_PROXY  = http://127.0.0.1:" + _main.Proxy.Port + "\n" +
                        "  HTTPS_PROXY = http://127.0.0.1:" + _main.Proxy.Port + "\n\n" +
                        "已运行的进程读不到新变量，请重启 VS Code / 终端后再登录 GitHub。\n" +
                        "（VS Code 也可手动设置 http.proxy = http://127.0.0.1:" + _main.Proxy.Port + "）",
                        "全局加速已开启", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    EnvProxyService.Disable();
                    _main.Settings.GlobalEnv = false;
                    SettingsService.Save(_main.Settings);
                }
            }
            catch (Exception ex)
            {
                _swEnv.On = false;
                Util.Log("全局加速设置失败: " + ex.Message);
                MessageBox.Show(this, "写入环境变量失败：\n\n" + ex.Message, "失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdateState();
        }
    }
}
