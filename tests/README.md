# 测试工具说明

本目录用于「可维护性 / 可测试性」目标（见 `../docs/可维护性与可测试性目标.md`）里的边界验证。

## 一键冒烟

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\RunPortableSmoke.ps1
```

- 在 `%TEMP%` 建便携副本（`portable.txt` + `data\`）；
- 启动 `--proxy 8999`，`curl https://github.com/` 断言 HTTP 200；
- 检查日志关键字（质量优选 / 代理连接）；
- 结束恢复 hosts（脚本本身不写 hosts）；
- 输出 `SMOKE PASS` / `SMOKE FAIL`。

## T12：瞬时慢连重试（已实测 PASS）

时序：mock 延迟 3 秒才监听；测试程序先跑第一次（端口未监听 → False），等 4 秒后第二次（mock 已监听 → True）。

```powershell
# 窗口 A
powershell -NoProfile -ExecutionPolicy Bypass -File .\TcpRetryMock.ps1 -Port 18443 -DelayMs 3000 -HoldMs 6000

# 窗口 B（先编译测试程序）
csc /nologo /out:.\out\IpProbe.TcpRetry.Test.exe ..\src\Ip\IpProbe.cs .\IpProbe.TcpRetry.Test.cs
.\out\IpProbe.TcpRetry.Test.exe 18443
```

期望输出 `first=False second=True` 与 `PASS: 首次失败后重试成功`（2026-12-10 实测通过）。

## 边界矩阵

T1–T11 见文档表格；现有结论以 `D:\Doubao-specific workspace\GitHubBooster边界测试\` 下的报告为准。

## 注意

- 不要在本目录的测试里写真实 `%APPDATA%`、真实 hosts；
- `RunPortableSmoke.ps1` 只用于冒烟，不替代完整边界矩阵；
- 需要管理员/UI 的项（真实 hosts 写入、启动校正、并发串台）以源码证据为准。
