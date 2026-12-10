# P5 收尾：推送与分支保护说明

> 状态：workflow 与本地 CI 模拟已就绪；**推送后 GitHub Actions 才会实跑**。
> 仓库 remote 已配置：`https://github.com/zack2323-c/GitHubBooster.git`（本地提交 `86103e4`，工作区干净）。

## 1. 推送

```powershell
cd "F:\DeepSeek-Workspace\重制 GitHub 加速软件\GitHub Booster Project\GitHubBooster"
git push origin main
```

推送后：

- `CI` workflow 会在 `push` 与 `pull_request` 时自动运行（`build.ps1` → P1 → P4 → 上传产物）；
- `Nightly Smoke` 会在每天 18:00 UTC（北京 02:00）跑真实网络 smoke，允许失败、只记录趋势；
- 首次运行可在仓库 **Actions** 页查看。

## 2. 让「PR 必过」生效（分支保护）

GitHub 仓库 → **Settings → Branches → Add branch protection rule**：

1. Branch name pattern：`main`
2. 勾选：
   - **Require a pull request before merging**
   - **Require status checks to pass before merging**
   - 在状态检查里搜索并勾选 **CI**（workflow 名称）
   - **Require branches to be up to date before merging**（可选）
3. 保存。

之后 PR 的 `CI` 红灯时无法合并。

> 若仓库为私有且免费计划：分支保护可用，但部分高级项（如 rulesets）需付费计划；基础「Require status checks」免费可用。

## 3. 首次推送前的检查清单

- [ ] `build.ps1` 能通过（本地已验证：`tests/RunCi.ps1` → `CI SIMULATION PASS`）
- [ ] `tests/` 目录已提交（含 P0–P4 测试、FakeMirrorServer、截图基线、RunCi.ps1）
- [ ] `.github/workflows/ci.yml`、`nightly.yml` 已提交
- [ ] 无敏感信息（`data/`、`%APPDATA%` 未提交；`.gitignore` 已排除编译产物？）

## 4. 已知注意事项

- **构建工具**：workflow 用 `build.ps1`（csc，.NET Framework 4.x）而不是 `dotnet test`——本机/runner 都没有 .NET SDK 依赖，Windows runner 自带 .NET Framework 4.8 与 csc；
- **Roslyn**：本地构建已切 Roslyn csc（VS BuildTools），但 **runner 上没有 VS BuildTools**，`build.ps1` 里的 Roslyn 路径在 runner 上不存在。若 CI 跑失败，需要：
  - 方案 A（推荐）：`build.ps1` 增加回退——Roslyn 不存在时用 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（即当前已提交前的路径）；
  - 方案 B：workflow 里加 `msbuild` 安装步骤（choco install visualstudio2022buildtools）。
- **截图像素基线**：基线是在本机 1.0/1.25/1.5 缩放下生成的，runner 的 DPI 可能不同；`RunCi.ps1` 里截图步骤在 CI 上可能因 DPI 差异报警，可在 workflow 中跳过截图步骤（CI 只跑 build + P1 + P4）。
