# 截图差异比对：当前截图目录 vs 基线目录，逐页统计像素差异，超阈值报警。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File .\CompareScreenshots.ps1 -Current <dir> [-Baseline <dir>] [-Threshold 0.005]
param(
    [Parameter(Mandatory = $true)][string]$Current,
    [string]$Baseline = '',
    [double]$Threshold = 0.005
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

if ([string]::IsNullOrEmpty($Baseline)) {
    # 按当前截图的实际尺寸自动匹配基线档位（1.0 / 1.25 / 1.5），
    # 这样 150% 缩放的机器会用 baseline_1_5，而不是被误判为「尺寸不同」。
    $shotsRoot = Join-Path (Split-Path -Parent $PSCommandPath) 'screenshots'
    $probe = Get-ChildItem $Current -Filter '*.png' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($probe -ne $null) {
        $img0 = New-Object System.Drawing.Bitmap($probe.FullName)
        $w0 = $img0.Width
        $img0.Dispose()
        foreach ($d in (Get-ChildItem $shotsRoot -Directory -Filter 'baseline_*')) {
            $f0 = Get-ChildItem $d.FullName -Filter '*.png' -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($f0 -eq $null) { continue }
            $img1 = New-Object System.Drawing.Bitmap($f0.FullName)
            $w1 = $img1.Width
            $img1.Dispose()
            if ($w1 -eq $w0) { $Baseline = $d.FullName; break }
        }
    }
    if ([string]::IsNullOrEmpty($Baseline)) { $Baseline = Join-Path $shotsRoot 'baseline_1_0' }
    Write-Output ("自动匹配基线: " + (Split-Path -Leaf $Baseline))
}

if (-not (Test-Path $Current)) { Write-Output ("当前截图目录不存在: " + $Current); exit 1 }
if (-not (Test-Path $Baseline)) { Write-Output ("基线目录不存在: " + $Baseline); exit 1 }

$bad = 0
$checked = 0

foreach ($base in Get-ChildItem $Baseline -Filter '*.png') {
    $cur = Join-Path $Current $base.Name
    if (-not (Test-Path $cur)) {
        Write-Output ("[MISS] " + $base.Name + " 当前目录缺少该页")
        $bad++
        continue
    }
    $checked++
    $bmpA = New-Object System.Drawing.Bitmap($base.FullName)
    $bmpB = New-Object System.Drawing.Bitmap($cur)
    try {
        if ($bmpA.Width -ne $bmpB.Width -or $bmpA.Height -ne $bmpB.Height) {
            Write-Output ("[SIZE] " + $base.Name + " 尺寸不同：" + $bmpA.Width + "x" + $bmpA.Height + " vs " + $bmpB.Width + "x" + $bmpB.Height)
            $bad++
            continue
        }
        $total = $bmpA.Width * $bmpA.Height
        $diff = 0
        # 逐行采样（每 2 像素一行、每 2 列取一点），兼顾速度与灵敏度
        for ($y = 0; $y -lt $bmpA.Height; $y += 2) {
            for ($x = 0; $x -lt $bmpA.Width; $x += 2) {
                $pa = $bmpA.GetPixel($x, $y)
                $pb = $bmpB.GetPixel($x, $y)
                if ([Math]::Abs($pa.R - $pb.R) + [Math]::Abs($pa.G - $pb.G) + [Math]::Abs($pa.B - $pb.B) -gt 24) { $diff++ }
            }
        }
        $sampled = [Math]::Ceiling($bmpA.Width / 2) * [Math]::Ceiling($bmpA.Height / 2)
        $ratio = if ($sampled -gt 0) { $diff / $sampled } else { 0 }
        $pct = [Math]::Round($ratio * 100, 2)
        if ($ratio -gt $Threshold) {
            Write-Output ("[DIFF] " + $base.Name + " 差异 " + $pct + "%（阈值 " + ($Threshold * 100) + "%）")
            $bad++
        } else {
            Write-Output ("[OK]   " + $base.Name + " 差异 " + $pct + "%")
        }
    }
    finally {
        $bmpA.Dispose(); $bmpB.Dispose()
    }
}

Write-Output ("checked=" + $checked + " problems=" + $bad)
if ($bad -eq 0) { Write-Output 'SCREENSHOT PASS'; exit 0 } else { Write-Output 'SCREENSHOT FAIL'; exit 1 }
