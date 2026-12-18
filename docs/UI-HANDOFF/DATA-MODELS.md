# 业务数据模型

| 数据 | 关键字段 | 关联与持久化 |
| --- | --- | --- |
| ProjectContext | Id、Name、工程路径、工程版本、当前任务、外部模型权限 | `WorkspaceStore` 生成快照。子项目和重解析路径受项目边界校验。 |
| ChatSession | Id、ProjectId、ProviderId、Model、Messages | 复用 alpha.1 会话文件，项目会话与全局历史、网络与本地分别保存。 |
| ChatMessage · 工具 | AgentTaskId、ToolName、ToolResult、Content | 新记录由调用结果填写 ToolResult，取值 `succeeded`、`failed`、`cancelled` 或 `mcp_unknown`。旧记录缺少已知结果值时保留正文并标为历史记录。正文中的图标和模型回复不决定调用状态。 |
| AgentTask | Version、Id、ProjectId、SessionId、Environment、ProviderId、Model、Mode、State、ErrorKind、起止时间、Steps | `agent-tasks/<环境>/<项目目录键>/<任务 ID>.json`。目录键为项目 ID 哈希或 unbound。每个记录原子替换并保留 .bak。 |
| AgentStep | Kind、Name、State、ErrorKind、起始时间、ElapsedMs、HttpStatus、Attempts、OutputCharacters、InputTokens、OutputTokens、TerminalFrame、StreamedText、ReceiptId、McpOutcomeUnknown | 步骤隶属 AgentTask。Tokens 来自模型响应，未知为 null。可选的 McpOutcomeUnknown 记录网关是否尝试发送后未能确认结果。旧记录与非 MCP 步骤可缺省，保持 v1 JSON 路径和版本。 |
| ModelProbe | Model、Protocol、Ok、StreamedText、TerminalFrame、状态码、耗时、错误类型、Tokens | 设置界面即时结果。既有服务商持久化连接状态。 |
| McpServer / McpGrant | Id、ProjectId、Name、Transport、Address、Arguments、Enabled、TimeoutMs、Revision、Grants | `mcp-gateway/servers.json`，事务式原子替换。授权指纹包含服务名、服务版本、协商版本和工具说明／Schema／提示。 |
| McpCatalog / McpTool | ServerId、ProjectId、服务标识、协议版本、工具名、描述、两个 Schema、Annotations | 来自实时协议的内存目录。工具权限以再次发现的定义为依据。 |
| McpReceipt / McpResult | 项目、服务、操作、工具、回执 ID、状态、耗时、协议版本、HTTP/RPC 码、工具数、输出长度、是否尝试发送 | `mcp-gateway/receipts/<服务 ID>/<回执 ID>.json`。最近 250 条服务回执保留。原始结果和参数随内存返回，Bearer 在管理窗口内提供。 |

应用备份可复制新增目录和 JSON 数据。Agent 执行任务在重开后以中断状态显示，避免自动再次执行。MCP 注册从备份加载时停用服务并清空旧授权。日志仅由实际操作生成，作工程诊断和追溯用途。

[状态定义](UI-STATES.md) · [数据边界与兼容性](DESIGN-CONSTRAINTS.md)

## alpha.3 数据

| 模型 | 关键字段 |
| --- | --- |
| EngineeringSource | Type、项目相对 Document、原文件 Sha256、Version、Encoding、Bytes。 |
| EngineeringDocument / EngineeringRecord | Source、Records、Issues。对象 Key、Kind、Name、Parent、Fields、Recognized、StartLine / EndLine、原文 Location。 |
| EngineeringDiff / EngineeringDelta | 项目、两个来源和哈希、计数、诊断及单字段前后值、前后定位。 |
| EngineeringTag | TagId、ProjectId、TagName、SystemId、EquipmentId、Description、DataType、SignalType、EngineeringUnit、RangeLow/RangeHigh、Address、来源、时间和 Revision。 |
| TagSourceLink / TagRelation | 来源类型、原文、版本、哈希和编码。Relation 预留 instrument、requirement、test、incident、document 的稳定 ID。 |
| TagImportPreview / TagImportResult | 带锁定源和台账版本的候选行、冲突/错误、写入结果统计和 TagIds。 |
| TagSystemComparison / TagMatch | 两个系统共用一个 ProjectId、LedgerStamp 和 Recovered 标记。每行保留双方 EngineeringTag、判定、Changed、Missing。仅凭内存快照查看，不创建新台账或合并 TagId。 |
| McpGrant / AgentStep | 增加明确授权的 AllowAgent 与批准时实际 Schema。AgentStep.ReceiptId 关联执行时的网关回执。 |

台账 `engineering-tags/` 分项目存储，带校验和、版本、原子写入和上一版。备份只读、修复明确确认。旧会话、项目文件、TIA 和 MCP 手动配置沿用。

`TagImportPreview` 是临时预览。核对摘要按固定顺序覆盖项目、台账版本、来源、行、映射字段、原始值和诊断。提交时复制预览并从副本重新计算，拒绝外加来源与关联。校验和写入使用同一副本。该摘要不会替代来源文件的 SHA-256，也不会写入旧版台账。

## alpha.4 验证领域

| 模型 | 业务用途 |
| --- | --- |
| ValidationPlan / ValidationDocument | 项目范围、阶段、验证计划、受控文档和法规依据。 |
| ValidationRequirement / DesignReference / RiskAssessment | 需求及其来源、设计依据、风险、适用性和控制措施。 |
| TestProtocol / TestCase / TestStep | 测试方案、用例、步骤、前置条件和预期结果。 |
| TestExecution | 人工结果、执行人、执行时间、执行状态、用例修订和重测历史。 |
| Evidence | 原件或衍生件、来源、文件名、哈希、大小、归档及执行关联。 |
| Deviation / CAPARecord / PunchItem | 偏差调查、措施、复验、CAPA 和遗留问题。 |
| ReviewRecord | 审核对象及其版本、审核人员、结论、时间和意见。 |
| TraceLink | 稳定 ID 的多对多关系，带项目归属、修订和来源信息。 |
| ChangeImpact | 两版工程来源、差异、已匹配和待核对对象、候选影响。 |
| ValidationBaseline / Deliverable | 固定记录及 Tag 版本的基线、验证交付清单。 |

实体使用稳定 ID、项目归属、修订、创建时间、更新时间和来源。工作台使用当前工程的 TagId 关联工程数据。文档号和需求号供人搜索与审阅。测试执行保存用例版本及步骤快照，过往审核保留当时记录版本。

[服务接口](SERVICE-CONTRACTS.md) · [验证工作指南](../V5-ALPHA4-GUIDE.md)

### 追踪边类型

- `derives` 连接两条需求。可按项目规则用它连接 URS、FS 和 DS。
- `design` 连接需求与下游需求或设计引用。`risk` 连接需求或设计引用与风险。`verifies` 连接需求、设计或风险与测试用例。覆盖率沿这些有向边计算。
- `evidence` 连接需求、用例、执行或 Punch Item 与证据。`deviation` 连接证据、执行或用例与偏差。`retest` 和 `capa` 从偏差指向重测执行与 CAPA。
- `tag` 连接同项目的稳定 Tag ID。`document` 指向项目内验证文档。
- `impact` 连接已记录的变更影响与需求、用例、证据或风险。`task` 和 `incident` 通过专用入口关联 Punch Item 与现有模块记录。截图证据也可建立 `incident` 关联，保留事件项目和建立时版本。
- 测试执行自身保存 TestCaseId 及 TestCaseRevision。证据、偏差和人工审核另外保存实际目标 ID。图和报告须同时读取这些直接引用与追踪边。

## alpha.5.3 通信资料

- `CommunicationCatalog` 按项目保留版本列表、修订令牌及恢复状态。`CommunicationRevision` 有独立 ID、ProjectId、导入时间、人员及快照。
- 快照沿用 `EngineeringDocument`、`EngineeringSource` 和 `EngineeringRecord`。点位键为资料 `PointId`，原文位置来自实际表格，`TagId` 引用同工程的 Tag。差异报告复用 `EngineeringDiff`。
- `CommunicationPreview` 包含已验证的文档、字段及诊断，应用服务校验预览完整性、输入来源和台账修订后发布。 [字段表](../V5-ALPHA5-COMMUNICATION.md#表头与识别范围)

## alpha.5.4 历史数据

- `HistorianPreview` 包含 ProjectId、带哈希的来源、列名和前 24 条原始记录。`HistorianMapping` 接受零基列索引及日期格式、源时区、时间和变量筛选、间隔阈值。
- `HistorianReport` 区分输入和匹配记录数、诊断分类、重复检测覆盖数及间隔可用状态。样本包含 UTC 原点、数值及源行。报告保留文件格式和映射以供重算。
- `UflInspection` 保留同项目的工程来源、字段、消息、过滤器位置和检查诊断。未分析语句保留在原文。 [模型规则](../V5-ALPHA5-HISTORIAN.md#判定规则)

## alpha.5.5 / alpha.5.6 工程知识检索

- `KnowledgeSearchOutcome` 是一次不持久化的查询结果，带 `ProjectId`、查询、本批扫描数、`Incomplete`、`HitsTruncated`、范围绑定的不透明 `NextCursor`、词项、命中及问题。调用方原样传回游标，目录变化后可能需要重查。命中截断时禁止返回游标，调用方需增大上限从头重查。
- `KnowledgeSearchHit` 包含受控完整路径、UI 项目相对路径、解析器定位、原文摘录、文件 SHA-256、匹配词和确定性分数。

## alpha.5.7 工程截图

- `ScreenEvidenceFrame` 绑定捕获时的工程上下文，包含模式、绝对屏幕矩形、UTC 时间及原始像素位图。选区基于当前帧像素，标注坐标是相对当前原图的像素坐标。帧及未提交的标注在内存中编辑。
- 截图归档为现有 `Evidence`。标注副本的 `ParentEvidenceId` 对应原图证据，两个记录分别校验大小和 SHA-256。执行关联继承测试用例和阶段。事件关联通过 `TraceLink` 保存现有事件 ID 和建立时版本。 [数据与接口](../V5-ALPHA5-SCREEN-EVIDENCE.md#数据与接口)
- `KnowledgeSearchIssue` 独立记录单个文件读取错误，避免把解析失败伪装成无匹配。
- 返回 UI 前按当前项目重新校验来源。SHA-256 用于文件身份核对，不代表不可篡改存储。

## 现场事件照片与视频

- `IncidentMediaFile` 仅在待存期间持有项目上下文、相对路径、类型、大小和 SHA-256。选择文件时不写台账。
- `Evidence.Source.Type` 为 `incident-photo` 或 `incident-video`。原件通过 `TraceLink.Kind = incident` 关联到项目、事件 ID 和归档时的事件版本。同一事件对相同内容去重。保留既有截图证据类型。
- 不将本机路径、二进制或验证证据 ID 写入同步 DTO。既有 `IncidentDto.AttachmentIds` 原值保留。文字版本与附件事务独立，后者失败时可用已保存的版本重试。[工作流程](USER-FLOWS.md#现场事件照片与视频)
- iPhone 在 Application Support 的 `IncidentMedia-v1` 下，以项目 ID 与事件 ID 的独立 SHA-256 作为两级目录名。批次由 UUID 定位，`index.json` 保留名称、字节数与内容摘要。批内以摘要分目录存放原件，允许不同内容使用同名文件。文件写入受保护目录并排除自动备份。仅将完整批次移入事件目录。


## alpha.5.8 故障案例库

`FaultCase` 由稳定事件 ID、项目 ID、事件版本、内容指纹、字段值和复核元数据构成。记录跨项目拒绝。仪表与证据使用 `FaultCaseReference`，包含稳定 ID、版本、来源，证据另含原图 ID 和归档摘要。 [操作、数据和验收](../V5-ALPHA5-FAULT-CASES.md)

## alpha.5.9 工程日报与周报

`ProjectWorkReportDraft` 提供 ProjectId、Weekly、FromDate、ThroughDate、GeneratedAt、TimeZoneId、ValidationRecovered 和只读 Paragraphs。任务 ID、事件 ID 及版本、验证记录及用例修订写入相应段落。 [取数口径与验收](../V5-ALPHA5-WORK-REPORTS.md)

## alpha.6.1 项目报告计划

`ProjectReportPlan` 由 ProjectId、周期、授权目录、当地分钟、保存时刻、修订和近期历史组成。 `ProjectReportRun` 包含稳定 ID、触发日期、报告日期、实测终态和相对文件名。 [计划及权限](../V5-ALPHA6-REPORT-SCHEDULES.md)

## PLC 旧版记录归属

旧版和全局目录共用 `tia-requirement[-local].json`、`tia-programming[-local]/<任务 ID>/task.json` 与 `tia-jobs/<作业 ID>/`。需求只有文本。编程记录按 AI 环境区分，作业回执沿用共用目录。作业读取同目录 `approved-operation.json` 与 `result.json`，没有结果时只读核对 `write-started.json`。

人工确认按记录在数据目录 `tia-legacy-links/<Key>.json` 原子新建关联，保留 `ProjectId`、区分类型和环境的 `Key`、原文件 `Sha256`、可选的请求文件 `RequestSha256` 和 `ConfirmedUtc`。原始哈希包含 UTF-8 BOM。关联不存正文，随原数据目录一起备份。原路径和原文件须保留，缺失或校验不通过时不能根据名称重建归属。这些字段不具备电子签名效力。

## 位号搜索与定位

[命令窗口](USER-FLOWS.md#全局命令定位位号)复用 `TagPage`。搜索时 `Total` 是该项目中匹配的记录总数，两个系统里的同名位号各占一条。`Items` 是排序后的候选，`Recovered` 指示读取备份。定位时 `Total` 为 1，`Items` 只含按项目和版本复核过的那一条新记录。候选仅在内存中保留，不新增持久化索引。

## 跨系统 Tag 判据

按台账已有的位号规则配对，忽略首尾空格和大小写。标点、前导零、内部空格均保留。系统 ID 要在该项目中真实存在，重复位号导致配对不唯一时拒绝给出结果。两个系统整体统计采用互斥分类。

| 判定 | 依据 |
| --- | --- |
| 仅 A、仅 B | 另一系统无同名位号。保留已有一侧的记录。 |
| 字段差异 | 两边都有值的可比字段中至少一项不同。如果另有缺失字段，在同一行同时列出。 |
| 资料不足 | 没有已确认差异，但数据类型缺失、字段仅在一侧有值，或任一端已填量程而上下限或单位未齐。 |
| 可比字段相同 | 不属于以上情况。双方都空的可选字段不作推断。 |

核对设备编号、数据类型、信号类型、工程单位和量程上下限。数据类型忽略大小写，单位、设备编号、信号类型保留大小写差异。量程按十进制数值比较。地址、描述、来源只作核查信息。不转换单位或猜测厂商类型别名。备份快照使用自身版本并明确标注。[实现](../../src/Application/TagSystemComparison.cs)
