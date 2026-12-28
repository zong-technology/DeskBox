# 业务服务接口

接口为进程内 C# 方法。需要网络、文件索引或子进程的同步接口应放到后台线程。调用方传入当前工程 ID 或已授权的工程上下文。取消来自操作专用 CancellationToken，运行环境变更也会取消网络或第三方工具运行。

| 服务入口 | 输入 | 输出与错误 |
| --- | --- | --- |
| `Json.Save / SaveTextAtomic`、`ProviderStore` | 同目录临时文件，刷盘后替换或只新建 | 失败向调用方抛出，保留原目标。服务商增删改失败还原配置列表，迁移发布成功后才删除源文件。单文件操作。 |
| `ToolRegistry.IsAllowed`、`ChatService.Load` | 项目快照、文件开关与授权文件或目录 | 文件工具要求绑定，按平台比较路径，拒绝嵌套项目和已变更的项目边界。缺少 ID 的项目历史不参与会话选择。旧全局记录缺失项目字段且含消息时沿用本地受限标志。 |
| `WorkflowEngine.Run / RunV2` | 全局工作流与预演标志 | 单项操作失败计入结果。回执追加失败单独设置 `ReceiptState=failed` 并提示，已执行的动作不会自动重试。 |
| `AgentRuntime.IsExplicitLocalCommand`、`ModelRestriction` | 去掉首尾空白的输入，或当前会话服务商、有效模型、项目、受限资料标记和 AI 环境 | NOVA 草稿、发送与运行时共用本机命令判断。驾驶舱按会话模型和权限显示配置状态，未发起连通性探测。`ChatService.RefreshPermissions` 在授权变化后发布 Changed |
| `WorkspaceStore` 写操作 | 项目 ID 或新建目录 | 同一锁内重读列表和选择，按 ID 修改原行。保留扩展字段、旧键和未显示行。已有 ID 重复时拒绝加载及写入。新增已落盘但选择失败时明确报告部分成功。 |
| `WorkspaceStore.TogglePin / SetArchived` | 项目 ID，归档操作另传目标布尔值 | 本机项目列表新增 `Archived`，旧数据默认 false。归档与恢复均清除置顶。拒绝置顶已归档项目。保存失败回滚标记并抛错。保留工程权限、目录和移动端协议。 |
| `DesktopIconTakeover.IsTakenOver`、`ExplorerViewReadiness` | 实际窗口、所属进程、可见性、系统偏好和单调时钟 | 接管状态独立于设置开关。仅对已接管后出现的新 Explorer 进程允许等待，先确认同一视图连续可见，最多观察 5 秒。初始隐藏、人工显示和未知偏好均须保留。[操作](USER-FLOWS.md#桌面图标接管与恢复) |
| `ChatService.AttachPath / Send` | 文件、目录或带附件的输入 | 未绑定时拒绝附件并提示先绑定项目，不创建任务。普通文字会话仍可用。 |
| `ChatService.SetProjectContext(ProjectContext)` | 工程快照或 null | 启动和切换均选取范围内最近会话，未绑定仅使用全局会话。权限或范围变化时取消旧运行，清除会话临时文件和目录授权。 |
| `ChatService.Send(string)`、`Regenerate()`、`Cancel()` | 当前会话消息或活动操作 | 会话通过 Changed、MessageDelta、StatusChanged 反馈。忙时拒绝第二个文本请求。 |
| `ChatService.LatestProjectTask`、`ActiveTask`、`ReadAgentTask`、`ListAgentTasks` | 运行快照、指定回执或当前项目历史 | LatestProjectTask 受当前工程和环境限制。ActiveTask 再限定到选中会话。单条读取校验会话，跨项目或环境查询返回空值或空列表。 |
| `ChatService.CanCancelAgentTask`、`TryCancelAgentTask` | 选中的 AgentTask | 服务再次核对工程、AI 环境、会话、活动任务 ID 和状态。仅向对应操作发取消请求。返回 true 表示请求已发出，最终结果仍以任务回执为准。 |
| `ChatService.CheckLocalQuerySession / NewLocalQuerySession` | 当前工程范围、当前 AI 环境 | 预检后显示会话页，创建前再次核验。拒绝任务占用或未处理的附件。新会话立即继承本机资料保护，只填入草稿。 |
| [AgentRunStatus.Phase](../../src/Application/AgentRunStatus.cs) | AgentTask 和该次运行的取消请求标志 | 按已落盘的任务及最近步骤判断可见阶段。已知终态优先。无可确认步骤时沿用运行中或未知，禁止从对话文字推断。 |
| `AgentRuntime.Run(AgentRunRequest, CancellationToken, …)` | Text、SessionId、Project、Provider、Model、ToolRounds、可选 BuildPrompt / CreateToolContext / ConfirmTool | AgentTask、步骤记录、状态与文本回调。未传工具上下文时仅有直接文本及受限的本地工具。BuildPrompt 会在每轮模型请求前重建。持久化失败向调用方抛出。 |
| `AgentRuntime.ProbeModel(AiProvider, CancellationToken)` | 模型服务商快照与取消令牌 | ModelProbe。以一个短流式请求检测文本增量和终止帧。未检测能力保持未知。 |
| `AgentTaskStore.List(projectId, environment, limit)` | 工程 ID 或空字符串、`network` / `local`、1–100 条 | 最近 AgentTask。读原文件失败时读上一快照，恢复待运行记录为中断。 |
| `McpGateway.Servers(projectId, out recovered)` | 当前范围 | McpServer 列表及恢复标志。 |
| `McpGateway.SaveServer(projectId, draft)` | 草稿，编辑时包含原 Id 和 Revision | 保存后当前记录。冲突、无效输入或活动操作抛出。端点或启动参数改变会停用服务并清空原授权。 |
| `McpGateway.Discover(projectId, serverId, bearer, cancellation)` | 当前范围、已注册服务器、可选令牌、取消 | McpResult。包含回执；成功时附实际 McpCatalog。初始化时协商版本，每页读取实际目录。 |
| `McpGateway.SetToolGrant(projectId, catalog, name, approved)` | 当前工程内实际发现的目录、工具名和决定 | 持久化新权限，返回当前配置。写入或破坏提示拦截授权。 |
| `McpGateway.RevokeTool(projectId, serverId, name)` | 同一工程内的注册及授权名称 | 无需网络即可撤销。已运行操作期间须先取消或等待。 |
| `McpGateway.Invoke(projectId, serverId, name, argumentsJson, operatorApproved, bearer, cancellation)` | 当前范围、指定工具、原样 JSON、人工确认和可选令牌 | McpResult。发送前核对凭据、实时 Schema、服务身份和权限。返回实际工具结果、RPC 错误、超时或取消。 |
| `McpGateway.Receipts(projectId, serverId)` | 当前范围与服务器 ID | 最近 50 条回执。读取失败向调用方抛出。 |
| `TiaOpenness.ProbeMcp(projectContext, cancellation)` | 当前工程和取消 | 本机私有 stdio 的实际协议协商及回执。由 TiaMcpPolicy 管理。 |

[输入命令](COMMANDS.md) · [事件与状态](EVENTS.md) · [数据结构](DATA-MODELS.md)

## alpha.3 读资料、差异及 Tag

| 服务入口 | 输入 | 输出和校验 |
| --- | --- | --- |
| `EngineeringDocuments.Read(project, path, version, token, encoding, worksheet)` | 项目快照，文件，版本，可选编码、工作表 | EngineeringDocument，源哈希、对象、字段、位置及诊断。仅本地当前工程路径。 |
| `EngineeringDocuments.PreviewText(project, path, encoding, token)` | 当前项目内的文本导出，编码选项取自 `EngineeringDocuments.TextEncodings` | EngineeringTextPreview 返回原文前缀、实际编码、末行号和截断标记。最多 65,536 个 UTF-16 代码单元，保留完整字符和 CRLF。空文件末行号为 0。 |
| `EngineeringDocuments.Excerpt(project, source, firstLine, maxLines, token)` | 当前项目、原始来源和行号 | 有界带行号的原文。读取前重新验证哈希。XLSX 返回工作表/行定位给导入流程。 |
| `EngineeringDocuments.Headers(project,path,worksheet,encoding,token)` | 授权工作簿／CSV／TSV | 列标题。可用 `TagCenter.DefaultMapping` 得到默认索引。 |
| `EngineeringDocuments.Compare(project,beforePath,afterPath,token,…)` | 两份授权资料，版本、工作表、映射 | EngineeringDiff。保留源哈希、差异计数和字段位置。阻塞诊断时返回诊断状态。 |
| `EngineeringDocuments.ExportDiff(project,diff,destination,token)` | 当前项目的差异对象与新 JSON 路径 | 仅创建新文件。 |
| `TagCenter.Preview(project,path,version,defaultSystem,token,mapping,worksheet,encoding)` | 授权来源，零基列映射，默认系统 | TagImportPreview、校验诊断、字段冲突与来源。 |
| `TagCenter.Commit(project, preview, replaceExistingFields, token)` | 原预览、合并决定 | TagImportResult 和各 TagId。复制待写记录，核对预览字段、诊断、映射、工程、源哈希、台账版本，单次原子写入。返回值与原预览隔离。 |
| `TagCenter.Query / Save / History / CompareRevisions / Link` | 项目、查询/筛选/排序、TagId、预期版本或关联 ID | 查询分页、版本和关联。写入检查并发。 |
| `TagCenter.Export / Restore` | 项目、新 CSV 或 XLSX 路径，或明确恢复请求 | 导出或恢复完成。恢复保留损坏原件。 |
| `TagCenter.SearchNames(project,keyword,limit,token)` | 项目、非空位号关键字、数量、取消令牌 | TagPage。先按名称完整、开头、包含匹配排序，再按位号、系统和 ID 排序。Total 不限页，Items 上限 500，命令窗口取 20。 |
| `TagCenter.Locate(project,selection,token)` | 当前项目与选中记录 | 重新读台账，核验 ProjectId、TagId、Revision、TagName、SystemId，返回一条新快照。两个接口都报告 Recovered。 |
| `TagCenter.SystemIds(project,token)`、`CompareSystems(project,left,right,token)` | 工程快照、台账中的两个系统 ID | 全量去重系统列表，或一次读取两侧的 [TagSystemComparison](DATA-MODELS.md#跨系统-tag-判据)。保留快照标记与备份状态，支持取消。 |
| `EngineeringDocuments.SourceLocation(project,link,token)` | 所选侧及版本的 TagSourceLink | 在工程范围内核验 SHA-256。返回来源和位置，有行号的文本最多摘录 16 行。摘要不符或文件无法访问时不返回旧内容。 |
| `AgentEngineeringTools.TagComparisonCommand` | 核对结果与其中一行 | 生成含位号和快照的[本机命令](COMMANDS.md#跨系统-tag-命令)。人工发送后才由 Runtime 重新取数、校验并生成回执。 |
| `TiaOpenness.Run / PlcEngineering.ReadExports` | 已有项目、已有授权任务或导出物、CancellationToken | 沿用真实 TIA 及离线服务。结构数据层复用同一 PLC 导出解析器。 |
| `McpGateway.SetToolGrant(..., allowAgent) / AgentTools / InvokeForAgent` | 项目、真实工具目录、工具身份、JSON、单次审批 | 已授权工具目录、验证错误、真实 MCP 响应和执行回执。每次重新发现。 |

## alpha.4 验证接口

所有业务接口接收当前项目的 `ProjectContext` 或绑定该上下文的快照，耗时操作接收 `CancellationToken`。表单刷新前核对项目与快照版本。

| 服务 | 职责 |
| --- | --- |
| `ValidationService.Read / Save / Link / WithdrawLink` | 读取项目记录、校验当前修订、保存实体，以及按项目稳定 ID 建立或撤回有效关系。 |
| `ValidationService.LinkTask / LinkIncident` | 为 Punch Item 关联当前项目的已有任务和现场事件。调用方从相应模块选择现有记录。 |
| `InstrumentService.ReadLinks / AssetsLinkedTo` | 通过当前项目、资产或来源 ID 查询。读取返回历史、来源检测结果、候选记录和恢复状态。反查返回有效关联的资产 ID。 |
| `InstrumentService.AddLink / WithdrawLink / RestoreLinks` | 人工选择同项目真实来源。写入校验资产、项目和当前存储状态。撤回保存记录人、时间和历史，显式恢复保留原损坏文件。异步界面向全部接口传取消令牌。 |
| `CommunicationService.Preview / Commit / Read` | 预览输入工程内表格、版本、可选工作表及编码。输出点位、逐行诊断及来源。确认返回独立版本 ID，预览过期或含阻塞项时拒绝写入。读取返回版本列表与只读恢复状态。 |
| `CommunicationService.SubscribeOpcUa` | 仅本机进程内。单次消费 `OpcUaSubscriptionConsent`，绑定项目、版本、点位、NodeId 和端点，重查台账后连接。后台同步回调 `OpcUaUpdate`，含订阅 ID、序列号、发布时间、待发标志和 UnifiedTag 数组。空数组表示保活。取消或失败须丢弃未完成结果。[短订阅](../OPC-UA-READ.md#短订阅) |
| `CommunicationService.ReadOpcUa / BrowseOpcUa` | 仅本机人工诊断。按当前项目、已保存版本 ID 和点位 ID 重查 OPC UA 节点，另传端点和取消令牌，可报告连接状态。返回 UnifiedTag 快照或 UaReference 数组。[协议范围](../OPC-UA-READ.md) |
| `CommunicationService.Compare / Locate / Export / DecodeFloat / Restore` | 比较两个同项目版本 ID，按点位 ID 定位校验来源。导出只创建新文件。解码使用手工输入，恢复应用到当前项目并保留损坏原件。 [通信字段与状态](../V5-ALPHA5-COMMUNICATION.md) |
| `HistorianService.Preview / Analyze / InspectConfiguration` | 当前项目目录内的文件、分隔符、表头、编码、显式字段和时区。输出含 SHA-256 的原始行、质量统计、诊断、实际趋势样本或 UFL 声明，均响应取消。 |
| `HistorianService.Locate / Export` | 来源定位校验项目归属和哈希。报告原子创建，保留时间和列映射，已有文件触发错误。 [统计及错误范围](../V5-ALPHA5-HISTORIAN.md) |
| `KnowledgeSearchService.Search(project, root, query, limit, cancellation)` / `Search(..., cursor, cancellation)` | 接收工程上下文、工程内根目录、1–256 字符查询、1–300 命中上限、可选续页令牌及取消令牌。本地解析器返回绑定 ProjectId 的 `KnowledgeSearchOutcome`，含本批扫描数、`Incomplete`、`HitsTruncated`、`NextCursor`、命中、来源定位、摘录、SHA-256 和逐文件错误。每批最多扫描 100 份文档，每份最多 3 个定位。工作台请求 300 个位置以保全该批结果。若命中截断则不提供续页游标，应增大上限从头重查。令牌绑定项目、根目录、查询及嵌套项目范围，UI 原样传回。迟到的批次仍需核对 `SameScope`。检索不调用模型、不写业务数据。 |
| `ValidationService.CaptureSource(project, path, location, version, token, type)` | 从工程授权路径获取 SHA-256、相对路径、版本和位置。 |
| `ValidationService.RecordExecution` | 记录人工测试执行或复验，验证用例及步骤版本，保留旧执行。 |
| `ValidationService.ArchiveEvidence / VerifyEvidence / EvidencePath / ExportEvidence / RestoreEvidence` | 归档原件或衍生件，通过 SHA-256 与大小复核证据，定位或导出当前项目归档；只允许用大小和哈希一致的项目文件恢复异常证据。 |
| `ScreenEvidenceService.Capture / Crop / Preview / Render` | 接收项目、Windows 窗口或坐标、模式、区域或标注及取消令牌。返回需要释放的帧或位图。编辑副本使用原始像素坐标。 |
| `ScreenEvidenceService.Targets / Archive / ReadIncidentEvidence` | 读取当前项目的关联候选，接受可选测试执行、现场事件和说明。归档输出原图及可选衍生证据，反查核对事件当前项目归属。备份只读或关联失效时拒绝写入。 [截图契约](../V5-ALPHA5-SCREEN-EVIDENCE.md#数据与接口) |
| `LocalSyncCoordinator.SaveIncidentRevision` | 内部调用。以预期版本保存文字，返回实际写入的 SyncRecord。既有 SaveIncident 签名和同步协议保持不变。 |
| `ValidationService.PrepareIncidentMedia / AttachIncidentMedia` | 项目文件预检返回 IncidentMediaFile。提交传入 ProjectContext、事件 ID、预期版本、待存选择、取消令牌和可选进度。复核原件、版本与项目后在同一证据事务内归档并建立关联，返回新增 Evidence 列表。重复项不计入新增。 |
| iPhone `IncidentEditingSession` 与 `IncidentMediaLibrary` | 从系统选择器接收已授权文件。流式暂存、检查照片类型或视频轨、按内容去重。保存前后核对事件和项目。文字变更复用 OfflineStore，影像批次独立提交。预览或导出前校验大小和 SHA-256。[原生检查](../../tools/mobile-incident-media-check.swift) |
| `ValidationService.Review / CloseDeviation / AssessImpact` | 根据验证计划中的审核人执行验证工作流，处理偏差、依据明确的审核版本关闭，以及授权人员评估变更重测决定。 |
| `ValidationService.Restore` | 从可验证的上一版台账执行明确恢复。 |
| `ValidationTrace.Related(project, snapshot, id, token, service)` | 按记录 ID 或 TagId 读取同项目有效入边和出边。 |
| `ValidationTrace.Query(project, snapshot, filter, token, service)` | 从同一项目的快照计算 RTM。可传服务核对证据实际文件。返回当前执行及证据、各次执行的关联偏差和按记录 ID 可回查的诊断。 |
| `ValidationTrace.Statistics(project, snapshot, filter, token, service)` | 计算实际统计，分别返回指标、分子、可空分母和可空比率。 |
| `ValidationTrace.RecordImpact(service, project, diff, title, actor, token)` | 结合 alpha.3 的 `EngineeringDiff` 及可核对来源，为受影响记录保存待评估清单。 |
| `ValidationTrace.CaptureBaseline(service, project, title, actor, token)` | 固定记录修订、Tag 版本、来源、关联和作者。 |
| `ValidationTrace.CompareBaselines(project, before, after, token)` | 提供两个已保存基线间按实体 ID 的变化。 |
| `ValidationImport.Headers / DefaultMapping` | 读取 CSV、单工作表 XLSX 或 DOCX 候选列，生成按列号的默认映射。 |
| `ValidationImport.Preview(project, path, options, token)` | 选阶段、逻辑文档号及其版本、导入类型和列映射。返回新增、修改、已移除、未变及阻塞诊断。 |
| `ValidationImport.Commit(project, preview, applyRevision, token, retireMissing)` | 人工确认后按原源哈希、项目和台账版本提交。仅当完整的需求表格修订获明确确认时支持作废缺失项。 |
| `ValidationImport.CompareRequirement / Locate` | 按需求稳定 ID 比较两个正式历史修订，或按绑定的来源哈希定位原表格行、Word 段落或表格行。 |
| `ValidationReports.Export(project, kind, destination, token, templatePath, templateMapping, stage)` | 从真实记录生成 XLSX 或 DOCX，带来源、版本、状态和草稿标记。可选无宏 DOCX 模板及正文占位映射。 |
| `validation.query` | 确定性验证查询，仅供本机回环模型或显式本地命令。读当前项目，不提供通过、关闭、审核或附件修改能力。 |

[状态和错误](ERROR-STATES.md) · [统计口径](../V5-VALIDATION-METRICS.md)

## alpha.5.8 故障案例库

`FaultCaseService.Search / Read / Review / Export / Restore` 接受固定 `ProjectContext` 与取消令牌。复核和导出需要详情返回的事件版本及 SHA-256；`incident.cases` 为本地只读工具。 [操作、数据和验收](../V5-ALPHA5-FAULT-CASES.md)

## alpha.5.9 工程日报与周报

`ProjectWorkReportService.Build` 接受项目、周期、日期锚点、本地时区、生成时刻和取消令牌。返回含时间、来源状态和只读段落的 `ProjectWorkReportDraft`。 `Export` 原子发布项目内的新 .docx 文件。 [取数口径与验收](../V5-ALPHA5-WORK-REPORTS.md)

## alpha.6.1 项目报告计划

`ProjectReportScheduleService.Read / Configure / RecoverDisabled / RunDue` 继承固定工程范围并接受取消令牌。 `Configure` 使用预期修订与实际授权时刻。 [计划及权限](../V5-ALPHA6-REPORT-SCHEDULES.md)
## alpha.6.2 项目工作流

`WorkflowEngine.CreateProjectWorkflow / UpdateProjectNodeParams / RunProject / ListFor / HistoryFor` 提供业务动作。调用传入稳定项目上下文。执行检查相对路径，写入请求人工确认。 [操作与接口](../V5-ALPHA6-PROJECT-WORKFLOWS.md)

## alpha.6.3 项目文件触发

`ConfigureProjectFileTrigger` 写入项目授权，`FileTriggerStatus` 读取启用／监听／暂停状态及错误。 [操作与接口](../V5-ALPHA6-FILE-TRIGGERS.md)

## PLC Studio 未发送需求

`TiaRequirementDrafts.Read / Remember / Save` 接受当前项目与 AI 环境，未绑定项目使用独立的全局范围。两个桌面布局共用主窗口持有的会话实例。编辑和清空只更新内存，明确选择保存时才原子写入既有 `tia-requirement.json` 或 `tia-requirement-local.json`。重启后读取显式保存值，写入失败保留内存编辑并向操作者报告错误。工程绑定、模型批准、运行和工具权限独立管理。[应用服务](../../src/Application/TiaRequirementDrafts.cs)

## PLC Studio 旧版记录

[`TiaLegacyRecords`](../../src/Application/TiaLegacyRecords.cs) 绑定 `WorkspaceStore` 的当前范围及 AI 环境。按需调用 `Scan(token)` 获取候选对象，`Read(selection, confirmProject, token)` 只接受本次服务签发的选择。用户按下确认按钮才可新建归属。全局查看不创建归属。禁止传入任意文件路径，禁止把旧回执送入任务恢复或执行接口。

- 项目内编程历史须有目标来源、相同的步骤输入和可核对的指纹。所有来源须在项目中存在，排除其他项目子目录和重解析点。打开时复算导出指纹或原生工程目录指纹。
- 原生回执核对同一作业目录的请求、项目 ID、工程路径、副本路径及来源指纹。已打开工程的历史只读回执没有目录指纹时，要求显式匹配项目 ID、原路径与只读标志。检查点仅表明曾开始操作。发现和目录查询没有可认领的工程来源。
- 再次打开时比对原始字节哈希。过期选择、关联冲突、损坏或来源改变时停止。界面退出后不回填旧结果。该手工核对不向模型或 MCP 提供资料。[存储约定](DATA-MODELS.md#plc-旧版记录归属)

## 现场工程工具

[工程计算服务](../../src/Engineering/EngineeringTools.cs) 可独立于 UI 调用。量程沿用 `FromCurrent` 与 `ToCurrent`，输入数值必须有限，分别呈现错误、超出量程及有效结果。地址解析使用 `ParseS7Address`，Modbus 转换使用 `ParseRegister` 和 `DecodeModbusFloat`。本地计算无需连接设备。

[统一工具目录](../../src/UI/ReferenceToolStudio.cs) 接收分类跳转，保留旧路径与启动台。临时输入按项目与分类在内存中隔离，窗口调整尺寸不重建输入。验证模板生成复用 `ValidationTemplates.Generate`，导出时保留已经编辑的正文。工程任务仍需明确确认。
