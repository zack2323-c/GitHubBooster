# P1 特征测试一键运行（全量源码编译，含 DownloadEngine 的 Sidecar/chunk 测试）
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File .\RunP1Tests.ps1
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Split-Path -Parent $here
$srcDir = Join-Path $proj 'src'
$dir  = Join-Path $env:TEMP ('ghb_p1full_' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$exe = Join-Path $dir 'P1.Tests.exe'

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { Write-Output ('缺少 csc: ' + $csc); exit 1 }

$refs = @('-r:System.dll','-r:System.Core.dll','-r:System.Windows.Forms.dll','-r:System.Drawing.dll','-r:System.Net.Http.dll','-r:System.Web.Extensions.dll')
$srcs = Get-ChildItem $srcDir -Recurse -Filter '*.cs' | ForEach-Object { $_.FullName }
$args = @('/nologo', "/out:$exe", '/main:GhBooster.Tests.P1Tests') + $refs + $srcs + @((Join-Path $here 'GitHubBooster.Tests\P1.Tests.cs'))

Write-Output 'compiling P1.Tests.exe (all sources) ...'
& $csc @args 2>&1 | Where-Object { $_ -match 'error CS' } | ForEach-Object { Write-Output $_ }
if (-not (Test-Path $exe)) { Write-Output 'COMPILE FAILED'; exit 1 }

Set-Location $dir
& '.\P1.Tests.exe'
$code = $LASTEXITCODE
Set-Location $here
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
if ($code -eq 0) { Write-Output 'P1 TESTS PASS'; exit 0 } else { Write-Output ('P1 TESTS FAIL (exit ' + $code + ')'); exit 1 }
