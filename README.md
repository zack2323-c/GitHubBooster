# GitHub Booster

一款独立的 Windows 桌面工具，加快 **GitHub 的下载、克隆和浏览**。

> 独立 Windows 桌面工具：把 GitHub 的下载、克隆、网页访问都放到浏览器外面做。
> 程序源码与构建脚本全部使用 ASCII 路径，避免中文路径在命令行 / 构建链上出问题。

当前版本：**v3.1.2**

---

## 仓库内容

本目录（`GitHubBooster/`）是**自包含的产品目录**，可以单独取出做仓库。

```
GitHubBooster/
├─ .git/                 本地仓库（版本管理用，运行时和编译都不需要）
├─ src/                  31 个 .cs（C# 5 / .NET Framework 4.x / WinForms）
├─ assets/               图标：app.ico / app.png / tray_on.png / tray_off.png / settings.png                       
├─ README.md             本文件
├─ CHANGELOG.md          版本记录
├─ LICENSE               MIT
└─ .gitignore
```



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

页面：`PageDownload`（下载）、`PageClone`（克隆仓库）、`PageAccel`（网页加速）、
`PageSettings`（设置）、`PageIp`（IP 优选）、`PageAbout`（关于）。

---

## Requirements

- Windows 10 / 11（x64）
- .NET Framework 4.x（系统自带，无需安装）
- Git（可选；克隆功能才需要）

---

## 运行方式

| 场景 | 做法 |
|---|---|
| 直接运行 | 双击 `GitHubBooster.exe`（首次会在 `%APPDATA%\GitHubBooster` 或 exe 同目录 `data/` 落配置） |
| 便携运行 | exe 同目录放 `portable.txt`（或存在 `data/` 目录），配置、日志都写在程序目录 |
| 便携包 | 解压 `GitHubBooster-Portable.zip`，双击里面的 `GitHubBooster.exe`；克隆用内置 `MinGit/` |
| 需要 IP 直连 | 以管理员身份运行（否则无法写 hosts，会自动改用系统代理） |

---

## License

MIT — see `LICENSE`.
