# Changelog

All notable changes to this project are documented here.
Format follows [Keep a Changelog](https://keepachangelog.com/), versioning follows [SemVer](https://semver.org/).

> **2026-11-20 说明**：本文件在一次编辑中发生编码事故（UTF-8 被按 GBK 读写）。
> `2.6.3`–`2.6.11` 已按原文完整重建；`2.6.2` 及更早版本的内容保留，但部分中文标点
> （「」、。、—— 等）可能显示为 `�?`。后续如需，可按版本摘要重排这些旧记录。

## [Unreleased]

（开发中，尚未发布；下次发版时把本节内容移入新的版本号。）

---

## [0.1.0] - 2026-12-10

> 状态：**当前发布版本**。0.1.0 是重制版的首个版本，版本号从 3.1.x 序列归零；下方 3.1.19 及更早的记录按原样保留，属于旧版本序列的历史。


### Changed — 界面按「栅格 / 降噪 / 线性图标 / 真实文案」整体重做

- **栅格**：全部尺寸走 `Theme.S()` 的 4px 栅格 —— 边距 32、卡片内边距 24、卡片间距 16、
  控件高 36、标签列 84；页面只保留一个左基线和一个右基线，控件不再写死像素。
- **降噪**：底色分三层（侧栏 `#0A0C10` < 页面 `#0F1216` < 卡片 `#151A21`），凹槽 `#0B0E12`；
  取消卡片/按钮/输入框描边（输入框只留焦点 1px 环），分隔线只在表格行上出现一条 1px；
  语义色收敛为 4 个：`Accent #4C8DFF`、`Ok #4FA97A`、`Warn #C79A4E`、`Bad #DE6B77`，
  且只在「异常/可交互」处上色（如 IP 延迟值默认中性，≥400ms 才变琥珀、≥680ms 才变红）。
- **图标**：移除全部 emoji，改为 23 个自绘单色线性图标（`Icons`），统一 1.4px 线宽；
  侧栏 36×36、关于页 56×56 直接绘制 `assets/app.png` 真图标（白底圆角 + 黑猫闪电，
  高分辨率双三次缩放），`Icons.BrandMark` 只在资源缺失时兜底。侧栏菜单顺序与旧版一致：
  下载 / 克隆仓库 / 网页加速 / 设置 / IP 优选 / 关于（设置=滑杆、IP 优选=地图针），
  并去掉「工作区」小标题，品牌区下面直接是菜单。
- **图表**：IP 表与镜像表共用 0–800ms 横向延迟条（轨道 + 实测值 + 25%/50% 刻度），
  数值等宽右对齐；加速页加了近 60 秒吞吐曲线（当前速率 + 基线），行内任务卡也带速度曲线。
- **字体**：三种角色 —— 中文 `Microsoft YaHei UI`、纯 ASCII `Segoe UI`（按内容自动切换）、
  数字/路径/日志 `Cascadia Mono`（缺字体回退 `Consolas`）。
- **文案**：删掉「智能」「自动帮你」一类空话，换成可核验参数 —— 镜像数量、端口
  `127.0.0.1:8899`、域名数、并发数、中位/最慢延迟、git 版本、运行框架版本等。
- **组件**：新增 `FlatButton`（Primary/Danger/Ghost/Selected/Field）、`FlatTextBox`、
  `CaptionButton`、`NavItem`、`Toggle`、`Segmented`、`ProgressBarX`、`DarkCheck`、
  `DarkMenuRenderer`；`Theme.cs` 重写为设计系统（栅格 / 调色 / 字体 / 图标 / 图表 / 控件）。
- **窗口**：1120×720 设计尺寸、最小 1000×660；侧栏 236，品牌区/导航/状态块改为手工定位
  （Dock 的层叠顺序不可靠）；标题栏左上角保留「GitHub 加速器」灰色小字（不重复放图标），
  窗口标题栏、Toast、对话框同步换肤。
- 原有 `Border/BorderSoft/Input/Green/Yellow/Red/TextFaint/FontName` 等旧名保留为兼容层，
  业务代码（下载 / IP / 代理 / hosts）未改逻辑。
- **版本**：版本号由 `3.1.19` 归零为 `0.1.0`（重制版首个版本）；程序集 `AssemblyVersion` /
  `AssemblyFileVersion` / `AssemblyInformationalVersion`、README、源码结构说明同步。

### Fixed

- 字号在 150% DPI 下会被二次放大：字号公式统一乘 `LayoutScale`，`TextScale` 定为 1.10，
  修掉标签列、表格列反复省略号截断的问题。
- 「设置 · 镜像节点」滚动指示条改为直接画在内容层上（不再用子控件，避免被内容覆盖），
  镜像行行高 46，名称/前缀两行各留足行高，`g/y` 下缘不再被切。
- IP 表、镜像表数值列加宽并按字宽换算，`122 ms` 不再显示成 `12…`。

### Added — 回归测试体系（2026-12-03）

- `tests/GitHubBooster.Tests/P0.Tests.cs`：GHB_DATA_DIR / TEST_MODE / ILogSink / TestGuard（7 项）
- `tests/GitHubBooster.Tests/P1.Tests.cs`：Resolver 30 条矩阵、HostsFile、DownloadFeedback、SafeFileName、`.ghdl`、chunk 边界（65 项）
- `tests/GitHubBooster.Tests/P2.Tests.cs`：六个接缝（IClock/IHttpTransport/ISettingsStore/IIpProbe/IIpResolver/IHostsStore/IElevation/ISystemProxy/IEnvProxy）
- `tests/GitHubBooster.Tests/P3.Tests.cs`：WebAccel 3×6 全表、DownloadJobState、HostsPipeline 取消、SidecarStore、FileFinalizer、ChunkWriter、ProbeService、EndpointScheduler
- `tests/GitHubBooster.Tests/P4.Tests.cs`：FakeMirrorServer、下载九场景、代理四场景、hosts 三场景、代理所有权、看门狗
- `tests/CompareScreenshots.ps1`：六页截图与基线比对（阈值 0.5%）


### Removed

- 删除 `src/TestRunner.cs`（`#if TEST` 条件编译的开发自检器，默认构建不参与），备份在 `docs/备份/TestRunner.cs.bak`。
- 新增 `docs/源码结构说明.txt`。

---

## [3.1.19] - 2026-12-06

### Changed — 切加速方式不再自动打开网页加速代理

- 网页加速开关关闭时，点「IP 直连 / 系统代理」只切加速方式，不再把开关打开、也不再启动本地代理。
  - 系统代理 → IP 直连：关系统代理、启用 IP 优选并写 hosts，代理保持不启动。
  - IP 直连 → 系统代理：清 hosts、关「自动 IP 优选」，代理保持不启动、不设 PAC。
- 开关已经打开时仍按所选方式切换：IP 直连关 PAC 写 hosts；系统代理清 hosts 设 PAC。
- 确认框文案同步区分「开关关闭（只切方式，不启动代理）」和「开关已开（立即切换）」两种。

---

## [3.1.18] - 2026-12-06

### Fixed — 切换加速方式时 IP 优选跟着开关

- 网页加速代理打开时，加速方式从「系统代理」切到「IP 直连」：IP 优选页的开关立刻进入
  「开启中」（不再等十几秒测速写完才显示），hosts 写完后保持开启。
- 加速方式从「IP 直连」切到「系统代理」：清 hosts 后立刻刷新 IP 优选页，开关显示关闭。
- 「自动 IP 优选」的写入状态由主窗体统一记录（开始写 → 开关显示开启中，写完/失败 → 按实际
  hosts 是否生效显示）。

---

## [3.1.17] - 2026-12-06

### Fixed — 系统代理方式下打开 IP 优选必须弹窗

- IP 优选页：只要加速方式选的是「系统代理」，打开「自动 IP 优选」就弹「切换加速方式」确认框，
  不再要求代理进程正在运行（网页加速开关没开、代理没跑也一样弹）。
- 确认后切到「IP 直连」并写 hosts（代理在跑就先关代理）；取消则开关退回关闭、不写 hosts。
- 加速方式是「IP 直连」时打开 IP 优选仍然不弹，直接写 hosts。

---

## [3.1.16] - 2026-12-06

### Fixed — 切加速方式一律先弹确认框

- 点「IP 直连 / 系统代理」两个按钮时，只要加速方式真的变了，不管网页加速开关开没开，
  都先弹「切换加速方式」确认框；开关没开时点确认会直接把开关打开、按新方式生效。
- 「系统代理」已选中、自动 IP 优选还开着但开关没开时，再点「系统代理」也会弹框确认。
- 点当前已选中的方式且开关没开时，只提示「打开上面的开关后生效」，不做额外动作。

---

## [3.1.15] - 2026-12-06

### Fixed — 点「系统代理」按钮也要弹窗

- 「自动 IP 优选」正开着时，点「系统代理」按钮（不管网页加速开关是否已开、也不管这个按钮
  是否已经选中）都会弹「切换加速方式」确认框，样式和切到「IP 直连」的确认框一致：
  列出会清 hosts、关自动 IP 优选、设系统代理，按钮为「取消 / 切换为系统代理」。
- 按「切换为系统代理」：清掉 hosts、启动代理、设置系统代理；开关没开时顺便把开关打开。
- 按「取消」则完全不改：加速方式、系统代理、hosts、开关状态都保持原样。

---

## [3.1.14] - 2026-12-06

### Changed — IP 优选与系统代理双向确认

- IP 优选页：加速方式是「系统代理」时，打开「自动 IP 优选」会先弹确认；
  代理正在跑就提示「关闭网页加速，改用优选」，代理没跑就提示「切换为 IP 直连」。
  确认后加速方式按钮同步落到「IP 直连」，不再出现按钮还停在系统代理、实际却走 hosts 的矛盾。
- 反方向也加确认：自动 IP 优选（hosts）正在生效时，再打开「网页加速」开关且加速方式是
  「系统代理」，会先问「继续启用系统代理（清掉 hosts）/ 取消（保持 IP 优选）」；
  取消则开关退回未开启，代理不启动、hosts 原样保留。
- 加速方式是「IP 直连」时打开自动 IP 优选不再弹窗，直接写 hosts。

---

## [3.1.13] - 2026-12-06

### Changed — 开关跟随「加速方式」，两个按钮直接生效

- 「网页加速」开关不再一律走系统代理：当前是「IP 直连」时，打开开关只启动代理待命、
  不设置系统代理，由 hosts 负责加速；当前是「系统代理」时才让代理接管浏览器（并撤掉 hosts）。
- 开关开着时，点「IP 直连 / 系统代理」两个按钮会立刻按所选方式生效：
  IP 直连 → 关系统代理、写 hosts；系统代理 → 清 hosts、设系统代理。
- 开关关着时，点按钮只记录选择，并提示「打开上面的开关后生效」，不动系统代理 / hosts。
- IP 优选页的冲突弹窗只在「系统代理确实接管」时出现；IP 直连下代理只是待命，不再误报。
- 左下角状态按实际方式显示：IP 直连时写「IP 直连中」或「代理待命」，不再一律写「网页加速中」。

---

## [3.1.12] - 2026-12-06

### Added — 下载任务卡片新增「下载路线」行，卡片加高

- 卡片高度 108 → 132，底部新增一行「下载路线：<策略> → <实际线路>」。
- 策略按本次选择显示 `自动推荐 / 镜像加速 / IP 加速`；实际线路取本次主用线路，
  直连时带上解析到的 IP（如 `IP 加速 → 直连 140.82.112.3`），探测阶段显示 `探测中…`。
- `DownloadJob` 增加 `Mode` 字段，任务启动时写入本次策略，重跑跟着更新。
- 文件、状态、来源三行的位置保持不变，多出来的高度全部给路线行。

---

## [3.1.11] - 2026-12-06

### Changed — 下载任务卡片：状态行三段铺开，IP 不再被省略号吃掉

- 问题：状态行把「已下载 / 总大小、百分比、速度、IP」挤成一整串靠左排，
  IP 一长就顶到按钮前面被 `…` 截掉，右侧还空着一截。
- 现在：状态行拆成三段，按卡片可用宽度分别左对齐 / 居中 / 右对齐：
  - 左：`1.42 MB / 4.67 MB`
  - 中：`25.2%`
  - 右：`1.27 MB/s`（完成后显示 `用时 …`）
- IP 从状态行挪到下一行来源信息：`线路 4  主用 gh-proxy.org · IP 140.82.112.…`。
- 来源行也按「线路 / 主用 / IP」三段铺开，不再挤在左边。
- 文件名单独占一整行：按钮组在它下面，标题行直接用整张卡片的宽度，长文件名能多显示一截。
- 三段总宽超过可用宽度时自动退回单行省略，保证不会互相叠字。
- 顺带修正按钮排布：原来「打开目录」按固定坐标画，会把「暂停」整个盖住；
  现在从右往左依次排（`打开目录 / 暂停 / 取消 / ×`），互不重叠；
  文字区也按任务状态动态让出按钮宽度，不再一律预留 330。

---

## [3.1.10] - 2026-12-06

### Changed — 「网页加速」开关只解除按钮联动，加速行为按 3.1.8 回退

- 3.1.9 在解耦按钮的同时，把开关本身的行为也改了（IP 直连时只启动代理、不接管浏览器；
  关代理不再撤 hosts）。按要求只保留「开关不改加速方式」，其余全部回退：
  - 打开开关：仍然启动代理、设置 Windows 系统代理、撤掉 hosts 优选（与 3.1.8 一致），
    只是不再把下面「加速方式」改成「系统代理」；
  - 关闭开关：仍然停代理、还原系统代理和环境变量、撤掉 hosts 优选（与 3.1.8 一致），
    只是不再把「加速方式」改回「IP 直连」；
  - 点下面两个按钮：真正切换时弹确认框说明会改什么，取消则完全保持原样；
  - 启动恢复：恢复 3.1.8 的「IP 直连模式不主动拉起代理」。
- 结果：「加速方式」的选中状态只由用户点下面两个按钮决定，开关怎么开、怎么关都不动它。

---

## [3.1.9] - 2026-12-06

### Changed — 「网页加速」开关与「加速方式」解耦（上下不连动）

> 注：本版的开关行为（IP 直连时不接管浏览器、关代理不撤 hosts）已由 3.1.10 回退，
> 仅保留「开关不改加速方式」与按钮确认框。

- 问题：打开上面的代理开关，下面「加速方式」会自动跳到「系统代理」；关闭开关又自动跳回
  「IP 直连」。用户没有点过下面两个按钮，选中状态却被开关来回改。
- 现在：
  - 上面的开关只负责本地代理进程，**不再修改加速方式**；
  - 当前方式是「IP 直连」时，打开开关只启动代理、不设置系统代理，浏览器继续走 hosts；
  - 当前方式是「系统代理」时，打开开关才写 Windows 系统代理、接管浏览器；
  - 关闭开关只停代理、还原系统代理和环境变量，**不再停掉 hosts 优选**，也不改加速方式；
  - 点下面两个按钮切换方式时，**每次都会弹出确认框**说明会改什么（系统代理 / hosts），
    取消则完全保持原样；
  - 启动恢复：只要上次代理开着就恢复代理进程，是否接管浏览器由加速方式决定。
- 文案：开关下方的说明改为「开启后启动本地代理；加速方式选『系统代理』时才会接管浏览器」；
  方式提示会按实际状态显示「代理未开启，暂不生效」。

---

## [3.1.8] - 2026-12-06

### Fixed — hosts 写入成功后，IP 优选列表整片空白（连空态提示都没有）

- 根因：`MainForm.SetAutoHosts` 的 `finally` 直接调用 `onDone()`，而它运行在 `Task.Run` 的
  后台线程上。`onDone` 里是 `PageIp.RefreshAll()` → `BuildRows()`（先清空旧行、再重建行控件），
  跨线程时抛
  `ArgumentException：在某个线程上创建的控件不能成为在另一个线程上创建的控件的父级`，
  异常又被 `finally` 里的 `catch { }` 吞掉。于是 hosts 已经写成功、卡片显示“已开启 / 上次更新”，
  下面的 IP 列表却一行都没有；同时因为 `_entries` 非空，空态提示也不会绘制，只剩纯背景。
- 修复：`finally` 改为调用 `done()`（内部按 `InvokeRequired` 切回 UI 线程后再执行 `onDone`）。
- 防御：
  - `PageIp.RefreshAll` 检测到非 UI 线程时自动 `BeginInvoke` 回 UI 线程；
  - `BuildRows` 改为“先把新行建好、再整体替换旧行”的原子重建，失败时保留旧列表并写日志；
  - 列表没有行时绘制提示文案，不再因为 `_entries` 非空就直接 `return` 导致整片留白。

---

## [3.1.7] - 2026-12-06

### Added — 镜像池扩充

- 内置下载镜像 3 → 14 条；老配置自动补齐全；设置页可编辑/禁用/删除/测速。

---

## [3.1.6] - 2026-12-06

### Changed — 拆分「失败与反馈」

- 新增 `Download\DownloadFeedback.cs`：HttpHint / SummarizeFailures / MarkMirror / EndpointScore。
- `DownloadEngine` 改为调用该模块，职责更清晰。

---

## [3.1.5] - 2026-12-06

### Changed — 源码目录结构重构（功能不变）

- src 平铺 → App / Core / Download / Git / Hosts / Ip / Proxy / UI(Pages, Dialogs) 分目录。
- 命名空间与文件内容不变；build.ps1 递归收集源码，编译正常。

---

## [3.1.4] - 2026-12-06

### Added — 参考 release-downloader v1.7.2

- 全线路失败汇总（404 / 超时 / 其它 分类计数 + 最后一条原因）。
- 镜像健康度（成功/失败计数）参与自动推荐排序：失败多的线路排后，稳定线路小幅优先。

---

## [3.1.3] - 2026-11-22

### Fixed — 下载失败提示更明确

- 手动检查 HTTP 状态码：404 文件不存在 / 403 被拒绝 / 429 限流 / 401 需登录 / 其它显示具体 code，并写入日志。

---

## [3.1.2] - 2026-11-21

### Added — 按钮记忆

- 设置页镜像节点管理中心记住上次选中的标签（下载镜像 / Git 镜像）。

---

## [3.1.1] - 2026-11-21

### Changed — 镜像测速并入设置页

- 网页加速页移除「下载镜像测速」整块，只保留加速卡片；
- 设置 → 镜像节点管理中心新增「测速」按钮，对当前分类启用镜像逐个测速，
  每行显示 `123 ms` / `不可用`，结果写入 settings.json。

---
## [3.1.0] - 2026-11-20

### Changed — 网页加速切换语义

- 代理已开启时切换「IP 直连 ↔ 系统代理」，先弹**纯提示**确认框：弹框期间不改按钮、不改 `WebExitMode`、
  不动系统代理与 hosts；**取消 = 完全保持原状**；点「切换」才执行。
- 切到 **IP 直连**：代理进程保持运行，只关闭系统代理 + 写入 hosts（开关不需要手动重开）。
- 切到 **系统代理**：清除 hosts 条目 + 打开系统代理，确保代理进程运行。
- 快速连点切换有防抖，不再叠加后台任务。

### Fixed — IP 优选页「一直显示待写入、没有延迟」

根因：写入前摆出的「预览」一直留着，`RefreshAll` 命中预览分支后直接 `return`，
列表永远按预览渲染，后面的测速代码根本不执行。

- 写入成功后预览作废；
- 写入完成 → 后台 300ms → 回 UI 强制执行 `RefreshAll(true)` 全量测速；
- 行状态测到延迟优先显示 `xx ms`，只有真正写入中才显示「待写入」；
- 文案改为 `hosts 已写入：浏览器直连 hosts 里的 IP`。

### Fixed — 其他

- `SetAutoHosts` 互斥保护改为只在 `WebExitMode=1`（系统代理）时拒绝写 hosts；IP 直连时正常写。
- 设置页副标题更新为「托盘 / 开机启动 / 定时更换 IP / 镜像节点管理」。

---
## [3.0.1] - 2026-11-20

### Fixed

- **BUG-38**：代理隧道「已通后正常空闲」被 30 秒看门狗误杀，并 `Invalidate` 清掉 IP 缓存，
  导致下一次请求又回到约 20.8 秒。现在已通隧道空闲阈值回调到 **60 秒**，
  正常空闲断开**不算失败、不清缓存**；只有「首包 10 秒没来」才判失败并作废缓存。
- **BUG-37 收敛**：失败 IP 连续 2 次即拉黑 2 分钟（原 3 次 / 10 分钟），成功一次解封；
  失败时作废该域名缓存，下次换下一个健康 IP。
- hosts 权限不足时不再自动弹 UAC，只提示以管理员身份运行。

### Added

- 启动预热：后台预热 github.com / api.github.com / raw.githubusercontent.com 的 IP 缓存
  （A/B 实测冷启动首请求 26.8s → 19.1s）。
- `--proxy <port>` headless 模式，供 `测试记录\工具\ab_proxy_bench.ps1` A/B 脚本使用。
- 网页加速页「当前线路」行：加速方式 + 当前 hosts IP/代理端口 + 成功/失败次数 + 最近失败原因。

### UI

- 网页加速页空白收紧；镜像列表按行数自适应高度，去掉横竖滚动条。
- 克隆页恢复 Next 原版三开关，移除重复的线路按钮；关于页卡片收紧居中。

---
## [3.0.0] - 2026-11-20

**按《整体调整核心UI架构》重排三大业务页卡、镜像节点管理中心与 IP 优选页。**

### 三大业务页卡：加速线路

| 页卡 | 默认线路 | 说明 |
|---|---|---|
| 下载 | 镜像加速 | 镜像模式并发默认 5；**IP 加速时并发强制锁定 1** |
| 克隆仓库 | 镜像加速 | 走镜像中心 Git 分类的自动优选节点 |
| 网页加速 | IP 加速 | 网络出口默认「IP 直连」（走 hosts 优选） |

- 下载页新增「加速线路」：镜像加速 / IP 加速；切到 IP 时按钮旁提示
  「单线路，并发锁定 1」，副标题同步说明。
- 网页加速页新增「加速线路」+「网络出口」：
  - IP 加速 + IP 直连 → 走 hosts 优选，不经过本地代理；
  - IP 加速 + 系统代理 → 走本地代理，hosts 规则暂不生效（Toast 说明）；
  - 镜像加速 → 网页访问不接管，镜像只用于下载 / 克隆（出口按钮置灰）。

### 设置页：镜像节点管理中心

- 标签页：**下载镜像 / Git 镜像**（默认下载镜像）；
- 每个节点：勾选启用、编辑、删除（**内置节点不可删，只能禁用**）；
- 「自动优选（延迟最低）」开关，全场景生效；
- 「+ 添加节点」按当前分类添加；
- 首次启动自动跑一次全量镜像测速，之后只手动触发。

### 默认值（新用户 / 新建配置）

| 项 | 默认 |
|---|---|
| 下载线路 / 并发 | 镜像加速 / 5 条（IP 模式运行时强制 1） |
| 克隆镜像加速 | 开 |
| 网页加速线路 / 出口 | IP 加速 / IP 直连 |
| 修改 hosts（IP 优选） | 开（首次启动会请求权限） |
| 镜像自动优选 | 开 |
| hosts 定时更换 | 开（收归「高级设置」） |

老用户的 `settings.json` 不会被覆盖（只改默认值）。

### 异常提示（软件内）

- 下载页切 IP 加速：Toast「并发数已锁定为 1」；
- 网页加速切系统代理：Toast「本地 IP 优选 hosts 规则暂不生效」；
- 关闭 hosts 总开关：确认框「关闭后所有业务的 IP 加速将失效…」，取消回弹；
- 镜像全部测速失败：Toast「网络连接异常，测速已终止，请检查网络后重试」；
- IP 优选全部失败：沿用「当前网络没有可用 IP，已还原 hosts 交还系统 DNS」；
- hosts 写入失败：Toast 带失败原因（权限 / 占用 / 超时）。

### 高级设置

- 「定时更换 IP（每 5 分钟）」开关移到设置页，关闭后只手动刷新；
  开启时计时仍从「上次写入结束」重新开始。
- **设置页移除重复的「默认保存目录」**：保存目录统一由下载页「保存到」管理。
- **下载页新增「并发」选择**（原设置页的并发菜单迁移过来）：
  镜像加速时可调 4~64 条；IP 加速时按钮置灰并显示「并发 1 条（锁定）」。
- **设置页移除「下载线路」按钮组**：线路统一在各业务页卡切换，
  设置页不再出现自动推荐 / 只用 IP / 只用镜像这一组。

### 逻辑联动（UI 对应的后台行为）

| UI | 后台逻辑 |
|---|---|
| 下载线路 = IP 加速 | `RunAsync` 收到 `DownloadMode.IpOnly`，并发强制 1 |
| 下载「并发 N 条」 | 写入 `Settings.Connections`，镜像/自动模式直接使用 |
| 下载 / 克隆镜像来源 | 下载取 `DownloadMirrors()`（dl 分类，空则回退全部）；克隆取 `GitMirrors()`（git 分类，空则回退 dl） |
| 网页加速线路 = 镜像 | 启动不恢复代理、不恢复 hosts 优选 |
| 网页出口 = IP 直连 | 启动恢复 hosts 优选，**跳过代理恢复** |
| 网页出口 = 系统代理 | 启动恢复代理，不恢复优选 |
| 设置页「定时更换 IP」 | 切换立即生效（开→重启 5 分钟计时；关→取消定时器） |
| 设置页节点分类 | 老配置节点默认归为「下载镜像」；Git 分类为空时克隆自动回退 |

### Fixed — 加速后的网络留痕（实测确认无残留）

| 场景 | 关闭 / 退出后 |
|---|---|
| 系统代理（PAC） | `ProxyEnable` / `ProxyServer` / `AutoConfigURL` 还原为空；环境变量清空；WinHTTP 直连；8899 端口释放 |
| IP 直连（hosts） | 托管块删除，hosts 行数与原文**完全一致**（34 行 = 34 行） |
| 来回切换（代理 ↔ 直连） | 切代理时 PAC 生效、8899 监听；切回直连时 PAC 清空、hosts 写入；退出后全部还原 |

**hosts 还原改为「快照」方案**（不是只靠删块）：

- 写入前把「去掉托管块后的原文」存为快照（`hosts.orig`，只存首次）；
- 移除时若当前内容与快照一致 → **整文件按快照还原**，一字不差；
- 若加速期间用户手动改过 hosts → 只剥离托管块、**保留用户改动**，不覆盖；
- 快照与临时状态文件在还原后删除。

实测两种场景：正常写入→退出 = 34 行完全一致；写入后手动加一行→退出 = 用户行保留、托管块删除。

修复的相关 bug：

1. **「系统代理」按钮点了不生效**：`Toggle.On` 的 setter 不触发事件，原来靠赋值 `_sw.On = true` 不会启动代理——改为直接调 `ToggleProxy(true)`；
2. **删除 hosts 块后多 1 行空行**：payload 以换行结尾，`Split` 多出空元素被写入——写入前 `TrimEnd` 掉；
3. **删除时误删用户末尾空行**（34 → 21 行）：改为记录「写入时是否加了分隔空行」（`hosts.state`），删除时只精确去掉那 1 行；
4. **写入前安全校验误判「少 1 行」中止**：行数计算改用与写入一致的内容（TrimEnd 后）；
5. `hosts.state` 在无需移除时也一并清掉，不留状态文件。

**同类表面问题一并修掉**：

- 禁用按钮原来外观不变（看起来能点、点了没反应）→ `FlatButton` 增加禁用灰化绘制（IP 模式下的「并发」按钮现在明显是灰的）；
- 「恢复默认 / 清理」的 hosts 备份原来写成 `etc\hosts.bak-时间戳`，每操作一次留一个 → 改为 **程序数据目录 `hosts.backup.txt` 固定一份覆盖**，系统 etc 目录不再新增文件；
- 设置页新增「清理 hosts 旧备份」按钮，可一键清掉历史遗留的 `hosts.bak-*`（需管理员权限，点一下 UAC 即可）。

---

### Changed — UI 架构调整第一阶段（依据《整体调整核心UI架构》）

**下载页卡**

- 新增「加速线路」选择：**镜像加速 / IP 加速**（默认镜像加速）；
- IP 加速模式下**并发强制锁定为 1**，副标题与行内提示都会说明
  （`单线路，并发锁定 1`）；
- 下载引擎按模式取并发：`IpOnly → 1`，镜像/自动用设置里的连接数。

**默认值（影响新用户 / 新建配置）**

| 项 | 默认 |
|---|---|
| 下载线路 | 镜像加速 |
| 下载并发 | 5（IP 模式运行时强制 1） |
| 克隆镜像加速 | 开 |
| 修改 hosts（IP 优选） | 开 |
| 镜像自动优选（延迟最低） | 开 |

**IP 优选页**

- 关闭 hosts 总开关前弹软件内确认框：
  "关闭后所有业务的 IP 加速模式将失效…"，取消则开关回弹。

> 老用户的已有配置不会被覆盖（只改默认值，不强制迁移）。

---

## [2.6.12] - 2026-11-20

### Changed — 「网页加速」与「IP 优选」互斥，切换时弹软件内确认框

**用户要求**：两者只能开一个；同时开会互相干扰，切换时要给**软件内**的提示弹窗，
让用户自己选，而不是静默替用户关掉另一个。

**新增 `ConfirmDialog`**：深色、无边框、和主界面同主题的确认框
（不用系统 MessageBox），带主/次按钮。

**行为**：

1. IP 页点开「自动 IP 优选」时，若「网页加速」正在运行：
   弹框「切换加速方式」→ 确认后**后台**停代理（还原系统代理/环境变量），
   再开始测速写 hosts；取消则开关回弹、什么也不做。
2. 网页加速页开「网页加速」时，若 IP 优选开着（或 hosts 有托块）：
   弹框确认 → 关优选（取消在飞任务 + 删 hosts 块）再开代理；取消则回弹。
3. 启动时若两者配置都是开：保留代理，优选不启动，用 Toast 说明（不弹窗）。

**为什么必须互斥**：代理收到的是 CONNECT 里的域名，由代理自己用 DoH 解析，
**不读系统 hosts**；同时开时 hosts 对走代理的程序完全无效，只剩"看起来生效"的假象。

---

## [2.6.11] - 2026-11-20

### Changed — IP 优选：点开立刻出列表，顺序改为「先 IP → 再测速 → 最后写入」

**问题**：点开「自动 IP 优选」后，列表要等全部测速完成才一次性出现；
测速那十几秒里列表完全空白，用户以为"开关开了但不显示"。

**新的执行顺序**（用户要求）：

```
① 点开开关 → 立刻按 6 个托管域名建行（带 hosts 里现有 IP）
② 逐个域名测速 → 每测出一个就填一个 IP，行显示"测速中…"
③ 全部选出后 → 并行测延迟（5 秒封顶），行显示毫秒数
④ 最后 → 写 hosts（弹 UAC）
⑤ 写入完成 → 再测一次延迟，显示最终状态
```

**实现**：

- `PageIp.ShowInitialRows()`：点开即建 6 行，带现有 IP；
- `HostsManager.ProbeBest(..., onDomainDone)`：每完成一个域名回调
  `MainForm.OnProbeProgress` → 行内实时填 IP；
- `MainForm.ApplyHostsNow`：先 `OnProbeFinished(entries)` 显示 IP，
  再 `MeasureEntries` 测延迟并 `OnProbeMeasured` 更新，最后才 `Apply`；
- 写入前留 800ms 给界面呈现。

**验证**（真实点击，代理开着）：

```
T+0.6s  rows=6，全部"测速中…"
T+2.4s  api.github.com → 20.200.245.245
        github.githubassets.com → 185.199.109.215
        其余仍在测速
```

### Fixed — 写入完成后 IP 列表会"消失"

**原因**：后台写入也会走 UI 预览。

- 「hosts 健康检查」每 60 秒触发一次 `ApplyHostsNow(false, ...)`；
- `_hostsTimer` 每 5 分钟触发一次；
- 这两条静默路径之前同样会调 `OnProbeProgress` / `OnProbeFinished` /
  `OnProbeMeasured`，把列表**清空重建**成"预览行"（还带空 IP、测速中）。
- 静默写入没有 `onDone` 回调用真实数据恢复界面 → 列表就停在预览/空状态，
  用户看到的是"写入完成后 IP 列表消失了"。

**修复**：

- 预览/进度回调只在 `interactive == true`（用户点开关 / 刷新 IP）时发出；
- 静默写入不碰列表，写入成功后通过 `OnHostsSilentUpdate` 原地更新。

### Changed — 后台定期更换 IP：每 5 分钟一次，计时从「写入结束」开始

**之前**：`_hostsTimer` 是固定周期（5 分钟从打开开关算起），且定时任务走
`ProbeBest(keepExisting=true)`，多数时候只是"沿用现有 IP"，并不会真的换。

**现在**：

- 定时器改为**单次触发**，每次写入结束（成功 / 失败 / 跳过）后
  由 `RestartHostsTimer()` 重新开始计 5 分钟；
- 定时任务改用 `ApplyHostsNow(..., forceReProbe: true)`，真正全量重测、
  重新优选，换一批 IP；
- 定时任务属于静默写入，不重建 IP 列表（不打扰界面）。

```
写入成功 → 重新计时 5 分钟 → 强制重测 → 写入 → 再计时 …
```

### Changed — 定时更换时列表"原地替换"，不再清空重建

**问题**：定时更换写入成功后调用 `RefreshAll()`，内部 `BuildRows()` 会先删光所有行再重建，
中间有一帧空白；用户看到的是"IP 列表闪一下/消失"。

**修复**：新增 `PageIp.UpdateRowsInPlace(entries)`：

- 已有行按域名更新 IP / 延迟 / 状态（引用不变，不删除、不重建）；
- 新域名补行，hosts 里没有的行移除；
- 静默写入完成后通过 `OnHostsSilentUpdate` 回调更新，**不经过 `BuildRows`**。

验证：更新前 2 行 → 更新后 3 行，前 2 行对象引用完全复用（`复用的行对象数 = 2 / 2`），
中间无空白。

### Changed — 健康检查会自动修复，但只原地更新列表

健康检查（每 60 秒）发现坏 IP / hosts 为空时，仍会自动重新优选并写入，但：

- 走静默路径，**不清空列表**，写入成功后原地替换行内容（`UpdateRowsInPlace`）；
- 5 分钟定期更换仍以「写入结束」为起点重新计时。

> 2026-11-20 曾短暂尝试"间隔期间完全不动（只记录不更换）"，
> 因 IP 失效后无法及时恢复而回退。

**关于"列表中间的 IP 是哪一批"**：显示的是**最近一次写入成功后**的 IP；
5 分钟到点被原地替换成新一批；健康检查若中途发现坏 IP，也会原地换掉那一条。

### Fixed — 写入 hosts 不再弹 UAC（能直接写就直接写）

**问题**：写入 hosts 一律走 `runas` 提权。UAC 弹窗期间主窗口被系统遮住，
用户看到的是"一写入就卡死"；有些机器上 UAC 还会连续弹。

**根因**：不是所有机器都需要提权——很多机器的 `hosts` 对 `BUILTIN\Users`
开放 FullControl（本项目测试机就是）。

**修复**：

1. 先 `File.Copy(temp, hosts, true)` **直接写**；成功就不弹 UAC；
2. 只有直接写抛 `UnauthorizedAccessException`（被 ACL 拒绝）才回退 `runas`；
3. 直接写后调用 `dnsapi.dll!DnsFlushResolverCache()` 刷 DNS 缓存（普通权限即可，
   不需要管理员）。

**实测**（本项目测试机）：

```
hosts 直接写入成功（无需提权）
Apply  ok=True  耗时 13ms
Remove ok=True  耗时 15ms
```

没有 UAC、没有"未响应"。

### Changed — 切页测速节流（10 秒）

**问题**：每次切到「IP 优选」页都会 `RefreshAll()` → `MeasureAsync()`，
对 6 个域名重新测一遍（最长 5 秒）。来回切页卡时会反复触发，
网络和界面都受拖累。

**修复**：

- `RefreshAll(forceMeasure)` 增加节流：距上次开始测速不足 **10 秒**就跳过自动测速，
  只刷新已显示的数据；
- 用户点「刷新 IP」传 `forceMeasure: true`，无视节流立即重测；
- `MeasureAsync` 开始时就记录时间戳，防重入逻辑保持不变。

### Fixed — 打开网页加速后再开优选：界面卡死

**现象**：先开「网页加速」，再点开「自动 IP 优选」，界面卡住不动，列表也像被清空。

**根因**：切换时要先停代理，而这段全是**同步阻塞系统调用**：

- `Proxy.Stop()` 关闭监听与所有连接；
- `SetSystemProxy(false)` 还原注册表代理；
- `ProxyEnv.Disable()` 清环境变量并**广播 `WM_SETTINGCHANGE`**（会等各窗口响应）。

这些原来跑在 **UI 线程**上，消息泵被堵住，界面就"卡死"；这期间列表刷新也停摆。
（不是 CPU 不够——多核帮不上忙，因为 UI 消息泵只有一个线程。）

**修复**：

1. 把"停代理 → 还原系统代理 → 清环境变量"整段移到后台 `Task.Run`，
   在测速写 hosts 之前执行；
2. `StopProxyOnly()` 里的界面更新（开关、状态文字）用 `InvokeRequired + BeginInvoke`
   切回 UI 线程；
3. 写 hosts 走"直接写"路径（13ms，不弹 UAC）。

**验证**：

```
点击处理耗时 < 100ms
2 秒内最大消息间隔 = 134ms（说明 UI 没卡）
列表 6 行正常显示，代理已停、优选进入测速
```

---

## [2.6.10] - 2026-11-20

### Fixed — 「IP 一写入就卡死」

**现象**：点开「自动 IP 优选」或点「刷新 IP」后，程序像卡住；窗口内容不更新，
按钮点不动，只能等或强杀。

**根因（两处）**：

1. **写入完成的回调跑在后台线程，直接操作了控件。**
   `SetAutoHosts` 的 `onDone` 在 `Task.Run` 的 `finally` 里执行，PageIp 收到回调后
   直接 `RefreshAll()` → `BuildRows()` / `_list.Invalidate()` / `_head.Invalidate()`，
   全是跨线程操作。轻则异常被吞（界面停在旧状态），重则界面卡住。
   `Toast()` 同样没有线程检查，后台线程（写入完成、代理回调）会直接改控件。
2. **代理运行时还允许写 hosts。**
   代理自己解析域名、不读 hosts，此时写 hosts 只会：① 弹一次无谓的 UAC；
   ② 让 IP 页出现"开关关着、hosts 却有块"的自相矛盾状态。
   用户此时反复点开关，就会连续触发 UAC，表现就是"一点写入就卡死"。

**修复**：

```csharp
// 1) onDone 统一切回 UI 线程
Action done = delegate {
    if (onDone == null) return;
    if (IsHandleCreated && InvokeRequired) BeginInvoke(onDone);
    else onDone();
};

// 2) Toast 自己做线程检查
if (IsHandleCreated && InvokeRequired) { BeginInvoke(...); return; }

// 3) 代理运行中开优选：自动停代理（两者互斥），而不是拒绝
if (on && Proxy != null && Proxy.Running) {
    _pAccel.StopProxyOnly();   // 停代理、还原系统代理/环境变量，不动 hosts
    Toast("已自动关闭网页加速，改用 hosts 优选");
}
```

### Fixed — 点开「自动 IP 优选」要真正生效（不再"自己关掉"）

**现象**：代理开着时点开优选，开关翻上去又弹回，看起来像程序不让你用。

**根因（两层）**：

1. 点击后先 `RefreshAll()`，它读的是**旧的** `Settings.AutoHosts`，
   `_sw.On = applied || (_writing && wanted)` 算出来 false，把刚点开的开关拨回去；
2. 更深一层：代理与 hosts 互斥，之前的设计是让用户"自己去关代理"——这是把问题推给用户。

**修复（改设计，不是拦截）**：

1. **互斥由程序自动切换**：点开优选 → 自动停止本地代理（还原系统代理、清环境变量）→
   继续写 hosts。用户点哪个，哪个就生效。
2. 反过来，手动开「网页加速」时仍自动关优选（原有逻辑保留）。
3. 点开时不再先 `RefreshAll()`，只更新卡片文案，等写入结果回来再统一刷新。
4. `RefreshAll` 开头统一 `_head.Invalidate()`，胶囊"已开启/已关闭"跟随开关。

**验证**：代理运行中点开优选 → 日志 `启用 hosts 优选：先停止本地代理` → 代理停止、
系统代理还原 → 优选进入"正在测速并写入"；开关保持开、胶囊"已开启"、
左下角"网页加速未开启"；无卡顿、无"跳回"。

---

## [2.6.9] - 2026-11-20

### Fixed — IP 优选页「列表全空、连提示都没有」

**现象**：IP 优选页列表区一片空白；开关是蓝的、胶囊却写"已关闭"；
点「刷新 IP」时窗口偶尔"未响应"。

**根因**（真实屏幕截图 + 染红实验定位）：

1. 空态提示由 `Label` 承载。这个 Label 在 PageIp（自绘 Panel）里
   **只画背景、不画文字**——真实屏幕与 `DrawToBitmap` 都复现。
   用户看到的"空列表"其实是"提示存在但永远不可见"。
2. 「已开启 / 已关闭」胶囊画在 `_head.Paint` 里，`RefreshAll` 改完
   `_sw.On` 只重绘了开关本身，没重绘卡片 → 胶囊文字停在旧值。

**修复**：

- 空态提示改为在 `_list.Paint` 里自绘（`TextRenderer.DrawText`），不再依赖 Label；
- `RefreshAll` 在状态变化后同时 `_list.Invalidate()` + `_head.Invalidate()`。

### Fixed — 启动时「代理」和「hosts 优选」互相打架

**现象**：启动后 hosts 被反复写入 / 移除，最终设置是"关"、hosts 里却有块，
IP 页状态自相矛盾。

**日志证据**（01:22 启动）：

```
01:22:05  正在测速并写入 hosts
01:22:06  开启本地代理：hosts 优选在代理模式下不生效，已自动关闭
01:22:14  已写入 hosts（5 条）        ← 在飞任务又把块写回去
01:22:18  hosts 写入被取消（用户已关闭优选）
```

**修复**：启动时若 `Settings.ProxyEnabled`（马上要恢复代理），不再启动 hosts 优选，
直接把 `AutoHosts` 置 false 并保存。两者互斥在启动阶段就确定，不再靠运行时互相关闭。

### Fixed — 退出 / 还原时 hosts 可能被写回（BUG-18）

- `ReallyExit` 与 `OnFormClosing` 都先 `_hostsCts.Cancel()`；
- 新增 `MainForm.CancelHostsPipeline()`：只取消任务和定时器，不碰 hosts；
- IP 页「还原 hosts」→ `CancelHostsPipeline()` + 一次 `RestoreDefault`（只弹一次 UAC）；
- 网页加速页「还原 hosts」→ 统一调用 `SetAutoHosts(false)`。

### Fixed — 「刷新 IP」的两处问题

- **BUG-35**：优选开启分支补 `IpPicker.ClearAll()`，刷新会真正重测，不再复用旧 IP；
- `FlushDns()` 移到后台线程：点「刷新 IP」不再卡住 UI（"未响应"的一个来源）。

### Fixed — BUG-33 文案

- 页面顶部说明与「上次更新」改为读 `MainForm.REFRESH_MINUTES`（5 分钟），不再写死"30 分钟"。

### 验证

- 空态：真实屏幕截图可见"还没有写入 hosts…"提示；
- 有数据：hosts 5 条时列表 5 行、胶囊"已开启"、开关蓝色、文案"每 5 分钟"；
- 测试后 hosts 已还原为用户原值（5 条，时间戳 01:22:14），系统代理无残留。

---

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

### Fixed �?「自�?IP 优选」开关在两个页面重复出现

**问题**：网页加速页�?IP 优选页各有一个「自�?IP 优选」开关，改的�?*同一个设�?*
（`Settings.AutoHosts`）。两处都能点，用户不知道以哪个为准�?
**修复**：网页加速页只保留跳转入口，开关统一�?IP 优选页

```
自动 IP 优选（hosts）：在「IP 优选」页管理 �?```

点击直接跳转�?IP 优选页（`NavigateTo(4)`）�?
### Fixed �?开代理�?hosts 条目�?不可�?但开关还显示"已开�?

**问题**：本地代理和 hosts 优选是两套并行方案。同时开启时**只有代理生效**—�?代理收到的是 CONNECT 里的域名，由代理自己解析，不读本�?hosts�?结果 IP 优选页显示三条"不可�?的过期条目，开关却写着"已开�?�?
**修复**：开启本地代理时自动关闭 hosts 优选并提示

```csharp
if (HostsManager.IsApplied())
{
    Util.Log("开启本地代理：hosts 优选在代理模式下不生效，已自动关闭");
    _main.SetAutoHosts(false);
    _main.Toast("已开启代理，hosts 优选已自动关闭（代理会自己解析域名�?);
}
```

### 界面变化

```
网页加速页
─────────────
[●] 正在加�?   127.0.0.1:8899
[○] 全局加速：让命令行工具…也走代�?
自动 IP 优选（hosts）：在「IP 优选」页管理 �?    �?只剩跳转，不再有开�?```

## [2.6.1] - 2026-11-19

### Fixed �?「系统代理指向死端口」导致整机断网（豆包反复断网的根因）

**场景**：系统代理被设成 `127.0.0.1:7890`，但 7890 上没有任何程序监听�?Chromium 内核程序（豆包、Chrome、Electron 应用）只认系统代理，
于是每个请求都卡�?TCP `SYN_SENT`，直到超时，界面显示"网络异常"�?
**修复前的处理**：`EnvCheck` 能检测到这个状态，�?`FixAll` �?不是本程序设的代�?
只输出一�?已保留未改动" —�?用户看到了提示却没有修复路径�?
**修复�?*：用户确认后可以一键关闭�?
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
        sb.AppendLine("�?系统代理：已关闭 127.0.0.1:" + deadPort + "（用户确认）");
    }
}
```

确认框会明确说明�?
```
�?检测到系统代理指向一个无人监听的端口�?   这种情况会让所有走系统代理的程序（豆包、Chrome 等）全部上不了网�?   这个代理不是本程序设置的，但修复时会一并关闭它（可随时在系统设置里重开）�?```

**实测**�?
```
问题�? 1
  - SystemProxyDead | 系统代理指向一个没在运行的端口 |
    127.0.0.1:7890 没有程序监听，所有走系统代理的软件都会连不上�?```

### 完整防护�?
| �?| 机制 |
|---|---|
| 1 | 启动�?`EnvCheck.Run()` 检测死代理 |
| 2 | UI 显示「⚠ 环境问题 N 项」横�?|
| 3 | 用户确认后一键关�?|
| 4 | `NotifyProxyChanged()` 立即通知系统刷新 |
| 5 | 本程序自己的代理走所有权语义，绝不碰用户配置 |

## [2.6.0] - 2026-11-19

**按审查清单执�?P1、P2 批次�?9 项，完成 13 项）�?*

### P1 下载入口链路

**P1-01 仓库�?zip URL**
```
修复前：.../archive/refs/heads/HEAD.zip   �?实测 404
修复后：.../archive/HEAD.zip              �?实测 200
```

**P1-02 RunJob 复用解析结果**
`DownloadJob` 新增 `Resolved` 字段。之�?`RunJob` 重新 `Parse(job.InputUrl)`�?把已转成 archive 的仓库页又解析回 RepoPage（HTML）�?
**P1-03 URL 归一�?+ Gist**
- 去掉 `?tab=...`、`#readme`、`.git`
- Gist 改为 `<gist url>/download`

实测四种输入�?```
github.com/owner/repo                     �?200
github.com/owner/repo?tab=readme-ov-file  �?200
github.com/owner/repo#readme              �?200
github.com/owner/repo.git                 �?200
```

### P1 下载完整�?
**P1-04 单流补写 .ghdl**：新�?`SaveStreamSidecar`（`chunk=-1` 标记单流�?
**P1-05 校验 Content-Range 起点**：防止镜像返回错位数�?
**P1-06 sidecar 串行�?*：加�?+ 唯一临时文件�?
**P1-07 FinalizeFile 原子替换**
```csharp
// 修复前：先删旧文件再 move，失败就两头�?File.Delete(SavePath); File.Move(partPath, SavePath);
// 修复后：�?.staged �?File.Replace
File.Move(partPath, stagedPath);
File.Replace(stagedPath, SavePath, null);
```

**P1-08 SHA256 校验期间显示"正在校验�?**

**P1-09 并发计数**
- `OperationCanceledException` �?`Active--` 执行两次 �?变负数，**已修**
- 成功�?`backoff` 重置（原来一次抖动就永久 3000ms�?- `pick` 兜底尊重 `MaxConcurrency`

**P1-10 删除竞�?*：`Cancelled` 标记，`FinalizeFile` 看到就不落盘

**P1-11 Reset 不打断下�?*：旧 client 延迟 60 �?Dispose

### P1 hosts / IP / UI

**P1-12 404 不再判死**
```csharp
if (status == 403 || status >= 500) 淘汰;   // 只这两种算失�?// 404 视为"节点可用、路径不存在"
```

**P1-14 hosts 全量比较 + 过滤拉黑**

**P1-15 Remove 无托管块直接返回**（不再弹无谓�?UAC�?
**P1-16 FixEnvIssues 移出 UI 线程**

**P1-18 PageIp 跨线�?+ 防重�?+ finally 清标�?*

**P1-19 候选上�?12 �?16**

### P2

**P2-01 明文 HTTP 默认端口 80**（之前是 443�?
**P2-04 git 只隔�?insteadOf**
```csharp
// 之前：GIT_CONFIG_GLOBAL=NUL（凭据助手、longpaths 全丢�?// 现在：生�?去掉 insteadOf、其余保�?的临时配�?```

### 未完成（下一批）

| ID | 事项 | 原因 |
|---|---|---|
| P1-13 | 探测可取�?| 需重构令牌传�?|
| P2-02 | 代理性能 | 改动面大，需压测 |
| P2-03 | SmartHosts/PAC 一�?| 需构造测�?|
| P3-01/02 | 死代�?细节 | 不影响功�?|

## [2.5.0] - 2026-11-19

**按审查清单执�?P0 批次：代理所有权。这一组会删用户配置，风险最高，优先修�?*

### P0-01 �?是否拥有代理"变成单一状�?
新增 `AppSettings.ProxyOwned`，`SetSystemProxy` 改成严格的所有权语义�?
```csharp
// 开启：没所有权 �?快照用户原配置，标记 ProxyOwned=true
// 关闭：只�?ProxyOwned && ProxyBackupValid 才还�?if (st == null || !st.ProxyOwned || !st.ProxyBackupValid)
{
    Util.Log("当前不是本程序接管的状态，跳过还原（不改动用户配置�?);
    return;      // �?关键：没有所有权�?no-op
}
```

**修复前的致命分支**�?```csharp
else
{
    // 没有快照：按"没有代理"处理
    k.SetValue("ProxyEnable", 0);
    k.DeleteValue("ProxyServer", false);      // �?用户自己配的代理被直接删�?    k.DeleteValue("AutoConfigURL", false);    // �?用户自己�?PAC 也没�?}
```

### P0-02 退出清理只保留一个入�?
**之前**：`ReallyExit` �?`OnFormClosing` 各清理一遍�?第一次执行完所有权标记就清了，第二次走"没有所有权"分支清注册表�?
**现在**�?```csharp
public void ReallyExit()
{
    ReallyExitFlag = true;
    // dispose 托盘/定时�?    Close();     // 只关窗口，清理统一�?OnFormClosing �?}

protected override void OnFormClosing(FormClosingEventArgs e)
{
    if (!_exitCleanupDone)      // 幂等，只执行一�?    {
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

**之前**�?```csharp
// IsEnabled：任何包�?127.0.0.1 的都�?我们设的"
return v.ToString().Contains("127.0.0.1");

// Disable：删除所有包�?127.0.0.1: 的变�?if (v.ToString().Contains("127.0.0.1:")) k.DeleteValue(key);
```
用户自己配的 `HTTPS_PROXY=http://127.0.0.1:7890` 会被误认成我们的，然后被删掉�?
**现在**�?- 新增 `EnvProxyOwned` + 4 组快照（`BackupEnvHttp/Https/All/NoProxy` + 各自 `Existed` 标志�?- `IsEnabled` 只认 `EnvProxyOwned && 值包�?127.0.0.1:我们的端口`
- `Disable` 没有所有权直接 return

### P0-04 残留清理只认自己的代�?
**之前**�?```csharp
if (srv.ToString().Contains("127.0.0.1:8"))   // �?泛匹配，8080/8888 都会被误�?```

**现在**�?```csharp
bool fixedProxyOurs = IsOurProxyString(srv, ourPort);           // 精确比对端口
bool pacOurs = pac.Contains("127.0.0.1:" + ourPort + "/proxy.pac");

// 别人�?PAC / 代理：只记录，绝不删
else if (pac != null) Util.Log("检测到非本程序�?PAC�? + pac + "），保持不动");
```

`EnvCheck.FixAll` �?`SystemProxyDead` 分支同理�?
### 实测验证（用户代�?127.0.0.1:7890 场景�?
```
18:14:27  检测到非本程序的系统代理（127.0.0.1:7890），保持不动
18:14:29  代理所有权：接管系统代理（�?ProxyEnable=1, ProxyServer=127.0.0.1:7890�?18:14:44  检测到本程序残留的 PAC（http://127.0.0.1:8899/proxy.pac），还原
18:14:44  代理所有权：已还原用户原有系统代理
```

## [2.4.4] - 2026-11-19

### Changed �?hosts 更新�?当前质量"决定要不要换，IP 没变就不写文�?
**用户要求**�?> 进行 IP 更新时，如果检测到的新 IP 和原来写入的 IP 一样就不动�?> 如果 IP 质量更佳就变换（比较的是**当时测的质量**，不是之前测的）�?
**实现**

```
�?先测 hosts 里当前正在用�?IP（网页评估器�? 轮，�?TTFB�?   ├─ 质量 >= 70 �? �?沿用，不测其他候�?         （耗时�?1-2 秒）
   └─ 质量 < 70 �?/ 已失�?�?进入 �?
�?完整优选（12 个候选并行测速）                    （耗时�?5-10 秒）
   └─ 得到当前最�?IP

�?写文件前比对：每个域名的 IP 都和现有记录一致？
   ├─ 一�?�?跳过写入，不�?UAC
   └─ 有变�?�?写入 hosts
```

日志会明确写出每一步的决策�?
```
hosts 沿用：github.com �?20.205.243.166（质�?96.0 分，达标�?hosts 需重测：api.github.com 的现�?IP 20.27.177.114 质量 52.3 分，低于 70 �?hosts 优�?api.github.com �?20.205.243.168�? 个可用）
hosts 优选：所有域�?IP 与现有记录一致，跳过写入
```

### 为什么之前慢

| 阶段 | 之前 | 现在 |
|---|---|---|
| 现有 IP 检�?| 无（每次都全量重测） | 6 个并发，�?1.5 �?|
| 域名测�?| **总是** 6 × 12 候�?| **只测不达标的域名** |
| TLS 复检 | 串行 6 × 4 �?= 24 �?| 并行�? 秒封�?|
| �?hosts（UAC�?| 每次都弹 | **IP 没变就不�?* |
| **典型耗时** | **10-30 �?* | **1-2 秒（IP 都好的时候）** |

慢的三个原因都消掉了�?1. 不管好坏都全量重�?�?现在先验现有 IP，好就停
2. TLS 复检串行 �?改并�?3. IP 没变也要写文件、弹 UAC �?现在比对后跳�?
### 关于"不要动原来的 IP"

`WriteViaPowerShell` 的实现一直是**只替换我们自己的托管�?*�?```csharp
// 逐行读原文件
foreach (string l in lines)
{
    if (t == BeginMark) { skipping = true; continue; }
    if (t == EndMark)   { skipping = false; continue; }
    if (!skipping) keep.Add(l);      // 托管块以外的行原样保�?}
```
你自己在 hosts 里加的任何条目不受影响�?
## [2.4.3] - 2026-11-19

### Changed �?hosts 更新改为增量，不再全量重�?
**之前**：每次更新都重新测速全�?6 个域名，然后整个托管块重写�?哪�?5 个域名的 IP 都还很好，也会被换成重新测出来的（可能更差的）结果�?
**现在**：先检查现�?IP 还能不能�?
```csharp
foreach (string domain in WebDomains)
{
    if (hosts 里有这个域名�?IP
        && IpProbe.TcpProbe(ip, 443, 1500, out ms) && ms <= 800)
    {
        result[domain] = ip;    // 保留，不参与测�?        continue;
    }
    // 不�?/ 过慢 / 本来就没�?�?才去重新优�?}
```

日志会写明：
```
hosts 增量：github.com 沿用现有 IP 140.82.116.3�?14ms�?hosts 增量：api.github.com 的现�?IP 20.27.177.114 不通，重新优�?```

**「刷�?IP」按钮例�?*：它�?`forceReProbe=true`，强制全部重测—�?用户点刷新就是想要新结果，沿用旧的没有意义�?
### Fixed �?写入慢：TLS 复检从串行改并行

**之前**（v2.4.1 加的 TLS 复检）：
```csharp
foreach (var kv in best) {           // 串行
    TlsHandshakeAsync(...).GetAwaiter().GetResult();   // 每个最�?4 �?}
// 6 个域�?× 4 �?= 最�?24 �?```

**现在**�?```csharp
Parallel.For(0, keys.Count, delegate (int i) {
    // TCP 快速筛 + TLS 握手验证
});
// 总耗时 �?最慢的那一个，4 秒封�?```

### 写入耗时对比

| 阶段 | 之前 | 现在 |
|---|---|---|
| 现有 IP 检�?| 无（全量重测�?| 6 个并�?TCP，约 1.5 �?|
| 域名测�?| 6 �?× 12 候选（并行�?| **只测需要更新的**，没有就跳过 |
| TLS 复检 | 串行 6 × 4 �?= 24 �?| **并行�? 秒封�?* |
| �?hosts（提权） | 1 �?| 1 �?|
| **合计** | **�?10-30 �?* | **�?2-6 �?*（且 IP 好时可能完全跳过测速） |

## [2.4.2] - 2026-11-19

### Fixed �?回退 DNS 之后永远不会自动恢复

**问题现场**（用�?13:42 的检测报告）�?```
[3/5] �?hosts 无对应记录，直接走公�?DNS 解析
[4/5] [通] 20.205.243.166  115 ms
[5/5] B 良好�?14ms，TLS MATCH�?```

hosts 是空的，网络其实已经恢复（DNS 给的 IP 能用），�?*没人把它写回�?*�?
时间线：
```
13:29  hosts=20.6.7.17    不可�?13:35  hosts 无记�?       回退 DNS ✓（这一步是对的�?13:42  hosts 仍无记录      网络恢复了，但没有触发重新写�?```

**根因**：健康检查里这一�?
```csharp
if (!HostsManager.IsApplied()) return;   // hosts 空了就直接跳�?```

hosts 一旦被回退成空，健康检查就认为"没有需要维护的东西"�?*永远不再尝试写入**�?用户看到「自�?IP 优选」开关还是开着的，以为在加速，其实完全没生效�?
**修复**：区分两�?hosts 为空"的情�?
```csharp
if (!HostsManager.IsApplied())
{
    // 开关开着�?hosts �?= 之前回退�?DNS，网络恢复后要补�?    if ((DateTime.Now - _lastHealthRetry).TotalMinutes < 10) return;  // 10 分钟冷却
    _lastHealthRetry = DateTime.Now;
    Util.Log("hosts 健康检查：优选开关是开着的但 hosts 为空（之前回退�?DNS），尝试重新写入");
    ApplyHostsNow(false, token);
    return;
}
```

冷却�?发现�?IP 重测"共用同一个计时器，避免频繁弹 UAC�?
### 现在�?hosts 生命周期（完整）

| 状�?| 触发 | 行为 |
|---|---|---|
| 开关打开 | 用户点击 | 测�?�?写入 |
| �?IP 失效 | 每分钟健康检�?| 重测替换 |
| IP 建连 > 800ms | 每分钟健康检�?| 重测替换 |
| **全部 IP 不可�?* | 重测结果为空 | **回退 DNS（删 hosts�?* |
| **hosts 为空但开关开着** | **每分钟健康检�?* | **10 分钟冷却后重新尝试写�?* �?本次修复 |
| 关闭开�?/ 退�?| 用户操作 | 删除 hosts |

## [2.4.1] - 2026-11-19

### Fixed �?选了一�?TLS 校验失败�?IP，却跳过延迟�?6 倍的优秀节点

**问题现场**（用�?13:24:57 的检测报告）�?```
hosts:  140.82.116.3    �? 712 ms，抖�?1004 ms，TLS FAIL，D 差（46 分）
DNS:    20.205.243.166  �? 113 ms，抖�?4 ms，TLS MATCH，A 优秀�?6 分）
```

一�?TLS 都握不上的节点被写进 hosts，而同一时刻 DNS 给的 A 级节点被跳过�?
**根因**：写入前的复检只看 **TCP 通不�?*

```csharp
// 修复�?if (!IpProbe.TcpAlive(kv.Value, 443, 1500)) { 剔除 }
```

`140.82.116.3` �?TCP 是通的�?14ms），所以通过了复检�?但它�?TLS 校验 FAIL、抖�?1004ms，实际体验极差�?
**修复：复检升级为两�?*

```csharp
// �?TCP 快速筛�?.5 秒）
if (!IpProbe.TcpAlive(ip, 443, 1500)) { 剔除; continue; }

// �?TLS 握手验证�? 秒）—�?新增
SslStream ssl = IpProbe.TlsHandshakeAsync(ip, host, 4000).GetAwaiter().GetResult();
if (ssl == null) { 剔除; }     // 证书不匹�?/ 握手失败 / 超时
else ssl.Dispose();
```

日志会明确区分两种失败：
```
写入前复检：github.com �?140.82.116.3 TCP 不通，剔除
写入前复检：github.com �?140.82.116.3 TLS 握手失败，剔�?```

### 时间线补充说�?
同一份报告里还有个细节：
```
13:29  hosts=20.6.7.17  �?不可�?13:35  hosts 无记�?    �?已回退公网 DNS �?13:38  DNS=20.205.243.166 A 优秀�?14ms�?13:38:34 之后同一 IP 持续不�?```

**13:35 那次"hosts 无记�?说明回退逻辑生效�?*——所有优�?IP 都不可用时自动交�?DNS�?�?13:38 之后网络继续恶化，连 DNS 给的 IP 也开始不通，这是链路本身在断，不是选路问题�?
## [2.4.0] - 2026-11-19

代码重构：消除多轮迭代累积的重复实现�?*行为完全不变**，只是把散落的逻辑收敛�?
### Removed �?死代�?85 �?
| 函数 | 行数 | 引用次数 |
|---|---|---|
| `IpPicker.TlsProbeAsync` | 53 | 0 |
| `IpPicker.TcpPingAsync` | 32 | 0 |

两个都是早期版本留下的，早被 `HttpProbeAsync` 取代，一直没人删�?
### Added �?`IpProbe` 公共探测层（104 行）

把散�?8 个地方的「TCP 连接 + 超时 + Close」和 4 处证书校验回调收敛成一处：

```csharp
public static class IpProbe
{
    Task<TcpClient> ConnectAsync(ip, port, timeoutMs, ct)   // 失败返回 null
    bool TcpAlive(ip, port, timeoutMs)                       // 同步�?    bool TcpProbe(ip, port, timeoutMs, out int elapsedMs)    // 带耗时
    SslStream CreateVerifiedSsl(Stream inner)                // 强制校验证书
    int ParseStatusCode(string head)
}
```

**替换的重复实�?*

| 位置 | 原来 | 现在 |
|---|---|---|
| `MainForm.TcpAlive` + `TcpProbe` | 22 �?| `IpProbe.TcpProbe` |
| `HostsUtil.TcpOk` | 12 �?| `IpProbe.TcpAlive` |
| `HostsManager.MeasureEntries` 内联 | 16 �?| `IpProbe.TcpProbe` |
| `IpPicker.IsTcpReachableAsync` | 12 �?| `IpProbe.ConnectAsync` |
| `IpQuality` 证书回调 | 10 �?| `IpProbe.CreateVerifiedSsl` |
| `WebIpQuality` 证书回调 | 10 �?| `IpProbe.CreateVerifiedSsl` |
| `IpQuality.ParseStatusCode` | 12 �?| `IpProbe.ParseStatusCode` |
| `WebIpQuality.ParseStatusCode` | 12 �?| `IpProbe.ParseStatusCode` |

**最大的收益是安�?*：「证书必须完全有效」这条规则以前要�?4 个地方各写一遍，
漏改一处就留个洞。现在只�?`IpProbe.CreateVerifiedSsl` 一个实现�?
### 行数变化

```
重构�? 10,280 �?重构�? 10,258 �?  (-22)
```

总行数几乎没变（新增�?IpProbe 抵消了删除的重复），�?*重复代码�?8 处降�?1 �?*�?这次的目标不是减少行数，是消�?同一个逻辑散在多处、改一处漏三处"的风险�?
### 回归验证（全部通过�?
```
断点续传    URL 不同 �?test (2).bin        �?hosts 优�? 候�?12 个，全部实测              �?网页评估    12 个候选正常评�?淘汰            �?```

## [2.3.4] - 2026-11-19

### Fixed �?健康检查只�?通不�?�?122ms �?IP 被判定为健康

**问题现场**（用�?13:29 的检测报告）�?```
hosts 记录:  20.6.7.17     �?记忆库把它找回来�?�?443 测试:    [通] 1122 ms
质量报告:    0/1 不可�?```

`20.6.7.17` �?13:17 时是 **A �?96 分（116ms�?*，现在劣化到 **1122ms**—�?慢了 10 倍，网页要等十几秒才出来�?
但健康检查只判断「TCP 通不通」，1122ms �?�?，所�?*不触发重�?*�?用户就一直用着这个劣化节点�?
**修复：健康检查增加延迟阈�?*

```csharp
const int SLOW_MS = 800;
foreach (Entry e in entries)
{
    int ms;
    bool ok = TcpProbe(e.Ip, 443, 2500, out ms);   // 现在会返回建连耗时
    if (!ok)            { unhealthy = true; break; }   // 连不�?    if (ms > SLOW_MS)   { unhealthy = true; break; }   // 连得上但太慢
}
```

日志会明确区分：
```
hosts 健康检查：20.6.7.17 �?443 已不通，立即重新优�?hosts 健康检查：20.6.7.17 建连 1122ms 过慢�?800ms），重新优�?```

### Fixed �?防重测风�?
如果当前网络所有候选都慢（比如整体劣化），健康检查会每分钟触发一次重测，
每次重测都要�?UAC —�?用户会被弹窗刷屏�?
加了 **10 分钟冷却**�?```csharp
if ((DateTime.Now - _lastHealthRetry).TotalMinutes < 10) return;
```

### 验证 �?记忆库确认生�?
用户 13:29 的报告显示：`hosts 记录: 20.6.7.17`

这正�?13:17 时测�?A �?96 分、之�?DNS 再也不返回的那个 IP�?**2.3.3 的「历史高�?IP 记忆库」起作用�?*——DNS 不给它，软件把它从记忆里捞了回来�?
## [2.3.3] - 2026-11-19

### Added �?历史高分 IP 记忆�?
**问题**（用户提供的 13:13~13:21 完整时间线）�?
```
13:17  DNS �?20.6.7.17      A �?96 分（116ms / 抖动 6ms�?13:18  DNS �?20.6.7.17      B �?72 �?13:21  DNS 只给 140.82.116.3 C �?53 分（3 轮只 1 轮通）
```

DNS 是轮换的——某个时刻给�?A 级节点，之后就不再给了�?如果软件只依�?当前 DNS 返回什�?，那个曾经验证过的好节点就彻底丢了�?
**修复**：每次评估时记住高分 IP（分�?�?0），下次候选池把它带上重新测�?
```csharp
// 评估结束
IpHealthTracker.Remember(host, q.Ip, q.Score);   // 只记 >=60 分的

// 组装候选池（现在是四路来源�?ips.AddRange(KnownIps[host]);              // �?硬编�?ips.AddRange(await DohAsync(host));        // �?DoH
ips.AddRange(系统 DNS 解析结果);            // �?系统 DNS（总是加入�?ips.AddRange(IpHealthTracker.Recall(host)); // �?历史高分记忆（新增）
```

每个域名最多记 6 个，重新测速时仍然验证——还能用就继续用，不能用了自然淘汰�?
### 时间线验证（来自用户报告�?
| 时间 | hosts 指向 | 质量 | 说明 |
|---|---|---|---|
| 13:13 | 20.205.243.166 | D 不可�?| 443 超时 |
| 13:17 | 20.205.243.166 | 117ms �?| 恢复 |
| **13:21** | **140.82.116.3** | **A 91 �?* | **健康检查自动换�?IP** �?|
| 13:21 | 140.82.116.3 | C 53 �?| �?IP 后续不稳�?|

13:21 那次自动切换证明 2.3.1 的「每分钟健康检查」是有效的—�?发现�?IP 不通后立刻重测并替换，没有�?30 分钟�?
## [2.3.2] - 2026-11-19

### Fixed �?系统 DNS 能解析到�?IP，但软件从不用它

**问题现场**（用户检测报告）�?```
hosts 记录:  20.205.243.166   443 通但 1123ms，质�?0/1 不可�?DNS 解析:    20.6.7.17        104ms，抖�?7ms，TLS 证书 MATCH，B 良好
```

明明 DNS 给了一个好得多�?IP，软件却死守硬编码列表里的�?IP�?
**根因**�?```csharp
// 修复�?if (ips.Count == 0)     // �?只有 KnownIps �?DoH 都拿不到时才用系�?DNS
{
    IPAddress[] addrs = await Dns.GetHostAddressesAsync(host);
    ...
}
```
硬编码列表永远非空，所以系�?DNS 分支**永远不会执行**�?运营�?DNS 偶尔返回的新节点（如 `20.6.7.17`）完全进不了候选池�?
**修复**：三路来源合并，一起参与测速排�?
```csharp
List<string> ips = new List<string>();
ips.AddRange(KnownIps[host]);            // �?硬编码已知节�?ips.AddRange(await DohAsync(host, ct));  // �?DoH（防污染�?foreach (IPAddress a in await Dns.GetHostAddressesAsync(host))  // �?系统 DNS（总是加入�?    if (a.AddressFamily == InterNetwork && !ips.Contains(...)) ips.Add(...);
```

### 说明
`20.6.7.17` �?DNS 轮换的结果——GitHub �?DNS 会按地理位置/负载返回不同节点�?每次解析可能不同。所以软件不能只依赖某一时刻的固定列表，
必须每次都把"当前 DNS 实际给出的地址"纳入候选一起测�?
## [2.3.1] - 2026-11-19

### Fixed �?hosts 写入失效 IP 后网页完全打不开，且软件无感�?
**问题现场**（用户提供的检测报告）�?```
hosts 记录:  20.205.243.166 github.com
443 测试:    [不通] 20.205.243.166  超时无响�?DNS 解析:    20.247.166.64（但 hosts 优先，浏览器仍走�?IP�?结果:        github.com 打不开，界面却显示"正常"
```

**根因**：hosts 是静态映射，写进去之后浏览器就一直用它�?优�?IP 可能几分钟内就失效（限流、路由变化、节点下线）�?而原来只�?30 分钟一次的定时重测，中间这段时间用户完全打不开�?且没有任何提示�?
**三道修复**

**�?每分钟健康检查（新增 `StartHostsHealthCheck`�?*
```csharp
// �?60 秒检查一�?hosts 里的 IP 还能不能连上 443
foreach (Entry e in HostsManager.ReadEntries())
    if (!TcpAlive(e.Ip, 443, 2500)) { dead = true; break; }

if (dead) ApplyHostsNow(false, token);   // 立刻重测替换
```
发现不通就**立即**重新优选，不等 30 分钟�?
**�?重测间隔 30 分钟 �?5 分钟**
```csharp
const int REFRESH_MINUTES = 5;
```

**�?写入前二次验�?+ 全部失效时回退 DNS**
```csharp
// 测速结果再快�?TCP 复检一遍（1.5 秒），刚挂掉的当场剔�?foreach (var kv in best)
    if (!TcpAlive(kv.Value, 443, 1500)) best.Remove(kv.Key);

// 一个可用的都没�?�?删掉 hosts，交还公�?DNS
if (best.Count == 0 && HostsManager.IsApplied())
    HostsManager.Remove(out msg);
```
留着一条坏 IP 比没有更糟——浏览器会一直连那个死地址�?
### 影响
修复后即使优�?IP 再次失效，也会在 **60 秒内**被发现并替换�?若当前网络所有候选都不可用，会自动回退系统 DNS，不会让用户卡在�?IP 上�?
## [2.3.0] - 2026-11-19

**完成开发校验清单里 T-2 ~ T-7 的全部待办�?*

### Added �?IP 健康度管理（T-2 + T-4�?
新增 `IpHealth.cs` / `IpHealthTracker`，给每个 IP 建健康档案：

| 字段 | 用�?|
|---|---|
| `FailStreak` | 连续失败次数，成功一次清�?|
| `TotalFail/TotalOk` | 长期稳定性观�?|
| `LastScore/BestScore` | 判断"跌了多少" |
| `LastSpeedKBps` | 吞吐趋势 |
| `BanUntilTicks` | 拉黑到期时间 |

**规则**
- 连续失败 **3 �?* �?拉黑 **10 分钟**（期间不作为候选，避免每次先撞同一个坏 IP 白等 5 秒）
- 分数相对历史最好值跌�?**> 60%** �?标记退化，排到候选末�?- 任何一次成�?�?连败清零、解除拉黑（网络会恢复，不能永久封）
- 拉黑到期自动放出，重新参与测�?
**接入�?*
- `ProxyServer.ConnectUpstream`：连之前�?`Filter()` 剔除拉黑 IP，连成功/失败都上�?- `IpQualityEvaluator` / `WebIpQualityEvaluator`：每次评估结束上报分数和吞吐

### Added �?降级日志（T-5�?
下载线路选定后明确记录原因：

```
降级：直连不可用，已自动切换到镜像「ghproxy.net�?线路选择：镜像「ghfast」比直连更快，已优先使用
线路选择：使用直连（2 条候选可用）
```

不再出现"悄悄用镜像，用户以为在直�?的情况�?
### Added �?连接池可重建（T-6�?
`HttpEngine.Client` �?`readonly` 改为可重建，新增 `HttpEngine.Reset()`�?
```csharp
public static void Reset()
{
    HttpClient old = _client;
    _client = CreateClient(60);   // 全新 handler + 空连接池
    old?.Dispose();
}
```

「刷�?IP」现在会调用它——彻底丢弃指向旧 IP 的连接，比只�?DNS 更彻底�?
### Added �?IPv6 探测后择优（T-7�?
策略�?完全不用 IPv6"升级�?测通才�?�?
```
解析 AAAA 记录
  �?最多取 2 个地址�?443 TCP 连通测试（3 秒超时）
  �?只有真实连通的才加入候�?  �?连不通的直接跳过，不浪费任何等待时间
```

这样既保留了 IPv6 更快时的收益，又不会重蹈"AAAA 有记录但完全不通导致长时间卡住"的坑�?
### 清单状�?
`docs/双模式开发校验清�?md` �?**63 个检查项全部标记为已实现**，无剩余待办�?
## [2.2.1] - 2026-11-19

### Added �?双模式开发校验清�?新增 [docs/双模式开发校验清�?md](docs/双模式开发校验清�?md)，把「IP 优选直连」和「镜像多线程下载�?两套模式的职责边界�? �?IP 直连坑位�? 类镜像坑位、兜底降级和安全合规逐条列出�?每条都标注了「已实现 / 部分实现 / 未实现」和对应代码位置，供后续开发自查�?
### Fixed �?对照清单核查时发现的两个真问�?
**�?`HttpEngine` 全局关闭了证书校�?*
```csharp
ServicePointManager.ServerCertificateValidationCallback = delegate { return true; };  // 删掉
```
整个下载通道（包括第三方镜像）都不验证证书，镜像被劫持时下回来的就是攻击者的文件�?现在�?.NET 默认校验；证书有问题的镜像会在探测阶段被淘汰，而不是悄悄接受�?
**�?连接�?/ DNS 缓存不失�?*
- 新增 `ServicePointManager.DnsRefreshTimeout = 30000`：hosts �?IP �?30 秒内生效
- 「刷�?IP」自动执�?`ipconfig /flushdns`，解�?IP 换了但速度没变"

### Added �?SHA256 完整性校�?- 下载完成�?*总是**计算文件 SHA256 并记录到日志和任务信�?- 如果调用方设置了 `DownloadJob.ExpectedSha256`，完成前严格比对�?  不一致直接判失败（不把坏文件交给用户�?- 长度校验保留，作为第一道闸

## [2.2.0] - 2026-11-19

**根据用户提供�?v2.1.9 完整测试报告�?5 个缺陷，2 �?P0）逐个修复�?*

### Fixed �?P0

**BUG-01 断点残片复用导致"下载完成但内容损�?**
- 原来只看 `.part` 是否存在就直接续传，来路不明的残片会被当作续传起点，
  拼出的文件长度刚好对得上，`FinalizeFile` 只校验长度，于是判定"完成"但内容是错的�?- 新增 `CanTrustResume()`：必须同时满足「`.ghdl` 存在�?「记录的 URL 与本次完全一致」才允许续传�?- �?`.part` 但断点不可信 �?**强制换名**（`档案 (2).zip`），脏残片留在原地由用户处理�?- 实测：`--resume-test` �?3 项从 `test.bin` 变为 `test (2).bin` �?
**BUG-02 关闭优选后的竞态：hosts 被写回、定时器复活**
- 新增 `_hostsCts`（CancellationTokenSource）；`SetAutoHosts` 每次调用先取消上一轮在飞任务并 Dispose 定时器�?- `ApplyHostsNow` 全链路检查令牌：测速前后、写 hosts 前都验证「是否仍开启」�?- 后台完成回调也先检�?`Settings.AutoHosts` 才创�?30 分钟定时器�?
### Fixed �?P1

**BUG-03 关闭网页加速不�?hosts 定时�?*
- `ToggleProxy(false)` 改为统一调用 `SetAutoHosts(false)`，一次把「删 hosts + 取消任务 + 停定时器」做全�?
**BUG-04 0 个可用仍写入 hosts**
- `IpPicker` 不再把全部候选回填成"可用"。新�?`allowFallback` 参数�?  - hosts 优选传 `false`（只用真正验证过的）
  - 代理�?`true`（允许兜底试一下）
- 0 可用时日志明确写「候选全部不可用，返回空（不写入 hosts）」�?
**BUG-05 单流下载无超时，可无限卡 0 字节**
- `SingleStreamAsync` 的每�?`ReadAsync` 增加 **25 秒无数据超时**，超时抛 `TimeoutException` 切换到下一条线路�?
**BUG-06 单流下载进度�?0%**
- �?400ms �?`DoneBytes / TotalBytes` 更新 `job.Progress`，进度条正常推进�?
**BUG-07 启用 PAC 不备份，关闭时删掉用户原代理**
- 启用前快�?`ProxyEnable` / `ProxyServer` / `AutoConfigURL` / `ProxyOverride` �?Settings�?- 关闭时原样写回；只在首次开启时快照（重复开启不会把我们的值备份进去）�?
**BUG-08 全局 git insteadOf 覆盖程序选的镜像**
- `GitHelper.RunAsync` 增加 `GIT_CONFIG_GLOBAL=NUL` + `GIT_CONFIG_NOSYSTEM=1`�?  彻底隔离用户全局配置，克隆只走程�?`-c` 传入的镜像�?
### Fixed �?P2 / P3

- **BUG-09**：URL 不同强制换名（已�?BUG-01 中一并修复）
- **BUG-10**：镜像候选按最�?URL 去重，不再出现两条相同地址
- **BUG-11**：「刷�?IP」不再偷偷开启优选——优选关着时只清线路缓存，不动 hosts
- **BUG-12**：网页加速页�?hosts 开关也�?`HostsManager.IsApplied()` 为准，与 IP 页一�?- **BUG-13**：补充注释说明「退出时�?hosts」是设计行为，启动恢复逻辑仅兼容旧版本
- **BUG-14**：`settings.json` 改为**原子�?*（临时文�?+ `File.Replace` + `.bak`），
  避免写一半崩溃导致配置丢�?- **BUG-15**：保存目录不可用时不再静默改�?C 盘，会在任务信息里明确提�?
### 验证记录
```
--resume-test
1) 无任何文�?       -> test.bin
2) 断点 url 相同     -> test.bin        (应等�?test.bin)
3) 断点 url 不同     -> test (2).bin    (应换�?   �?修复前是 test.bin
```

## [2.1.9] - 2026-11-18

### Fixed �?IP 优选开�?打不开"（点开又自己弹回去�?两个原因叠在一起：

**�?刷新时机错了**
```csharp
// 错的
_sw.Changed += delegate { SetAutoHosts(_sw.On); RefreshAll(); };
```
`SetAutoHosts(true)` 内部�?`Task.Run` 异步�?hosts，但 `RefreshAll()` 下一行就执行了—�?此时 hosts 还没写，读到"�?，于是按"hosts 为准"的规则把开关拨回关闭�?
**�?状态同步规则太激�?*
```csharp
// 错的：只�?hosts 有没有内�?_sw.On = applied && Settings.AutoHosts;
```
正在写入的这段时间里 `applied=false`，开关就被误判成"应该�?�?
修法：引�?`_writing` 标志区分三种状�?
| 状�?| 开关显�?|
|---|---|
| `applied=true` | 开 |
| `applied=false` 且正在写�?| 保持用户点的状�?+ 显示"正在测速并写入�? |
| `applied=false` 且不在写�?| �?+ 提示"写入未成功（可能是管理员权限被拒绝）" |

并且 `SetAutoHosts` 增加�?`onDone` 回调，UI 只在**真正写完**之后才刷新�?
### 说明
「自动推荐」是**下载线路模式**，和 IP 优选是两个独立功能，互不影响�?如果开自动推荐�?IP 优选打不开，是上面这个 bug，不是功能冲突�?
## [2.1.8] - 2026-11-18

### Changed �?hosts 生命周期跟着"加速状�?�?用户的要求：**不再加速时，hosts 里不该留着本程序写的东西�?*

三处联动清理�?
**�?关闭「网页加速」时**
```csharp
_main.Settings.AutoHosts = false;
if (HostsManager.IsApplied()) HostsManager.Remove(out msg);
```
关掉代理 = 不再加速，hosts 条目一并撤掉，避免"以为关了其实 DNS 还被改着"�?
**�?软件正常退出时**
```csharp
protected override void OnFormClosing(...)
{
    Proxy.Stop(); SetSystemProxy(false); ProxyEnv.Disable();
    if (HostsManager.IsApplied()) HostsManager.Remove(out msg);   // 新增
    Settings.AutoHosts = false;
}
```

**�?启动时补清理"孤儿 hosts"**
上次退出时如果�?UAC 挡掉 / 进程被强杀，托管块会残留，而设置里已经�?false�?新增 `CleanupOrphanHosts()`：启动时发现「设置关着�?hosts 有托管块」就清掉�?
实测日志�?```
23:17:21  检测到残留�?hosts 托管块（设置里已关闭优选），清�?23:17:21  孤儿 hosts 已清�?清理后托管块: 0
```

### 说明
退出时清理 hosts 需要管理员权限，如�?UAC 点「否」会失败——这时靠�?�?条在下次启动时兜底�?
## [2.1.7] - 2026-11-18

### Fixed �?hosts 测速从 23 秒降�?9 �?`ProbeBest()` 原来�?*串行**遍历 6 个域名，每个最多等 12 秒，最�?72 秒�?用户看到的就�?正在写入�?卡很久�?
改成并行�? 个域名同时开跑，总耗时 �?单个域名�?实测�?
```
改之前：  23 秒（6 个域名轮流）
改之后：   9 秒（并行�?```

### Fixed �?开关状态与 hosts 实际情况不同�?用户手动删掉 hosts 托管块后，设置里 `AutoHosts` 还是 `true`�?界面继续显示「已开启」，但实际什么都没生效�?
现在 `RefreshAll()` �?`HostsManager.IsApplied()` 为准�?
```csharp
bool applied = HostsManager.IsApplied();
_sw.On = applied && Settings.AutoHosts;   // 两者都成立才算开�?```

hosts 里没有条目时直接显示「hosts 里没有本程序的条目（未生效）」�?
### 验证过的行为
- **自动推荐**：正常。日志实�?4 条候选里选中最快的 �?`ghproxy.net�?453ms），独占 16 并发`
- **hosts 移除**：关掉开关后完全清空，`grep -c` 结果�?0，非注释行为�?
## [2.1.6] - 2026-11-18

### Added �?网页/API 专用评估器（`WebIpQualityEvaluator`�?�?2.1.5 的下载类评估器分开，两套规则各管各的�?
**为什么必须分开**：实测同一时刻、同一台机器—�?
```
网页类最�? 140.82.113.3     总分 80.4   TTFB 367ms
下载类最�? 185.199.110.133  总分  9.3   25 KB/s
```

两个最优解完全不同。一个首包快但带宽差的节点适合开网页、不适合下大文件�?反过来也一样。用同一套分数选，必然有一边选错�?
**前置过滤**（与下载类相同）
- TCP 443 连�?- TLS 握手成功 + 证书链完全有�?- HEAD 请求返回�?4xx/5xx�?01/302 允许�?- 3 轮中任何一轮失败整体淘�?
**打分（总分 100�?*
| �?| 分�?| 依据 |
|---|---|---|
| TLS + TTFB | 55 | 握手完成到收到响应首字节�?00ms 内满分�?000ms 归零 |
| 延迟抖动 | 20 | 3 �?TTFB 极差�?0ms 内满分�?00ms 归零 |
| TCP RTT | 15 | 连接建立耗时�?0ms 内满分�?00ms 归零 |
| 传输丢包 | 10 | 3 �?TTFB 的最�?最快比值（某轮骤增 = 丢了包在重传�?|

**实现要点**
- �?**HEAD** 请求，不拉正文，�?3 轮流量也几乎无感
- 全部异步 + 并发限流，不阻塞 UI
- 只用 .NET 原生 API

### 实测（github.com�?2 个候选）
```
140.82.113.3    总分 80.4  | TTFB 367ms (53.6/55)  抖动 350ms (11.7/20)  RTT 245ms  丢包 (4.1/10)
20.27.177.113   总分 65.0  | TTFB 327ms (54.5/55)  抖动 723ms ( 2.0/20)  RTT 423ms  丢包 (1.1/10)
140.82.112.3    总分 54.9  | TTFB 900ms (42.8/55)  抖动1656ms ( 0.0/20)  RTT 257ms  丢包 (1.4/10)
```

12 个里 9 个被前置过滤淘汰（TCP 超时 / TLS 超时 / 连接被关），
说明当前链路质量确实很差——不是评估器太严，是候选真的连不上�?
## [2.1.5] - 2026-11-18

### Added �?IP 质量评估器（`IpQualityEvaluator`�?�?下载�?CDN 节点"的实际使用场景设计的评分体系，替换原来只看握手延迟的粗糙判断�?
**前置过滤（不满足直接淘汰�?*
- TCP 443 必须连�?- TLS 握手必须成功�?*证书链完全有�?*（域名不匹配直接淘汰�?- HTTP 状态必须是 200/206�?03 直接淘汰
- 3 轮采样中任何一轮失败（超时 / 无正�?/ 异常）整体淘�?
**打分（总分 100�?*
| �?| 分�?| 依据 |
|---|---|---|
| 大包传输速度 | 60 | 真实下载 512KB 的平均速度�?048 KB/s 封顶 |
| 传输稳定�?| 20 | �?32KB 窗口采样，最慢窗�?最快窗口的比值（丢包会让它骤降） |
| TCP RTT | 10 | 连接建立耗时�?0ms 内满分�?00ms 归零 |
| 延迟抖动 | 10 | 3 �?RTT 的极差，5ms 内满分�?00ms 归零 |

**实现要点**
- 全程 HTTPS 真实请求�?*不用 ICMP ping**
- 下载类域名自动使用真实文件路径（`raw` �?`MASTER` 文档、`codeload` �?打包接口），
  避免 `/` 返回 404 导致全被误淘�?- 异步 + 并发限流（默�?6），支持批量 IP 输入
- 只用 .NET 原生 API（`System.Net.Sockets` + `System.Net.Security`�?
### 说明
"丢包与重�?这一�?.NET 没有直接 API，用**传输窗口速度的稳定�?*作为代理指标�?真实丢包会让某些窗口速度骤降到接�?0，比值就会很差。实测一个劣化链路：

```
185.199.110.133  总分 9.3  | 速度 25 KB/s (0.7/60)  稳定 0.1/20  RTT 157ms  抖动 225ms
185.199.111.133  总分 7.0  | 速度 28 KB/s (0.8/60)  稳定 1.4/20  RTT 442ms  抖动 994ms
185.199.109.133  总分 3.1  | 速度 15 KB/s (0.4/60)  稳定 2.7/20  RTT 1578ms 抖动 4298ms
185.199.108.133  淘汰（第 2 轮无正文，间歇性断流）
```

## [2.1.4] - 2026-11-18

### Fixed �?安全
- **IP 优选时�?TLS 探测原来忽略所有证书错�?*（`delegate { return true; }`），
  意味着任何 IP 只要能完�?TLS 握手就会被判�?可用"�?  DNS 污染返回的劫�?IP 也会通过，被写进 hosts 后用户会被导向假站点�?- 现在要求证书链完全有效（`SslPolicyErrors.None`），域名不匹配直接判失败�?- 实测：修复后 `api.github.com` 的优选结果从 `20.27.177.114` 变成 `20.205.243.168`�?  说明确实过滤掉了不合格的候选�?
### 说明
`57.155.223.240` 这类"看起来不�?GitHub"�?IP 通过了验证，是因为它确实是合法的�?证书 `CN=github.com` �?Sectigo 签发、PTR 也指�?github.com，只是不在旧的硬编码列表里�?
## [2.1.3] - 2026-11-18

### Changed �?IP 优选页排版
- 标题旁增�?*状态胶�?*（已开�?/ 已关闭），开开关一眼能看出�?- 三个按钮从标题区挪到卡片右侧、统一基线�?  - **刷新 IP** —�?蓝底主操�?  - **还原 hosts** —�?红框（破坏性操作，视觉上区分开�?  - **编辑 hosts** —�?普通灰�?- 「上次更新」文字缩短为 `上次更新 11-18 21:52 · �?30 分钟自动刷新`�?  不再被裁�?- 去掉重复�?测速中"提示（列表每行已经显示）

## [2.1.2] - 2026-11-18

### Added
- **「编�?hosts」按�?*（IP 优选页）：用管理员权限的记事本直接打开 hosts�?  改完 Ctrl+S 就能保存，不用自己去 `C:\Windows\System32\drivers\etc` 里翻
- **「还�?hosts」按�?*：把 hosts **整体恢复�?Windows 初始状�?*
  （只剩注释、没有任何条目），原文件自动备份�?`hosts.bak-时间戳`

### Changed
- 「还�?hosts」的语义变了：以前只删本程序写入的托管块（保留用户自己的条目），
  现在按需求改成整体重置。两者都会先弹确认框说明"你自己的条目也会被清�?

## [2.1.1] - 2026-11-18

### Added
- **下载卡片显示直连实际使用�?IP**：状态行末尾追加 `· IP 20.27.177.113`�?  能直接看�?IP 直连"模式下到底连的哪个地址（开�?hosts 优选时就是优�?IP�?- **「刷�?IP」按�?*（IP 优选页）：清空代理的优选缓�?+ 重新测速写 hosts�?  之后新开的连接就会走新选出�?IP，不需要重启软�?
### Fixed
- 下载�?盲试"分支（探测全失败时）会崩�?`保存失败：文件名不能�?null`—�?  文件名和保存路径的计算被放在了盲�?return 之后
- 环境自检�?*自己写入�?hosts 优选块**当成"用户写死的坏 IP"反复报警�?  现在会跳�?`# >>> GitHubBooster (auto-managed) >>>` 这一�?- 下载卡片�?IP 文字被卡片底部裁切，改为合并到状态行

## [2.1.0] - 2026-11-18

这一版解决了一�?*架构层面的副作用**：加�?GitHub 不该让整台电脑的网络都绕一圈�?
### Changed �?系统代理改用 PAC（重大变更）
- 以前：`ProxyServer = 127.0.0.1:8899`�?*所有应�?*的流量都进代理�?  �?GitHub 域名虽然原样直通，但多了一跳、多一�?DNS、多一条长连接�?  豆包 / Electron 这类几十个并发长连接的应用会"能连上但用不�?�?- 现在：`AutoConfigURL = http://127.0.0.1:8899/proxy.pac`�?  PAC 里只�?GitHub 域名返回 `PROXY 127.0.0.1:8899`，其余一�?`DIRECT`�?- 收益�?  - �?GitHub 流量完全不进代理，零影响
  - **代理挂掉�?PAC 拿不到，Windows 自动退回直�?*——最�?GitHub 打不开�?    不会再出�?有网却整机上不了�?

### Removed �?不再设置 WinHTTP 代理
- `netsh winhttp set proxy` 只影�?Windows 更新和系统服务，加�?GitHub 不需要它
- 它就是两�?有网却上不了�?的真凶（注册表关了但 WinHTTP 还指着死端口）

### Added �?IP 优选页
- 新增导航页，列出 hosts 里正在生效的每条记录：域�?/ IP / 实时延迟 / 健康状�?- 显示上次更新时间�?重新测�?一键重测并重写 hosts
- 延迟着色：<200ms 绿�?600ms 黄、更高红

### Added �?修复网络工具
- `修复网络.cmd`：独立于软件的应急脚本，双击自动提权
- 一次做完四件事：关系统代理、重�?WinHTTP、清环境变量、刷�?DNS
- 软件被强杀、又不想打开它的时候用这个

### Fixed
- **代理异常退出后系统代理残留导致整机断网**�?  - 启动清理补上 WinHTTP 这一层（之前只清 WinINET�?  - 新增看门狗：�?5 秒检查，配置说该开但代理实际停了就立刻还原系统代理
- 侧栏「IP 优选」和「关于」的点击指向互换（两个页面互相跳错）
- IP 优选页标题�?测速中"文字重叠

## [2.0.0] - 2026-11-08

这一版把「能用」变成了「可预期」：下载不再莫名失败，线路策略可以自己选，
网页连通性不再依赖某个程序认不认代理�?
### Added �?下载线路策略
- 设置页新�?*三选一**：`自动推荐` / `只用 IP` / `只用镜像`，默认自�?- **自动**：测速后选最快的那条线路，独占全部并发（其余仅作故障备用�?- **只用 IP**：只走直连，配合 hosts 优选的 IP，单线路多连接分�?- **只用镜像**：多条镜像分摊带宽，完全不碰 `github.com`
- 下载 / 克隆 / 网页加速三�?*右上角显示当前线�?*，副标题随模式变�?
### Added �?hosts 自动 IP 优�?- �?GitHub 网页域名解析到实测最快的 IP�?*所有程序都生效**（不用配代理�?- 只托管网页必需域名（github.com / api / gist / assets / avatars / raw）；
  下载和克隆走镜像，那几个域名**故意不写**，避免优�?IP 失效时反而拖累下�?- �?30 分钟自动重新测速更新，�?UAC 提权
- 网页加速页加�?*还原 hosts**」按钮，一键清掉自己写的段并刷�?DNS

### Added �?下载交互
- **暂停 / 继续**：暂停后按钮变「继续」，从断点恢�?- **取消**：丢弃任务并删除 `.part` / `.ghdl`
- **×**：从列表移除，同时删掉磁盘上的文�?- 「打开目录」只在下载完成后出现

### Fixed
- 取消后重新下载会生成 `xxx (2).exe`，旧�?`.part` 留在目录�?�?断点复用
- `对路径的访问被拒绝`：`FileShare.Read` 改成 `ReadWrite`，文件被占用时自动换�?- 探测全失败时直接报「所有线路不可用」→ 改为盲试，暴露真�?HTTP 错误（如 404�?- 点暂�?取消/× 会卡 UI 1~2 �?�?`Cts.Cancel()` 与文件删除移到后台线�?- 暂停后按钮显示「重试」而不是「继续�?- 看门�?15 秒一刀切，误杀慢但正常的连�?�?分阶段（首包 20s / 已�?120s�?- 停止代理时残留连接不关闭 �?主动断开并清�?
### Changed
- 错误信息人性化：区分「没有写入权限」和「文件被占用」，并指出具体目�?- `GitHubBooster-Headless` 重建为「主项目去掉界面 + 自写 HTTP 服务」，
  不再依赖 `http.sys`（某些环�?`HttpListener` 直接�?`PlatformNotSupportedException`�?
## [1.2.9] - 2026-11-06

### Fixed
- 「打开日志」「数据目录」在某些机器上点了报 `explorer.exe 0xc0000142`，或 ShellExecute 返回成功但窗口不出现�?  根因�?*该机器新�?explorer 进程会失�?*（shell 扩展 / 安全软件注入），而这两个按钮原先都依赖它�?
### Changed
- 「打开日志」改�?*内置日志查看�?*（`LogViewer`）：直接读文件渲染，不调用任何外部程序，
  带「刷�?/ 打开文件�?/ 复制全部」，只读末尾 400 KB�?- 「数据目录」改�?*内置文件浏览�?*（`FileBrowser`）：列出文件、双击文本文件用内置查看器打开�?  可进入子目录、可复制路径，完全脱离系统资源管理器�?- 设置页与关于页的这两组按钮都换成了内置实现�?
## [1.2.6] - 2026-11-06

### Added
- **本地 PKI（OpenSSL 自签 CA�?*：`pki/` 目录提供一套完整的代码签名设施
  - `make-ca.sh` �?OpenSSL 生成�?CA（RSA 4096 / 10 年）+ 代码签名证书（RSA 3072 / 3 年，�?`codeSigning` EKU�?  - `sign.ps1` �?PowerShell 内置�?`Set-AuthenticodeSignature` 签名，不需�?Windows SDK / signtool
  - `install-root.ps1` / `uninstall-root.ps1` 安装/卸载根证书到「受信任的根证书颁发机构�?- `build.ps1` 末尾自动签名（证书存在时），保证 `pack.ps1` 打进 zip 的是已签名的 exe�?
### 边界说明
自签证书只改�?*本机对签名的判断**，不改变 SmartScreen 的云端信誉判定�?对外分发仍需正式 OV/EV 证书，详�?`pki/README.md` �?`docs/SIGNING.md`�?
## [1.2.5] - 2026-11-06

### Changed（针�?链路随机丢包"这一类网络问题的通用改进�?
背景：一台机器的实测表明，`github.com` 并不是固�?IP 被封，而是**同一条链路间歇性丢�?*—�?同一 IP 一分钟内一�?200、一次超时。原来的"选一个最�?IP"在这种链路下必然失败�?
- **TLS �?IP 优�?*：以前只�?TCP 能否握手，会�?TCP 通、TLS 被丢�?�?IP 当成好线路；
  现在对每个候选真正做一�?TLS 握手（显�?TLS 1.2 + SNI），只保留握手成功的�?  实测 `github.com` 11 个候选中 10 个真可用，最�?353 ms�?- **多候选连�?*：一次取整组可用 IP（按握手快慢排序），逐条尝试，全失败才回落到系统 DNS�?- **死链路看门狗**：隧�?15 秒没有任何数据流动就主动断开，让浏览器自己重试—�?  以前这种连接会一直挂着，直到浏览器 20 秒超时�?- 修正 TLS 探测的协议版本：.NET Framework 默认协议在某些系统上�?TLS 1.0�?  会被 GitHub 拒绝，导致所有候选被误判为不可用�?
实测对比（同一台机器、同一时刻）：

```
直连  https://github.com/login   -> 200 / 26.5 s
代理  https://github.com/login   -> 200 / 1.55 s�?.50 s�?.81 s
```

## [1.2.4] - 2026-11-06

### Added
- **启动即自检**（`EnvCheck`）：每次启动后台检查四�?死配�?，不依赖用户主动点按钮：
  - hosts 里写死的 GitHub IP 是否已经连不�?  - 系统代理是否指向一个没人监听的端口
  - 环境变量是否指向一个没人监听的端口
  - WinHTTP 代理是否指向一个没人监听的端口
- 「网页加速」页顶部会显示红色提示条（`�?环境问题 N 项：xxx  点这里一键修复`），
  点击后统一修复：清�?hosts（先备份、走 UAC）、关闭失效代理、清除失效环境变量、重�?WinHTTP�?- 托盘在后台发现环境问题时也会弹提示�?
> 设计说明：这些不是某台机器的特例。按网上教程往 hosts 写死 IP、代理软件被强杀�?> 是所有用户都可能踩的坑，所以按通用缺陷处理，而不是给某一台机器做一次性脚本�?
## [1.2.3] - 2026-11-06

### Added
- **hosts 检�?*：识�?hosts 里被写死�?GitHub IP（`20.205.243.166 github.com` 这类），
  逐个�?TCP 443，不可达就提示并支持一键清理（自动备份 `hosts.bak-时间戳`，走 UAC 提权）�?  这是另一台机�?VSCode 登录失败�?*真实原因**：hosts 钉死�?IP 在手机热点网络下完全不通�?- **WinHTTP 代理**：系统代理之外再�?`netsh winhttp set proxy`，覆盖只�?WinHTTP 的系统服务�?- 代理候�?IP 扩充�?11 个（新加�?日本/韩国/美国多地），优选时最多并发测 12 条�?
### Fixed
- **软件被强制结束时残留的环境变�?*：下次启动检测到 `HTTP_PROXY` 指向本机但代理未运行�?  自动清理（实测日志：`检测到上次残留的代理环境变量（http://127.0.0.1:8899），已清理`）�?- 系统代理残留检测的范围从写�?8899 放宽�?`127.0.0.1:8xxx`�?
## [1.2.2] - 2026-11-06

### Added
- **全局加�?*：写入用户环境变�?`HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY`�?  �?Node.js 程序（VSCode 扩展、npm、npx）、git、pip 等命令行工具也走本地代理�?  系统代理只对浏览器类程序生效，�?VSCode 登录 GitHub 走的�?Node 网络栈，这正是之前超时的原因�?- 「网页加速」页新增**连通性检�?*按钮，一次测 GitHub 登录链路用到�?4 个端�?  （`github.com/login/device`、`api.github.com/user`、`oauth/access_token`、raw）�?- 代理域名覆盖扩展�?`github.dev`、`vscode.dev`、`uploads.github.com`�?  `ghcr.io`、`api.githubcopilot.com` 等�?- 关闭代理或退出软件时自动清除环境变量，不会留下指向死端口的配置�?
### Changed
- `--shot` 截图模式不再参与单实例限制，开发时可以随时截图�?
## [1.2.1] - 2026-11-05

### Added
- PE 版本资源（CompanyName / ProductName / FileVersion / Copyright），降低安全软件误判概率
- 便携模式：程序目录存�?`portable.txt` �?`data/` 时，配置与日志写在本目录
- 添加自定义镜像后自动测速，失败会弹窗说明原�?- 项目目录结构标准化（`src/ build/ assets/ dist/ docs/ vendor/`），全部使用 ASCII 路径

### Changed
- 开机自启的注册表写入改为“仅在用户切换开关时”，不再每次启动都写
- 侧栏顺序修正：应用图标与名称回到顶部

### Fixed
- 窗口隐藏到托盘后无法找回（现在双击程序图标或单击托盘图标都能唤回�?- 本地代理端口被占用时启动失败（现在会清理自己的残留进程，或自动换端口�?- 任务栏图标不更新（窗�?`Icon` 属性此前从未设置）

## [1.1.0] - 2026-11-05

### Added
- 自定义镜像入口（添加 / 删除 / 自动校验�?- 记忆下载目录、克隆目录、上次克隆地址
- “关于”页：版本、构建日期、运行环境、快捷入�?
### Fixed
- 代理端口被占后直接失败且开关状态不恢复

## [1.0.1] - 2026-11-05

### Fixed
- 最小化按钮会把窗口彻底隐藏且没有恢复入�?
## [1.0.0] - 2026-11-05

### Added
- 多镜像分片下载引擎（断点续传�?29 冷却、单块超时换线）
- 镜像加�?clone / pull，不修改全局 gitconfig
- 本地 CONNECT 代理 + DoH 优�?IP
- 下载 / 克隆 / 网页加�?/ 设置 四个页面
- 系统托盘、剪贴板监听、拖拽下�?
