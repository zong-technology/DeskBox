# DeskBox V5 功能矩阵

Recovery 期间的历史对照、优先级和修复状态见 [新旧功能矩阵](RECOVERY-FUNCTION-MATRIX.md)。本文件保留各 V5 功能的交付与验收记载。

R3.1 后续 Alpha 记录当前工程增量。此前基线与 alpha.1 至 alpha.6 保留各自阶段的结果。VERIFIED 表示在列出的环境经验证，IMPLEMENTED 表示已经接通，PARTIAL 表示覆盖不完整，BLOCKED 表示受测试环境限制。MISSING、UI_ONLY、MOCK、BROKEN 用于记录缺少实现、仅有界面、回归夹具或缺陷。

## Recovery R3.1 后续 Alpha

| 功能 | 状态 | 操作与核查范围 |
| --- | --- | --- |
| Agent 执行回执与 MCP | VERIFIED | 会话与历史记录区分活动、等待审批、停止请求、终态与远端结果未知。键盘可展开长工具正文并读到末行。[Windows 验收](RECOVERY-ACCEPTANCE.md#alpha-agent-执行回执) |
| 跨系统 Tag 与来源 | VERIFIED | 同一项目内按两个系统的位号核对，支持筛选、分页、只读来源核验和文件变更提示。XML、FHX 预览与导入使用同一组校验值。[操作](UI-HANDOFF/USER-FLOWS.md#跨系统-tag-核对) |
| Tag 本机核对草稿 | VERIFIED | 保留原会话草稿，手动发送时复查台账版本，过期时拒绝执行。本机工具直接返回差异与缺项。[Windows 验收](RECOVERY-ACCEPTANCE.md#alpha-跨系统-tag-核对) |
| Ctrl+K 定位位号 | VERIFIED | 按名称和项目查找，核验同名系统与版本，Esc 返回原草稿，支持直达台账和跨系统核对。[三档 Windows 实测](RECOVERY-ACCEPTANCE.md#alpha-全局命令定位位号) |
| 桌面接管与恢复 | VERIFIED | 隔离 Windows 真实重启 Explorer 后，等待已接管桌面的替换视图可见，再接管并在退出时归还。保留初始隐藏和手动显示选择。[操作日志](RECOVERY-ACCEPTANCE.md#alpha-dbx-d04-桌面恢复) |
| 现场事件照片与视频 | VERIFIED | 项目内多选、拖入、核对、归档、查看及导出。时间轴依赖本机解码与定位能力。保留 HEIF 原件，附件不传至手机。[操作说明](V5-INCIDENT-MEDIA.md) · [原生验收](RECOVERY-ACCEPTANCE.md#alpha-现场事件照片与视频) · [窗口复测](RECOVERY-ACCEPTANCE.md#alpha-现场事件窗口复测) |
| 现场证据核对 | VERIFIED | 缩放窗口后检查原图与标注副本。按列宽折行，明细和复制内容跟随当前记录，归档值保持完整。[原生 Windows 记录](RECOVERY-ACCEPTANCE.md#alpha-现场证据核对) |
| 双模式工作空间 | PARTIAL | 已确认两种视觉基准。Alpha 保留 WinForms 工作台，已接入山景与[深浅主题](UI-DESIGN-V5/THEME-SYSTEM.md#alpha-现场工作区的实现范围)。完整重构与工作空间验收排在 Beta／RC。[阶段范围](UI-DESIGN-V5/IMPLEMENTATION-ROADMAP.md) |

## V5.0-alpha.5 仪表资产首批增量

| 功能 | 状态 | 验收范围 |
| --- | --- | --- |
| 仪表台账、修订及工程 Tag | VERIFIED | 业务套件验证稳定 ID、同项目关联、重复编号、版本冲突和项目隔离。 |
| 校准、维护、手册及证书 | VERIFIED | 业务套件验证追加记录、来源定位及 SHA-256、已归档证据复用、到期筛选依据。 |
| CSV/XLSX、备份与恢复 | VERIFIED | 业务套件验证真实台账导出、禁止覆盖、损坏回退、并发令牌与应用备份。 |
| 校准到期通知 | VERIFIED | alpha.5.1 通过 30 天边界、到期与逾期、按项目隔离、重启去重及重新校准清理的业务验收。 |
| 资产与现场事件或验证记录直接关联 | VERIFIED | alpha.5.2 通过同项目关联、版本追溯、并发去重、撤回与异常恢复检查。Windows 验证实际关联和双向查询入口。 |
| Modbus RTU/TCP、OPC UA 离线资料台账 | VERIFIED | alpha.5.3 原生 Windows 验证预览、错误拦截、版本、确定性差异、Tag 引用及恢复。[通信资料验收](V5-ALPHA5-COMMUNICATION.md#验收) |
| OPC UA 单次只读诊断 | PARTIAL | 已接入匿名 None、Read、单层 Browse 和单点短订阅，已测 TCP 回环。签名、加密、信任链、持续订阅及授权实机仍待开发或验证。[使用条件](OPC-UA-READ.md) |
| PI 历史数据预览和质量报告 | VERIFIED | alpha.5.4 原生 Windows 与 Mono 验证分隔文本、DAT、时区和列映射、数据质量、趋势、行级出处及 JSON 导出。 [专项验收](V5-ALPHA5-HISTORIAN.md#验收) |
| UFL 配置 | PARTIAL | alpha.5.4 已实现静态字段及消息检查、有行号的诊断和报告。厂商环境中的脚本语义和实际归档等待独立验收。 [支持范围](V5-ALPHA5-HISTORIAN.md#ufl-静态检查) |
| 项目工程知识正文检索 | VERIFIED | alpha.5.5 Windows 原生候选运行 `46472474963`：本地检索服务 10/10、UTF-8 BOM 管道夹具通过、96/120/144 DPI 下工程上下文 UI 各 152 项通过。支持当前项目内本地多词检索、词项相关度排序、PDF 页/Word 段落及表格/Excel 行/文本行定位、摘录和 SHA-256。每批最多扫描 100 份支持文档；这是确定性词项搜索，不是语义问答。持久全文索引和 OCR 仍未实现。大目录续查由 alpha.5.6 增量跟踪。 [操作、边界及验收](V5-ALPHA5-KNOWLEDGE.md#alpha55-windows-验收) |
| 工程知识检索分批续查 | VERIFIED | alpha.5.6 Windows 运行 `46559361964`：服务 18/18、Worker 205 份分页夹具、96/120/144 DPI 原生 UI 各 160 项通过。覆盖跨页无重复、截断不跳项、跨项目/查询拒绝、失效游标和实际结果窗继续操作；6 张分页截图在 UI 归档内。 [验收和哈希](V5-ALPHA5-KNOWLEDGE.md#alpha56-windows-验收) |
| 工程截图与证据助手 | VERIFIED | alpha.5.7 Windows 运行 `46574887332`。截图专项 34 项及三档 DPI 原生工程上下文各 172 项通过。使用单显示器验证前台窗口、单屏、整桌面、选区、标注、剪贴板、证据哈希、项目隔离与测试执行／事件关联。OCR、自动嵌图和多显示器实测待后续。 [使用与验收](V5-ALPHA5-SCREEN-EVIDENCE.md) |
| 故障案例搜索、人工复核和报告草稿 | VERIFIED | alpha.5.8 Windows 运行 `46600890914` 通过案例专项 39 项，三档 DPI 原生工程上下文各 185 项。覆盖项目隔离、事件与证据反查、人工复核、修订失效、报告出处及台账恢复。现有 Agent 可本机只读查询。 [操作、接口与验收](V5-ALPHA5-FAULT-CASES.md) |
| 工程日报和周报 | VERIFIED | alpha.5.9 在 Windows 运行 `46608147617` 通过工作报告专项 30 项，三档 DPI 原生工程上下文各 197 项。覆盖日期边界、实际任务和验证来源、切换工程后的草稿清理、Word 内容一致性及损坏回退。 [数据口径、操作与验收](V5-ALPHA5-WORK-REPORTS.md) |

[仪表操作与验收](V5-ALPHA5-INSTRUMENTS.md)

## V5.0-alpha.6 自动化增量

| 功能 | 状态 | 验收范围 |
| --- | --- | --- |
| 项目日报与周报计划 | VERIFIED | Windows 运行 `46658615760` 通过专项 28 项、旧工作流回归 23 项及三档 DPI 原生工程上下文各 204 项。覆盖本机实际定时器、按项目授权、补跑一次、同名保护、取消、去重和停用恢复。 [操作与验收](V5-ALPHA6-REPORT-SCHEDULES.md) |
| 项目工作流及执行回执 | VERIFIED | 按项目和目录绑定、检索和预演、本机新建文件及回执持久化。 [操作与验收](V5-ALPHA6-PROJECT-WORKFLOWS.md) |
| 项目文件变化触发 | VERIFIED | Windows 专项 18 项，原生界面验证显式启停、匹配文件只读预演回执和项目隔离。 [操作与验收](V5-ALPHA6-FILE-TRIGGERS.md) |
| AI 输入区与驾驶舱布局 | VERIFIED | 96、120、144 DPI 验证多行输入、真实键盘发送、回复边界、空任务紧凑显示、事件全文阅读和项目切换。 [界面日志与截图](https://github.com/zong-technology/DeskBox/actions/runs/47004815346/artifacts/15672152265) |

## V5.0-alpha.4 制药验证与工程追溯

| 功能 | 状态 | 交付与验收范围 |
| --- | --- | --- |
| 计划、阶段、验证文档与交付资料 | IMPLEMENTED | 独立验证计划和记录，保留原有阶段计划进度。实际统计由业务数据产生。 |
| URS、FS、DS、需求版本与导入 | VERIFIED | Windows 业务验收覆盖手工需求、修订、来源、CSV/XLSX 字段映射、DOCX 候选提取及人工确认。 |
| RTM 与统一 Tag | VERIFIED | Windows 业务验收覆盖稳定 ID、双向追溯、关联诊断、统计和 XLSX。RTM 按当前修订显示执行，汇总各次执行的偏差。 |
| 测试方案、用例、人工执行及复验 | VERIFIED | Windows 验收覆盖版本锁定和执行历史，状态与审核分别记录。 |
| 证据、偏差与人工审核 | VERIFIED | Windows 验收覆盖证据归档、哈希、衍生件、复验及审批。单证据原始字节修复另有 Linux 专项结果。 |
| 风险评估 | PARTIAL | 项目风险规则说明、控制、剩余风险及审核具备实际台账。可配置自动评分和风险流程扩展待后续。 |
| CAPA、Punch List 与合规辅助 | PARTIAL | 按项目记录、关系和审核。工作流集成及需正式验证的受监管能力留待后续。 |
| 变更影响与验证基线 | VERIFIED | 业务套件覆盖候选影响、稳定 ID、证据引用和版本冻结。WinForms 双文件入口使用默认映射。 |
| 验证报告与模板 | VERIFIED | Windows 业务验收产生 XLSX、DOCX 及 DOCX 企业模板草稿，独立解析库可重新打开。 |
| 受控 AI 验证助手 | VERIFIED | 回环协议核对当前项目只读查询和审核拒绝。商业外部模型验收单独记录。 |
| 持证 TIA 与授权 DeltaV 样本 | BLOCKED | 维持 alpha.3 对授权工程样本和外部环境的验收边界。 |

[验证指南](V5-ALPHA4-GUIDE.md) · [指标](V5-VALIDATION-METRICS.md) · [验收](V5-ALPHA4-VERIFICATION.md) · [交接](UI-HANDOFF/PRODUCT-OVERVIEW.md)

## V5.0-alpha.3 功能增量

| 功能 | 状态 | 交付与验收范围 |
| --- | --- | --- |
| alpha.2 证据及交接核对 | VERIFIED | 受测源码 `3047cb7`、文档 `9a6e77a`、14 份交接、试验范围和双文件 SHA-256 已核对。 |
| Agent 资料比较与 Tag 查询 | VERIFIED | 真实回环模型协议选择工程工具。结果包括真实差异、文件哈希、行号与稳定 Tag ID。外部商业模型的实际效果待授权测试。 |
| Agent 与第三方 MCP 联动 | VERIFIED | 默认停用，项目级授权、只读封闭能力、参数 Schema、逐次人工确认、实时协商、跨项目、撤销和断流已测试。模型介导的调用限于本机模型和回环 HTTP 工具。 |
| PLC 离线工程资料 | VERIFIED | 复用 SCL、XML、AML、CSV 分析和 TIA 工作台。增加来源定位、统一 Tag、字段差异和离线诊断回执查阅。 |
| TIA Openness 实机 | BLOCKED | 现有实例、版本、工程和 PLC 对象只读路径继续保留。真实连接、授权项目及 Siemens 实际编译待持证隔离环境。 |
| DeltaV FHX | PARTIAL | 结构、字段、未知对象和两版差异有真实文件与离线语法夹具测试。品牌版本和生产项目导出样本待验收。 |
| 统一工程 Tag | VERIFIED | 项目与系统隔离导入、字段映射、冲突、合并、手工管理、分页、版本、双格式导出和恢复。支持 PLC、FHX 与 IO List 汇入同一实体。 |
| 制药验证、仪表与事件关联 | PARTIAL | Tag 提供稳定实体关联接口。验证需求、用例、证据正式业务及仪表统一管理安排后续版本。 |
| 第三方 MCP OAuth | MISSING | 现有手动 HTTP Bearer 与 stdio 保持。OAuth、远程 Agent 服务与更宽的 Schema 方言待后续兼容验证。 |

[alpha.3 指南](V5-ALPHA3-GUIDE.md) · [FHX 矩阵](V5-DELTA-V-FHX-COMPATIBILITY.md) · [版本证据](V5-BUILD-PROVENANCE.md)

## V5.0-alpha.2 功能优先增量

| 功能 | 状态 | 已实现与验收边界 |
| --- | --- | --- |
| 桌面 Agent Runtime 与六层架构 | VERIFIED | 真模型协议、分步执行、真实工程计算、有限重试、项目／环境隔离、读写回执与崩溃恢复路径均有直接服务测试。保留 WinForms 及旧业务入口。 |
| 多模型协议及能力探测 | VERIFIED | 实测本地 Chat Completions 和 Responses 的 SSE，记录有据的文本增量、终止帧和供应商上报的 Tokens。实际商业供应商、价格及高级模型原生 function calling 留待专项。 |
| 本地确定性降级 | VERIFIED | 当前项目索引搜索、无可访问根时的拒绝、用量程确定性计算已有验收。明确本地命令支持在已配置模型时绕过模型。 |
| 通用 MCP 注册与协议 | VERIFIED | 项目注册、HTTP＋SSE、独立 stdio、JSON-RPC、分页、结构化参数/响应、权限、诊断和取消有实际传输证据。可同时保留内置 TIA MCP。 |
| 第三方 MCP 凭据、配置交换 | PARTIAL | 临时 Bearer 可用于 HTTP。OAuth、旧 SSE 传输和配置交换待评估。当前数据目录参与应用备份。 |
| 桌面模型调用第三方 MCP | MISSING | 本期第三方工具提供逐工具授权和单次人工执行。桌面 Agent 使用已有受控工具注册表。 |
| TIA 项目结构、DeltaV、统一 Tag | PARTIAL | 沿用 alpha.1 已验收的工程范围和离线导出读取。持证 V20 工程实机及 DeltaV FHX 兼容、统一 Tag 待 alpha.3。 |
| 验证追踪矩阵、证据与审核 | MISSING | alpha.4 按用户确定的需求、用例、证据和偏差模型推进。 |
| UI 设计交接 | IMPLEMENTED | 维护 14 份表现层交接文档和接口，先交付普通功能入口。最终视觉、布局和交互统一后置。 |

[alpha.2 服务、数据与操作](V5-ALPHA2-GUIDE.md) · [验收证据](V5-ALPHA2-VERIFICATION.md) · [设计交接](UI-HANDOFF/PRODUCT-OVERVIEW.md)

## V5.0-alpha.1 第一阶段增量

| 模块 | 状态 | 当期范围 |
| --- | --- | --- |
| 工程上下文、项目切换、任务与事件隔离 | VERIFIED | 读写范围、重名任务和嵌套目录、保存失败、重新加载均有验收。Tag 与资产数据关系仍待实现。 |
| 工程驾驶舱 | IMPLEMENTED | 当前工程、近 7 日到期任务、未关闭事件、变更文件、近期动作和服务状态已接入真实数据。RTM 覆盖率待实施。 |
| 工作台导航、工具抽屉和工作模式 | VERIFIED | 主模块键盘激活、项目选择器和顶栏布局有运行与截图证据。四种模式的入口已实现，模式切换的多屏布局和项目级停靠恢复待验收。 |
| AI 项目会话与文件访问 | VERIFIED | 验证开发版存储、项目切换、活跃请求取消、迟到流隔离、本地检索和旧版回滚历史范围。外部供应商费用和完整 Agent 任务中心为 PARTIAL。 |
| 本机 TIA MCP 管理 | VERIFIED | 实际 stdio 进程启动、协议、工具发现、策略、耗时和响应回执有测试。第三方 MCP 注册、配置交换与通用工具权限仍为 MISSING。 |
| PLC Studio | PARTIAL | 增加项目资料边界、独立草稿与作业。离线导出和工作台有证据，授权 V20 工程仍为 BLOCKED。 |
| DCS Studio | PARTIAL | 支持从项目内文件源读取 FHX 等文本预览。版本兼容性、对象解析与差异仍为 MISSING。 |
| 验证中心 | PARTIAL | 项目阶段、加权进度、资料入口和已有模板接入。证据库、追溯、偏差与签核仍为 MISSING。 |

[操作、技术架构、数据兼容和回退](V5-P0-GUIDE.md) · [综合验收](V5-P0-VERIFICATION.md)

## 历史基线 1930b40

| 模块 / 页面 | 基线 | 实际入口、服务与验收缺口 |
| --- | --- | --- |
| 驾驶舱、快捷启动、状态 | PARTIAL | `ReferenceOperationsDesk`、`ReferenceMissionHome` 和经典 `EngineerHomeView`，项目与验证进度有源，任务、近期文件、通知与工作记录未统一范围。 |
| 智能桌面 | IMPLEMENTED | `MainForm`、`IconBoard`、`FolderSession`、`DesktopWatcher`。已有真实路径、返回/前进/上级、分类、排序、显示隐藏项、预览与操作菜单。 |
| 桌面文件操作 | IMPLEMENTED | `ShellFileOperationService`、`ShellThumbnailService`、`FileOps`。双击、拖拽、剪切/复制/粘贴、重命名、回收站、部分撤销、Shell 缩略图。多屏、文件属性与异常退出恢复待专项验收。 |
| 多屏项目桌面恢复 | MISSING | 既有布局开关和文件夹历史，缺按项目的启动应用、文档、停靠布局和多屏恢复。 |
| 项目中心 | IMPLEMENTED | `WorkspaceStore`、`ReferencePortfolio`、`ReferenceProjectStudio`。经典入口共用项目中心。新建、筛选、置顶、归档与恢复、选中、进度、项目目录、备注与日期。 |
| 跨模块项目隔离 | BROKEN | 全局选中项目已落盘。任务历史名称、搜索路径、AI 会话、TIA 状态和事件过滤各自维护。 |
| 任务、详情、月历、截止提醒 | IMPLEMENTED | `TasksView`、`TaskMonthCalendar`、`NotificationStore`。详情、提醒、列表与月历有后端，项目一致性待整改。 |
| 里程碑、风险、交付清单、日报周报 | PARTIAL | 项目状态、风险等级、备注、任务与工作记录可读取。缺完整甘特、里程碑和交付结构，以及可追溯工作报告草稿。 |
| PLC Studio 离线资料 | IMPLEMENTED | `TiaEngineerView`、`PlcEngineering`、`SclEditing`、`AmlTopology`。支持 AML/XML/SCL/CSV、对象树、IO、静态检查、编辑与差异。 |
| PLC Studio SCL 规划和任务 | IMPLEMENTED | `TiaPlanning`、`TiaProgramming`。复用模型，区分计划、草稿和回执。需实际服务商、数据权限和项目隔离回归。 |
| PLC Studio V20 工程发现、只读附加 | BLOCKED | `TiaOpenness`、`TiaEnvironmentInspector`、`TiaMcp`，历史回归只证实接口夹具和私有进程往返。实际工程、CPU、变量与诊断需要持证 Windows。 |
| PLC Studio 副本编译、单块新增、签批 | BLOCKED | 存在离线副本/指纹/审批/回读路径。真实项目编译、回读、断线恢复待授权验证。 |
| 生产 PLC 控制 | MISSING | 没有 PLC 下载、RUN/STOP、强制变量或生产写入工具。 |
| DeltaV、SCADA、WinCC、Kepware 启动 | IMPLEMENTED | 驾驶舱与工程工具保存用户选定的本机软件路径。 |
| DeltaV Studio FHX / Alarm / Batch | MISSING | 无实际 FHX 台账、语法解析、跨版本兼容或批次分析。 |
| 通用 Tag 数据中心 | MISSING | 已有 TIA 变量/IO 资料解析，缺共享 Tag ID、来源追踪、跨模块关系及 Excel 导入导出。 |
| 验证阶段与模板 | IMPLEMENTED | `ValidationProgress`、`ValidationFlowControl`、`ProjectProgressForm`、`ValidationTemplates`。阶段权重、日期、进度和生成模板有真实实现。 |
| 验证追踪矩阵、原始证据与偏差 | MISSING | 现有进度不能推出需求覆盖率或通过率。缺正式实体关系、证据哈希与版本、偏差和授权审核。 |
| 合规辅助与日志 | PARTIAL | CSV 验证模板、应用运行日志、工程作业记录。缺完整 ALCOA+、Part 11、Annex 11 检查工作区及授权审核。 |
| 现场事件 | IMPLEMENTED | `IncidentsView`、`SyncStore`。附件、项目、调查、等级、版本、状态与同步，待按项目隔离。 |
| 仪表资产、校准、再利用案例 | PARTIAL | 现场事件含设备、原因和处理措施，缺单独资产台账、校准证书到期与可维护案例索引。 |
| 现场计算及通信辅助 | IMPLEMENTED | `EngineeringTools`、`EngineeringToolkitView`、`EngineeringSignalWorkspace`、计算器。包含信号换算、Pt100、S7、Modbus、用户主动 Ping/TCP 等。 |
| GSD/GSDML、OPC UA 信息与诊断库 | PARTIAL | 有启动、网络及协议工具，缺正式元数据管理、质量码资料库及授权导出诊断归档。 |
| PI 历史数据与 UFL | MISSING | 通用 CSV 和文本预览存在，缺 PI 质量和趋势分析、批读、DAT/UFL 检查。 |
| AI 文本、语音和模型设置 | IMPLEMENTED | `AiClient`、`ProviderStore`、`ChatService`、`ChatView`、`HolographicCallView`。多供应商、模型、流式、停止、连接探测、普通/离线环境。实际供应商本轮需分开验收。 |
| AI 应用及文档工具 | IMPLEMENTED | `ToolRegistry`、`ApplicationTools`、`DocumentSkills`。真实任务/项目/事件、文件/文档分析、路径授权、人工确认。历史客户端使用模拟端点做协议回归。 |
| AI 项目会话、工具范围与外发策略 | BROKEN | 历史按环境隔离，缺项目边界。历史内容及应用工具读数可能送到无项目级授权的模型。 |
| 通用 Agent Runtime | PARTIAL | 已有请求执行器与会话持久化，缺贯穿全部入口的项目级执行记录和费用，以及本地降级的一致入口。 |
| MCP TIA 本地能力 | IMPLEMENTED | 一作业一工具动态发现。已有真实进程审核和响应，非通用注册、导入导出和能力管理。 |
| MCP 通用管理中心 | MISSING | 可管理第三方服务器、逐工具权限和连接诊断的 UI 和持久化配置尚缺。 |
| 工程知识库、文件中心 | PARTIAL | `FileIndex`、`SearchView`、`IndexedFolderTree`、`PreviewService`、`FileLibrary`。索引元数据、收藏、过滤、预览可用，全文、项目治理、引用与页码整合尚不完整。 |
| 文档正文、OCR、预览 | PARTIAL | Python 文档 worker、系统 OCR、Office/文本格式路由存在。依赖安装需实测，且无可追溯证据库。 |
| 工程截图与证据助手 | MISSING | 现场事件可挂附件，缺全局截图入口、证据原图、标注副本、哈希与验证关联。 |
| 自动化中心 | PARTIAL | `WorkflowEngine`、`WorkflowRunner`、`ReferenceWorkflowStudio`、`WorkflowGraphControl`，已有模板、节点、预演、运行与历史。任意连线、事件触发、版本能力及现场需求仍缺。 |
| 移动协同本地服务 | IMPLEMENTED | `LocalSyncCoordinator`、TLS、设备信任、离线队列、冲突、附件；可选 CloudSyncAgent/Worker。Windows 与真机端到端须单测。 |
| iOS | BLOCKED | `mobile/DeskBoxMobile` 含项目、任务、现场事件、附件、云同步及语音。当前 Linux 无 Xcode、签名或真机环境。 |
| 天气、时钟、监控、剪贴板、存储 | IMPLEMENTED | `WeatherView`、`WidgetsPanel`、`MonitorView`、`ClipboardView`、`DiskView`。保留后台服务及入口。 |
| 历史、收藏、通知 | IMPLEMENTED | `RecordsView`、`HistoryView`、`FavoritesView`、`NotificationsView`，保留现有数据文件与操作。 |
| 设置、权限、备份、安装与回滚 | IMPLEMENTED | `SettingsCenterView`、`AiEnvironment`、`DataBackupService`、Inno Setup、既有 Windows CI。自动更新、数据故障细分与完整健康中心待补。 |
| 四种工作模式与布局持久化 | PARTIAL | 已有主导航、经典模式、TIA 折叠和部分联动，缺统一工作模式、停靠存档和多屏。 |
| NOVA 语音样片与回归夹具 | MOCK | 仓库保存测试模型、Siemens 反射夹具和独立样片。它们用于受控回归或原型，实际桌面统计不依赖这些数据。 |
