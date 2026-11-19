# Changelog

All notable changes to this project are documented here.
Format follows [Keep a Changelog](https://keepachangelog.com/), versioning follows [SemVer](https://semver.org/).

## [2.6.8] - 2026-11-20

### Changed — 工程目录重构（版本号未变，未单独出包）

源码、图标、代码签名证书全部收进 `GitHubBooster/` 子目录，让产品目录可以
整体取出单独做仓库；`build/`、`docs/`、`vendor/`、`GUIDE.md` 留在项目根，
属于工程设施。

```
GitHub Booster Project/
├── GitHubBooster/          ← 产品（src / assets / pki / README / LICENSE / CHANGELOG）
├── build/                  ← build.ps1 / pack.ps1 / sign.ps1 / archive.ps1 / _test.ps1
├── docs/                   ← 开发文档 + 双模式开发校验清单
├── vendor/mingit/          ← 便携 Git
└── GUIDE.md
```

`build.ps1`、`sign.ps1`、`pack.ps1` 的路径推导同步调整（全部基于 `$PSScriptRoot`
向上推导，不写死盘符）。**exe 版本号仍是 2.6.7，不单独发版。**

---

## [2.6.7] - 2026-11-20

### Fixed — 会弹 UAC 的阻塞调用全部移出 UI 线程

**问题**：`HostsManager.Remove` / `Apply` 内部会启动提权进程（UAC）。
在 UI 线程同步调用时，Windows 会把整个窗口变灰，直到用户点掉 UAC，
用户看到的就是"程序未响应"。

**修复**：所有入口改为 `Task.Run` + 回调刷新：

| 入口 | 位置 | 处理 |
|---|---|---|
| 关闭「自动 IP 优选」 | `MainForm.SetAutoHosts(false)` | 先判断 `IsApplied()`，有托管块才 `Task.Run(Remove)`；没有则直接返回，不弹 UAC |
| IP 页「还原 hosts」 | `PageAccel.RestoreHosts` | `Task.Run(Remove)`，完成后 `BeginInvoke` 弹结果 |
| 环境自检「一键修复」 | `PageAccel.FixEnvIssues` | 修复动作整体后台执行（P1-16） |
| 打开自动优选 | 原本就在后台线程 | `ApplyHostsNow` 在 `Task.Run` 里跑 |

```csharp
// MainForm.SetAutoHosts(false)
Toast("正在移除 hosts 条目…（会请求管理员权限）");
Task.Run(delegate {
    bool ok = HostsManager.Remove(out msg);
    ToastUi(ok ? "已移除 hosts 优选条目" : "移除失败：" + msg);
});
```

配合 P1-15：`Remove` 在没有托管块时立刻返回，不会再为"本来就没东西"
弹一次无谓的 UAC。

---

## [2.6.6] - 2026-11-20

### Fixed — 优选结果"跳出来一下又消失"（预览被 hosts 实际内容覆盖）

**现象**：打开自动优选后，IP 列表闪出 6 行"待写入"，立刻又变空。

**原因**：`ApplyPreview` 把测速结果画到列表后，某个 `RefreshAll`
（切页 / 定时器 / 测速回调）无条件 `ReadEntries()` 读 hosts——
此时 hosts 还没写入，是空的，于是 `BuildRows` 把预览行全清掉。

**修复**：新增 `_preview` 字段，`RefreshAll` 里"预览优先"：

```csharp
if (_preview != null && _preview.Count > 0)
{
    _entries = _preview;
    BuildRows();          // 用预览重建行，不让空 hosts 覆盖
    ...
    return;
}
```

- 写入成功后（`IsApplied()` 为 true）清掉 `_preview`，交回真实状态；
- 写入失败 / UAC 被拒时**保留预览**，让用户看到"本来要写什么"；
- 关闭开关时清 `_preview`。

---

## [2.6.5] - 2026-11-20

### Fixed — 测速结果错位，IP 列表整片显示"不可达"

**原因**：`MeasureAsync` 测的是 `_entries` 的快照，但 `ApplyMeasureResult`
回填时**重新取 `_entries`**。如果测速期间 `RefreshAll` 被触发
（健康检查 / 定时器），`_entries` 已被换成新对象——新对象 `Alive`
默认 `false`，于是列表整片"不可达"。

**修复**：测速开始时把列表固定成 `snapshot`，测完只回填这一份：

```csharp
List<HostsManager.Entry> snapshot = new List<HostsManager.Entry>(_entries);
await Task.Run(delegate { HostsManager.MeasureEntries(snapshot, 5000); });
ApplyMeasureResult(snapshot);   // 同一份数据
```

顺带把单条测速超时从 3 秒放宽到 5 秒：链路抖动时慢 IP 经常 1~3 秒才连上，
3 秒会误判成不可达。

---

## [2.6.4] - 2026-11-20

### Fixed — 自动 IP 优选：先出测速结果，再写 hosts

**问题**：点开开关后直接 `HostsManager.Apply`（弹 UAC 等用户确认），
期间列表是空的，用户只能干瞪眼，不知道软件在测什么、选出了哪些 IP。

**修复**：改成"先测速、先展示、再写入"：

```
ProbeBest 完成
   ↓
OnProbeFinished(best)          ← 回调，渲染"待写入"行（PageIp.ApplyPreview）
   ↓  Thread.Sleep(350)        ← 给 UI 时间把结果画出来（后台线程）
   ↓
HostsManager.Apply(best)       ← 这一步才弹 UAC
```

写完之后再查一次 `token.IsCancellationRequested || !Settings.AutoHosts`，
防止"用户已经关掉开关，后台还是把 hosts 写回去"。

---

## [2.6.3] - 2026-11-20

### Changed — 仅版本标识更新 / 重新打包（无独立功能改动，补记）

归档产物与 2.6.2 尺寸完全一致（`447,072 B`），SHA256 不同，差异仅在版本标识。
归档目录的「版本说明」没有保存本版变更描述，此处按产物事实补记，不臆造功能项。

---

## [2.6.2] - 2026-11-19

### Fixed — 「自动 IP 优选」开关在两个页面重复出现

**问题**：网页加速页和 IP 优选页各有一个「自动 IP 优选」开关，改的是**同一个设置**
（`Settings.AutoHosts`）。两处都能点，用户不知道以哪个为准。

**修复**：网页加速页只保留跳转入口，开关统一在 IP 优选页

```
自动 IP 优选（hosts）：在「IP 优选」页管理 →
```

点击直接跳转到 IP 优选页（`NavigateTo(4)`）。

### Fixed — 开代理后 hosts 条目变"不可达"但开关还显示"已开启"

**问题**：本地代理和 hosts 优选是两套并行方案。同时开启时**只有代理生效**——
代理收到的是 CONNECT 里的域名，由代理自己解析，不读本地 hosts。
结果 IP 优选页显示三条"不可达"的过期条目，开关却写着"已开启"。

**修复**：开启本地代理时自动关闭 hosts 优选并提示

```csharp
if (HostsManager.IsApplied())
{
    Util.Log("开启本地代理：hosts 优选在代理模式下不生效，已自动关闭");
    _main.SetAutoHosts(false);
    _main.Toast("已开启代理，hosts 优选已自动关闭（代理会自己解析域名）");
}
```

### 界面变化

```
网页加速页
─────────────
[●] 正在加速    127.0.0.1:8899
[○] 全局加速：让命令行工具…也走代理

自动 IP 优选（hosts）：在「IP 优选」页管理 →     ← 只剩跳转，不再有开关
```

## [2.6.1] - 2026-11-19

### Fixed — 「系统代理指向死端口」导致整机断网（豆包反复断网的根因）

**场景**：系统代理被设成 `127.0.0.1:7890`，但 7890 上没有任何程序监听。
Chromium 内核程序（豆包、Chrome、Electron 应用）只认系统代理，
于是每个请求都卡在 TCP `SYN_SENT`，直到超时，界面显示"网络异常"。

**修复前的处理**：`EnvCheck` 能检测到这个状态，但 `FixAll` 对"不是本程序设的代理"
只输出一行"已保留未改动" —— 用户看到了提示却没有修复路径。

**修复后**：用户确认后可以一键关闭。

```csharp
public static string FixAll(List<EnvIssue> issues, int runningProxyPort,
                            bool allowFixForeignDeadProxy = false)
{
    ...
    else if (allowFixForeignDeadProxy)
    {
        k2.SetValue("ProxyEnable", 0);
        k2.DeleteValue("ProxyServer", false);
        MainForm.NotifyProxyChanged();
        sb.AppendLine("✓ 系统代理：已关闭 127.0.0.1:" + deadPort + "（用户确认）");
    }
}
```

确认框会明确说明：

```
⚠ 检测到系统代理指向一个无人监听的端口。
   这种情况会让所有走系统代理的程序（豆包、Chrome 等）全部上不了网。
   这个代理不是本程序设置的，但修复时会一并关闭它（可随时在系统设置里重开）。
```

**实测**：

```
问题数: 1
  - SystemProxyDead | 系统代理指向一个没在运行的端口 |
    127.0.0.1:7890 没有程序监听，所有走系统代理的软件都会连不上网
```

### 完整防护链

| 层 | 机制 |
|---|---|
| 1 | 启动时 `EnvCheck.Run()` 检测死代理 |
| 2 | UI 显示「⚠ 环境问题 N 项」横幅 |
| 3 | 用户确认后一键关闭 |
| 4 | `NotifyProxyChanged()` 立即通知系统刷新 |
| 5 | 本程序自己的代理走所有权语义，绝不碰用户配置 |

## [2.6.0] - 2026-11-19

**按审查清单执行 P1、P2 批次（19 项，完成 13 项）。**

### P1 下载入口链路

**P1-01 仓库页 zip URL**
```
修复前：.../archive/refs/heads/HEAD.zip   → 实测 404
修复后：.../archive/HEAD.zip              → 实测 200
```

**P1-02 RunJob 复用解析结果**
`DownloadJob` 新增 `Resolved` 字段。之前 `RunJob` 重新 `Parse(job.InputUrl)`，
把已转成 archive 的仓库页又解析回 RepoPage（HTML）。

**P1-03 URL 归一化 + Gist**
- 去掉 `?tab=...`、`#readme`、`.git`
- Gist 改为 `<gist url>/download`

实测四种输入：
```
github.com/owner/repo                     → 200
github.com/owner/repo?tab=readme-ov-file  → 200
github.com/owner/repo#readme              → 200
github.com/owner/repo.git                 → 200
```

### P1 下载完整性

**P1-04 单流补写 .ghdl**：新增 `SaveStreamSidecar`（`chunk=-1` 标记单流）

**P1-05 校验 Content-Range 起点**：防止镜像返回错位数据

**P1-06 sidecar 串行化**：加锁 + 唯一临时文件名

**P1-07 FinalizeFile 原子替换**
```csharp
// 修复前：先删旧文件再 move，失败就两头空
File.Delete(SavePath); File.Move(partPath, SavePath);
// 修复后：先 .staged 再 File.Replace
File.Move(partPath, stagedPath);
File.Replace(stagedPath, SavePath, null);
```

**P1-08 SHA256 校验期间显示"正在校验…"**

**P1-09 并发计数**
- `OperationCanceledException` 时 `Active--` 执行两次 → 变负数，**已修**
- 成功后 `backoff` 重置（原来一次抖动就永久 3000ms）
- `pick` 兜底尊重 `MaxConcurrency`

**P1-10 删除竞态**：`Cancelled` 标记，`FinalizeFile` 看到就不落盘

**P1-11 Reset 不打断下载**：旧 client 延迟 60 秒 Dispose

### P1 hosts / IP / UI

**P1-12 404 不再判死**
```csharp
if (status == 403 || status >= 500) 淘汰;   // 只这两种算失败
// 404 视为"节点可用、路径不存在"
```

**P1-14 hosts 全量比较 + 过滤拉黑**

**P1-15 Remove 无托管块直接返回**（不再弹无谓的 UAC）

**P1-16 FixEnvIssues 移出 UI 线程**

**P1-18 PageIp 跨线程 + 防重入 + finally 清标志**

**P1-19 候选上限 12 → 16**

### P2

**P2-01 明文 HTTP 默认端口 80**（之前是 443）

**P2-04 git 只隔离 insteadOf**
```csharp
// 之前：GIT_CONFIG_GLOBAL=NUL（凭据助手、longpaths 全丢）
// 现在：生成"去掉 insteadOf、其余保留"的临时配置
```

### 未完成（下一批）

| ID | 事项 | 原因 |
|---|---|---|
| P1-13 | 探测可取消 | 需重构令牌传递 |
| P2-02 | 代理性能 | 改动面大，需压测 |
| P2-03 | SmartHosts/PAC 一致 | 需构造测试 |
| P3-01/02 | 死代码/细节 | 不影响功能 |

## [2.5.0] - 2026-11-19

**按审查清单执行 P0 批次：代理所有权。这一组会删用户配置，风险最高，优先修。**

### P0-01 把"是否拥有代理"变成单一状态

新增 `AppSettings.ProxyOwned`，`SetSystemProxy` 改成严格的所有权语义：

```csharp
// 开启：没所有权 → 快照用户原配置，标记 ProxyOwned=true
// 关闭：只有 ProxyOwned && ProxyBackupValid 才还原
if (st == null || !st.ProxyOwned || !st.ProxyBackupValid)
{
    Util.Log("当前不是本程序接管的状态，跳过还原（不改动用户配置）");
    return;      // ← 关键：没有所有权就 no-op
}
```

**修复前的致命分支**：
```csharp
else
{
    // 没有快照：按"没有代理"处理
    k.SetValue("ProxyEnable", 0);
    k.DeleteValue("ProxyServer", false);      // ← 用户自己配的代理被直接删掉
    k.DeleteValue("AutoConfigURL", false);    // ← 用户自己的 PAC 也没了
}
```

### P0-02 退出清理只保留一个入口

**之前**：`ReallyExit` 和 `OnFormClosing` 各清理一遍。
第一次执行完所有权标记就清了，第二次走"没有所有权"分支清注册表。

**现在**：
```csharp
public void ReallyExit()
{
    ReallyExitFlag = true;
    // dispose 托盘/定时器
    Close();     // 只关窗口，清理统一由 OnFormClosing 做
}

protected override void OnFormClosing(FormClosingEventArgs e)
{
    if (!_exitCleanupDone)      // 幂等，只执行一次
    {
        _exitCleanupDone = true;
        Proxy?.Stop();
        SetSystemProxy(false);
        ProxyEnv.Disable();
        if (HostsManager.IsApplied()) HostsManager.Remove(out msg);
        Settings.AutoHosts = false;
    }
    base.OnFormClosing(e);
}
```

### P0-03 ProxyEnv 增加快照/恢复

**之前**：
```csharp
// IsEnabled：任何包含 127.0.0.1 的都算"我们设的"
return v.ToString().Contains("127.0.0.1");

// Disable：删除所有包含 127.0.0.1: 的变量
if (v.ToString().Contains("127.0.0.1:")) k.DeleteValue(key);
```
用户自己配的 `HTTPS_PROXY=http://127.0.0.1:7890` 会被误认成我们的，然后被删掉。

**现在**：
- 新增 `EnvProxyOwned` + 4 组快照（`BackupEnvHttp/Https/All/NoProxy` + 各自 `Existed` 标志）
- `IsEnabled` 只认 `EnvProxyOwned && 值包含 127.0.0.1:我们的端口`
- `Disable` 没有所有权直接 return

### P0-04 残留清理只认自己的代理

**之前**：
```csharp
if (srv.ToString().Contains("127.0.0.1:8"))   // ← 泛匹配，8080/8888 都会被误伤
```

**现在**：
```csharp
bool fixedProxyOurs = IsOurProxyString(srv, ourPort);           // 精确比对端口
bool pacOurs = pac.Contains("127.0.0.1:" + ourPort + "/proxy.pac");

// 别人的 PAC / 代理：只记录，绝不删
else if (pac != null) Util.Log("检测到非本程序的 PAC（" + pac + "），保持不动");
```

`EnvCheck.FixAll` 的 `SystemProxyDead` 分支同理。

### 实测验证（用户代理 127.0.0.1:7890 场景）

```
18:14:27  检测到非本程序的系统代理（127.0.0.1:7890），保持不动
18:14:29  代理所有权：接管系统代理（原 ProxyEnable=1, ProxyServer=127.0.0.1:7890）
18:14:44  检测到本程序残留的 PAC（http://127.0.0.1:8899/proxy.pac），还原
18:14:44  代理所有权：已还原用户原有系统代理
```

## [2.4.4] - 2026-11-19

### Changed — hosts 更新按"当前质量"决定要不要换，IP 没变就不写文件

**用户要求**：
> 进行 IP 更新时，如果检测到的新 IP 和原来写入的 IP 一样就不动；
> 如果 IP 质量更佳就变换（比较的是**当时测的质量**，不是之前测的）。

**实现**

```
① 先测 hosts 里当前正在用的 IP（网页评估器，1 轮，含 TTFB）
   ├─ 质量 >= 70 分  → 沿用，不测其他候选          （耗时约 1-2 秒）
   └─ 质量 < 70 分 / 已失效 → 进入 ②

② 完整优选（12 个候选并行测速）                    （耗时约 5-10 秒）
   └─ 得到当前最优 IP

③ 写文件前比对：每个域名的 IP 都和现有记录一致？
   ├─ 一致 → 跳过写入，不弹 UAC
   └─ 有变化 → 写入 hosts
```

日志会明确写出每一步的决策：

```
hosts 沿用：github.com → 20.205.243.166（质量 96.0 分，达标）
hosts 需重测：api.github.com 的现有 IP 20.27.177.114 质量 52.3 分，低于 70 分
hosts 优选 api.github.com → 20.205.243.168（5 个可用）
hosts 优选：所有域名 IP 与现有记录一致，跳过写入
```

### 为什么之前慢

| 阶段 | 之前 | 现在 |
|---|---|---|
| 现有 IP 检查 | 无（每次都全量重测） | 6 个并发，约 1.5 秒 |
| 域名测速 | **总是** 6 × 12 候选 | **只测不达标的域名** |
| TLS 复检 | 串行 6 × 4 秒 = 24 秒 | 并行，4 秒封顶 |
| 写 hosts（UAC） | 每次都弹 | **IP 没变就不写** |
| **典型耗时** | **10-30 秒** | **1-2 秒（IP 都好的时候）** |

慢的三个原因都消掉了：
1. 不管好坏都全量重测 → 现在先验现有 IP，好就停
2. TLS 复检串行 → 改并行
3. IP 没变也要写文件、弹 UAC → 现在比对后跳过

### 关于"不要动原来的 IP"

`WriteViaPowerShell` 的实现一直是**只替换我们自己的托管块**：
```csharp
// 逐行读原文件
foreach (string l in lines)
{
    if (t == BeginMark) { skipping = true; continue; }
    if (t == EndMark)   { skipping = false; continue; }
    if (!skipping) keep.Add(l);      // 托管块以外的行原样保留
}
```
你自己在 hosts 里加的任何条目不受影响。

## [2.4.3] - 2026-11-19

### Changed — hosts 更新改为增量，不再全量重写

**之前**：每次更新都重新测速全部 6 个域名，然后整个托管块重写。
哪怕 5 个域名的 IP 都还很好，也会被换成重新测出来的（可能更差的）结果。

**现在**：先检查现有 IP 还能不能用

```csharp
foreach (string domain in WebDomains)
{
    if (hosts 里有这个域名的 IP
        && IpProbe.TcpProbe(ip, 443, 1500, out ms) && ms <= 800)
    {
        result[domain] = ip;    // 保留，不参与测速
        continue;
    }
    // 不通 / 过慢 / 本来就没有 → 才去重新优选
}
```

日志会写明：
```
hosts 增量：github.com 沿用现有 IP 140.82.116.3（214ms）
hosts 增量：api.github.com 的现有 IP 20.27.177.114 不通，重新优选
```

**「刷新 IP」按钮例外**：它传 `forceReProbe=true`，强制全部重测——
用户点刷新就是想要新结果，沿用旧的没有意义。

### Fixed — 写入慢：TLS 复检从串行改并行

**之前**（v2.4.1 加的 TLS 复检）：
```csharp
foreach (var kv in best) {           // 串行
    TlsHandshakeAsync(...).GetAwaiter().GetResult();   // 每个最多 4 秒
}
// 6 个域名 × 4 秒 = 最坏 24 秒
```

**现在**：
```csharp
Parallel.For(0, keys.Count, delegate (int i) {
    // TCP 快速筛 + TLS 握手验证
});
// 总耗时 ≈ 最慢的那一个，4 秒封顶
```

### 写入耗时对比

| 阶段 | 之前 | 现在 |
|---|---|---|
| 现有 IP 检查 | 无（全量重测） | 6 个并发 TCP，约 1.5 秒 |
| 域名测速 | 6 个 × 12 候选（并行） | **只测需要更新的**，没有就跳过 |
| TLS 复检 | 串行 6 × 4 秒 = 24 秒 | **并行，4 秒封顶** |
| 写 hosts（提权） | 1 秒 | 1 秒 |
| **合计** | **约 10-30 秒** | **约 2-6 秒**（且 IP 好时可能完全跳过测速） |

## [2.4.2] - 2026-11-19

### Fixed — 回退 DNS 之后永远不会自动恢复

**问题现场**（用户 13:42 的检测报告）：
```
[3/5] ❌ hosts 无对应记录，直接走公网 DNS 解析
[4/5] [通] 20.205.243.166  115 ms
[5/5] B 良好（114ms，TLS MATCH）
```

hosts 是空的，网络其实已经恢复（DNS 给的 IP 能用），但**没人把它写回去**。

时间线：
```
13:29  hosts=20.6.7.17    不可用
13:35  hosts 无记录        回退 DNS ✓（这一步是对的）
13:42  hosts 仍无记录      网络恢复了，但没有触发重新写入
```

**根因**：健康检查里这一行

```csharp
if (!HostsManager.IsApplied()) return;   // hosts 空了就直接跳过
```

hosts 一旦被回退成空，健康检查就认为"没有需要维护的东西"，**永远不再尝试写入**。
用户看到「自动 IP 优选」开关还是开着的，以为在加速，其实完全没生效。

**修复**：区分两种"hosts 为空"的情况

```csharp
if (!HostsManager.IsApplied())
{
    // 开关开着但 hosts 空 = 之前回退过 DNS，网络恢复后要补写
    if ((DateTime.Now - _lastHealthRetry).TotalMinutes < 10) return;  // 10 分钟冷却
    _lastHealthRetry = DateTime.Now;
    Util.Log("hosts 健康检查：优选开关是开着的但 hosts 为空（之前回退过 DNS），尝试重新写入");
    ApplyHostsNow(false, token);
    return;
}
```

冷却和"发现坏 IP 重测"共用同一个计时器，避免频繁弹 UAC。

### 现在的 hosts 生命周期（完整）

| 状态 | 触发 | 行为 |
|---|---|---|
| 开关打开 | 用户点击 | 测速 → 写入 |
| 有 IP 失效 | 每分钟健康检查 | 重测替换 |
| IP 建连 > 800ms | 每分钟健康检查 | 重测替换 |
| **全部 IP 不可用** | 重测结果为空 | **回退 DNS（删 hosts）** |
| **hosts 为空但开关开着** | **每分钟健康检查** | **10 分钟冷却后重新尝试写入** ← 本次修复 |
| 关闭开关 / 退出 | 用户操作 | 删除 hosts |

## [2.4.1] - 2026-11-19

### Fixed — 选了一个 TLS 校验失败的 IP，却跳过延迟低 6 倍的优秀节点

**问题现场**（用户 13:24:57 的检测报告）：
```
hosts:  140.82.116.3    →  712 ms，抖动 1004 ms，TLS FAIL，D 差（46 分）
DNS:    20.205.243.166  →  113 ms，抖动 4 ms，TLS MATCH，A 优秀（96 分）
```

一个 TLS 都握不上的节点被写进 hosts，而同一时刻 DNS 给的 A 级节点被跳过。

**根因**：写入前的复检只看 **TCP 通不通**

```csharp
// 修复前
if (!IpProbe.TcpAlive(kv.Value, 443, 1500)) { 剔除 }
```

`140.82.116.3` 的 TCP 是通的（214ms），所以通过了复检；
但它的 TLS 校验 FAIL、抖动 1004ms，实际体验极差。

**修复：复检升级为两级**

```csharp
// ① TCP 快速筛（1.5 秒）
if (!IpProbe.TcpAlive(ip, 443, 1500)) { 剔除; continue; }

// ② TLS 握手验证（4 秒）—— 新增
SslStream ssl = IpProbe.TlsHandshakeAsync(ip, host, 4000).GetAwaiter().GetResult();
if (ssl == null) { 剔除; }     // 证书不匹配 / 握手失败 / 超时
else ssl.Dispose();
```

日志会明确区分两种失败：
```
写入前复检：github.com → 140.82.116.3 TCP 不通，剔除
写入前复检：github.com → 140.82.116.3 TLS 握手失败，剔除
```

### 时间线补充说明

同一份报告里还有个细节：
```
13:29  hosts=20.6.7.17  → 不可用
13:35  hosts 无记录     → 已回退公网 DNS ✓
13:38  DNS=20.205.243.166 A 优秀（114ms）
13:38:34 之后同一 IP 持续不通
```

**13:35 那次"hosts 无记录"说明回退逻辑生效了**——所有优选 IP 都不可用时自动交还 DNS。
但 13:38 之后网络继续恶化，连 DNS 给的 IP 也开始不通，这是链路本身在断，不是选路问题。

## [2.4.0] - 2026-11-19

代码重构：消除多轮迭代累积的重复实现。**行为完全不变**，只是把散落的逻辑收敛。

### Removed — 死代码 85 行

| 函数 | 行数 | 引用次数 |
|---|---|---|
| `IpPicker.TlsProbeAsync` | 53 | 0 |
| `IpPicker.TcpPingAsync` | 32 | 0 |

两个都是早期版本留下的，早被 `HttpProbeAsync` 取代，一直没人删。

### Added — `IpProbe` 公共探测层（104 行）

把散在 8 个地方的「TCP 连接 + 超时 + Close」和 4 处证书校验回调收敛成一处：

```csharp
public static class IpProbe
{
    Task<TcpClient> ConnectAsync(ip, port, timeoutMs, ct)   // 失败返回 null
    bool TcpAlive(ip, port, timeoutMs)                       // 同步版
    bool TcpProbe(ip, port, timeoutMs, out int elapsedMs)    // 带耗时
    SslStream CreateVerifiedSsl(Stream inner)                // 强制校验证书
    int ParseStatusCode(string head)
}
```

**替换的重复实现**

| 位置 | 原来 | 现在 |
|---|---|---|
| `MainForm.TcpAlive` + `TcpProbe` | 22 行 | `IpProbe.TcpProbe` |
| `HostsUtil.TcpOk` | 12 行 | `IpProbe.TcpAlive` |
| `HostsManager.MeasureEntries` 内联 | 16 行 | `IpProbe.TcpProbe` |
| `IpPicker.IsTcpReachableAsync` | 12 行 | `IpProbe.ConnectAsync` |
| `IpQuality` 证书回调 | 10 行 | `IpProbe.CreateVerifiedSsl` |
| `WebIpQuality` 证书回调 | 10 行 | `IpProbe.CreateVerifiedSsl` |
| `IpQuality.ParseStatusCode` | 12 行 | `IpProbe.ParseStatusCode` |
| `WebIpQuality.ParseStatusCode` | 12 行 | `IpProbe.ParseStatusCode` |

**最大的收益是安全**：「证书必须完全有效」这条规则以前要在 4 个地方各写一遍，
漏改一处就留个洞。现在只有 `IpProbe.CreateVerifiedSsl` 一个实现。

### 行数变化

```
重构前  10,280 行
重构后  10,258 行   (-22)
```

总行数几乎没变（新增的 IpProbe 抵消了删除的重复），但**重复代码从 8 处降到 1 处**。
这次的目标不是减少行数，是消除"同一个逻辑散在多处、改一处漏三处"的风险。

### 回归验证（全部通过）

```
断点续传    URL 不同 → test (2).bin        ✓
hosts 优选  候选 12 个，全部实测              ✓
网页评估    12 个候选正常评分/淘汰            ✓
```

## [2.3.4] - 2026-11-19

### Fixed — 健康检查只看"通不通"，1122ms 的 IP 被判定为健康

**问题现场**（用户 13:29 的检测报告）：
```
hosts 记录:  20.6.7.17     ← 记忆库把它找回来了 ✓
443 测试:    [通] 1122 ms
质量报告:    0/1 不可用
```

`20.6.7.17` 在 13:17 时是 **A 级 96 分（116ms）**，现在劣化到 **1122ms**——
慢了 10 倍，网页要等十几秒才出来。

但健康检查只判断「TCP 通不通」，1122ms 算"通"，所以**不触发重测**，
用户就一直用着这个劣化节点。

**修复：健康检查增加延迟阈值**

```csharp
const int SLOW_MS = 800;
foreach (Entry e in entries)
{
    int ms;
    bool ok = TcpProbe(e.Ip, 443, 2500, out ms);   // 现在会返回建连耗时
    if (!ok)            { unhealthy = true; break; }   // 连不上
    if (ms > SLOW_MS)   { unhealthy = true; break; }   // 连得上但太慢
}
```

日志会明确区分：
```
hosts 健康检查：20.6.7.17 的 443 已不通，立即重新优选
hosts 健康检查：20.6.7.17 建连 1122ms 过慢（>800ms），重新优选
```

### Fixed — 防重测风暴

如果当前网络所有候选都慢（比如整体劣化），健康检查会每分钟触发一次重测，
每次重测都要弹 UAC —— 用户会被弹窗刷屏。

加了 **10 分钟冷却**：
```csharp
if ((DateTime.Now - _lastHealthRetry).TotalMinutes < 10) return;
```

### 验证 — 记忆库确认生效

用户 13:29 的报告显示：`hosts 记录: 20.6.7.17`

这正是 13:17 时测出 A 级 96 分、之后 DNS 再也不返回的那个 IP。
**2.3.3 的「历史高分 IP 记忆库」起作用了**——DNS 不给它，软件把它从记忆里捞了回来。

## [2.3.3] - 2026-11-19

### Added — 历史高分 IP 记忆库

**问题**（用户提供的 13:13~13:21 完整时间线）：

```
13:17  DNS 给 20.6.7.17      A 级 96 分（116ms / 抖动 6ms）
13:18  DNS 给 20.6.7.17      B 级 72 分
13:21  DNS 只给 140.82.116.3 C 级 53 分（3 轮只 1 轮通）
```

DNS 是轮换的——某个时刻给过 A 级节点，之后就不再给了。
如果软件只依赖"当前 DNS 返回什么"，那个曾经验证过的好节点就彻底丢了。

**修复**：每次评估时记住高分 IP（分数 ≥60），下次候选池把它带上重新测。

```csharp
// 评估结束
IpHealthTracker.Remember(host, q.Ip, q.Score);   // 只记 >=60 分的

// 组装候选池（现在是四路来源）
ips.AddRange(KnownIps[host]);              // ① 硬编码
ips.AddRange(await DohAsync(host));        // ② DoH
ips.AddRange(系统 DNS 解析结果);            // ③ 系统 DNS（总是加入）
ips.AddRange(IpHealthTracker.Recall(host)); // ④ 历史高分记忆（新增）
```

每个域名最多记 6 个，重新测速时仍然验证——还能用就继续用，不能用了自然淘汰。

### 时间线验证（来自用户报告）

| 时间 | hosts 指向 | 质量 | 说明 |
|---|---|---|---|
| 13:13 | 20.205.243.166 | D 不可用 | 443 超时 |
| 13:17 | 20.205.243.166 | 117ms 通 | 恢复 |
| **13:21** | **140.82.116.3** | **A 91 分** | **健康检查自动换了 IP** ✓ |
| 13:21 | 140.82.116.3 | C 53 分 | 该 IP 后续不稳定 |

13:21 那次自动切换证明 2.3.1 的「每分钟健康检查」是有效的——
发现旧 IP 不通后立刻重测并替换，没有等 30 分钟。

## [2.3.2] - 2026-11-19

### Fixed — 系统 DNS 能解析到好 IP，但软件从不用它

**问题现场**（用户检测报告）：
```
hosts 记录:  20.205.243.166   443 通但 1123ms，质量 0/1 不可用
DNS 解析:    20.6.7.17        104ms，抖动 7ms，TLS 证书 MATCH，B 良好
```

明明 DNS 给了一个好得多的 IP，软件却死守硬编码列表里的老 IP。

**根因**：
```csharp
// 修复前
if (ips.Count == 0)     // ← 只有 KnownIps 和 DoH 都拿不到时才用系统 DNS
{
    IPAddress[] addrs = await Dns.GetHostAddressesAsync(host);
    ...
}
```
硬编码列表永远非空，所以系统 DNS 分支**永远不会执行**。
运营商 DNS 偶尔返回的新节点（如 `20.6.7.17`）完全进不了候选池。

**修复**：三路来源合并，一起参与测速排序

```csharp
List<string> ips = new List<string>();
ips.AddRange(KnownIps[host]);            // ① 硬编码已知节点
ips.AddRange(await DohAsync(host, ct));  // ② DoH（防污染）
foreach (IPAddress a in await Dns.GetHostAddressesAsync(host))  // ③ 系统 DNS（总是加入）
    if (a.AddressFamily == InterNetwork && !ips.Contains(...)) ips.Add(...);
```

### 说明
`20.6.7.17` 是 DNS 轮换的结果——GitHub 的 DNS 会按地理位置/负载返回不同节点，
每次解析可能不同。所以软件不能只依赖某一时刻的固定列表，
必须每次都把"当前 DNS 实际给出的地址"纳入候选一起测。

## [2.3.1] - 2026-11-19

### Fixed — hosts 写入失效 IP 后网页完全打不开，且软件无感知

**问题现场**（用户提供的检测报告）：
```
hosts 记录:  20.205.243.166 github.com
443 测试:    [不通] 20.205.243.166  超时无响应
DNS 解析:    20.247.166.64（但 hosts 优先，浏览器仍走死 IP）
结果:        github.com 打不开，界面却显示"正常"
```

**根因**：hosts 是静态映射，写进去之后浏览器就一直用它。
优选 IP 可能几分钟内就失效（限流、路由变化、节点下线），
而原来只有 30 分钟一次的定时重测，中间这段时间用户完全打不开，
且没有任何提示。

**三道修复**

**① 每分钟健康检查（新增 `StartHostsHealthCheck`）**
```csharp
// 每 60 秒检查一次 hosts 里的 IP 还能不能连上 443
foreach (Entry e in HostsManager.ReadEntries())
    if (!TcpAlive(e.Ip, 443, 2500)) { dead = true; break; }

if (dead) ApplyHostsNow(false, token);   // 立刻重测替换
```
发现不通就**立即**重新优选，不等 30 分钟。

**② 重测间隔 30 分钟 → 5 分钟**
```csharp
const int REFRESH_MINUTES = 5;
```

**③ 写入前二次验证 + 全部失效时回退 DNS**
```csharp
// 测速结果再快速 TCP 复检一遍（1.5 秒），刚挂掉的当场剔除
foreach (var kv in best)
    if (!TcpAlive(kv.Value, 443, 1500)) best.Remove(kv.Key);

// 一个可用的都没有 → 删掉 hosts，交还公网 DNS
if (best.Count == 0 && HostsManager.IsApplied())
    HostsManager.Remove(out msg);
```
留着一条坏 IP 比没有更糟——浏览器会一直连那个死地址。

### 影响
修复后即使优选 IP 再次失效，也会在 **60 秒内**被发现并替换；
若当前网络所有候选都不可用，会自动回退系统 DNS，不会让用户卡在死 IP 上。

## [2.3.0] - 2026-11-19

**完成开发校验清单里 T-2 ~ T-7 的全部待办。**

### Added — IP 健康度管理（T-2 + T-4）

新增 `IpHealth.cs` / `IpHealthTracker`，给每个 IP 建健康档案：

| 字段 | 用途 |
|---|---|
| `FailStreak` | 连续失败次数，成功一次清零 |
| `TotalFail/TotalOk` | 长期稳定性观察 |
| `LastScore/BestScore` | 判断"跌了多少" |
| `LastSpeedKBps` | 吞吐趋势 |
| `BanUntilTicks` | 拉黑到期时间 |

**规则**
- 连续失败 **3 次** → 拉黑 **10 分钟**（期间不作为候选，避免每次先撞同一个坏 IP 白等 5 秒）
- 分数相对历史最好值跌幅 **> 60%** → 标记退化，排到候选末尾
- 任何一次成功 → 连败清零、解除拉黑（网络会恢复，不能永久封）
- 拉黑到期自动放出，重新参与测速

**接入点**
- `ProxyServer.ConnectUpstream`：连之前用 `Filter()` 剔除拉黑 IP，连成功/失败都上报
- `IpQualityEvaluator` / `WebIpQualityEvaluator`：每次评估结束上报分数和吞吐

### Added — 降级日志（T-5）

下载线路选定后明确记录原因：

```
降级：直连不可用，已自动切换到镜像「ghproxy.net」
线路选择：镜像「ghfast」比直连更快，已优先使用
线路选择：使用直连（2 条候选可用）
```

不再出现"悄悄用镜像，用户以为在直连"的情况。

### Added — 连接池可重建（T-6）

`HttpEngine.Client` 从 `readonly` 改为可重建，新增 `HttpEngine.Reset()`：

```csharp
public static void Reset()
{
    HttpClient old = _client;
    _client = CreateClient(60);   // 全新 handler + 空连接池
    old?.Dispose();
}
```

「刷新 IP」现在会调用它——彻底丢弃指向旧 IP 的连接，比只清 DNS 更彻底。

### Added — IPv6 探测后择优（T-7）

策略从"完全不用 IPv6"升级为"测通才用"：

```
解析 AAAA 记录
  → 最多取 2 个地址做 443 TCP 连通测试（3 秒超时）
  → 只有真实连通的才加入候选
  → 连不通的直接跳过，不浪费任何等待时间
```

这样既保留了 IPv6 更快时的收益，又不会重蹈"AAAA 有记录但完全不通导致长时间卡住"的坑。

### 清单状态

`docs/双模式开发校验清单.md` 中 **63 个检查项全部标记为已实现**，无剩余待办。

## [2.2.1] - 2026-11-19

### Added — 双模式开发校验清单
新增 [docs/双模式开发校验清单.md](docs/双模式开发校验清单.md)，把「IP 优选直连」和「镜像多线程下载」
两套模式的职责边界、7 类 IP 直连坑位、3 类镜像坑位、兜底降级和安全合规逐条列出，
每条都标注了「已实现 / 部分实现 / 未实现」和对应代码位置，供后续开发自查。

### Fixed — 对照清单核查时发现的两个真问题

**① `HttpEngine` 全局关闭了证书校验**
```csharp
ServicePointManager.ServerCertificateValidationCallback = delegate { return true; };  // 删掉
```
整个下载通道（包括第三方镜像）都不验证证书，镜像被劫持时下回来的就是攻击者的文件。
现在走 .NET 默认校验；证书有问题的镜像会在探测阶段被淘汰，而不是悄悄接受。

**② 连接池 / DNS 缓存不失效**
- 新增 `ServicePointManager.DnsRefreshTimeout = 30000`：hosts 换 IP 后 30 秒内生效
- 「刷新 IP」自动执行 `ipconfig /flushdns`，解决"IP 换了但速度没变"

### Added — SHA256 完整性校验
- 下载完成后**总是**计算文件 SHA256 并记录到日志和任务信息
- 如果调用方设置了 `DownloadJob.ExpectedSha256`，完成前严格比对，
  不一致直接判失败（不把坏文件交给用户）
- 长度校验保留，作为第一道闸

## [2.2.0] - 2026-11-19

**根据用户提供的 v2.1.9 完整测试报告（15 个缺陷，2 个 P0）逐个修复。**

### Fixed — P0

**BUG-01 断点残片复用导致"下载完成但内容损坏"**
- 原来只看 `.part` 是否存在就直接续传，来路不明的残片会被当作续传起点，
  拼出的文件长度刚好对得上，`FinalizeFile` 只校验长度，于是判定"完成"但内容是错的。
- 新增 `CanTrustResume()`：必须同时满足「`.ghdl` 存在」+「记录的 URL 与本次完全一致」才允许续传。
- 有 `.part` 但断点不可信 → **强制换名**（`档案 (2).zip`），脏残片留在原地由用户处理。
- 实测：`--resume-test` 第 3 项从 `test.bin` 变为 `test (2).bin` ✓

**BUG-02 关闭优选后的竞态：hosts 被写回、定时器复活**
- 新增 `_hostsCts`（CancellationTokenSource）；`SetAutoHosts` 每次调用先取消上一轮在飞任务并 Dispose 定时器。
- `ApplyHostsNow` 全链路检查令牌：测速前后、写 hosts 前都验证「是否仍开启」。
- 后台完成回调也先检查 `Settings.AutoHosts` 才创建 30 分钟定时器。

### Fixed — P1

**BUG-03 关闭网页加速不停 hosts 定时器**
- `ToggleProxy(false)` 改为统一调用 `SetAutoHosts(false)`，一次把「删 hosts + 取消任务 + 停定时器」做全。

**BUG-04 0 个可用仍写入 hosts**
- `IpPicker` 不再把全部候选回填成"可用"。新增 `allowFallback` 参数：
  - hosts 优选传 `false`（只用真正验证过的）
  - 代理传 `true`（允许兜底试一下）
- 0 可用时日志明确写「候选全部不可用，返回空（不写入 hosts）」。

**BUG-05 单流下载无超时，可无限卡 0 字节**
- `SingleStreamAsync` 的每次 `ReadAsync` 增加 **25 秒无数据超时**，超时抛 `TimeoutException` 切换到下一条线路。

**BUG-06 单流下载进度恒 0%**
- 每 400ms 按 `DoneBytes / TotalBytes` 更新 `job.Progress`，进度条正常推进。

**BUG-07 启用 PAC 不备份，关闭时删掉用户原代理**
- 启用前快照 `ProxyEnable` / `ProxyServer` / `AutoConfigURL` / `ProxyOverride` 到 Settings。
- 关闭时原样写回；只在首次开启时快照（重复开启不会把我们的值备份进去）。

**BUG-08 全局 git insteadOf 覆盖程序选的镜像**
- `GitHelper.RunAsync` 增加 `GIT_CONFIG_GLOBAL=NUL` + `GIT_CONFIG_NOSYSTEM=1`，
  彻底隔离用户全局配置，克隆只走程序 `-c` 传入的镜像。

### Fixed — P2 / P3

- **BUG-09**：URL 不同强制换名（已在 BUG-01 中一并修复）
- **BUG-10**：镜像候选按最终 URL 去重，不再出现两条相同地址
- **BUG-11**：「刷新 IP」不再偷偷开启优选——优选关着时只清线路缓存，不动 hosts
- **BUG-12**：网页加速页的 hosts 开关也以 `HostsManager.IsApplied()` 为准，与 IP 页一致
- **BUG-13**：补充注释说明「退出时清 hosts」是设计行为，启动恢复逻辑仅兼容旧版本
- **BUG-14**：`settings.json` 改为**原子写**（临时文件 + `File.Replace` + `.bak`），
  避免写一半崩溃导致配置丢失
- **BUG-15**：保存目录不可用时不再静默改存 C 盘，会在任务信息里明确提示

### 验证记录
```
--resume-test
1) 无任何文件        -> test.bin
2) 断点 url 相同     -> test.bin        (应等于 test.bin)
3) 断点 url 不同     -> test (2).bin    (应换名)   ← 修复前是 test.bin
```

## [2.1.9] - 2026-11-18

### Fixed — IP 优选开关"打不开"（点开又自己弹回去）
两个原因叠在一起：

**① 刷新时机错了**
```csharp
// 错的
_sw.Changed += delegate { SetAutoHosts(_sw.On); RefreshAll(); };
```
`SetAutoHosts(true)` 内部是 `Task.Run` 异步写 hosts，但 `RefreshAll()` 下一行就执行了——
此时 hosts 还没写，读到"空"，于是按"hosts 为准"的规则把开关拨回关闭。

**② 状态同步规则太激进**
```csharp
// 错的：只看 hosts 有没有内容
_sw.On = applied && Settings.AutoHosts;
```
正在写入的这段时间里 `applied=false`，开关就被误判成"应该关"。

修法：引入 `_writing` 标志区分三种状态

| 状态 | 开关显示 |
|---|---|
| `applied=true` | 开 |
| `applied=false` 且正在写入 | 保持用户点的状态 + 显示"正在测速并写入…" |
| `applied=false` 且不在写入 | 关 + 提示"写入未成功（可能是管理员权限被拒绝）" |

并且 `SetAutoHosts` 增加了 `onDone` 回调，UI 只在**真正写完**之后才刷新。

### 说明
「自动推荐」是**下载线路模式**，和 IP 优选是两个独立功能，互不影响。
如果开自动推荐时 IP 优选打不开，是上面这个 bug，不是功能冲突。

## [2.1.8] - 2026-11-18

### Changed — hosts 生命周期跟着"加速状态"走
用户的要求：**不再加速时，hosts 里不该留着本程序写的东西。**

三处联动清理：

**① 关闭「网页加速」时**
```csharp
_main.Settings.AutoHosts = false;
if (HostsManager.IsApplied()) HostsManager.Remove(out msg);
```
关掉代理 = 不再加速，hosts 条目一并撤掉，避免"以为关了其实 DNS 还被改着"。

**② 软件正常退出时**
```csharp
protected override void OnFormClosing(...)
{
    Proxy.Stop(); SetSystemProxy(false); ProxyEnv.Disable();
    if (HostsManager.IsApplied()) HostsManager.Remove(out msg);   // 新增
    Settings.AutoHosts = false;
}
```

**③ 启动时补清理"孤儿 hosts"**
上次退出时如果被 UAC 挡掉 / 进程被强杀，托管块会残留，而设置里已经是 false。
新增 `CleanupOrphanHosts()`：启动时发现「设置关着但 hosts 有托管块」就清掉。

实测日志：
```
23:17:21  检测到残留的 hosts 托管块（设置里已关闭优选），清理
23:17:21  孤儿 hosts 已清理
清理后托管块: 0
```

### 说明
退出时清理 hosts 需要管理员权限，如果 UAC 点「否」会失败——这时靠第 ③ 条在下次启动时兜底。

## [2.1.7] - 2026-11-18

### Fixed — hosts 测速从 23 秒降到 9 秒
`ProbeBest()` 原来是**串行**遍历 6 个域名，每个最多等 12 秒，最坏 72 秒。
用户看到的就是"正在写入…"卡很久。

改成并行：6 个域名同时开跑，总耗时 ≈ 单个域名。
实测：

```
改之前：  23 秒（6 个域名轮流）
改之后：   9 秒（并行）
```

### Fixed — 开关状态与 hosts 实际情况不同步
用户手动删掉 hosts 托管块后，设置里 `AutoHosts` 还是 `true`，
界面继续显示「已开启」，但实际什么都没生效。

现在 `RefreshAll()` 以 `HostsManager.IsApplied()` 为准：

```csharp
bool applied = HostsManager.IsApplied();
_sw.On = applied && Settings.AutoHosts;   // 两者都成立才算开启
```

hosts 里没有条目时直接显示「hosts 里没有本程序的条目（未生效）」。

### 验证过的行为
- **自动推荐**：正常。日志实测 4 条候选里选中最快的 → `ghproxy.net（1453ms），独占 16 并发`
- **hosts 移除**：关掉开关后完全清空，`grep -c` 结果为 0，非注释行为空

## [2.1.6] - 2026-11-18

### Added — 网页/API 专用评估器（`WebIpQualityEvaluator`）
和 2.1.5 的下载类评估器分开，两套规则各管各的。

**为什么必须分开**：实测同一时刻、同一台机器——

```
网页类最优  140.82.113.3     总分 80.4   TTFB 367ms
下载类最优  185.199.110.133  总分  9.3   25 KB/s
```

两个最优解完全不同。一个首包快但带宽差的节点适合开网页、不适合下大文件；
反过来也一样。用同一套分数选，必然有一边选错。

**前置过滤**（与下载类相同）
- TCP 443 连通
- TLS 握手成功 + 证书链完全有效
- HEAD 请求返回非 4xx/5xx（301/302 允许）
- 3 轮中任何一轮失败整体淘汰

**打分（总分 100）**
| 项 | 分值 | 依据 |
|---|---|---|
| TLS + TTFB | 55 | 握手完成到收到响应首字节，300ms 内满分、3000ms 归零 |
| 延迟抖动 | 20 | 3 轮 TTFB 极差，30ms 内满分、800ms 归零 |
| TCP RTT | 15 | 连接建立耗时，40ms 内满分、800ms 归零 |
| 传输丢包 | 10 | 3 轮 TTFB 的最慢/最快比值（某轮骤增 = 丢了包在重传） |

**实现要点**
- 用 **HEAD** 请求，不拉正文，测 3 轮流量也几乎无感
- 全部异步 + 并发限流，不阻塞 UI
- 只用 .NET 原生 API

### 实测（github.com，12 个候选）
```
140.82.113.3    总分 80.4  | TTFB 367ms (53.6/55)  抖动 350ms (11.7/20)  RTT 245ms  丢包 (4.1/10)
20.27.177.113   总分 65.0  | TTFB 327ms (54.5/55)  抖动 723ms ( 2.0/20)  RTT 423ms  丢包 (1.1/10)
140.82.112.3    总分 54.9  | TTFB 900ms (42.8/55)  抖动1656ms ( 0.0/20)  RTT 257ms  丢包 (1.4/10)
```

12 个里 9 个被前置过滤淘汰（TCP 超时 / TLS 超时 / 连接被关），
说明当前链路质量确实很差——不是评估器太严，是候选真的连不上。

## [2.1.5] - 2026-11-18

### Added — IP 质量评估器（`IpQualityEvaluator`）
按"下载类 CDN 节点"的实际使用场景设计的评分体系，替换原来只看握手延迟的粗糙判断。

**前置过滤（不满足直接淘汰）**
- TCP 443 必须连通
- TLS 握手必须成功，**证书链完全有效**（域名不匹配直接淘汰）
- HTTP 状态必须是 200/206，403 直接淘汰
- 3 轮采样中任何一轮失败（超时 / 无正文 / 异常）整体淘汰

**打分（总分 100）**
| 项 | 分值 | 依据 |
|---|---|---|
| 大包传输速度 | 60 | 真实下载 512KB 的平均速度，2048 KB/s 封顶 |
| 传输稳定性 | 20 | 按 32KB 窗口采样，最慢窗口/最快窗口的比值（丢包会让它骤降） |
| TCP RTT | 10 | 连接建立耗时，40ms 内满分、800ms 归零 |
| 延迟抖动 | 10 | 3 轮 RTT 的极差，5ms 内满分、200ms 归零 |

**实现要点**
- 全程 HTTPS 真实请求，**不用 ICMP ping**
- 下载类域名自动使用真实文件路径（`raw` → `MASTER` 文档、`codeload` → 打包接口），
  避免 `/` 返回 404 导致全被误淘汰
- 异步 + 并发限流（默认 6），支持批量 IP 输入
- 只用 .NET 原生 API（`System.Net.Sockets` + `System.Net.Security`）

### 说明
"丢包与重传"这一项 .NET 没有直接 API，用**传输窗口速度的稳定性**作为代理指标：
真实丢包会让某些窗口速度骤降到接近 0，比值就会很差。实测一个劣化链路：

```
185.199.110.133  总分 9.3  | 速度 25 KB/s (0.7/60)  稳定 0.1/20  RTT 157ms  抖动 225ms
185.199.111.133  总分 7.0  | 速度 28 KB/s (0.8/60)  稳定 1.4/20  RTT 442ms  抖动 994ms
185.199.109.133  总分 3.1  | 速度 15 KB/s (0.4/60)  稳定 2.7/20  RTT 1578ms 抖动 4298ms
185.199.108.133  淘汰（第 2 轮无正文，间歇性断流）
```

## [2.1.4] - 2026-11-18

### Fixed — 安全
- **IP 优选时的 TLS 探测原来忽略所有证书错误**（`delegate { return true; }`），
  意味着任何 IP 只要能完成 TLS 握手就会被判为"可用"。
  DNS 污染返回的劫持 IP 也会通过，被写进 hosts 后用户会被导向假站点。
- 现在要求证书链完全有效（`SslPolicyErrors.None`），域名不匹配直接判失败。
- 实测：修复后 `api.github.com` 的优选结果从 `20.27.177.114` 变成 `20.205.243.168`，
  说明确实过滤掉了不合格的候选。

### 说明
`57.155.223.240` 这类"看起来不像 GitHub"的 IP 通过了验证，是因为它确实是合法的：
证书 `CN=github.com` 由 Sectigo 签发、PTR 也指向 github.com，只是不在旧的硬编码列表里。

## [2.1.3] - 2026-11-18

### Changed — IP 优选页排版
- 标题旁增加**状态胶囊**（已开启 / 已关闭），开开关一眼能看出来
- 三个按钮从标题区挪到卡片右侧、统一基线：
  - **刷新 IP** —— 蓝底主操作
  - **还原 hosts** —— 红框（破坏性操作，视觉上区分开）
  - **编辑 hosts** —— 普通灰框
- 「上次更新」文字缩短为 `上次更新 11-18 21:52 · 每 30 分钟自动刷新`，
  不再被裁切
- 去掉重复的"测速中"提示（列表每行已经显示）

## [2.1.2] - 2026-11-18

### Added
- **「编辑 hosts」按钮**（IP 优选页）：用管理员权限的记事本直接打开 hosts，
  改完 Ctrl+S 就能保存，不用自己去 `C:\Windows\System32\drivers\etc` 里翻
- **「还原 hosts」按钮**：把 hosts **整体恢复成 Windows 初始状态**
  （只剩注释、没有任何条目），原文件自动备份成 `hosts.bak-时间戳`

### Changed
- 「还原 hosts」的语义变了：以前只删本程序写入的托管块（保留用户自己的条目），
  现在按需求改成整体重置。两者都会先弹确认框说明"你自己的条目也会被清掉"

## [2.1.1] - 2026-11-18

### Added
- **下载卡片显示直连实际使用的 IP**：状态行末尾追加 `· IP 20.27.177.113`，
  能直接看出"IP 直连"模式下到底连的哪个地址（开了 hosts 优选时就是优选 IP）
- **「刷新 IP」按钮**（IP 优选页）：清空代理的优选缓存 + 重新测速写 hosts，
  之后新开的连接就会走新选出的 IP，不需要重启软件

### Fixed
- 下载走"盲试"分支（探测全失败时）会崩在 `保存失败：文件名不能为 null`——
  文件名和保存路径的计算被放在了盲试 return 之后
- 环境自检把**自己写入的 hosts 优选块**当成"用户写死的坏 IP"反复报警，
  现在会跳过 `# >>> GitHubBooster (auto-managed) >>>` 这一段
- 下载卡片的 IP 文字被卡片底部裁切，改为合并到状态行

## [2.1.0] - 2026-11-18

这一版解决了一个**架构层面的副作用**：加速 GitHub 不该让整台电脑的网络都绕一圈。

### Changed — 系统代理改用 PAC（重大变更）
- 以前：`ProxyServer = 127.0.0.1:8899`，**所有应用**的流量都进代理。
  非 GitHub 域名虽然原样直通，但多了一跳、多一次 DNS、多一条长连接，
  豆包 / Electron 这类几十个并发长连接的应用会"能连上但用不了"。
- 现在：`AutoConfigURL = http://127.0.0.1:8899/proxy.pac`，
  PAC 里只对 GitHub 域名返回 `PROXY 127.0.0.1:8899`，其余一律 `DIRECT`。
- 收益：
  - 非 GitHub 流量完全不进代理，零影响
  - **代理挂掉时 PAC 拿不到，Windows 自动退回直连**——最多 GitHub 打不开，
    不会再出现"有网却整机上不了网"

### Removed — 不再设置 WinHTTP 代理
- `netsh winhttp set proxy` 只影响 Windows 更新和系统服务，加速 GitHub 不需要它
- 它就是两次"有网却上不了网"的真凶（注册表关了但 WinHTTP 还指着死端口）

### Added — IP 优选页
- 新增导航页，列出 hosts 里正在生效的每条记录：域名 / IP / 实时延迟 / 健康状态
- 显示上次更新时间，"重新测速"一键重测并重写 hosts
- 延迟着色：<200ms 绿、<600ms 黄、更高红

### Added — 修复网络工具
- `修复网络.cmd`：独立于软件的应急脚本，双击自动提权
- 一次做完四件事：关系统代理、重置 WinHTTP、清环境变量、刷新 DNS
- 软件被强杀、又不想打开它的时候用这个

### Fixed
- **代理异常退出后系统代理残留导致整机断网**：
  - 启动清理补上 WinHTTP 这一层（之前只清 WinINET）
  - 新增看门狗：每 5 秒检查，配置说该开但代理实际停了就立刻还原系统代理
- 侧栏「IP 优选」和「关于」的点击指向互换（两个页面互相跳错）
- IP 优选页标题与"测速中"文字重叠

## [2.0.0] - 2026-11-08

这一版把「能用」变成了「可预期」：下载不再莫名失败，线路策略可以自己选，
网页连通性不再依赖某个程序认不认代理。

### Added — 下载线路策略
- 设置页新增**三选一**：`自动推荐` / `只用 IP` / `只用镜像`，默认自动
- **自动**：测速后选最快的那条线路，独占全部并发（其余仅作故障备用）
- **只用 IP**：只走直连，配合 hosts 优选的 IP，单线路多连接分块
- **只用镜像**：多条镜像分摊带宽，完全不碰 `github.com`
- 下载 / 克隆 / 网页加速三页**右上角显示当前线路**，副标题随模式变化

### Added — hosts 自动 IP 优选
- 把 GitHub 网页域名解析到实测最快的 IP，**所有程序都生效**（不用配代理）
- 只托管网页必需域名（github.com / api / gist / assets / avatars / raw）；
  下载和克隆走镜像，那几个域名**故意不写**，避免优选 IP 失效时反而拖累下载
- 每 30 分钟自动重新测速更新，带 UAC 提权
- 网页加速页加「**还原 hosts**」按钮，一键清掉自己写的段并刷新 DNS

### Added — 下载交互
- **暂停 / 继续**：暂停后按钮变「继续」，从断点恢复
- **取消**：丢弃任务并删除 `.part` / `.ghdl`
- **×**：从列表移除，同时删掉磁盘上的文件
- 「打开目录」只在下载完成后出现

### Fixed
- 取消后重新下载会生成 `xxx (2).exe`，旧的 `.part` 留在目录里 → 断点复用
- `对路径的访问被拒绝`：`FileShare.Read` 改成 `ReadWrite`，文件被占用时自动换名
- 探测全失败时直接报「所有线路不可用」→ 改为盲试，暴露真实 HTTP 错误（如 404）
- 点暂停/取消/× 会卡 UI 1~2 秒 → `Cts.Cancel()` 与文件删除移到后台线程
- 暂停后按钮显示「重试」而不是「继续」
- 看门狗 15 秒一刀切，误杀慢但正常的连接 → 分阶段（首包 20s / 已通 120s）
- 停止代理时残留连接不关闭 → 主动断开并清理

### Changed
- 错误信息人性化：区分「没有写入权限」和「文件被占用」，并指出具体目录
- `GitHubBooster-Headless` 重建为「主项目去掉界面 + 自写 HTTP 服务」，
  不再依赖 `http.sys`（某些环境 `HttpListener` 直接抛 `PlatformNotSupportedException`）

## [1.2.9] - 2026-11-06

### Fixed
- 「打开日志」「数据目录」在某些机器上点了报 `explorer.exe 0xc0000142`，或 ShellExecute 返回成功但窗口不出现。
  根因是**该机器新建 explorer 进程会失败**（shell 扩展 / 安全软件注入），而这两个按钮原先都依赖它。

### Changed
- 「打开日志」改为**内置日志查看器**（`LogViewer`）：直接读文件渲染，不调用任何外部程序，
  带「刷新 / 打开文件夹 / 复制全部」，只读末尾 400 KB。
- 「数据目录」改为**内置文件浏览器**（`FileBrowser`）：列出文件、双击文本文件用内置查看器打开、
  可进入子目录、可复制路径，完全脱离系统资源管理器。
- 设置页与关于页的这两组按钮都换成了内置实现。

## [1.2.6] - 2026-11-06

### Added
- **本地 PKI（OpenSSL 自签 CA）**：`pki/` 目录提供一套完整的代码签名设施
  - `make-ca.sh` 用 OpenSSL 生成根 CA（RSA 4096 / 10 年）+ 代码签名证书（RSA 3072 / 3 年，带 `codeSigning` EKU）
  - `sign.ps1` 用 PowerShell 内置的 `Set-AuthenticodeSignature` 签名，不需要 Windows SDK / signtool
  - `install-root.ps1` / `uninstall-root.ps1` 安装/卸载根证书到「受信任的根证书颁发机构」
- `build.ps1` 末尾自动签名（证书存在时），保证 `pack.ps1` 打进 zip 的是已签名的 exe。

### 边界说明
自签证书只改变**本机对签名的判断**，不改变 SmartScreen 的云端信誉判定。
对外分发仍需正式 OV/EV 证书，详见 `pki/README.md` 与 `docs/SIGNING.md`。

## [1.2.5] - 2026-11-06

### Changed（针对"链路随机丢包"这一类网络问题的通用改进）

背景：一台机器的实测表明，`github.com` 并不是固定 IP 被封，而是**同一条链路间歇性丢包**——
同一 IP 一分钟内一次 200、一次超时。原来的"选一个最快 IP"在这种链路下必然失败。

- **TLS 级 IP 优选**：以前只测 TCP 能否握手，会把"TCP 通、TLS 被丢包"的 IP 当成好线路；
  现在对每个候选真正做一次 TLS 握手（显式 TLS 1.2 + SNI），只保留握手成功的。
  实测 `github.com` 11 个候选中 10 个真可用，最快 353 ms。
- **多候选连接**：一次取整组可用 IP（按握手快慢排序），逐条尝试，全失败才回落到系统 DNS。
- **死链路看门狗**：隧道 15 秒没有任何数据流动就主动断开，让浏览器自己重试——
  以前这种连接会一直挂着，直到浏览器 20 秒超时。
- 修正 TLS 探测的协议版本：.NET Framework 默认协议在某些系统上是 TLS 1.0，
  会被 GitHub 拒绝，导致所有候选被误判为不可用。

实测对比（同一台机器、同一时刻）：

```
直连  https://github.com/login   -> 200 / 26.5 s
代理  https://github.com/login   -> 200 / 1.55 s、0.50 s、0.81 s
```

## [1.2.4] - 2026-11-06

### Added
- **启动即自检**（`EnvCheck`）：每次启动后台检查四类"死配置"，不依赖用户主动点按钮：
  - hosts 里写死的 GitHub IP 是否已经连不上
  - 系统代理是否指向一个没人监听的端口
  - 环境变量是否指向一个没人监听的端口
  - WinHTTP 代理是否指向一个没人监听的端口
- 「网页加速」页顶部会显示红色提示条（`⚠ 环境问题 N 项：xxx  点这里一键修复`），
  点击后统一修复：清理 hosts（先备份、走 UAC）、关闭失效代理、清除失效环境变量、重置 WinHTTP。
- 托盘在后台发现环境问题时也会弹提示。

> 设计说明：这些不是某台机器的特例。按网上教程往 hosts 写死 IP、代理软件被强杀，
> 是所有用户都可能踩的坑，所以按通用缺陷处理，而不是给某一台机器做一次性脚本。

## [1.2.3] - 2026-11-06

### Added
- **hosts 检查**：识别 hosts 里被写死的 GitHub IP（`20.205.243.166 github.com` 这类），
  逐个测 TCP 443，不可达就提示并支持一键清理（自动备份 `hosts.bak-时间戳`，走 UAC 提权）。
  这是另一台机器 VSCode 登录失败的**真实原因**：hosts 钉死的 IP 在手机热点网络下完全不通。
- **WinHTTP 代理**：系统代理之外再设 `netsh winhttp set proxy`，覆盖只认 WinHTTP 的系统服务。
- 代理候选 IP 扩充到 11 个（新加坡/日本/韩国/美国多地），优选时最多并发测 12 条。

### Fixed
- **软件被强制结束时残留的环境变量**：下次启动检测到 `HTTP_PROXY` 指向本机但代理未运行，
  自动清理（实测日志：`检测到上次残留的代理环境变量（http://127.0.0.1:8899），已清理`）。
- 系统代理残留检测的范围从写死 8899 放宽到 `127.0.0.1:8xxx`。

## [1.2.2] - 2026-11-06

### Added
- **全局加速**：写入用户环境变量 `HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY`，
  让 Node.js 程序（VSCode 扩展、npm、npx）、git、pip 等命令行工具也走本地代理。
  系统代理只对浏览器类程序生效，而 VSCode 登录 GitHub 走的是 Node 网络栈，这正是之前超时的原因。
- 「网页加速」页新增**连通性检测**按钮，一次测 GitHub 登录链路用到的 4 个端点
  （`github.com/login/device`、`api.github.com/user`、`oauth/access_token`、raw）。
- 代理域名覆盖扩展到 `github.dev`、`vscode.dev`、`uploads.github.com`、
  `ghcr.io`、`api.githubcopilot.com` 等。
- 关闭代理或退出软件时自动清除环境变量，不会留下指向死端口的配置。

### Changed
- `--shot` 截图模式不再参与单实例限制，开发时可以随时截图。

## [1.2.1] - 2026-11-05

### Added
- PE 版本资源（CompanyName / ProductName / FileVersion / Copyright），降低安全软件误判概率
- 便携模式：程序目录存在 `portable.txt` 或 `data/` 时，配置与日志写在本目录
- 添加自定义镜像后自动测速，失败会弹窗说明原因
- 项目目录结构标准化（`src/ build/ assets/ dist/ docs/ vendor/`），全部使用 ASCII 路径

### Changed
- 开机自启的注册表写入改为“仅在用户切换开关时”，不再每次启动都写
- 侧栏顺序修正：应用图标与名称回到顶部

### Fixed
- 窗口隐藏到托盘后无法找回（现在双击程序图标或单击托盘图标都能唤回）
- 本地代理端口被占用时启动失败（现在会清理自己的残留进程，或自动换端口）
- 任务栏图标不更新（窗口 `Icon` 属性此前从未设置）

## [1.1.0] - 2026-11-05

### Added
- 自定义镜像入口（添加 / 删除 / 自动校验）
- 记忆下载目录、克隆目录、上次克隆地址
- “关于”页：版本、构建日期、运行环境、快捷入口

### Fixed
- 代理端口被占后直接失败且开关状态不恢复

## [1.0.1] - 2026-11-05

### Fixed
- 最小化按钮会把窗口彻底隐藏且没有恢复入口

## [1.0.0] - 2026-11-05

### Added
- 多镜像分片下载引擎（断点续传、429 冷却、单块超时换线）
- 镜像加速 clone / pull，不修改全局 gitconfig
- 本地 CONNECT 代理 + DoH 优选 IP
- 下载 / 克隆 / 网页加速 / 设置 四个页面
- 系统托盘、剪贴板监听、拖拽下载
