# 本地全量测试入口：P0/P1/P2/P3/P4 + 截图，一条命令跑完。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File .\RunAll.ps1
# 说明：每次现场编译到带时间戳的临时目录，避免跑到 tests/out 里的旧 exe。
$ErrorActionPreference = 'Continue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Split-Path -Parent $here
$srcDir = Join-Path $proj 'src'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs = @('-r:System.dll','-r:System.Core.dll','-r:System.Windows.Forms.dll','-r:System.Drawing.dll',
          '-r:System.Net.Http.dll','-r:System.Web.Extensions.dll')
$srcs = Get-ChildItem $srcDir -Recurse -Filter '*.cs' | ForEach-Object { $_.FullName }
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$fail = 0

function Run-Case($name, $mainClass, $extraFiles, $entryArgs) {
    Write-Host ""
    Write-Host ("=== " + $name + " ===") -ForegroundColor Cyan
    $dir = Join-Path $env:TEMP ("ghb_all_" + $stamp + "_" + ($name -replace '[^A-Za-z0-9]', ''))
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $exe = Join-Path $dir ($name + '.exe')
    $args = @('/nologo', "/out:$exe", "/main:$mainClass") + $refs + $srcs + $extraFiles
    & $csc @args 2>&1 | Where-Object { $_ -match 'error CS' } | ForEach-Object { Write-Host $_ }
    if (-not (Test-Path $exe)) { Write-Host ("COMPILE FAILED: " + $name) -ForegroundColor Red; $script:fail++; return }
    Push-Location $dir
    $env:GHB_SRC_DIR = $srcDir
    if ($entryArgs) { & $exe @entryArgs } else { & $exe }
    if ($LASTEXITCODE -ne 0) { Write-Host ("TEST FAILED: " + $name) -ForegroundColor Red; $script:fail++ }
    Remove-Item Env:\GHB_SRC_DIR -ErrorAction SilentlyContinue
    Pop-Location
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
}

# P0
Run-Case 'P0' 'GhBooster.Tests.P0Tests' @((Join-Path $here 'GitHubBooster.Tests\P0.Tests.cs')) $null

# P2
Run-Case 'P2' 'GhBooster.Tests.P2Tests' @((Join-Path $here 'GitHubBooster.Tests\P2.Tests.cs')) $null

# P3
Run-Case 'P3' 'GhBooster.Tests.P3Tests' @((Join-Path $here 'GitHubBooster.Tests\P3.Tests.cs')) $null

# P1 / P4 / 截图：交给 RunCi.ps1
Write-Host ""
Write-Host "=== P1 + P4 + 截图（RunCi.ps1）===" -ForegroundColor Cyan
$ciOut = powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'RunCi.ps1') 2>&1
$ciOut | ForEach-Object { Write-Host $_ }
if (-not (($ciOut -join "`n") -match 'CI SIMULATION PASS')) { $fail++ }

Write-Host ""
if ($fail -eq 0) { Write-Host "ALL TESTS PASS" -ForegroundColor Green; exit 0 }
else { Write-Host ("ALL TESTS FAIL (" + $fail + ")") -ForegroundColor Red; exit 1 }
