# ---------------------------------------------------------------------------
#  卸载自签根证书（需要管理员权限）
# ---------------------------------------------------------------------------
$ErrorActionPreference = 'Continue'

$isAdmin = ([Security.Principal.WindowsPrincipal] `
    [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Host "需要管理员权限。正在提权重启..." -ForegroundColor Yellow
    Start-Process powershell -Verb RunAs -ArgumentList @(
        '-NoProfile','-ExecutionPolicy','Bypass','-File',"`"$PSCommandPath`""
    )
    exit
}

$found = Get-ChildItem Cert:\LocalMachine\Root | Where-Object { $_.Subject -like '*GitHub Booster*' }
if (-not $found) {
    Write-Host "没有找到 GitHub Booster 的根证书。" -ForegroundColor DarkGray
} else {
    foreach ($c in $found) {
        Write-Host ("==> 删除 " + $c.Subject + "  " + $c.Thumbprint.Substring(0, 16) + "...")
        Remove-Item -LiteralPath $c.PSPath -Force
    }
    Write-Host "已卸载。" -ForegroundColor Green
}

# 顺手清掉当前用户的签名证书
$userCerts = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -like '*GitHub Booster*' }
foreach ($c in $userCerts) {
    Write-Host ("==> 删除用户证书 " + $c.Subject)
    Remove-Item -LiteralPath $c.PSPath -Force
}

Write-Host ""
Read-Host "按回车退出"
