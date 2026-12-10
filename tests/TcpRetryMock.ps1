# T12 瞬时慢连 mock：延迟 DelayMs 后才开始监听（模拟「首次连接失败、随后恢复」）。
# 监听持续 HoldMs，期间接受任意连接（不主动关闭），便于测试程序第二次连接成功。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File .\TcpRetryMock.ps1 -Port 18443 -DelayMs 3000 -HoldMs 6000
param([int]$Port = 18443, [int]$DelayMs = 3000, [int]$HoldMs = 6000)

Write-Output ("mock: will listen on 127.0.0.1:" + $Port + " after " + $DelayMs + "ms")
Start-Sleep -Milliseconds $DelayMs

$listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, $Port)
$listener.Start()
Write-Output ("mock listening 127.0.0.1:" + $Port)

$deadline = (Get-Date).AddMilliseconds($HoldMs)
while ((Get-Date) -lt $deadline) {
    if ($listener.Pending()) {
        $c = $listener.AcceptTcpClient()
        Start-Sleep -Milliseconds 200
        $c.Close()
    }
    Start-Sleep -Milliseconds 50
}
$listener.Stop()
Write-Output "mock done"
