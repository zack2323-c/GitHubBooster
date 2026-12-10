# GitHub Booster

一款独立的 Windows 桌面工具，加快 **GitHub 的下载、克隆和浏览**。

> 独立 Windows 桌面工具：把 GitHub 的下载、克隆、网页访问都放到浏览器外面做。
> 程序源码与构建脚本全部使用 ASCII 路径，避免中文路径在命令行 / 构建链上出问题。

当前版本：**v0.1.0**（重制版首个版本；3.1.x 及更早的版本记录保留在 CHANGELOG）



***

## 仓库内容

本目录（`GitHubBooster/`）是完整的源码仓库；运行和编译只需要 `src/`、`assets/`、`GitHubBooster.csproj`（或已编译的 exe），`docs/`、`tests/`、`.github/`、`pki/` 是开发/发布资料，不参与运行。`bin/`、`obj/` 是构建产物，已被 `.gitignore` 忽略。



```
GitHubBooster/
├─ .git/                 本地仓库（版本管理用，运行时和编译都不需要）
├─ src/                  68 个 .cs（C# 7.3 / .NET Framework 4.x / WinForms；旧机器回退 C# 5）
│  ├─ App/               程序入口与生命周期
│  ├─ Core/              设置、日志、HTTP、状态机、接缝
│  ├─ Download/          探测、调度、分片、落盘
│  ├─ Git/               克隆命令
│  ├─ Hosts/             hosts 托管块与流水线
│  ├─ Ip/                DNS/DoH、IP 池、健康度
│  ├─ Proxy/             本地 CONNECT 代理
│  └─ UI/                WinForms 页面与控件
├─ assets/               图标：app.ico / app.png / tray_on.png / tray_off.png / settings.png
├─ docs/                 开发与排查文档（不参与运行）
├─ tests/                P0–P4 测试、RunAll.ps1、截图基线（不参与运行）
├─ .github/workflows/    CI 工作流
├─ GitHubBooster.csproj  MSBuild 工程文件
├─ 源码结构说明.txt       按目录列出的源码结构
├─ README.md             本文件
├─ CHANGELOG.md          版本记录
├─ LICENSE               MIT
└─ .gitignore
```



***

## Features



| 模块                     | 说明                                                                                                        |
| ---------------------- | --------------------------------------------------------------------------------------------------------- |
| **Downloader**         | 多镜像 × 多分片并发、断点续传、429 自动降速换线；线路可选「自动推荐 / 镜像加速 / IP 加速」，自动推荐会先测速选最快线路独占全部并发                                 |
| **Mirror-aware clone** | `git -c url.<mirror>.insteadOf=...` 只对单次命令生效，不污染全局 gitconfig；支持浅克隆 / `blob:none` / 子模块并行（`--jobs 4`）      |
| **Web acceleration**   | 两种加速方式，互斥：**IP 直连**（hosts 写入最快 IP，浏览器直连）与 **系统代理**（127.0.0.1 本地 CONNECT 代理，DoH 解析 + TCP 测速优选 IP，失败自动换 IP） |
| **IP 优选**              | 自动 / 手动测速 GitHub 各域名候选 IP，写入 hosts 前后都可见延迟；非管理员启动会自动改用系统代理并提示                                             |
| **Mirror center**      | 设置页统一管理下载镜像与 Git 镜像（添加 / 编辑 / 启用 / 测速 / 自动优选），测速结果显示每行延迟                                                  |
| **Portable mode**      | exe 同目录存在 `portable.txt` 或 `data/` 时，配置和日志写在程序目录，不碰 `%APPDATA%`                                           |

### 加速方式与状态



* 三页各自记忆自己的选择：下载页（线路 + 并发 + 保存目录）、克隆页（镜像 / 浅克隆 / 按需下载）、网页加速（IP 直连 / 系统代理）、设置页镜像标签。

* 代理已开启时切换网页加速方式会先弹**纯提示**确认框：取消完全保持原状，确认才切换。

* 切到「IP 直连」时代理进程保持运行，只关闭系统代理并写入 hosts；切到「系统代理」会清除 hosts 条目。

* 非管理员启动无法写 hosts，会自动切换为「系统代理」并提示（需要 IP 直连请以管理员身份运行）。

页面位于 `src\UI\Pages\`：`PageDownload`（下载）、`PageClone`（克隆仓库）、`PageAccel`（网页加速）、`PageSettings`（设置）、`PageIp`（IP 优选）、`PageAbout`（关于）。



***

## Requirements



* Windows 10 / 11（x64）

* .NET Framework 4.x（系统自带，无需安装）

* Git（可选；克隆功能才需要）



***

## 运行方式



| 场景       | 做法                                                                           |
| -------- | ---------------------------------------------------------------------------- |
| 直接运行     | 双击 `GitHubBooster.exe`（首次会在 `%APPDATA%\GitHubBooster` 或 exe 同目录 `data/` 落配置） |
| 便携运行     | exe 同目录放 `portable.txt`（或存在 `data/` 目录），配置、日志都写在程序目录                         |
| 便携包      | 解压 `GitHubBooster-Portable.zip`，双击里面的 `GitHubBooster.exe`；克隆用内置 `MinGit/`    |
| 需要 IP 直连 | 以管理员身份运行（否则无法写 hosts，会自动改用系统代理）                                              |



***

## 网络受限环境下的排查

如果 GitHub 打不开，先分清三层，不要只看 ping：

| 检查 | 命令 | 说明 |
|---|---|---|
| DNS | `nslookup github.com` | 能解析只说明域名没坏，不代表能连 |
| TCP 443 | `Test-NetConnection github.com -Port 443` | 失败才是「连不上」的硬证据；ping 超时不算 |
| 多 IP | `Test-NetConnection 20.6.7.17 -Port 443` | 多个 GitHub IP 都失败，排除单节点 |
| 境外对照 | `Test-NetConnection 1.1.1.1 -Port 443`、`Test-NetConnection www.microsoft.com -Port 443` | 如果它们也失败，才是「境外链路整体受限」；只有 GitHub 失败，更像 GitHub 特定 IP/SNI 被拦 |
| 本机对照 | 换手机热点 / 换另一台设备 | 热点能通=原网络出口问题；另一台也失败=网络问题；只有本机失败=本机防火墙/安全软件/代理策略 |
| 路径 | `tracert -d -h 15 20.205.243.166` | 看在哪一跳断；ICMP 可能被拦，仅作参考 |
| TLS/HTTP | `curl.exe -v --connect-timeout 5 https://github.com` | 区分 TCP connect 失败还是 TLS 失败 |

注意：GitHub 节点通常不响应 ICMP，ping 超时不能作为连通性判据；以 TCP 443 为准。如果是在单位/学校网络，先确认网络使用政策；临时关闭防火墙/安全软件只用于对照测试，测完立即恢复。

结论分「已证实 / 待证实」：

* 已证实：DNS 正常、TCP 443 到多个 GitHub IP 失败、国内网站正常。
* 待证实：是否「整个境外链路」受限——需要上面的非 GitHub 境外对照和本机对照。

如果确认是境外 443 整体受限：

* 直连路径不会通，IP 优选也救不了（所有候选 IP 的 443 都不通）；
* 能用的是可达的镜像，或有可达入口的代理；
* 本工具的镜像前缀、PAC/本地代理只是「选一条能走的路」，不能凭空造一条被运营商封掉的出境链路。

***

## License

MIT — see `LICENSE`.