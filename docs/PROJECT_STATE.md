# DeskBox 当前项目状态

## 2026-12-28 · Windows 安装候选 CI 衔接

基线 `457519e`。本轮文档与 [installer workflow](../.github/workflows/windows-installer.yml) 分开交接。打包前核对本次验收的 HEAD、最终汇总和程序哈希。上传前复核冒烟范围、安装器清单和原验收程序哈希，另存各阶段结果。原 13 组脚本和独立验收工作流未改。[产物核对方法](LOCAL-RELEASE.md#windows-安装候选与冒烟)

- Linux 重新编译 Mono / Roslyn 均 0 错误。13 组 472、工程数据 132、OPC UA 156，合计 760 项通过。另有 PowerShell 模拟流程 19 + 13 个场景通过。证据见交接目录 `evidence/deskbox-win-ci/`。
- BLOCKED 等待工作流代推审批和 Windows 运行。尚无本轮安装包、原生安装与卸载、签名、DPI 或人工验收结果。原生运行 `52080358993` 只对应 `698267c`。

## 2026-12-28 · OPC UA 单点短订阅

本地分支 `codex/deskbox-installer` 在文档头 `c15c546` 上接入[通信资料短订阅](OPC-UA-READ.md#短订阅)。选中已入册点位，每次确认后匿名明文监视一个 Value，最多 5 次 Publish 响应（含保活）。可取消，无后台重连。仅变更源码、专项与文档，未更新下方便携包、安装器或工作流。

- Linux、C# 5、.NET Framework 4.8 引用程序集。261 份主程序源文件，Mono 6.8 与 Roslyn 4.8 均 0 错误，警告分别 17 和 5。原 13 组 472、工程数据 132、OPC UA 156，共 760 项通过、0 失败，原 V2 额外组不在本次范围。
- [专项](../tools/opcua-accept.cs)协议与服务 118 项（两套编译器计一次）、Xvfb 25 项、原 python-opcua 读与浏览 6 项、独立 [open62541 测试服务](../tools/opcua-subscription-server.c)互通与清理 7 项。TCP 仅回环，使用合成节点。完整提交与证据索引见交接目录 `report5-deskbox-opcua-next.md`。
- BLOCKED 包括签名、加密、证书信任链、持续订阅、真实 PLC 和原生 Windows 复验。意外断网只能保证本地停止，服务器可能等到寿命到期才释放。未连接生产设备。

## 2026-12-28 · P0 本地交接

**DeskBox 已产出 Windows 便携候选，`DeskBox-Setup.exe` 待 Windows CI。** `DeskBox-5.0.0-recovery.r3.1-Portable.zip` 的[归档与程序哈希](V5-BUILD-PROVENANCE.md#p0-安装候选与便携包)对应 `6d34707`。清单为 `SetupIncluded=false`、`NativeAndInstallerVerified=false`。未签名。

| 证据等级 | 交接记录 `report3-deskbox-installer.md` 的适用范围 |
| --- | --- |
| 代码与本地实测 | Linux 交叉编译，13 组 472 项 + 工程数据 132 项 + OPC UA 73 项 = 677 通过、0 失败。73 项含 TCP 回环 57（两套编译器计一次）、Xvfb 10、独立服务器 6。解压程序仅在 Mono 检查非 UI 入口 |
| 模拟 | 合成节点和资料。PowerShell 模拟安装器、注册表、进程与窗口，13 个冒烟场景另计 |
| 历史失败 | 旧 V2 核心组 65 过、1 项内存采样失败，本次未重跑，排除在 677 项外 |
| CI | `698267c` 的 Windows 13 组据交接记录通过，见下方候选 B。`875dd28` 及本轮增量无对应 Windows 运行。actionlint 和脚本解析仅在本地通过 |
| 原生 Windows | BLOCKED，缺本轮 Inno 编译、新装、重装、主窗取证、卸载保留数据及便携版两次启动证据 |
| 实机 | BLOCKED，人工交互、真实 DPI、多屏、旧版升级回退和授权工业设备互通待验。未连接生产设备 |

### 待推队列与下一步

- `codex/deskbox-installer` 无远端。普通队列从 `698267c` 接续，锁定 `875dd28`（OPC UA 匿名只读）→ `affa875`（打包与冒烟）。文档补丁可接在代码头。
- workflow 单列。交接头 `6d34707` 仅新增 `.github/workflows/windows-installer.yml`。审批排队期间先核对代码和文档，未推送或发起审批。
- 下一步获授权后在同一提交跑 Windows 13 组，用同一 EXE 构建安装器并核验 `smoke.json`、截图与 `SHA256SUMS.txt`。另按人工清单复验项目中心和缩放。Aveia（原 ECO）为可选调用方，和 Aveia Cloud 的现场联动仍需独立取证。

本次文档核验以 `git diff --cached --check`、本地引用和包内清单为准，未重跑上述产品回归。

## 分阶段记录

以下各批的工作区、未提交状态与测试结论仅适用于当时版本。

### 2026-12-27 Windows 安装候选

基于 `875dd28` 复用 [Inno 脚本](../packaging/DeskBox.iss)、[本地发行脚本](../tools/release-windows.ps1) 和[按 PID 取证](../windows-acceptance/capture.ps1)。新增固定文件名候选、独立安装冒烟回执和预构建程序的便携封装。[构建与隔离要求](LOCAL-RELEASE.md#windows-安装候选与冒烟)

Linux 上 260 份应用源码用 Mono 6.8 与 Roslyn 4.8 编译均为 0 错误，分别有 17、5 条警告。原 13 组 472 项、工程数据 132 项、OPC UA 73 项通过。PowerShell 7 校验了候选打包和异常分支，使用模拟的安装器与 Windows 接口。安装器编译、Windows 实装、签名、实机 DPI 和人工验收均待验证。旧版 Windows 记录仅对应各自的受测提交。

### 2026-12-27 OPC UA 只读增量

以候选 B `698267c` 为基线，在独立分支 `codex/deskbox-opcua` 实现[单次授权诊断](OPC-UA-READ.md)。通信资料页复用项目台账，手工输入端点，确认后匿名连接，读取选中节点或浏览下一级并断开。结果仅回填内存快照，不新增生产依赖。签名、加密、证书、订阅及实机验收仍阻塞。

- Linux 上 260 份应用源文件按 C# 5 和 .NET Framework 4.8 编译。Mono mcs 6.8 与 Roslyn 4.8 均为 0 错误，分别有 17 与 5 条警告。
- [真实回环 TCP 专项](../tools/opcua-accept.cs)通过协议及服务 57 项（两套编译器各通过，计一次）、Mono/Xvfb WinForms 10 项。另用隔离的 python-opcua 0.98.13 服务端交叉验证 6 项。合成数据仅在本机测试。
- 工程数据 132 项、原候选 13 组 472 项通过。文档组首次使用系统 Python 缺少 PyMuPDF，切换回原文档验收环境后同一程序 26 项通过。额外的 V2 核心组与基线均为 65 通过、1 失败，Linux 内存采样为 0 B。未改变旧测试。
- 本增量没有原生 Windows、真实 PLC 或受信任通信验收，基线的 Windows 结果不能代替本次验证。

### 2026-12-27 P0-D2 候选 B

分支 `agent/codex/p0-d2-candidate-b`，受测源码 `0ed700f3632d2f084c847776155abccbd7222dea`，包含 `ec3b24b` 的统一服务层。[构建校验值](V5-BUILD-PROVENANCE.md#p0-d2-候选-b)

- Linux x64 在仓库根目录执行 `npm ci`、`npm run build` 和 `npm test`。全息 Web 预览构建成功，10 项测试全部通过。未打包 Electron，未连接真实语音服务。
- [Windows 运行 52076098687](https://github.com/zong-technology/DeskBox/actions/runs/52076098687) 结论为 `failure`。主程序及 13 组测试均编译成功。12 组通过，`backup-restore-accept` 读取备份证据时抛出 `PathTooLongException`。主窗口等待 45 秒超时，未取得截图或 UI Automation 控件记录。

后续仅调整[Windows 验收脚本和说明](../windows-acceptance/ACCEPTANCE-STEPS.md)。5 组按路径深度切换独立临时目录，取证按 PID 枚举窗口并记录启动、退出及标准错误。Linux PowerShell 7.4.20 解析两份脚本均为 0 错误，Mono 6.8 抽查上下文 80、项目工作流 25、报告计划 27、运行时 103、备份恢复 18，共 253 项通过。38 字符临时目录下实测同秒恢复前快照中的证据路径为 238 字符。据交接记录，修复提交 `698267c` 在[Windows 运行 52080358993](https://github.com/zong-technology/DeskBox/actions/runs/52080358993)中已通过 13/13 组。本次未独立复核该运行的截图或控件记录，人工与 DPI 仍待验。

### 此前工作区与基线记录

2026-12-26 P0-D2 后续批次以 Recovery `9000764` 上的候选 B 工作区为起点。开工时源码清单 SHA-256 与收尾记录一致。与 GitHub `9a836c5` 比对仅多两份本地交付文件，复核时分支头 `4db309f` 只新增 Windows 验收工作流。本轮未改工作流，未提交、推送、合并、部署或打包。

- 修复 JSON 保存失败上报、索引和服务商配置替换、旧配置迁移、工作流备份与回执、项目文件授权、无归属历史、路径穿越及日志和导出脱敏。见[服务约束](UI-HANDOFF/SERVICE-CONTRACTS.md)及[回归流程](UI-HANDOFF/USER-FLOWS.md#候选-b-后续保存与权限回归)。
- 受测 240 份 C# 源文件按相对路径排序逐文件取 SHA-256 后再汇总为 `493b5daf8ec24980d20c87decd4704e554be87da518bd14cff4fbbf5c0b7b66a`。Ubuntu 24.04 下 Mono mcs 6.8 和 Roslyn 4.8 均退出 0，警告分别 17 和 5。六组服务测试 309/0，[新增专项](../tools/v5-next-batch-accept.cs)两套编译器各 40/0，计一次。另测工具 20、工作流 23、文档 26、备份恢复 18、知识检索 18。合计 454 项通过、0 失败。
- 首轮上下文测试缺少 GB18030 运行库，补齐同版本 Mono I18N.CJK 后复跑 80/0。仅使用隔离合成数据、回环 HTTP/SSE 与独立 stdio 进程。单文件原子发布不提供跨文件事务。Windows 原生交互、DPI、DPAPI、Windows OCR、断电与工业实机未测。

2026-12-26 候选 B 新增 [Windows 原生回归验收包](../windows-acceptance/ACCEPTANCE-STEPS.md)，沿用下述未提交源码。脚本覆盖六组服务测试，人工清单分开记录单实例、并发写入及三档缩放。仅做 Python 静态检查，Windows PowerShell 解析、构建、运行和人工验收均待测。未提交或推送。

2026-12-26 候选 B 收尾，基线为 Recovery `900076410c65c41a239c45f76cb0d4f81a5c2d2a`。核对经典与工程工作区路由后删除旧项目舱，保留[项目中心入口与返回路径](UI-HANDOFF/USER-FLOWS.md#从经典模式进入项目中心)。删除后全量 240 个 C# 源文件，Mono mcs 和 Roslyn 均退出 0，隔离服务 6 组共 309 项通过。两份受影响的 UI 验收程序编译通过，Windows 原生交互及 DPI 待验。未提交、推送、合并或打包。

2026-12-26 候选 B 在 Recovery `900076410c65c41a239c45f76cb0d4f81a5c2d2a` 上完成 L4 工作区修复。241 个源码文件按 C# 5 全量交叉编译，Mono mcs 与 Roslyn 均退出 0。隔离服务 6 组共 309 项通过，覆盖双进程写入、旧项目兼容、全局会话、未绑定附件及日志脱敏。未提交、未推送、未打包。Windows 原生交互和 DPI 待测。[修复与测试记录](../CODEX-FIX-B.md)

2026-12-26 顶栏与主导航批次沿用 Recovery `900076410c65c41a239c45f76cb0d4f81a5c2d2a` 上的未提交工作区。修复列表重排后项目误选及首次进入设置时的滚动异常。Linux Mono 交叉编译通过，17 个警告。Xvfb 控件 106 项、NOVA 60 项、工程上下文及项目工作流与报告 135 项通过。六组项目中心截图差异限于顶栏和左栏。Windows 原生输入及 DPI 矩阵待测，未打包。[日志、对照图及范围](recovery-evidence/shell/README.md)

2026-12-26 在 `agent/codex/p0-d2-batch1` 工作区完成 NOVA 面板、任务回执和状态卡核对。基线与远端 Recovery 均为 `900076410c65c41a239c45f76cb0d4f81a5c2d2a`，包含工作区原有未提交修改。Linux Mono 交叉编译通过，17 个警告。隔离服务测试通过 243 项，Xvfb 控件检查通过 60 项。未运行原生 Windows、真实 DPI 矩阵或生产服务，未打包。[验收与截图](recovery-evidence/nova/README.md)

项目中心（基于 `900076410c65c41a239c45f76cb0d4f81a5c2d2a` 的未提交工作区）修复首屏漏行、展开详情时滚动条异常、按钮文字未刷新和浅色风险提示。Linux Mono 6.8 使用 .NET Framework 4.8 引用程序集编译通过（17 个警告）。隔离合成资料运行 `v5-context-accept` 无参数 80 项、`v5-project-workflow-accept` 25 项、`v5-work-report-accept` 30 项均通过。Xvfb 临时副本以 96 DPI 替代 Mono 缺少的 DeviceDpi，按键直接调用控件事件，29 项通过，含 Cyber、Daylight 三档窗口（1024×768、1280×800、1600×900）及经典列表检查。日志与截图在本机 `dist/ui-qa-project-center/`。未运行原生 Windows 操作及缩放矩阵，未打包。[操作与边界](UI-HANDOFF/USER-FLOWS.md#项目中心筛选与归档)

基于 900076410c65c41a239c45f76cb0d4f81a5c2d2a 的未提交工作区更新 Cyber 主题。Linux Mono 使用 .NET Framework 4.8 引用程序集交叉编译通过（17 个警告）。临时 Xvfb 控件测试通过四主题卡片、选中导航绘制及回切 Cyber，自定义强调色保持，Cyber 卡片四种文字色最低对比度 6.72∶1。git diff --check 通过。未打包，原生 Windows 各窗口及 DPI 档位、项目选择和 NOVA AI 交互未验收。

基于 900076410c65c41a239c45f76cb0d4f81a5c2d2a 的未提交工作区，Linux Mono 6.8.0.105 使用 .NET Framework 4.8 引用程序集编译，隔离合成数据运行 `v5-context-accept.exe`（无参数）。初测 15 项通过后 PLC 草稿读取失败。处理 JSON 字符串外围空白后，41 项通过后发现 Mono 回写时间戳损失 8 个 tick。测试改用可精确恢复的初始时间，保留严格相等检查，新增草稿内部空白用例。连续 4 次均为 `V5 context: PASS 72 / FAIL 0`，退出码 0。未运行原生 Windows UI 和 DPI 验收。

P0-D2 第 4 步（9000764 工作区）已补齐旧工程 ID。Linux Mono 4.8 引用程序集编译通过，隔离迁移 7 项通过，另测 16 个并发加载只生成一份回滚副本。v5-context-accept 通过 15 项后在 PLC 草稿读取失败，原始 9000764 同处失败（通过 5 项）。git diff --check 通过，未运行原生 Windows。

P0-D2 第 3 步（9000764 工作区）已检查创建、当前项目保存与广播顺序，git diff --check 通过。已补充 v5-context-accept 用例，Linux 缺少 C# 编译器，待 Windows 运行与重启复测。

新建项目修复（基于 9000764 的工作区）已通过目录比较、重入和同步状态的源码检查及 `git diff --check`。Linux 环境缺少 C# 编译器，待 Windows 编译与交互验证。

先按仓库指令核对当前分支、工作区与远端。当前产品恢复分支为 `codex/deskbox-v5-recovery`，从 `codex/deskbox-v5-p0` 的 `7758d5d` 建立。R3.1 后继续 Alpha 核心功能，优先处理当前恢复清单的业务缺口。下表保留恢复前的 Windows 基准。R3.1 后的 Alpha 测试包沿用版本号，按受测源码与 SHA-256 区分。 [仓库指令](../AGENTS.md) · [历史 Alpha 操作与归档](RECOVERY-ACCEPTANCE.md#alpha-现场事件窗口复测) · [R3.1 基线](#recovery-r31)

| 项目 | 已核实状态 |
| --- | --- |
| 恢复前验收基准 | `5.0.0-alpha.6.4` AI 输入区与工程驾驶舱，WinForms / .NET Framework 4.8 |
| 功能实现提交 | `2c3c27b`、`8ae5779`、`612bf2b` |
| Windows 受测源码 | `612bf2b0c7707d0c00c11cc61911589f0d2f8bd2` |
| Windows 构建与验收 | 原生应用 138 项、安装升级及回退 85 项、文件触发 18 项、项目工作流 25 项、全局工作流 23 项通过 |
| 原生 UI | 96、120、144 DPI 下工程上下文各通过 226 项。复看 1366×768 的 AI 回复和驾驶舱实测截图。归档 213 张截图。 |
| 产物 | GitHub Actions ZIP 含安装器、便携版及校验清单。 [下载 alpha.6.4](https://github.com/zong-technology/DeskBox/actions/runs/47004815346/artifacts/15671716541) · [构建与校验](V5-BUILD-PROVENANCE.md#alpha64-ai-输入与工程驾驶舱候选-sha-256) |
| 本轮入口 | AI 工程中心支持多行输入，工程驾驶舱可从列表查看完整事件描述并跳到现场记录 |

[Windows 运行](https://github.com/zong-technology/DeskBox/actions/runs/47004815346) · [原生截图和日志](https://github.com/zong-technology/DeskBox/actions/runs/47004815346/artifacts/15672152265) · [功能矩阵](V5-FUNCTION-MATRIX.md)

恢复前的 Windows 云测试使用单屏和合成工程资料，采集了 1366×768、1600×900、1920×1080 三种窗口尺寸的截图。便携包的独立启动已在后续恢复版本验证。2K、4K、200% 缩放和多屏仍待实测。 [验收要求](UI-HANDOFF/ACCEPTANCE-CRITERIA.md#alpha64-ai-输入与工程驾驶舱)

UI/UX Pro Max v2.15.0 已纳入仓库项目技能。已验证 Codex 发现、设计系统生成、可访问性检索与数据校验。后续 UI 任务依据项目规则使用。 [工具链及安装来源](UI-TOOLCHAIN.md#uiux-pro-max)

## V5.0 设计归档与 Alpha 续作

2026-12-12 收到并核对两张内嵌图。按图一专业工程工作空间、图二沉浸式 AI 指挥中心补齐[逐区视觉基准](UI-DESIGN-V5/VISUAL-BASELINE.md)、[真实状态映射](UI-DESIGN-V5/AI-INTERACTION.md)和[防遮挡用例](UI-DESIGN-V5/UI-ACCEPTANCE-CRITERIA.md)。尚无可按原字节复制的 PNG，两份[原件登记](UI-DESIGN-V5/references/README.md)仍待补。Alpha 沿用 WinForms 和原有数据格式。

2026-12-11 核对远端开发提交 `46cbbdc`。产品负责人已确定专业工程工作空间与沉浸式 AI 指挥中心两种模式，原始 PNG 分别登记待补。架构核查记录了项目切换时 PLC 输入的生命周期、DCS 预览解码、命令路由和 Win32/DPI 等迁移障碍。当前按 Alpha 功能优先推进。Beta.1 冻结与实测选型，Beta.2 分批重构，RC 以原生证据验收。[设计索引](UI-DESIGN-V5/DESIGN-VISION.md) · [核查结果](UI-DESIGN-V5/ARCHITECTURE-REVIEW.md) · [交接](UI-DESIGN-V5/AGENT-HANDOFF.md)

Alpha 已处理 DBX-T02。PLC Studio 的未发送需求由当前桌面会话按项目 ID 与 AI 环境保存，项目切换重建视图后可继续编辑。显式保存沿用已有 JSON。工程绑定与批准随原有项目切换流程失效。[用户操作](UI-HANDOFF/USER-FLOWS.md) · [Windows 操作与截图](RECOVERY-ACCEPTANCE.md#alpha-dbx-t02)

Alpha 已处理 DBX-T07。DCS Studio 的原文预览和结构化解析沿用同一编码。小窗口可以在文件列表和完整宽度的原文之间切换，大窗口可并排核对。文件名、来源详情、长行和操作按钮随可用空间换行。顶栏按文字宽度预留空间，侧栏按字体和可用高度分配行距。[操作](UI-HANDOFF/USER-FLOWS.md#工程资料与统一-tag) · [兼容范围](V5-DELTA-V-FHX-COMPATIBILITY.md) · [Windows 回归与原图](RECOVERY-ACCEPTANCE.md#alpha-dbx-t07)

DBX-T01 已在 PLC Studio 提供“旧版记录”。原始需求文本保留在全局，有明确来源的旧历史和回执经确认后可只读核对。受测源码 `d6c9a87` 通过了三档 Windows 回归。[操作](UI-HANDOFF/USER-FLOWS.md#plc-studio-旧版记录) · [Windows 原图与范围](RECOVERY-ACCEPTANCE.md#alpha-dbx-t01)

DBX-T05 已统一现场工程工具目录，保留量程、仪表、PLC / Modbus、通信诊断、验证记录和软件启动入口。调整窗口保留输入，未导出内容在本次会话中按项目隔离。PLC Studio 的七个标签可分行显示，支持左右键和 Windows 辅助功能切页。受测源码 `88ac978` 在 96、120、144 DPI 下分别通过 387、389、388 项工程回归。安装版核对了六页实际内容。沿用版本字段 `5.0.0-recovery.r3.1`，仅生成 QA 包。[操作](UI-HANDOFF/USER-FLOWS.md#现场工程工具) · [截图及范围](RECOVERY-ACCEPTANCE.md#alpha-dbx-t05) · [构建](V5-BUILD-PROVENANCE.md#alpha-dbx-t05-验收构建)

PLC Studio 已补充硬件与网络拓扑的自适应布局。机架按模块名留出空间，清单按当前资料测量列宽。工作区较窄时画布、清单和详情上下排列，选中连接后的端点操作保留在滚动区外。受测源码 `dcf490a` 的三档工程操作回归分别通过 409、411、410 项。1600×900 的实际点击及跳转已通过，安装回退和便携版已复测。[QA 构建](V5-BUILD-PROVENANCE.md#alpha-plc-硬件与拓扑验收构建) · [查看完整名称和路径](UI-HANDOFF/USER-FLOWS.md#plc-studio-硬件与拓扑) · [原生截图及实测范围](RECOVERY-ACCEPTANCE.md#alpha-plc-硬件与拓扑)

Alpha 已补充 DBX-A02 执行回执。会话与执行记录区分取消请求、终态和远端结果未知。长工具回执支持键盘展开与翻页，短窗口优先留出完整回复末行和可编辑草稿。受测源码 `85f0a35` 在 96、120、144 DPI 下分别通过 458、460、459 项工程回归，回环 Agent / MCP 通过 97 项。[操作](UI-HANDOFF/USER-FLOWS.md#核对和停止-agent-任务) · [Windows 证据](RECOVERY-ACCEPTANCE.md#alpha-agent-执行回执) · [QA 包与校验](V5-BUILD-PROVENANCE.md#alpha-agent-执行回执验收构建)

2026-12-13 Alpha 增加[跨系统 Tag 核对](UI-HANDOFF/USER-FLOWS.md#跨系统-tag-核对)。同一项目下按位号查看两侧字段、版本和原件，支持本机核对草稿与快照过期保护。导入保留现有数据格式。受测源码 `5c08a4b` 在 96、120、144 DPI 下通过 489、491、490 项工程上下文检查。离线工程数据通过 122 项，回环 Agent / MCP 通过 103 项。[操作与截图](RECOVERY-ACCEPTANCE.md#alpha-跨系统-tag-核对) · [本轮 QA 包](https://github.com/zong-technology/DeskBox/actions/runs/49069056727/artifacts/16656609414) · [SHA-256](V5-BUILD-PROVENANCE.md#alpha-跨系统-tag-核对验收构建)

2026-12-13 Ctrl+K 支持[定位当前项目位号](UI-HANDOFF/USER-FLOWS.md#全局命令定位位号)，同名位号可按系统和修订辨认。缩窄命令窗口会优先保留全文和所选对象。受测源码 `b241cfe` 在 96、120、144 DPI 下通过 513、515、514 项工程检查。初次桌面重启用例出现间歇性失败，相同源码复跑通过。[原图与跟踪](RECOVERY-ACCEPTANCE.md#alpha-全局命令定位位号) · [测试包及校验](V5-BUILD-PROVENANCE.md#alpha-全局命令定位位号验收构建)

2026-12-13 DBX-D04 修复接管桌面重启 Explorer 时遗漏延迟显示的视图。测试保留了人工显示和预先隐藏的选择。源码 `b50ea53` 已在隔离 Windows 通过正常退出、强制终止和真实 Explorer 重启。[复现与验收](RECOVERY-ACCEPTANCE.md#alpha-dbx-d04-桌面恢复) · [测试包和校验](V5-BUILD-PROVENANCE.md#alpha-dbx-d04-桌面恢复验收构建)

2026-12-18 Windows `984ee2c7` 完成附件详情和事件输入区复测。深浅主题、三档 DPI、播放定位、安装与便携启动通过。[窗口复测](RECOVERY-ACCEPTANCE.md#alpha-现场事件窗口复测) · [构建与校验值](V5-BUILD-PROVENANCE.md#alpha-现场事件窗口复测构建)

2026-12-15 现场事件支持在当前项目内添加、核对、播放和导出照片或视频。归档限本机，继续沿用原事件文字协议。驾驶舱、事件及证据窗口采用山景与银蓝、深空蓝紫配色。源码 `4024159a` 在 100%、125%、150% 缩放下分别通过 593、595、594 项工程上下文检查，另有 63 项截图及证据服务检查。[操作说明](V5-INCIDENT-MEDIA.md) · [原生验收](RECOVERY-ACCEPTANCE.md#alpha-现场事件照片与视频) · [下载与 SHA-256](V5-BUILD-PROVENANCE.md#alpha-现场事件照片与视频验收构建)

2026-12-13 现场证据窗口和验证工作台按当前记录更新明细，文件名和 SHA-256 随列宽折行。源码 `81c3c28` 已在 635×425 最小窗口和常规窗口通过 100%、125%、150% 的原生检查。重复验证桌面归还、安装升级与回退。[操作与前后对照](RECOVERY-ACCEPTANCE.md#alpha-现场证据核对) · [测试包和校验](V5-BUILD-PROVENANCE.md#alpha-现场证据核对验收构建)

## Recovery R0

- 审查 V2.1、可取得的 V3 与 V4.0–V4.3 源码和证据、V5 alpha.1–6.4。共登记 28 项，高 15 项、中 13 项。 [审查](RECOVERY-AUDIT.md) · [新旧功能](RECOVERY-FUNCTION-MATRIX.md)
- R0 通过 Windows 验收的候选为 `5.0.0-recovery.r0.2`，受测源码 `cfb5ad33218d4f5925c19928a116020f6fa9e481`。`af876da` 与 `cfb5ad3` 修复工程桌面项目隔离、桌面筛选编辑、AI 新对话输入和驾驶舱记录定位。 [安装器和便携包](https://github.com/zong-technology/DeskBox/actions/runs/47127016557/artifacts/15734880760) · [Windows 验收与适用范围](RECOVERY-ACCEPTANCE.md)
- 后续优先恢复智能桌面、搜索、软件快速入口、AI 执行回执以及 TIA 离线工作流。正式布局重排前提交高保真预览供选择。 [恢复路线](RECOVERY-ROADMAP.md)

## Recovery R1

- R1 修复四个工程软件按钮、桌面偏好、全局搜索、AI 三种工作模式和任务回执。聊天输入可直接使用，附件正文读取在当前项目内核验原文和哈希，右栏显示实际执行状态。 [问题与源码](RECOVERY-AUDIT.md#实施状态) · [符合度](RECOVERY-R1-CONFORMANCE.md)
- `c23ef26` 的 R1.2 确认 150% 回复裁切修复，三档原生功能及独立深浅色路由通过，桌面文件启动验收未通过。[截面和复测](RECOVERY-R1-UI-REVIEW.md) · [R1.2 原生运行](https://github.com/zong-technology/DeskBox/actions/runs/47248093470)
- 上一轮供用户验收的版本为 `5.0.0-recovery.r1.4`，Windows 受测源码 `6d3682f7eb66f845d3beb08904236808fbbbd04e`。已验证实际文件启动、重启后偏好、Explorer 正常及异常恢复，安装、升级、回退及卸载通过。安装器和便携包重下载校验通过。 [下载](https://github.com/zong-technology/DeskBox/actions/runs/47250980540/artifacts/15801946128) · [受测运行](https://github.com/zong-technology/DeskBox/actions/runs/47250980540) · [哈希](V5-BUILD-PROVENANCE.md#recovery-r14-候选-sha-256)
- A/B 高保真稿已覆盖全部十二页。下一步在选定设计后从智能桌面、AI、PLC 开始，使用同一操作场景比对原生效果。 [两套 PDF 及设计源文件](../design/recovery-r1/README.md)

### Recovery R1.5

Windows 受测源码 `b1d7b3916e26bb9b801c0a86cbfae88f5d90ac05`。智能桌面首先使用可收起的详情栏，小窗口按真实 DPI 优先展示文件。修复目录检测会删除同名文件的问题。原版和候选版分别从交付 ZIP 解压并启动两次，均正常退出，已有同名文件在 R1.5 保留。安装、升级、回退、卸载及重启偏好已实测。下一项为已绑定工程的 PLC 工作区小窗操作和离线资料定位。 [候选下载](https://github.com/zong-technology/DeskBox/actions/runs/47295972360/artifacts/15823011464) · [验收](RECOVERY-ACCEPTANCE.md#recovery-r15) · [桌面对照](recovery-evidence/r15-smart-desktop.jpg)

### Recovery R1.6

Windows 受测源码为 `32d959fe8de87ce0afb9de52f5496d09539225fc`。绑定离线导出资料后，工程树和诊断均可定位到导入时的 SCL 程序块和原文。小窗口支持正文、引用、代码工具及需求输入的键盘切换。Windows 在 100%、125%、150% 缩放下完成原生界面回归，安装、升级、回退、卸载和便携版独立启动通过。 [下载候选](https://github.com/zong-technology/DeskBox/actions/runs/47502093260/artifacts/15925187958) · [验收与实测截图](RECOVERY-ACCEPTANCE.md#recovery-r16) · [文件哈希](V5-BUILD-PROVENANCE.md#recovery-r16-候选-sha-256)

## Recovery R3.1

受测源码为 `9eeec2c7d67cdfe9ae7d890c4fe149625ba8e04b`。驾驶舱、知识库、项目中心、AI 会话和验证中心按可用空间排列内容，十二个一级页面共用一套导航。在三种窗口尺寸和三档缩放下分别采集了深浅主题的 Windows 截图。 [验收与下载](RECOVERY-ACCEPTANCE.md#recovery-r31) · [文件哈希](V5-BUILD-PROVENANCE.md#recovery-r31-候选-sha-256)

## alpha.5 仪表资产首批增量

从 `b629418` 继续开发，首批候选源码为 `2497092`。仪表台账已经接入现场工程、工程上下文和统一 Tag。支持稳定 ID、型号及量程、手册、校准及维护、证据引用和校验、到期筛选、导出与恢复。Linux 交叉构建和 28 项仪表专项通过。 [操作及测试](V5-ALPHA5-INSTRUMENTS.md) · [首批 Windows 候选运行](https://github.com/zong-technology/DeskBox/actions/runs/46134844982)

alpha.5.1 接通当前项目的校准到期汇总、跨重启去重、通知快捷入口和设置开关。业务增量 `92a2310`，最终候选 `b3188ab` 修复通知中心高 DPI 标签截断。Linux 交叉构建和 38 项仪表专项已通过。 [操作及测试](V5-ALPHA5-INSTRUMENTS.md#alpha51-校准到期提醒) · [Windows 候选运行](https://github.com/zong-technology/DeskBox/actions/runs/46145171210)

alpha.5.2 支持同项目的仪表、现场事件及验证记录双向查询。机器可读的稳定 ID 和建立版本保存在独立关联文件，撤回记录继续可读，来源跨项目时立即隐藏详情。资产台账和现有同步格式保持兼容。 [关联操作和测试](V5-ALPHA5-INSTRUMENTS.md#alpha52-现场与验证关联)

alpha.5.3 通过标准表格导入 Modbus RTU/TCP 寄存器和 OPC UA 节点资料，按项目保留来源、行级诊断、Tag 关联及历史版本。可离线解码已采集的 FLOAT32 样本。在线诊断及厂商互操作需要独立验收。 [表头、示例和操作](V5-ALPHA5-COMMUNICATION.md)

alpha.5.4 支持分隔历史数据预览、显式列和源时区映射、数据质量与趋势分析、UFL 字段和消息静态检查。数据流式处理，报告保留源文件 SHA-256、行号、列映射、时间范围和覆盖状态。真实厂商导出及运行环境未验收。 [PI/UFL 操作和测试](V5-ALPHA5-HISTORIAN.md)

alpha.5.5 增加项目范围内本地多词文档正文检索，结果带原文位置、摘录、源文件 SHA-256 和逐文件错误；搜索可取消，工程切换会隔离迟到结果。Windows 原生运行已验证 10 项检索服务验收、UTF-8 BOM 子进程输入、96/120/144 DPI（100%/125%/150% 缩放）下每档 152 项上下文断言及已安装程序的操作。安装、便携与原生程序字节一致。便携版独立启动、2K/4K 实屏仍未验收。 [操作与验收](V5-ALPHA5-KNOWLEDGE.md#alpha55-windows-验收) · [运行证据](https://github.com/zong-technology/DeskBox/actions/runs/46472474963)

alpha.5.6 将知识检索扩展为可续查批次，每批最多100份支持文件并保留最多300个定位，提供低结果上限截断标记，避免游标跳过未返回命中。应用游标绑定项目、目录、查询和嵌套项目范围；搜索词变化重新开始，取消和工程切换维持原有语义。Linux .NET Framework 4.8 构建、Worker 夹具及 Windows 服务/UI 集成通过，相关测试、截图和包哈希见 [alpha.5.6 验收](V5-ALPHA5-KNOWLEDGE.md#alpha56-windows-验收)。

alpha.5.7 增加项目内截图和证据归档。用户可手工截取前台窗口、单屏或所有屏幕，选择区域、标注、复制并关联已有测试执行或现场事件。PNG 原图及副本沿用验证证据的哈希和恢复机制。Windows 实测已覆盖快捷键、实际像素、裁剪、遮挡、剪贴板、台账故障回退和事件反查。 [操作、接口及验收](V5-ALPHA5-SCREEN-EVIDENCE.md)

## DeskBox 与 Aveia 接入准备（历史名称 ECO）

已基于分支 `codex/deskbox-v5-p0` 的 `51d7a81` 核对 WinForms、项目上下文、文件检索、任务、Agent Runtime、MCP、工作流和移动同步。DeskBox 保留独立运行和完整人工入口。项目及文件查询、执行、状态和回执已有可复用的内部服务。Aveia 的可选接入入口、调用者权限、对外能力目录和事件契约仍待实现。先随实际用例验证最小授权只读范围，继续按既定顺序开发 alpha.5。

本轮 Linux .NET Framework 4.8 交叉构建通过，0 错误、5 项既有警告。使用合成文件、进程内模拟调用方、回环 HTTP/SSE 和独立 stdio 夹具复跑，工程上下文 32 项、Agent／MCP 72 项、离线工程数据 48 项全部通过。覆盖项目及文件隔离、取消、授权撤销、Schema 变化和回执。Aveia 公开契约落地后单独进行端到端验收。

[专属规范](DESKBOX_SPEC.md) · [接口现状、缺口和接入顺序](INTERFACE_SPEC.md#eco-接入准备评估) · [技术决策](DECISIONS.md) · [工程上下文测试](../tools/v5-context-accept.cs) · [Agent／MCP 测试](../tools/v5-runtime-accept.cs) · [工程数据测试](../tools/v5-engineering-data-accept.cs)

基于 `ed731e3` 增补 ECO × DeskBox 协议草案 `1.0.0-draft.1`。消息 Schema、示例和进程内模拟任务服务的 10 项契约测试通过，覆盖 36 种状态组合。桌面运行时仍使用已验收版本。传输、认证、事件投递及双方兼容验证等待确认。 [协议草案](INTERFACE_SPEC.md#eco--deskbox-统一通信协议-v10-草案) · [契约测试](../test/eco_deskbox_contract_test.py)

## 未验证与限制

- 持证并获授权的 TIA Portal V20、真实 DeltaV 版本样本、外部商业模型效果、iPhone 真机、200% DPI、2K／4K 及多屏需要相应环境。
- alpha.4 提供验证辅助与基于本机身份的人工审核。正式电子签名、受监管审计追踪及部署合规验证未验收。RTM 当前状态与独立历史记录的呈现范围、企业模板限制及 CAPA/Punch 的关联边界见技术债。
- 本轮 Windows 便携包为未签名候选。历史 GitHub Actions 保存各版构建和运行证据，`V5-BUILD-PROVENANCE.md` 记录其与源码及文档的对应。

[技术债](V5-TECHNICAL-DEBT.md) · [项目接口](INTERFACE_SPEC.md)

## 下一阶段与本文件维护

在包含本轮安装 workflow 的提交上重新验收全部 13 组，核对备份证据校验、主窗口枚举日志、截图与控件记录，按[人工清单](../windows-acceptance/ACCEPTANCE-STEPS.md)核对交互和 DPI。

alpha.6 当时的计划是完善通用工作流的项目范围和持久化回执，再接入文件事件与工程资料整理。项目工作空间和移动同步按独立运行与故障恢复验收。截图 OCR 和 Word 草稿自动嵌图仍待开发。R3.1 已验证便携包独立启动。多显示器混合 DPI、2K/4K 和 200% 缩放待目标环境复验。每轮记录受测源码、验收后的文档提交及工作流的对应关系。

[路线](ROADMAP.md) · [变更记录](../CHANGELOG.md)
