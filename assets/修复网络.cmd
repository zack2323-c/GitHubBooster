@echo off
chcp 65001 >nul
title 修复网络（GitHub 加速器残留清理）
echo.
echo ============================================================
echo   网络修复工具
echo   用来清除"代理软件异常退出"留下的死配置
echo ============================================================
echo.

REM ---- 检查管理员 ----
net session >nul 2>&1
if %errorlevel% neq 0 (
    echo 需要管理员权限，正在请求提权……
    powershell -NoProfile -Command "Start-Process '%~f0' -Verb RunAs"
    exit /b
)

echo [1/4] 关闭系统代理（WinINET，浏览器走的那套）
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings" /v ProxyEnable /t REG_DWORD /d 0 /f >nul
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings" /v ProxyServer /f >nul 2>&1
echo       完成

echo [2/4] 重置 WinHTTP 代理（系统服务 / Windows 更新走的那套）
netsh winhttp reset proxy >nul 2>&1
echo       完成

echo [3/4] 清除代理环境变量（git / npm / VSCode 扩展走的那套）
setx HTTP_PROXY "" >nul 2>&1
setx HTTPS_PROXY "" >nul 2>&1
setx ALL_PROXY "" >nul 2>&1
setx http_proxy "" >nul 2>&1
setx https_proxy "" >nul 2>&1
setx all_proxy "" >nul 2>&1
echo       完成

echo [4/4] 刷新 DNS 缓存
ipconfig /flushdns >nul 2>&1
echo       完成

echo.
echo ============================================================
echo   修复完毕。请重新打开浏览器试试（个别软件要重启一次）。
echo ============================================================
echo.
echo 当前的代理配置：
echo.
powershell -NoProfile -Command "$p = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings'; Write-Host ('  ProxyEnable = ' + $p.ProxyEnable); if ($p.ProxyServer) { Write-Host ('  ProxyServer = ' + $p.ProxyServer) } else { Write-Host '  ProxyServer = (空)' }"
echo.
netsh winhttp show proxy
echo.
echo 按任意键退出……
pause >nul
