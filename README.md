# 桌匣 DeskBox · 智能桌面与 AI 工程工作台

面向自动化、系统及制药设备工程师的 Windows 智能桌面与 AI 工程工作台。使用项目上下文浏览真实文件、查找工程资料、执行获授权的工具和开展 TIA 离线分析。

- **原生程序**：C# WinForms，`.NET Framework 4.8`，主程序无需 Node 或 .NET Core；AI 文档扩展需要 Python 运行时及解析库，详见文档技能说明。
- **桌面接管**：由 DeskBox 绘制桌面文件层。取消接管或正常退出时恢复系统图标。
- **可靠数据目录**：优先 `DESKBOX_HOME`，其次 `D:\DeskBox\data\`；D 盘不可写时回退 `%LOCALAPPDATA%\DeskBox\data`。

## Windows 下载与开发状态

通信资料页的[匿名只读短订阅](docs/OPC-UA-READ.md)属于 `c15c546` 之后的本地源码增量。下方便携包不含此功能。仅在授权隔离环境手工诊断，未验证实机。

**2026-12-28 · DeskBox 便携 ZIP 已产出，`DeskBox-Setup.exe` 待 Windows CI。** 锁定 `875dd28`（OPC UA 只读），打包代码 `affa875`，交接头 `6d34707` 仅含独立 workflow。Linux 指定范围 677 项通过。安装器流程用模拟接口验证，本轮未触发 CI，Windows 原生启动、实装、签名与实机 DPI 均为 BLOCKED。[证据和待推队列](docs/PROJECT_STATE.md) · [便携包校验](docs/V5-BUILD-PROVENANCE.md#p0-安装候选与便携包)

本地交付的 `DeskBox-5.0.0-recovery.r3.1-Portable.zip` 沿用旧版文件名。核对 SHA-256 后，使用隔离 Windows 测试账户，先将 `DESKBOX_HOME` 指向新的可写测试目录。包内无安装器。

据交接记录，候选 B 在 `0ed700f` 通过 12/13 组，修复后 `698267c` 通过 13/13 组（[Windows 运行 52080358993](https://github.com/zong-technology/DeskBox/actions/runs/52080358993)）。两次结果都早于本轮增量。[失败与复验记录](windows-acceptance/ACCEPTANCE-STEPS.md) · [全息 Web 预览](docs/SILVERWING-WEB-PREVIEW.md#验证)

V5 Alpha 已在「现场工程 → 现场事件」增加照片和视频入口。可从当前项目多选或拖入原件，核对后随事件保存。手机与电脑各自保留本机影像，文字按原设置同步。[影像操作和移交](docs/V5-INCIDENT-MEDIA.md) · [当前受测版本](docs/PROJECT_STATE.md) · [双模式设计与分阶段路线](docs/UI-DESIGN-V5/IMPLEMENTATION-ROADMAP.md)

下表保留历史版本与分支。已过标注保留期的链接仅供追溯。候选 B 尚未发布，旧包的验收结果仅适用于各自的源码。

| 版本或分支 | 用途 |
| --- | --- |
| [Alpha 现场影像安装器与便携版](https://github.com/zong-technology/DeskBox/actions/runs/50203675737/artifacts/17186028322) | Windows 未签名测试包，源码 `984ee2c7`，版本字段沿用 R3.1。归档保留期至 2026-12-25 01:54 UTC。[操作与原生截图](docs/RECOVERY-ACCEPTANCE.md#alpha-现场事件窗口复测) · [校验](docs/V5-BUILD-PROVENANCE.md#alpha-现场事件窗口复测构建) |
| [Recovery R3.1 安装器与便携版](https://github.com/zong-technology/DeskBox/actions/runs/48684228003/artifacts/16474566014) | 恢复阶段的 Windows 基线。十二页共用自适应导航，驾驶舱、项目目录、AI、搜索与验证台账按当前任务分配空间。归档保留到 2026-12-18 00:59 UTC。 [改版对照](docs/recovery-evidence/r31-layout-comparison.jpg) · [验收](docs/RECOVERY-ACCEPTANCE.md#recovery-r31) · [校验](docs/V5-BUILD-PROVENANCE.md#recovery-r31-候选-sha-256) |
| [Recovery R1.6 安装器与便携版](https://github.com/zong-technology/DeskBox/actions/runs/47502093260/artifacts/15925187958) | 历史 Windows 候选。PLC Studio 支持从诊断定位离线 SCL 原文。归档保留期至 2026-12-12 09:10 UTC。 [实测](docs/RECOVERY-ACCEPTANCE.md#recovery-r16) · [校验](docs/V5-BUILD-PROVENANCE.md#recovery-r16-候选-sha-256) |
| [Recovery R1.5 安装器与便携版](https://github.com/zong-technology/DeskBox/actions/runs/47295972360/artifacts/15823011464) | 智能桌面与便携启动的历史候选。当时的 ZIP 含安装器、便携 ZIP、哈希与启动回执。归档保留到 2026-12-11 08:23 UTC。 [实测](docs/RECOVERY-ACCEPTANCE.md#recovery-r15) · [校验](docs/V5-BUILD-PROVENANCE.md#recovery-r15-候选-sha-256) |
| [Recovery R1.4 安装器与便携版](https://github.com/zong-technology/DeskBox/actions/runs/47250980540/artifacts/15801946128) | R1.4 对照候选。历史 ZIP 内含安装器、便携版、安装报告和 SHA-256 清单。 [验收](docs/RECOVERY-ACCEPTANCE.md#recovery-r1) · [校验](docs/V5-BUILD-PROVENANCE.md#recovery-r14-候选-sha-256) |
| [Recovery R0.2 Windows 候选](https://github.com/zong-technology/DeskBox/actions/runs/47127016557/artifacts/15734880760) | R1 以前的已验收对照，可用于回退。 |
| [V5 alpha.6.4 Windows 候选](https://github.com/zong-technology/DeskBox/actions/runs/47004815346/artifacts/15671716541) | 原 V5 开发分支的已验收基准。用于对照和必要时回退。 |
| [Windows 历史安装包](https://github.com/zong-technology/DeskBox/releases/tag/v4.3.0-alpha.3) | V4.3 alpha.3 公开预发行，含安装报告与 TIA 截图。 |
| [产品恢复分支](https://github.com/zong-technology/DeskBox/tree/codex/deskbox-v5-recovery) | Recovery 审查和分阶段整改。当前候选及实测证据查阅[项目状态](docs/PROJECT_STATE.md)。 |

Windows 10/11 x64 和 .NET Framework 4.8+。安装器未签名。先从托盘退出旧程序，升级时选择原目录。依据随包说明校验哈希并使用安装回退入口。 [安装与升级](docs/WINDOWS-INSTALL.md)

开发从仓库规则和项目状态恢复。 [仓库规则](AGENTS.md) · [项目状态](docs/PROJECT_STATE.md) · [恢复审查](docs/RECOVERY-AUDIT.md) · [分阶段路线](docs/RECOVERY-ROADMAP.md) · [真实验收](docs/RECOVERY-ACCEPTANCE.md)

Recovery R1 的原生界面审查与 A/B 布局评审分别保留。两套设计稿使用相同例子，可在 1920×1080 与 1366×768 比较主要操作。 [十二页实测](docs/RECOVERY-R1-UI-REVIEW.md) · [两套 PDF 与设计源文件](design/recovery-r1/README.md)

- 智能桌面和工程驾驶舱直接启动已配置的 TIA Portal、WinCC、DeltaV 和 Kepware。智能桌面按 `Ctrl+F` 筛选当前目录。
- `Ctrl+Shift+F` 直达全局工程搜索，并采用当前项目范围。
- AI 工程中心使用「日常聊天」「资料分析」「任务执行」切换。附件正文在本机读取，工具执行可打开与当前会话匹配的回执。

## 历史版说明与参考界面

新增操作说明：[多项目验证进度](docs/多项目验证进度使用说明.md)、[手机配对与同步](docs/手机配对与同步说明.md)。

AI&SI 实际文档读取与内容搜索：[文档技能使用说明](docs/AI文档技能使用说明.md)。

AI&SI 的「全息 AI 通话」现在直接在软件内进入沉浸投影，只显示全息光场与下方实时字幕。在「功能与设置 → 全息语音」一次保存服务、模型和密钥，后续进入自动连接；通话中没有配置面板、场景菜单或工具栏。Esc 返回，Ctrl+M 静音。使用说明见 [全息对话](docs/SILVERWING-NATIVE.md)。

![沉浸全息界面原生渲染预览](docs/quantum-native.png)

历史发布与启动记录见[旧版说明](docs/LATEST-REVIEW.md)。不同路径的旧进程必须从托盘退出后，才能加载新程序功能。

面向自动化、DCS、Siemens PLC、系统工程与制药设备验证工作：

- 默认“工程驾驶舱”：项目、系统遥测、任务、风险、最近文件和 AI&SI 快速入口集中显示。
- `Ctrl+Alt+Space` 可从其他应用全局呼出命令矩阵；DeskBox 内按 `Ctrl+K`。
- 工程项目舱：固定 PLC/DCS/SCADA/CSV 项目根目录，自动加入文件索引，不复制或改动工程源文件。
- 工程工具矩阵：4–20mA、Pt100、压力/温度单位、S7 地址解析、Modbus Float 字节序、Ping/TCP 端口诊断。
- 制药验证：生成 URS/DQ/IQ/OQ/PQ、CSV 风险评估与 21 CFR Part 11 Markdown 清单，可生成跟踪任务。
- AI&SI 工程模式：自动化系统、Siemens PLC、DCS、CSV/验证、故障诊断、通用工程；参数真实传入 API。
- AI 确定性工具：量程计算、S7 地址、Modbus Float、验证模板，不依赖模型心算。
- Cyber 工程矩阵主题：深色青蓝仪表风格，自适应 1080p/2K 主屏。

[历史原生界面归档](https://github.com/zong-technology/DeskBox/actions/runs/43732494072/artifacts/14168239002) · [Recovery 原生截图索引](docs/RECOVERY-ACCEPTANCE.md#windows-原生界面)

## 功能

| 模块 | 说明 |
|---|---|
| 分类整理 | 9 个内置分类（文档/图片/视频/音频/程序/压缩包/快捷方式/文件夹/其他）按扩展名自动归类；可新建、重命名、换色、拖拽排序、右键删除 |
| 归入分类 | 拖动图标到左侧分类即归类；右键 →「移动到分类」；支持 Ctrl 点选 / Ctrl+A 多选后批量操作 |
| 隐藏、恢复与回收 | 智能桌面右键菜单分别提供隐藏与移动到回收站。已隐藏项可从桌面入口恢复。画板内 `Delete` 调用回收站，回收前显示确认。 |
| 多视图 | 网格 / 列表 / 紧凑 三视图（顶栏按钮循环切换），名称·时间·大小·类型排序，图标 40–96px 可调，搜索框实时过滤 |
| 时间日期 | 大号时钟（24/12 小时制、秒可关）、`2026年10月29日 周四`、时区 `UTC+08:00 · 北京` |
| 天气定位 | Open-Meteo 实时天气 + 6 日预报，自动定位/手动城市，`实时 / 缓存 / 离线示意` 三种来源标记，断网自动降级 |
| 任务 | 回车快速添加、优先级（低/普通/高点击循环）、截止日期、完成勾选、全部/未完成/已完成筛选 |
| 日志 | 扫描、隐藏、显示、归类、打开、任务、设置全部落盘 `logs.jsonl`，卡片实时刷新，可一键清空 |
| 托盘 | 隐藏/显示 DeskBox、接管桌面图标开关、开机自启开关、刷新桌面、设置、退出（自动恢复系统图标） |

## 历史安装证据与本地构建

在左侧打开「博图 AI 工程师」，点击「输入工程需求」开始。V4.2.2 增加经人工批准的 SCL 离线写入路径、可保存布局和工程语音暂停与继续。真实 V20 工程闭环待持证 Windows 和授权工程验证。[Windows 预览安装包](https://github.com/zong-technology/DeskBox/releases/tag/v4.2.2-tia.3) · [逐项验收](docs/TIA-V422-ACCEPTANCE.md)

本地一键更新打包：Windows 双击 `build-update.cmd`；iPhone 在 Mac 运行 `bash tools/release-ios.sh`。日常更新不依赖 Actions 云端额度，见[本地构建与低成本更新](docs/LOCAL-RELEASE.md)。

历史 V2 语音版和 iPhone 预览可在其发布页查看。手机文字 AI 和全息 AI 可独立连接已配置模型，电脑文件和工作流需连接已授权电脑。离线生成要求 iOS 26+ 及支持并启用 Apple Intelligence 的设备。 [Windows V2.1.0-hologram.13](https://github.com/zong-technology/DeskBox/releases/tag/v2.1.0-hologram.13) · [iPhone 0.11.0 IPA（build 12）](https://github.com/zong-technology/DeskBox/releases/tag/v0.11.0-mobile-hologram) · [AI 环境设置](docs/AI-ENVIRONMENTS.md) · [历史验收](docs/AI-ENVIRONMENT-RELEASE-REVIEW.md)

历史全息语音分支为 `feat/holographic-ai-call`。当前 Recovery 及已有开发分支参见[项目状态](docs/PROJECT_STATE.md)。 [Windows 与 macOS 构建流程](docs/LOCAL-RELEASE.md)

重新构建 / 换机器安装：

```powershell
# 从 DeskBox 源码根目录运行
powershell -ExecutionPolicy Bypass -File build.ps1 -OutDir dist     # 编译 -> dist\DeskBox.exe
powershell -ExecutionPolicy Bypass -File install.ps1 -InstallDir D:\DeskBox   # 复制到 D 盘 + 快捷方式（可选 -AutoStart）
powershell -ExecutionPolicy Bypass -File uninstall.ps1 -InstallDir D:\DeskBox # 卸载（-Purge 连数据一起删）
```

> 构建前请先退出正在运行的 DeskBox。升级脚本不覆盖 `data`，并在覆盖前保留 `DeskBox.previous.exe`。

## 使用要点

- **退出**：托盘图标右键 →「退出（恢复系统图标）」。Recovery R1 增加独立的图标恢复进程，恢复本次接管前可见的 Explorer 图标。较早的版本强制退出后，可在 Windows 桌面右键菜单「查看」中核对「显示桌面图标」。 [测试范围](docs/RECOVERY-ACCEPTANCE.md#recovery-r1)
- **误隐藏找不回**：左侧「已隐藏」→ 右键条目 →「取消隐藏」。
- **看不到壁纸**：DeskBox 会读取系统壁纸并按比例铺满，再叠一层主题色；设置 →「外观」里的主题（深空/极光/明亮）会改变这层色调。
- **多屏**：当前版本管理主屏（`Screen.PrimaryScreen.WorkingArea`），副屏保持系统默认。
- **开机自启**：托盘或设置里打开，写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，不落文件。

## 目录结构

```
deskbox/
├─ src/
│  ├─ Program.cs              入口：单实例、托盘、数据目录
│  ├─ Native/Win32.cs         Desktop 层、系统图标开关、Shell 图标、打开/定位
│  ├─ Core/
│  │  ├─ Models.cs            AppSettings / Category / DesktopItem / TaskItem / LogEntry
│  │  ├─ Store.cs             state.json / tasks.json / logs.jsonl 原子读写
│  │  ├─ DesktopScanner.cs    注册表探测桌面目录 + 扫描 + 按 id 保留分类/隐藏
│  │  └─ Weather.cs           Open-Meteo + 10 分钟缓存 + 离线降级
│  └─ UI/
│     ├─ MainForm.cs          顶栏/侧栏/画板/小部件/状态栏、壁纸背景、拖放、设置
│     ├─ IconBoard.cs         图标画板（三视图、命中测试、拖拽、右键、滚动）
│     ├─ Sidebar.cs           分类栏（计数、拖放高亮、右键菜单）
│     ├─ WidgetsPanel.cs      时钟/天气/任务/日志/统计卡片
│     ├─ SettingsForm.cs      设置 + 开机自启
│     ├─ MenuBuilder.cs       暗色菜单/输入框/确认框
│     └─ Palette.cs           三套主题色板 + 圆角/文字工具
├─ assets/deskbox.ico
├─ build.ps1 / install.ps1 / uninstall.ps1
└─ shots/native/              实机截图
```

## 数据文件（`D:\DeskBox\data`）

| 文件 | 内容 |
|---|---|
| `state.json` | 分类、条目覆盖信息（分类/隐藏）、设置 |
| `tasks.json` | 任务列表 |
| `logs.jsonl` | 操作日志（JSON Lines） |
| `notifications.json` | 可回看的应用内通知 |
| `ai-providers.json` | AI&SI 服务商配置（API Key 为 DPAPI 密文） |
| `chats.json` | AI&SI 对话历史 |
| `workflows.json` / `workflow-runs.jsonl` | 自动化定义与运行记录 |
| `engineering-workspaces.json` | PLC/DCS/CSV 工程项目路径与元数据 |
| `cache/weather.json` | 天气缓存（只缓存在线结果） |

删掉 `data` 目录即恢复出厂状态。

## 已知限制

- 只支持 Windows（依赖 `SHELLDLL_DefView` / `SysListView32` 与 `HKCU` 注册表）。
- 桌面图标层是 DeskBox 自己绘制的，**不是** Windows 原图标；系统图标被隐藏期间，Explorer 的图标拖拽布局不可用（由 DeskBox 接管）。
- 窗口置底：按 Alt+Tab / Win+D 时 DeskBox 会和桌面一起被遮挡或最小化，从托盘双击可重新置底显示。
- 天气/城市依赖 `api.open-meteo.com` 可访问；被代理拦截时显示「离线示意」。
- 设置窗口沿用系统控件风格（未做自绘），与主界面玻璃拟态存在视觉差异。

---

# v2 更新：从桌面整理工具 → 个人桌面工作台

新增 9 个模块（左侧导航切换），全部基于真实系统接口，无演示数据。详细架构见 [docs/ARCHITECTURE-V2.md](docs/ARCHITECTURE-V2.md)。

| 模块 | 能力 | 真实数据来源 |
|---|---|---|
| 🔍 搜索 | 文件名/类型/路径/时间/大小组合筛选、排序、补全；启动自动建索引（默认桌面+文档+下载） | 文件系统遍历，60477 条实测，162 ms 查询 |
| ★ 收藏 | 收藏分组、最近访问计数、标签与反查 | `favorites.json` / `recent.json` / `tags.json` |
| 💽 磁盘 | 大文件 Top N、目录占用、SHA-256 重复文件候选、一键移入备份 | `Directory` + `SHA256` |
| 🕘 历史 | 打开/移动/复制/重命名/删除/收藏/搜索全记录，按动作筛选，一键撤销 | `history.jsonl` + `undo.json` |
| ✦ AI | 文档摘要、文件对比（行级差异+相似度）、工作总结、整理建议、自然语言搜索 | 本地解析，**不联网**；远程需显式配置 |
| ⚡ 自动化 | 触发器（手动/启动/定时）→ 条件 → 动作，先预演后执行，运行日志 | `workflows.json` + `workflow-runs.jsonl` |
| 📈 监控 | CPU、内存、磁盘卷、网络上下行 | GetSystemTimes / GlobalMemoryStatusEx / DriveInfo / IPv4Statistics |
| 📋 剪贴板 | 历史记录、回写、暂停、敏感内容屏蔽且不落盘 | AddClipboardFormatListener（事件驱动） |
| 预览 | 图片/文本/代码/CSV/XLSX/PDF 元信息，右侧面板联动 | 编码探测（BOM→UTF-8→GBK）、ZipArchive 读 xlsx |

另外新增：批量重命名对话框（规则配置 + 新旧名对照 + 冲突标红 + 撤销）。

**验收**：`tools/v2-core-test.cs` 在临时沙箱造真实文件，66 项断言全部通过（索引搜索 10 / 收藏标签 6 / 重命名撤销 14 / 预览 6 / 自然语言 8 / AI 6 / 磁盘 6 / 监控 5 / 自动化 5）。

**安全边界**：索引不扫全盘、可配置排除目录；AI 默认全本地；删除类操作只能进 `data/backup/`，全部可撤销；高危动作（批量重命名/工作流执行/清空）均二次确认。

---

# v3 更新：AI&SI、自动化 v2 与数据安全

- AI&SI：多服务商、DPAPI 密钥保护、真实 HTTP/SSE、多轮/取消/重生成、受控工具调用。
- 自动化 v2：条件/AI/动作节点、`{{prev}}` 数据传递、超时、重试、取消、并发限制；页面提供真实可执行模板。
- 天气：城市唯一 ID/经纬度切换、24 小时/6 日预报、摄氏/华氏、可配置刷新周期与缓存降级标记。
- 通知与记录：任务/自动化非阻塞通知中心，统一工作记录筛选与详情。
- 备份恢复：设置中心可备份、验证并安排下次启动恢复；恢复前自动创建安全快照。
- 安装安全：升级绝不复制开发目录的 `dist\data`，保留用户数据与上一版 EXE。

v3 当时的审查、测试与已知限制见 `docs/AUDIT-REPORT.md` 和 `docs/DELIVERY-REPORT.md`。
