# DeskBox 新旧版本功能矩阵

功能回归以源码、实际入口及可取回的运行证据三者核对。保留表示查到可用代码路径，运行范围以[审查](RECOVERY-AUDIT.md)和[验收](RECOVERY-ACCEPTANCE.md)为准。

以下历史对照以 alpha.6.4 为截止版本。R1 的十二页入口、真实运行、保留功能和未验范围见 [R1 产品功能符合度](RECOVERY-R1-CONFORMANCE.md)。

## 版本定位

| 阶段 | 源码与重点比较 | 可核对的证据 |
| --- | --- | --- |
| V2.1 | `b88773b` 与 `aea5454` 的目录、文件操作、AI、经典布局与工具启动。 | [V2.1 首版实际安装](https://github.com/zong-technology/DeskBox/actions/runs/43732494072/artifacts/14168239002) · [后期发布](https://github.com/zong-technology/DeskBox/releases/tag/v2.1.0-hologram.13) |
| V3 | `bc9f0ed` 导入的 Mission / Focus / System 源码、模块开关及显示。独立 0.6.0 安装版缺证。 | [经典三布局审查](design-qa-legacy-three-layouts.md) |
| V4.0–4.1 | V4.0 无独立可核对标签或安装包。V4.1 从导入树到工程工具、工作区和文件中心检查功能映射。 | [V4.1 源码映射](V4.1-IMPLEMENTATION.md) · [设计预览](../design/DeskBox-V4.1-29-Previews-Final.zip) |
| V4.2 | 核对 `3308e29`、`49762d6`、`b46b2b6`，离线 TIA、工程树、程序块、硬件、拓扑、窄屏和回执。 | [V4.2.2 UI 对照](https://github.com/zong-technology/DeskBox/releases/tag/v4.2.2-ui.11-evidence) |
| V4.3 | `b1fcfd7` 公开 alpha.3 与 `1930b40` alpha.7。保留的 TIA 工作台和本机工具入口作为恢复参照。 | [V4.3 Release](https://github.com/zong-technology/DeskBox/releases/tag/v4.3.0-alpha.3) · [alpha.7 Windows 证据](https://github.com/zong-technology/DeskBox/actions/runs/45555072419) |
| V5 alpha.1 | `89b4fd7` 项目范围、工程入口、候选构建。DCS 初始文本原文。 | [V5 基线及验收](V5-BUILD-PROVENANCE.md) |
| V5 alpha.2 | `3047cb7` 的 Agent Runtime、通用 MCP Gateway、持久化回执与取消取证。 | [AI/MCP 回归](V5-ALPHA2-VERIFICATION.md) |
| V5 alpha.3 | `55fb003` 的 FHX 结构、统一 Tag、工程离线差异与 AI 授权工具联动。 | [工程数据验收](V5-ALPHA3-VERIFICATION.md) |
| V5 alpha.4 | `5f9c95c` 的验证实体、RTM、原始证据、偏差、导出。 | [验证验收](V5-ALPHA4-VERIFICATION.md) |
| V5 alpha.5–5.9 | 逐步增加仪表、通信/PI UFL、工程知识、截图、案例、报告。 | [分阶段产物](V5-BUILD-PROVENANCE.md) |
| V5 alpha.6.1–6.4 | 本机报告计划、项目工作流和文件触发；最后调整空驾驶舱和多行输入。当前受测 SHA `612bf2b`。 | [alpha.6.4 Windows 运行](https://github.com/zong-technology/DeskBox/actions/runs/47004815346) |

## Windows 桌面、文件与项目入口

| 功能 | V2.1 源码 | V3 可达源码 | V4.1–V4.3 源码 | alpha.6.4 与恢复判断 |
| --- | --- | --- | --- | --- |
| 真实桌面与目录浏览 | 桌面扫描与 `FolderSession`，用 Shell 打开文件 | 参考 Shell 嵌入同一画板，可返回、上级、回桌面、新建 | 保持同一实现 | **保留**。比较 `aea5454` 与 `612bf2b` 的 `src/Core/DesktopScanner.cs`、`src/Shell/FolderSession.cs`、`src/Shell/ShellFileOperationService.cs`、`src/UI/IconBoard.cs` 没有源码差异。当前安装截图能看到真实索引文件。文件夹打开的操作时长待实测。 |
| 本机文件操作与分类 | 右键打开、定位、复制剪切粘贴、重命名、回收站、仅 DeskBox 隐藏；Ctrl/Shift 多选；拖入文件及拖至分类 | 保持原画板及 Shell 调用，参考页附分类开关 | 入口保留 | **保留**。当前 `MainForm.ShowDesktopContextMenu`、`HandleDesktopShortcut`、`IconBoard.OnDragDrop` 仍走真实文件与项目外的 Windows 桌面操作。手动批量拖入、隐藏恢复、壁纸与系统图标恢复另行验收。 |
| 网格、列表、详细、紧凑及缩略图 | `CycleView` 与存储配置，网格按图标尺寸请求缩略图 | 参考页复用视图、排序与预览 | 继续复用 | **保留，偏好存在缺陷**。视图由保存设置恢复，参考模式及分类展开状态另有临时字段。DBX-D03。 |
| 工程软件快速启动 | 默认工程工作区有本机启动台 | 同一实际启动台源码 | V4.1 设计稿 02 与代码入口对应 | **增加一步**。保留真实启动实现，按操作频率恢复首页直接入口。DBX-D02。 |
| 文件名、目录与正文搜索 | Header 输入按 Enter 直达文件中心；文件名组合筛选与 `FileIndex`；原 AI 文档扩展可读正文 | 已导入的参考页具目录树、真实预览、打开、定位、收藏 | 目录树及预览保留 | **能力增强，键盘与可见性需恢复**。工程项目文件范围与正文检索加入 V5；绑定后顶层「全部文件」范围按钮隐藏，侧栏「全部文件」表示当前范围内全部类型。桌面 Ctrl+F 缺陷见 DBX-D05；紧凑屏全局搜索由布局审查另列。 |
| 项目切换、最近资料和待办 | 桌面右侧项目摘要、任务与全局最近资料 | 原参考布局继续存在 | 同一历史图层 | **部分一致性缺陷**。V5 全局项目范围与服务升级，旧桌面仍自行取数。已改复用工程范围和任务匹配。DBX-D01。 |
| 桌面时钟、天气、系统监控及壁纸 | 经典 `WidgetsPanel`、实时采样，原生壁纸适配 | 参考天气页及经典切换 | 保留经典窗口和天气模块 | **保留，分散至工具菜单**。当前「工具 → 天气与时间 / 系统监控」及「切换经典模式」可用。主题、自适应样式和壁纸跨屏证据待补。 |
| 系统桌面图标接管与恢复 | 托盘切换，正常程序退出恢复 | 保留 Explorer 真实接管 | 正常路径保留 | **保留，异常恢复待补**。现阶段代码证据区分正常退出和强制终止。DBX-D04。 |


## AI、语音、MCP 与 ECO

| 功能 | V2.1.0-hologram.13 | V3／V4.0–4.1 | V4.2／V4.3 | V5 alpha.1–6.4 | 恢复取向 |
| --- | --- | --- | --- | --- | --- |
| AI 文本、流式回复、本机或远端服务商 | 工程区顶端提供现有模型选择和真工具卡。模型缺失时提示配置。 | V3 三布局审查指出 Focus 参考图的 AI 上下文区未达到效果。V4.1 ZIP 为设计参考，单独拿它无法确定历史操作路径。 | 4.3 源码沿用文字界面与服务调用，TIA 独立需求/语音入口继续扩展。 | alpha.1 项目上下文。alpha.2 持久化步骤和本地确定性回退。alpha.6.4 文字编辑器三行、空态及模型菜单。 | 保留分层与本地能力，优化首动作及配置说明。DBX-A01/A03/A04。 |
| 项目与文件权限、会话上下文 | 本地隔离与网络开放各自保存设置、历史和目录授权，已有文件工具路径验证。 | 参考稿展示按项目文件与内容，独立行为证据不足。 | 4.3.7 基线可走 TIA 项目工作台和语音。 | alpha.1 项目 ID 与外部模型授权，alpha.2 项目/环境回执，alpha.3+ 项目比较、Tag 及授权只读工具，alpha.4 验证、alpha.5.8 案例查询仅限本机。 | 保留稳定 ID 和授权链，跨项目复核。 |
| 全息语音及转写 | 800×500 语音图与 128 项已安装原生检查，合成/离线音频。 | Figma 插件、WebGL 层、截图参考与实现分开存档。 | 4.3 发布的 TIA 语音原生图，支持将转写加入需求。 | 当前 `MainForm.ShowLiveVoice / ShowTiaVoice` 各走语音服务，项目不许外发时拒绝远端，现有音频夹具继续执行。 | 保留语音响应、停止及手工入口。付费语音、真实麦克风、蓝牙和真机仍待授权验证。 |
| 工具、MCP、可追溯执行 | 有内置扁平工具注册和工具卡，无 V5 的外部通用网关。 | 缺少同范围可操作证据。 | TIA 适配器与工程作业回执，不能据此推定通用网关。 | alpha.2 手动 Gateway，alpha.3 实际工具发现及 Agent 只读许可。本机规程限制、Schema 漂移再授权及超时/取消。 | 保持网关共享，避免并建一套。DBX-A02/A05；OAuth 和生产环境保持原范围。 |
| ECO 界面契约 | 不适用。 | 不适用。 | 不适用。 | `b629418` 引入草案 `1.0.0-draft.1`，协议目录与测试从该提交无后续变动。进程内测试通过，服务端真实 ECO 接入、传输、认证和双边版本协商尚待确认。 | 恢复期间仅回归草案契约，项目人工运行与真实授权继续独立。 |


## TIA、DCS 与工程工具

| 功能 | V2／V3 与未确认的 V4.0／4.1 | V4.2 | V4.3 alpha.3／alpha.7 | V5 alpha.1–6.4 | 恢复阶段 |
| --- | --- | --- | --- | --- | --- |
| TIA 离线导出、树、SCL／LAD／FBD | 首个可定位工作台为 V4.2.0-tia.1 | AML、SimaticML、SCL、UDT、DB 与 IO CSV。V4.2.1 有检查、机架、拓扑及节点定位 | alpha.3 五区，alpha.7 底部输入、过程记录及上下文 | 保留，增加项目范围、诊断导入与 Tag。LAD/FBD 展示导出网络、引用与端点，图形编辑无证据。 | P0 R2 保留、复验点击来源和大文件。 [导出读取](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Engineering/Tia/PlcEngineering.cs#L133-L187) |
| TIA 绑定、只读状态、回执 | 无独立证据 | 依赖检测、工程副本、独立 PLC 选择 | alpha.3 有绑定目标与任务步骤，alpha.7 有活动实例发现 | 项目隔离和本地回执保留，历史和状态说明见 T01–T03。V20 持证工程实际附加与 Siemens 诊断待验。 | P0 [旧版记录归属与只读核对](RECOVERY-ACCEPTANCE.md#alpha-dbx-t01)和[需求续写](RECOVERY-ACCEPTANCE.md#alpha-dbx-t02)已完成隔离测试。持证环境另验。 [V4.3 Openness](https://github.com/zong-technology/DeskBox/blob/1930b40/docs/TIA-V43-MCP.md) |
| 变量、交叉引用、工程差异 | 运行证据不足 | 变量、对比、地址建议，按源定位 | 安装夹具显示变量、诊断、差异与机架 | alpha.3 扩展带来源、版本、SHA-256 的通用工程比较与稳定 Tag。 | P0／P1 保留共用服务。 [工程数据处理](https://github.com/zong-technology/DeskBox/blob/612bf2b/docs/V5-ALPHA3-VERIFICATION.md) |
| DCS FHX、PI/UFL | 工程结构无独立证据 | 常见计算、协议工具涉及 PLC／DCS | 有厂商软件启动台，独立结构解析缺证据 | alpha.1 FHX 文本、alpha.3 结构／差异、alpha.5.4 PI/UFL。真实 DeltaV 版本样本待验。 | P1 编码一致性 T07。 [FHX 兼容](https://github.com/zong-technology/DeskBox/blob/612bf2b/docs/V5-DELTA-V-FHX-COMPATIBILITY.md) |
| 工程计算、通信诊断和启动台 | 专业工具范围需独立证据 | 工具、计算与软件启动分组 | 工具目录与启动台连续打开 | 确定性算法及本机启动保留，重复导航、错目标与任务关联见 T04–T06。 | P0／P1 现场工程统一目录，原量程和计算入口分别定位到量程及 PLC / Modbus。[操作路径](UI-HANDOFF/USER-FLOWS.md#现场工程工具) |
| 验证、校准、仪表、移动协作 | 正式验证或仪表台账未验证 | 检查单和模板 | 模板及项目字段，移动发布有签名状态说明 | alpha.4 加入验证追踪业务，后续仪表、校准、事件关联与报告。Windows 协议回归存在，iPhone 签名后真机待验。 | P2 保留数据、权限与人工入口。 |


## 横跨模块的保留和调整

| 能力 | 已发现的路径及状态 | 取舍 |
| --- | --- | --- |
| 智能桌面详情与文件区 | R1.4 的项目详情持续占用一列，R1.5 的详情可由文件区标题旁的按钮展开、收起。 | 宽窗口同时查看项目和文件，紧凑窗口优先浏览文件。显式选择持久化。 [Windows 复验](RECOVERY-ACCEPTANCE.md#recovery-r15) |
| 工作场景布局 | V3 经典的三个布局仍可通过工具菜单切换经典模式后进入。V5 增加工程设计、现场、验证、项目管理模式，按各自入口打开模块。 | 保留用户可选布局，恢复常用场景的可发现性。 |
| 项目任务、验证进度与同步 | V2 有任务、阶段进度和移动同步。V5 项目上下文、稳定 ID、任务明细、验证证据和通知可关联。任务及现场事件的原记录通过 R0 导航复核。 | 保留任务快速操作。验证文档和台账从对应项目与工程对象进入。 |
| 自动化与计划 | V2 存在本机触发、条件和动作。V5 追加项目隔离工作流、草稿回执和只读文件触发。 | 保留手动、定时及文件触发。入口以任务回执、执行状态和授权为主。 [现行流程](V5-ALPHA6-FILE-TRIGGERS.md) |
| 仪表与校准、案例和报告 | 新增于 V5 alpha.5 以后，有来源、附件、项目和故障关联。 | 降为 P2，从项目、Tag、事件或验证记录进入。保留既有数据。 |
| 安全和兼容 | 历史用户数据、接管恢复、升级备份、安装回滚和模板现有行为；项目外发授权、TIA 只读和 ECO 契约继续适用。 | 分阶段回归。授权、异常恢复、历史资料绑定与数据兼容独立验收。 |
| 重复入口 | 「工程工具」「计算与诊断」及全局工具抽屉提供相近入口。 | 现场工程下保留一个工具目录，原快捷路径复用同一分类及输入，软件启动台仍可直达。 |

[整改路线](RECOVERY-ROADMAP.md) · [V5 原功能矩阵](V5-FUNCTION-MATRIX.md)
