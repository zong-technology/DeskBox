# 表现层边界核查

核查对象为 `codex/deskbox-v5-recovery` 的 `46cbbdc08f4d171d487b3ffcb7e511c58ab9e2bf`。R3.1 的 Windows 受测源码是 `9eeec2c7d67cdfe9ae7d890c4fe149625ba8e04b`。以下为源代码核查，Windows 实测范围见对应版本验收。[架构](../ARCHITECTURE.md) · [R3.1 证据](../RECOVERY-ACCEPTANCE.md#recovery-r31)

## 可直接复用的边界

目标依赖方向为表现层 → 应用服务/命令/DTO/事件 → 领域服务 → 通过基础设施完成集成和持久化。权限、项目范围和事务应在服务侧再校验。替换外壳时保留 Agent、MCP、PLC 离线分析、DeltaV FHX、Tag、制药验证、知识检索、文件与项目管理、存储、权限、备份恢复及移动同步。每个核心用例应能在无窗体测试中运行，原生输入、设备、窗口与系统授权另行验证。

- AgentRuntime 接受请求、取消和审批回调。AgentTask/AgentStep 与 AgentTaskStore 提供项目、环境和执行记录。McpGateway 在调用入口核验批准及权限。新的 AI 外壳可以订阅同一任务并复查回执。[运行时](../../src/Application/AgentRuntime.cs) · [网关](../../src/Application/McpGateway.cs) · [专项](../../tools/v5-runtime-accept.cs)
- EngineeringDocuments、FhxParser、TagCenter 和 ValidationService 已有独立的数据对象及读写入口。新 UI 应传稳定项目 ID、来源哈希、修订和取消令牌，复用项目文件、版本及恢复规则。[工程文档](../../src/Application/EngineeringDocuments.cs) · [FHX 解析](../../src/Integration/FhxParser.cs) · [Tag 服务](../../src/Application/TagCenter.cs) · [验证服务](../../src/Application/ValidationService.cs)
- WorkspaceStore、ProjectContext、SyncStore 与备份服务管理现有数据。项目范围还包括目录、嵌套项目与外部模型授权。仅比较显示名称或缓存文件路径不足以验证权限。[工程范围](../../src/Engineering/ProjectContext.cs) · [备份恢复](../../src/Core/DataBackupService.cs) · [移动存储](../../src/Sync/SyncStore.cs)

## 已定位的耦合与技术障碍

| 位置与现状（上述基线） | UI 替换时的影响 | 收敛方式与验证 |
| --- | --- | --- |
| MainForm.ApplyProjectContext 取消活动、刷新多个视图、销毁并重建 PLC 页，ReferenceWorkspace 另有缓存。TiaEngineerView.RestoreRequirement 的未提交文本仅以 AI 环境为键存在视图实例。 | 换项目、权限变化和重建窗口会丢编辑内容。若复用旧控件又可能带回原工程绑定。 | 把文本按项目与环境交给独立生命周期管理，新视图重新校验绑定、后台任务与授权。同名项目 A→B→A、清空输入、两 AI 环境和历史显式保存分别回归。[主窗](../../src/UI/MainForm.cs) · [参考外壳](../../src/UI/ReferenceWorkspace.cs) · [PLC 窗体](../../src/UI/Views/TiaEngineerView.cs) |
| MainForm.ShowCommandPalette/BuildDynamicCommands 同时枚举和过滤业务对象，并将跳转动作写在窗体的 Execute 回调中。 | 分屏、历史恢复或独立窗口难以复用同一对象定位，命令打开时项目可能已变化。 | 按实际增量提取对象标识与应用命令，执行时再核验范围，保留现有热键和人工路径。[命令构建](../../src/UI/MainForm.cs) |
| ReferenceWorkspace.BuildDcsStudio 包含文件预览与 ReadDcsText，结构化 FHX 读取在 EngineeringDocuments 中支持编码选项。 | 两套解码路径对同一合法导出可能给出不同结果，后台返回还需绑定当前项目。 | 在改动该流程时复用同一来源/解码逻辑，保留原文位置，对照 UTF-8、带 BOM、GB18030 与 1252 样本。[基线 DCS 页](https://github.com/zong-technology/DeskBox/blob/46cbbdc08f4d171d487b3ffcb7e511c58ab9e2bf/src/UI/ReferenceEngineering.cs) · [结构化入口](../../src/Application/EngineeringDocuments.cs) · [DBX-T07](../RECOVERY-AUDIT.md) |
| TiaEngineerView 的编程流程联结人工确认、控件选中项、上下文捕获和后台操作。任务与工程集成本身已有独立类型。 | 如把生成、批准、绑定与控件一起复制，可能产生两套执行路径。 | 先冻结请求、真实目标与审批返回，再复用现有工程适配器，替换 UI 时用同一组隔离资料验证取消、拒绝和源版本变化。[编程流程](../../src/UI/Views/TiaEngineerView.Programming.cs) · [工程任务](../../src/Engineering/Tia/TiaProgramming.cs) |
| Palette/DesignTokens 与窗体内指定的字体、宽度和颜色并存，桌面接管依赖 Win32，截图服务使用 System.Drawing 位图。 | 不同外壳的焦点、DPI、窗口句柄、坐标及资源生命周期不可直接照搬。 | 原型验证托盘、热键、Explorer 恢复、截图物理像素、混合 DPI、多窗口关闭与释放，批量迁移前取得实机对照。[令牌](../../src/UI/DesignTokens.cs) · [桌面适配器](../../src/Native/DesktopIconTakeover.cs) · [截图服务](../../src/Application/ScreenEvidenceService.cs) |
| Agent 的运行状态和步骤比最终核心的 12 种呈现状态粗，外部工具发送后取消可能得不到终态。 | 根据聊天文本或计时播放全息步骤会误报成功或在线。 | 冻结带运行/步骤/项目标识的事实，未知保持未知，部分成功或中断可回查。[AI 状态](AI-INTERACTION.md) · [现有事件](../UI-HANDOFF/EVENTS.md) |

Alpha 按业务功能逐处收敛，先给已知缺陷补复现与回归。Beta.1 用只读用例比较候选表现层。Windows 10/11、持证 TIA V20、真实获授权 FHX、iPhone 及跨屏环境各自记录证据。[技术债](../V5-TECHNICAL-DEBT.md) · [选型计划](TECH-STACK-EVALUATION.md)

后续提交 `1eee70b` 已处理表中 DBX-T02 的需求文本。会话服务独立于窗体，切项目仍重建 PLC 工作台并丢弃旧绑定。其余行保留对应基线的核查结论。[基线窗体](https://github.com/zong-technology/DeskBox/blob/46cbbdc08f4d171d487b3ffcb7e511c58ab9e2bf/src/UI/Views/TiaEngineerView.cs#L706-L730) · [新服务](../../src/Application/TiaRequirementDrafts.cs)

DBX-T07 后续将 DCS 原文读取移至 `EngineeringDocuments.PreviewText`。项目范围、解码、源行范围和截断结果可在无窗体测试中验证。窗体负责发起可取消的读取，并在显示结果前核对当前项目。Beta 更换外壳时可直接复用。[服务契约](../UI-HANDOFF/SERVICE-CONTRACTS.md) · [当前 DCS 页面](../../src/UI/ReferenceDcsStudio.cs) · [读取回归](../../tools/v5-engineering-data-accept.cs)

DBX-T01 的旧档案查找、项目匹配、指纹复核与人工归属放在 [TiaLegacyRecords](../../src/Application/TiaLegacyRecords.cs)。交接时保留全局需求没有可推断项目 ID 的规则。新界面只能提交当前范围签发的候选记录，不得从路径直接恢复作业。

DBX-T05 将旧路线统一到现场工程目录。离线计算仍复用 [EngineeringTools](../../src/Engineering/EngineeringTools.cs)。分类选择、按项目暂存输入、验证预览编辑与布局仍由 WinForms 管理，关闭桌面后临时值失效。Beta 迁移时要让新的工作区模型接管未提交输入，明确选中分类、字段标识、内容修改状态与项目 ID，避免依赖控件创建顺序。

[PLC 工作区标签](../../src/UI/Views/TiaWorkbenchChrome.cs)使用原生多行标签和自绘标题。Windows 在按钮样式下区分焦点与选中页。迁移时要同步键盘、辅助功能、可见正文和当前工程对象。用[安装版本操作](../../tools/DeskBoxInstallCapture.cs)核对页面切换及后续操作，单独设置控件的索引无法覆盖这条路径。

DBX-A02 的后续工作将[运行阶段判定](../../src/Application/AgentRunStatus.cs)从窗口文字中独立出来。[ChatService](../../src/Ai/ChatService.cs)校验历史读取范围和取消目标。执行记录与会话共用[状态文字和步骤格式](../../src/UI/AgentTaskText.cs)。[网关](../../src/Application/McpGateway.cs)的远端结果不确定性可以随步骤落盘。窗口仍负责跨线程刷新、焦点和可用空间。更换 UI 时按[已有信号](AI-INTERACTION.md)复用服务，补齐真实语音及规划事件后再呈现对应状态。

[跨系统 Tag 核对](../UI-HANDOFF/USER-FLOWS.md#跨系统-tag-核对)复用 [TagCenter](../../src/Application/TagSystemComparison.cs) 的快照配对与判定。核验文件走 `EngineeringDocuments.SourceLocation`，执行本地核对命令走 AgentRuntime。三者不依赖窗体控件。现有 [EngineeringDataForm](../../src/UI/EngineeringTagComparison.cs) 仍负责选择、翻页、来源视图和模态窗口交接，主窗体持有经典与当前工作区的 AI 视图。Beta 迁移时用宿主导航接口传递项目、系统、位号和快照，保留转入前预检、创建会话前复检、执行时快照检查和草稿隔离。不能通过换窗体直接把对象发送到模型。

[命令窗口定位位号](../UI-HANDOFF/USER-FLOWS.md#全局命令定位位号)的排序、项目隔离与版本复查由 [TagCenter.SearchNames / Locate](../../src/Application/TagCenter.cs) 完成。窗体只组合结果、管理输入和跳转。旧的功能、文件、任务等命令仍通过 MainForm 路由。Beta.1 应复验搜索中改词、窗口关闭、工程切换和对象被更新这四种情形，避免延迟结果跳错对象。

[DBX-D04 桌面恢复](../RECOVERY-ACCEPTANCE.md#alpha-dbx-d04-桌面恢复)将替换视图的等待条件拆入独立、可测试的 `ExplorerViewReadiness`。图标窗口身份、进程生命周期和归还仍依赖 Windows 原生服务。后续重构应分别读取用户选择与实际持有状态，保留异常退出后的恢复能力。

[证据列表](../RECOVERY-ACCEPTANCE.md#alpha-现场证据核对)的字体测量与断行留在 WinForms 表现层。`Evidence.FileName` 和 `Evidence.Sha256` 保留归档原值。新表现层必须在选中对象切换完成后读取对应 ID，重新测量列宽时保留选择。业务校验仍交给证据服务执行，显示归档值不能代表文件当前校验通过。

## 现场事件影像的边界

归档规则、原件复核和事件版本检查在 [ValidationService](../../src/Application/IncidentMedia.cs)。WinForms 负责选择文件、切换页签、显示状态和释放预览。照片使用 System.Drawing，视频依赖 [Windows Media Foundation](../../src/Native/LocalVideoPlayer.cs) 与窗口句柄。更换表现层时可替换查看器，保留项目访问与原件校验。

目前文字提交后再归档附件的流程由 [IncidentEditorForm](../../src/UI/IncidentEditorForm.cs) 协调。两次提交跨越同步存储和验证证据库。Beta.1 冻结接口时需保留实际事件版本与附件结果，明确部分成功、取消和重试。不得把本机原件隐式加入移动同步。 [数据模型](../UI-HANDOFF/DATA-MODELS.md#现场事件照片与视频)

iPhone 将系统选择器、查看器和文件导出放在 [IncidentMediaPanel](../../mobile/DeskBoxMobile/DeskBoxMobile/IncidentMediaPanel.swift)。[IncidentEditingSession](../../mobile/DeskBoxMobile/DeskBoxMobile/IncidentEditingSession.swift) 核对离线事件版本和编辑状态，[IncidentMediaLibrary](../../mobile/DeskBoxMobile/DeskBoxMobile/IncidentMediaLibrary.swift) 负责文件和批次。相册 URL 由系统临时授权，导入时必须在有效期内完成暂存。锁屏、磁盘空间不足和撤销系统授权需要真机复测。跨端若增加文件传输，须单独处理用户授权、限额、内容校验、断点续传和两个项目的同名记录。
