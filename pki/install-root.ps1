# ---------------------------------------------------------------------------
#  把自签根证书装进「受信任的根证书颁发机构」——**需要管理员权限**
#
#  装完之后，用同一个根签过名的 exe 在资源管理器属性里会显示
#  "数字签名：有效 / 签署者：GitHub Booster Project"。
#
#  注意：这只影响本机对签名的判断，不改变 SmartScreen 的云端信誉判定。
# ---------------------------------------------------------------------------
$ErrorActionPreference = 'Stop'

$crt = Join-Path $PSScriptRoot 'out\root-ca.crt'
if (-not (Test-Path $crt)) { throw "找不到 $crt（先跑 make-ca.sh）" }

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

Write-Host "==> 安装根证书到 LocalMachine\Root"
$c = Import-Certificate -FilePath $crt -CertStoreLocation Cert:\LocalMachine\Root
Write-Host ("    " + $c.Subject)
Write-Host ("    指纹 " + $c.Thumbprint)

Write-Host ""
Write-Host "已安装。之后用这张根签过名的程序会显示为「已验证的发布者：GitHub Booster Project」。" -ForegroundColor Green
Write-Host "卸载请运行 uninstall-root.ps1。" -ForegroundColor DarkGray
Write-Host ""
Read-Host "按回车退出"
