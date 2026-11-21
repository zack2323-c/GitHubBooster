# GitHub Booster

一款独立的 Windows 桌面工具，加快 **GitHub 的下载、克隆和浏览**。

> 独立 Windows 桌面工具：把 GitHub 的下载、克隆、网页访问都放到浏览器外面做。
> 目录与文件名全部使用 ASCII，避免中文路径在命令行 / 构建链上出问题。

当前版本：**v3.1.2**

---

## 仓库内容

本仓库是这个产品目录的**源码快照**：

```
GitHubBooster/
├─ src/                 31 个 .cs（C# 5 / .NET Framework 4.x / WinForms）
├─ assets/              图标：app.ico / app.png / tray_on.png / tray_off.png / settings.png
├─ README.md            本文件
├─ CHANGELOG.md         版本记录
├─ LICENSE              MIT
└─ .gitignore
```

**不在仓库里的东西**：构建与打包脚本（`build.ps1` / `pack.ps1` / `archive.ps1`）、内置便携 Git（MinGit）、用户指南 `GUIDE.md`、交接文档、PKI 签名脚本（`pki/`）。这些属于本地工程设施，没有随源码发布，所以克隆本仓库不能直接产出 exe，编译方式见 [Build](#build)。

---

## Features

| 模块 | 说明 |
|---|---|
| **Downloader** | 多镜像 × 多分片并发、断点续传、429 自动降速换线；线路可选「自动推荐 / 镜像加速 / IP 加速」，自动推荐会先测速选最快线路独占全部并发 |
| **Mirror-aware clone** | `git -c url.<mirror>.insteadOf=...` 只对单次命令生效，不污染全局 gitconfig；支持浅克隆 / `blob:none` / 子模块并行（`--jobs 4`） |
| **Web acceleration** | 两种加速方式，互斥：**IP 直连**（hosts 写入最快 IP，浏览器直连）与 **系统代理**（127.0.0.1 本地 CONNECT 代理，DoH 解析 + TCP 测速优选 IP，失败自动换 IP） |
| **IP 优选** | 自动/手动测速 GitHub 各域名候选 IP，写入 hosts 前后都可见延迟；非管理员启动会自动改用系统代理并提示 |
| **Mirror center** | 设置页统一管理下载镜像与 Git 镜像（添加 / 编辑 / 启用 / 测速 / 自动优选），测速结果显示每行延迟 |
| **Portable mode** | exe 同目录存在 `portable.txt` 或 `data/` 时，配置和日志写在程序目录，不碰 `%APPDATA%` |

### 加速方式与状态

- 三页各自记忆自己的选择：下载页（线路 + 并发 + 保存目录）、克隆页（镜像/浅克隆/按需下载）、网页加速（IP 直连 / 系统代理）、设置页镜像标签。
- 代理已开启时切换网页加速方式会先弹**纯提示**确认框：取消完全保持原状，确认才切换。
- 切到「IP 直连」时代理进程保持运行，只关闭系统代理并写入 hosts；切到「系统代理」会清除 hosts 条目。
- 非管理员启动无法写 hosts，会自动切换为「系统代理」并提示（需要 IP 直连请以管理员身份运行）。

页面：`PageDownload`（下载）、`PageClone`（克隆仓库）、`PageAccel`（网页加速）、`PageSettings`（设置）、`PageIp`（IP 优选）、`PageAbout`（关于）。

---

## Requirements

- Windows 10 / 11（x64）
- .NET Framework 4.x（系统自带，无需安装）
- Git（可选；便携包已内置 `MinGit`）

---

## Build

仓库不含构建脚本，从源码编译走 Windows 自带的编译器：

- 编译器：`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（无 SDK、无 NuGet、无第三方依赖）
- 引用：`System.dll`、`System.Drawing.dll`、`System.Windows.Forms.dll`
- 入口 `src/Program.cs`，输出类型 `winexe`，图标 `assets/app.ico`
- **路径必须纯 ASCII**，原因见下面 Why every path is ASCII

本地原工程的 `build.ps1` 做三件事：把源码镜像到 ASCII 临时目录 `C:\ProgramData\ghb_build` → 调 `csc.exe` 编译 → 若存在签名证书就自动签名；`pack.ps1` 再把 exe、MinGit、`portable.txt`、`GUIDE.md` 打成便携 zip。

### Command-line switches

| 参数 | 作用 |
|---|---|
| `--shot <png> <page>` | 无界面截图（开发/回归用），page 为页面序号 |
| `--proxy <port>` | headless 模式：只启动本地代理监听指定端口，不开 GUI（供 A/B 基准脚本用） |
| `--scale=<n>` | 覆盖 UI 缩放（调试 DPI 用） |

### Why every path is ASCII

`csc.exe` receives its arguments through the Windows ANSI code path on some
PowerShell 5.1 + non-UTF8 codepage combinations; a Chinese path silently turns
`-win32icon:<path>` into an empty value. The local build mirrors sources into an
ASCII scratch dir (`C:\ProgramData\ghb_build`) before invoking csc, and every
`.ps1` is saved as **UTF-8 with BOM** so PowerShell reads Chinese paths
correctly.

---

## Portable package

便携包由本地 `pack.ps1` 产出，结构固定：

```
GitHubBooster.exe      main program
portable.txt           切到便携模式
data/                  settings.json + log.txt
MinGit/                内置 git
docs/GUIDE.md          用户指南
README.txt             快速上手
```

解压到任意目录（U 盘也行），双击 `GitHubBooster.exe` 即用。

---

## License

MIT — see `LICENSE`.
