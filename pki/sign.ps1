# ---------------------------------------------------------------------------
#  用自签证书给 exe 签名
#
#  目录层级（v2.6.8 起）：
#    ...\重制 GitHub 加速软件\
#      ├─ 发布产物\GitHubBooster.exe          ← 要签的 exe
#      └─ GitHub Booster Project\
#         └─ GitHubBooster\pki\              ← 本脚本
#
#  用法：
#    powershell -File sign.ps1
#    powershell -File sign.ps1 -Exe "..\..\发布产物\GitHubBooster.exe"
# ---------------------------------------------------------------------------
param(
  # 默认：往上两级到 "GitHub Booster Project"，再进「发布产物」
  [string]$Exe = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) '发布产物\GitHubBooster.exe'),
  [string]$Pfx = (Join-Path $PSScriptRoot 'out\codesign.pfx'),
  [string]$Pass = 'booster-sign'
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path $Exe)) { throw "找不到 exe: $Exe" }
if (-not (Test-Path $Pfx)) { throw "找不到证书: $Pfx（先跑 make-ca.sh）" }

Write-Host "==> 导入证书到当前用户存储"
$sec = ConvertTo-SecureString -String $Pass -Force -AsPlainText
$cert = Import-PfxCertificate -FilePath $Pfx -CertStoreLocation Cert:\CurrentUser\My -Password $sec
Write-Host ("    " + $cert.Subject + "  (thumbprint " + $cert.Thumbprint.Substring(0, 16) + "...)")

Write-Host "==> 签名 $Exe"
$sig = Set-AuthenticodeSignature -FilePath $Exe -Certificate $cert -HashAlgorithm SHA256
if ($sig.Status -ne 'Valid' -and $sig.Status -ne 'UnknownError') {
    Write-Host ("    状态: " + $sig.Status) -ForegroundColor Yellow
}

Write-Host "==> 校验"
$check = Get-AuthenticodeSignature -FilePath $Exe
Write-Host ("    状态   : " + $check.Status)
Write-Host ("    签署者 : " + $check.SignerCertificate.Subject)
Write-Host ("    算法   : " + $check.SignatureType)

if ($check.Status -eq 'Valid') {
    Write-Host "    OK：签名有效（根证书已受信任）" -ForegroundColor Green
} elseif ($check.Status -eq 'UnknownError') {
    Write-Host "    签名已写入，但证书链未被本机信任。" -ForegroundColor Yellow
    Write-Host "    请以管理员运行 install-root.ps1 把根证书装进「受信任的根证书颁发机构」。" -ForegroundColor Yellow
} else {
    Write-Host ("    签名异常: " + $check.StatusMessage) -ForegroundColor Red
}
