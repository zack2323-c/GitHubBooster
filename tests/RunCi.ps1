# 本地 CI 模拟：按 .github/workflows/ci.yml 的步骤顺序跑一遍，验证命令链有效。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File .\RunCi.ps1
$ErrorActionPreference = 'Continue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Split-Path -Parent $here
$fail = 0
$env:GHB_SRC_DIR = Join-Path $proj 'src'

function Step($name) { Write-Host ""; Write-Host ("=== " + $name + " ===") -ForegroundColor Cyan }

Step "1/4 build.ps1"
Push-Location (Join-Path $proj '..\build')
$buildLog = Join-Path $env:TEMP ("ghb_build_" + [Guid]::NewGuid().ToString("N").Substring(0,6) + ".log")
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 *> $buildLog
Get-Content $buildLog | Select-Object -Last 3
if (-not (Test-Path (Join-Path $proj '..\编译产物\GitHubBooster.exe')) -or -not (Select-String -Path $buildLog -Pattern 'OK  ' -Quiet)) {
    Write-Host "BUILD FAILED（产物缺失或 build.ps1 未输出 OK）"; $fail++
}
Pop-Location

Step "2/4 P1 feature tests"
powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'RunP1Tests.ps1')
if ($LASTEXITCODE -ne 0) { Write-Host "P1 FAILED"; $fail++ }

Step "3/4 P4 integration tests (FakeMirrorServer)"
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $env:TEMP 'P4.CiTest.exe'
$dir = Join-Path $env:TEMP ('p4ci_' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$srcs = Get-ChildItem (Join-Path $proj 'src') -Recurse -Filter '*.cs' | ForEach-Object { $_.FullName }
$args = @('/nologo', "/out:$exe", '/main:GhBooster.Tests.P4Tests',
    '-r:System.dll', '-r:System.Core.dll', '-r:System.Windows.Forms.dll', '-r:System.Drawing.dll',
    '-r:System.Net.Http.dll', '-r:System.Web.Extensions.dll') + $srcs + @(
    (Join-Path $here 'GitHubBooster.Tests\FakeMirrorServer.cs'),
    (Join-Path $here 'GitHubBooster.Tests\P4.Tests.cs'))
& $csc @args 2>&1 | Where-Object { $_ -match 'error CS' } | ForEach-Object { Write-Host $_ }
if (-not (Test-Path $exe)) { Write-Host "P4 COMPILE FAILED"; $fail++ }
else {
    Push-Location $dir
    & $exe
    if ($LASTEXITCODE -ne 0) { Write-Host "P4 FAILED"; $fail++ }
    Pop-Location
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
}

# 截图回归：UI 正在重构（Theme/Pages），按用户要求暂停；这里只做「能生成」检查，不因像素差异判失败。
if ($env:GHB_SKIP_SCREENSHOTS -ne "1") {
Step "4/4 screenshot regression（UI 重构期间仅生成，不比对）"
    $shotCopy = Join-Path $env:TEMP ('ghb_ci_shot_' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
    New-Item -ItemType Directory -Force -Path $shotCopy | Out-Null
    Copy-Item (Join-Path $proj '..\编译产物\GitHubBooster.exe') (Join-Path $shotCopy 'ghb.exe') -Force
    Set-Content (Join-Path $shotCopy 'portable.txt') 'portable' -Encoding ASCII
    New-Item -ItemType Directory -Force -Path (Join-Path $shotCopy 'data') | Out-Null
    $env:GHB_TEST_MODE = '1'
    $env:GHB_DATA_DIR = (Join-Path $shotCopy 'data')
    $env:GHB_UI_SCALE = '1.0'
    $shotDir = Join-Path $shotCopy 'shots'
    New-Item -ItemType Directory -Force -Path $shotDir | Out-Null
    & (Join-Path $shotCopy 'ghb.exe') --shots $shotDir 2>&1 | Out-Null
    Start-Sleep -Milliseconds 500
    Remove-Item Env:\GHB_TEST_MODE -ErrorAction SilentlyContinue
    Remove-Item Env:\GHB_DATA_DIR -ErrorAction SilentlyContinue
    Remove-Item Env:\GHB_UI_SCALE -ErrorAction SilentlyContinue
    $png = (Get-ChildItem $shotDir -Filter '*.png' -ErrorAction SilentlyContinue).Count
    if ($png -lt 6) { Write-Host ("SCREENSHOT GENERATION FAILED（" + $png + " 张）"); $fail++ }
    else { Write-Host ("截图生成 OK：" + $png + " 张（UI 重构期间不比对基线）") }
    Remove-Item $shotCopy -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ""
if ($fail -eq 0) { Write-Host "CI SIMULATION PASS" -ForegroundColor Green; exit 0 }
else { Write-Host ("CI SIMULATION FAIL (" + $fail + ")") -ForegroundColor Red; exit 1 }
