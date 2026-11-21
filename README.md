# GitHub Booster

> **接手这个项目？先读 [`../交接文档.md`](../交接文档.md)。**
> 里面写了：项目目标、当前状态、关键决策、踩过的坑、版本演进、待办。
> 一份文档就能接上全部上下文，不用翻历史对话。

一款独立的 Windows 桌面工具，通过将所有流量从浏览器中转移出去，从而加快 **GitHub 的下载、克隆和浏览**——

> 独立 Windows 桌面工具：把 GitHub 的下载、克隆、网页访问都放到浏览器外面做。
> 目录与文件名全部使用 ASCII，避免中文路径在命令行 / 构建链上出问题。

当前版本：**v3.0.0**

---

## Features

| 模块 | 说明 |
|---|---|
| **Downloader** | 多镜像 × 多分片并发、断点续传、429 自动降速换线。实测 160 MB 文件 88 秒（≈1.9 MB/s），浏览器单线程通常只有几十 KB/s |
| **Mirror-aware clone** | `git -c url.<mirror>.insteadOf=...` 只对单次命令生效，不污染全局 gitconfig；支持浅克隆 / `blob:none` |
| **Local proxy** | 127.0.0.1 上的 CONNECT 代理，对 GitHub 域名做 DoH 解析 + TCP 测速优选 IP，失败自动换 IP |
| **Custom mirrors** | 用户可自行添加镜像前缀，添加后自动测速验证 |
| **Portable mode** | exe 同目录存在 `portable.txt` 或 `data/` 时，配置和日志写在程序目录，不碰 `%APPDATA%` |

---

## Requirements

- Windows 10 / 11（x64）
- .NET Framework 4.x（系统自带，无需安装）
- Git（可选；便携版已内置 `MinGit`）

---

## Layout

本目录（`GitHubBooster/`）是**自包含的产品目录**，可以单独取出做仓库：

```
GitHubBooster/
├─ src/                 C# sources（30 个 .cs，C# 5 / .NET Framework 4.x / WinForms）
├─ assets/              图标：app.ico / app.png / tray_on.png / tray_off.png / settings.png / make_icons.py
├─ pki/                 代码签名证书（out/ 是私钥，gitignore）
├─ README.md            本文件
├─ CHANGELOG.md         版本记录
├─ LICENSE              MIT
└─ .gitignore
```

工程设施不在本目录：构建脚本 `..\build\`、便携 Git `..\vendor\mingit\`、
用户指南 `..\GUIDE.md`、交接文档 `..\交接文档.md`。

---

## Build

构建脚本在项目根（本目录的上一级）的 `build/`：

```powershell
cd "..\build"
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1   # 编译 + 自动签名
powershell -NoProfile -ExecutionPolicy Bypass -File pack.ps1    # 打包便携 zip
```

输出（相对本目录）：

```
..\发布产物\GitHubBooster.exe             编译 + 签名
..\发布产物\GitHubBooster-Portable.zip    便携包
```

一键出包：运行 `..\一键打包.ps1`（编译 + 打包，不归档）。

`build.ps1` calls the .NET Framework compiler shipped with Windows:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
```

No SDK, no NuGet, no third-party dependency.

### Why every path is ASCII

`csc.exe` receives its arguments through the Windows ANSI code path on some
PowerShell 5.1 + non-UTF8 codepage combinations; a Chinese path silently turns
`-win32icon:<path>` into an empty value. The build mirrors sources into an
ASCII scratch dir (`C:\ProgramData\ghb_build`) before invoking csc, and every
`.ps1` is saved as **UTF-8 with BOM** so PowerShell reads Chinese paths
correctly.

---

## Portable build

`..\build\pack.ps1` 产出 `..\发布产物\GitHubBooster-Portable.zip`：

```
GitHubBooster.exe      main program（来自 ..\发布产物\）
portable.txt           switches the app into portable mode
data/                  settings.json + log.txt live here
MinGit/                bundled git（来自 ..\vendor\mingit）
docs/GUIDE.md          user guide（来自 ..\GUIDE.md）
README.txt             quick start（来自 ..\docs\PORTABLE-README.txt）
```

Unzip anywhere (even a USB stick), double-click `GitHubBooster.exe`.

---

## License

MIT — see `LICENSE`.
