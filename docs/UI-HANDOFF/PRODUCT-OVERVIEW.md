# DeskBox 产品交接

DeskBox 面向制药设备自动化、PLC、DCS、现场调试与验证工程师。顶部项目选择器决定本轮会话、文件检索、工程作业与事件的范围。未绑定工程是独立范围，保留旧数据和全局工具。

alpha.2 版交接包含桌面文字 Agent、第三方 MCP、本机 TIA MCP 与现有工程导航。第三方 MCP 供操作者按项目注册、发现和人工执行只读工具。Agent 使用 DeskBox 已注册的工具和现有工程权限。项目的外部 AI 权限与 MCP 服务授权分别配置。

现有 WinForms 保留。表现层整改复用业务入口、权限、状态和稳定标识。从 Recovery R0 开始同步复核界面和实际操作，按 R1–R4 的计划分模块实施，以用户确认的高保真方向为准。 [一级页面布局约束](../RECOVERY-ROADMAP.md#页面方案的任务与布局约束) · [Windows 证据](../RECOVERY-ACCEPTANCE.md)

[功能清单](FEATURE-INVENTORY.md) · [导航](NAVIGATION-MAP.md) · [验收](ACCEPTANCE-CRITERIA.md)

可从[跨系统位号核对](USER-FLOWS.md#跨系统-tag-核对)复验两种工作模式的共用业务。核对页按同一份台账比较，选定来源后再检查文件，发送草稿后才由本机工具重读。设计目标与现有 Alpha 能力分开验收。

## V5.0 最终交接入口

DeskBox V5.0 的最终定位为 Immersive AI Engineering OS（沉浸式 AI 工程操作系统）。模式 A 和 B 分别服务高密度工程工作与多步 AI 执行，共享项目、权限、运行、资料与数据。既有代码和验收在本目录按版本维护。双模式目标、24 页设计及原图状态集中归档。Recovery 历史 A/B 预览保留版本身份。Beta.1 冻结后逐项补齐交接包。[设计索引](../UI-DESIGN-V5/DESIGN-VISION.md) · [页面目标](../UI-DESIGN-V5/PAGE-INVENTORY.md) · [交接清单](../UI-DESIGN-V5/AGENT-HANDOFF.md)

2026-12-12 已核对产品负责人给出的两图。图一以浅银色工程标签区和右侧 NOVA 为识别点，图二以全息核心、任务链及两侧 PLC/DCS 资料为识别点。内嵌预览已核对，原始 PNG 仍待补充。交接时分别检查布局、真实运行回执和 Windows 证据。[逐区对照](../UI-DESIGN-V5/VISUAL-BASELINE.md) · [原件登记](../UI-DESIGN-V5/references/README.md) · [收窄顺序](../UI-DESIGN-V5/ADAPTIVE-WORKSPACE.md) · [防遮挡复测](../UI-DESIGN-V5/UI-ACCEPTANCE-CRITERIA.md)

## Recovery R1 交接

使用已授权的项目工具和持久化回执，保持任务状态、附件来源、项目切换和人工路径一致。全局搜索在紧凑窗口保留按钮与 `Ctrl+Shift+F`。桌面内打开文件及启动工程软件，均可核对实际系统动作。两套高保真方向覆盖十二页和关键紧凑窗口，可单独评审后连接现有服务。 [当前功能](../RECOVERY-R1-CONFORMANCE.md) · [原生与设计证据](../RECOVERY-R1-UI-REVIEW.md) · [源文件与 PDF](../../design/recovery-r1/README.md)

## 5.0.0-alpha.3

项目中心、PLC Studio 和 DCS Studio 共用工程文件服务和统一 Tag 台账。资料、来源、差异、审核前导入和版本恢复使用相同的工程范围。已许可的本机 MCP 只读工具可以由桌面 Agent 申请，随后由操作者单次授权。

[工程数据使用](../V5-ALPHA3-GUIDE.md) · [版本证据](../V5-BUILD-PROVENANCE.md)

## alpha.4 验证工作台

以当前项目的需求、设计依据、风险、测试、证据、偏差和交付资料形成验证记录链。工作台通过稳定标识衔接统一 Tag，通过文件 SHA-256 和原文位置衔接离线工程资料。现有阶段进度继续用于计划跟踪。

人工作出实际测试和审核决定。报告及变更影响都是工程准备材料，用于复核、交付及历史回查。

[验证工作指南](../V5-ALPHA4-GUIDE.md) · [统计定义](../V5-VALIDATION-METRICS.md)

## alpha.5.7 工程截图

工程师在任意当前窗口发起截图，选择项目内的测试执行或现场事件，将来源可追溯的原图和标注副本保存到验证证据库。事件页可反查，执行报告沿用证据记录引用。 [截图指南](../V5-ALPHA5-SCREEN-EVIDENCE.md) · [交接接口](SERVICE-CONTRACTS.md)

## Alpha 现场事件照片与视频

工程师从当前工程选择照片和视频，在现场事件内核对、保存及追溯原件。文字按既有配置同步，原件保存在当前工程的本机证据库。按事件 ID 反查影像，不以项目显示名或列表位置关联。[操作与范围](../V5-INCIDENT-MEDIA.md) · [页面与控件](PAGE-INVENTORY.md#现场事件照片与视频) · [状态和错误](ERROR-STATES.md#现场事件影像)

iPhone 从相册或「文件」选择，同一事件在手机和桌面各自保留本机原件。跨设备交接由用户主动导出并在目标项目中核对。当前同步协议不携带媒体字节。[手机操作](../V5-INCIDENT-MEDIA.md#在-iphone-添加和导出)
