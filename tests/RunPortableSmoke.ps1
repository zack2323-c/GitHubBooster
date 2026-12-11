# 便携副本冒烟（无管理员权限，不写真实 hosts）
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File RunPortableSmoke.ps1 [-ProxyPort 8999]
param([int]$ProxyPort = 8999)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Split-Path -Parent $here
$exe  = Join-Path $proj '编译产物\GitHubBooster.exe'
if (-not (Test-Path $exe)) { Write-Output ("缺少编译产物: " + $exe); exit 1 }

$dir = Join-Path $env:TEMP ('ghb_smoke_' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $dir | Out-Null
Copy-Item $exe (Join-Path $dir 'ghb.exe') -Force
Set-Content (Join-Path $dir 'portable.txt') 'portable' -Encoding ASCII
New-Item -ItemType Directory -Force -Path (Join-Path $dir 'data') | Out-Null

$settings = [pscustomobject]@{
    ProxyEnabled = $false; AutoHosts = $false; WebExitMode = 1; WebLineMode = 1
    GlobalEnv = $false; ProxyPort = 8899; Connections = 5; DownloadLineMode = 0
    CloneUseMirror = $true; MirrorAutoSelect = $true; FirstRunProbeDone = $true
    AutoRefreshHosts = $true; WatchClipboard = $false; MinimizeToTray = $false
    Mirrors = @(@{ Name = 'ghfast'; Prefix = 'https://ghfast.top'; Note = ''; Enabled = $true; Builtin = $true; Kind = 'dl' })
}
($settings | ConvertTo-Json -Depth 6) | Set-Content (Join-Path $dir 'data\settings.json') -Encoding UTF8

# hosts 备份/恢复（本脚本不写 hosts，只保险）
$hosts = 'C:\Windows\System32\drivers\etc\hosts'
$backup = Join-Path $env:TEMP ('hosts_smoke_' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.txt')
Copy-Item $hosts $backup -Force -ErrorAction SilentlyContinue

$p = Start-Process -FilePath (Join-Path $dir 'ghb.exe') -ArgumentList '--proxy', $ProxyPort -WorkingDirectory $dir -PassThru -WindowStyle Hidden
Start-Sleep -Seconds 7

$ok = $false
for ($i = 0; $i -lt 10; $i++) {
    try { $c = New-Object Net.Sockets.TcpClient; $c.Connect('127.0.0.1', $ProxyPort); $ok = $true; $c.Close(); break } catch { Start-Sleep -Milliseconds 300 }
}
Write-Output ("[1] 代理端口监听: " + $ok)

$code = & curl.exe -s -o NUL -w '%{http_code}' --proxy ("http://127.0.0.1:" + $ProxyPort) --noproxy '' --max-time 25 'https://github.com/'
Write-Output ("[2] curl 经代理 -> HTTP " + $code)

try { Stop-Process -Id $p.Id -Force } catch { }

# 日志检查：应出现质量优选、代理连接、池刷新等关键字
$log = Join-Path $dir 'data\log.txt'
if (Test-Path $log) {
    $text = Get-Content $log -Encoding UTF8
    $hasPick = ($text | Select-String -Pattern '质量优选' -SimpleMatch).Count -gt 0
    $hasConn = ($text | Select-String -Pattern '代理连接' -SimpleMatch).Count -gt 0
    Write-Output ("[3] 日志含质量优选: " + $hasPick + "  含代理连接: " + $hasConn)
    $text | Select-String -Pattern '池|优选|连接|复检' | Select-Object -Last 8 | ForEach-Object { "    " + $_.Line }
}

# 恢复 hosts（万一被测试副本改动）
if (Test-Path $backup) { Copy-Item $backup $hosts -Force -ErrorAction SilentlyContinue; Remove-Item $backup -Force -ErrorAction SilentlyContinue }
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue

if ($ok -and $code -eq '200') { Write-Output 'SMOKE PASS'; exit 0 } else { Write-Output 'SMOKE FAIL'; exit 1 }
