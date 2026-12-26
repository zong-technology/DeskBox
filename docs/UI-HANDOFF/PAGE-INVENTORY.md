# 页面与对话框清单

| 宿主 / 入口 | 实际表现层 | 现有内容与设计交接 |
| --- | --- | --- |
| 全局工作区 | `ReferenceWorkspace` / `MainForm` | 项目选择器、工作模式、一级模块、各模块的二级入口。 |
| 项目中心（含经典侧栏「项目舱」） | `ReferenceWorkspace.BuildPortfolio` | 经典入口切换到工程工作区。按项目 ID 选择、筛选、置顶、归档与恢复。 |
| Ctrl+K / 顶栏命令 | `CommandPaletteForm` → `EngineeringDataForm` | [按名称定位当前项目位号](USER-FLOWS.md#全局命令定位位号)，保留功能与文件入口。选中项全文独立显示。 |
| 智能桌面 | `MainForm.BuildReferenceDesktop` | 文件画板处理真实 Windows 文件。Ctrl+F 聚焦可见筛选框。工程模式按项目展示最近文件和待办，普通桌面保留通用本机历史。 |
| 工程驾驶舱 | `ReferenceWorkspace.BuildEngineeringDashboard` | 空任务紧凑显示。选中任务或事件后，Enter 跳到同一 ProjectId 下的原记录并在目标页选中。最近文件须校验当前项目的访问范围。 |
| AI 工程中心的工程会话 | `ChatView` | 空会话上方是可直接输入的多行编辑器，已有消息时移到下方。附件、模型、发送、停止和执行记录分属已有入口。同项目各会话草稿在当前运行中独立。 |
| 工程会话中的执行记录 | `AgentTasksForm` | 按项目、AI 环境读取最近任务，选择查看步骤，刷新，停止所选活动任务。 |
| AI 工程中心的 MCP 管理 | `McpCenterView` | 本机 TIA 策略、一个私有进程探测、回执及第三方管理入口。 |
| 第三方 MCP | `McpGatewayForm` | 选服务、注册、编辑、启停、探测、工具目录、Schema、逐工具授权、参数、调用、取消及历史。 |
| MCP 注册／编辑 | `McpRegistrationForm` | 名称、HTTP 或 stdio、地址、stdio 参数、超时、保存和取消。 |
| 系统设置中的 AI 服务商 | `SettingsCenterView` | AI 环境、供应商配置、普通连接检查及独立的文本流探测。凭据输入保持遮挡。 |

[组件清单](COMPONENT-INVENTORY.md) · [其他模块状态](../V5-FUNCTION-MATRIX.md)

## alpha.3 资料入口

`EngineeringDataForm` 由项目中心、PLC 变量管理和 DCS 原文预览区打开。Tag 台账页含查询、分页、排序、手工编辑、来源定位、版本比较与导出。资料页含导出文件读取、对象列表、原文跨度、版本比较、映射预览、确认导入及错误详情。`EngineeringFieldsForm` 提供命名字段映射、Tag 编辑及版本选择。「第三方 MCP」加入「允许 AI 申请」。

后续 Alpha 在同一窗口增设[跨系统核对](USER-FLOWS.md#跨系统-tag-核对)，上方选择系统和筛选，下方列表联动两侧原始值、版本与来源。从主工作台打开时可转到当前项目的 AI 会话继续核对。

## alpha.4 验证入口

| 位置 | 工作区 |
| --- | --- |
| 验证中心 → 打开验证工作台 | 保留已有阶段计划进度。工作台使用当前项目。 |
| 工作台 → 总览／阶段与计划／验证文件 | 查看业务统计，配置范围，记录源文件及版本。 |
| 需求管理／设计引用／风险评估 | 录入、提取预览、版本、关联及审核。 |
| 测试方案／测试用例／测试步骤／执行记录／证据库 | 管理设计、人工执行及其证据。 |
| 偏差管理／CAPA／Punch List／审核记录 | 处理开放项、复验和人工审核。 |
| 追踪关系／RTM／变更影响／验证基线 | 双向追踪、查缺、比较和历史快照。 |
| 合规辅助／交付资料／报告导出 | 记录检查依据、适用性与来源，检查项目交付项并生成草稿。 |

## alpha.5 仪表资产

「现场工程 → 仪表资产」和「工程上下文 → 仪表资产」打开当前项目台账。统一工程 Tag 的「关联仪表」按选中的 Tag ID 查看和录入。台账提供筛选、编辑、资产修订、校准维护、来源核验、导出和恢复。长操作可取消，项目范围变化时关闭视图。 [操作流程](../V5-ALPHA5-INSTRUMENTS.md) · [服务契约](../INTERFACE_SPEC.md#工程与验证)

台账内的「关联记录…」显示关联历史、来源详情和当前项目候选，可筛选、添加、撤回及恢复。现场事件、验证需求、测试用例、测试执行、证据和偏差可通过「关联仪表…」反查。空候选给出调整筛选或创建来源的提示。来源不可用保留关联历史。读取、校验失败和取消通过窗体状态行反馈。 [仪表关联操作](../V5-ALPHA5-INSTRUMENTS.md#alpha52-现场与验证关联)

「现场工程 → 通信资料」和统一工程数据的同名标签进入本项目通信台账。按文件、版本和工作表预览，阻塞诊断禁止确认，历史版本可查阅、比较和导出。来源位置与哈希位于点位详情，读取、错误和取消通过状态行呈现。 [操作流程](../V5-ALPHA5-COMMUNICATION.md)

「工程驾驶舱 → 通知」展示当前工程汇总。使用键盘选中校准提醒并按 Enter，或点击「查看校准到期」，打开已启用到期筛选的台账。通知标题、日期状态和数量可直接阅读，焦点不会因后台刷新主动跳转。 [提醒流程](../V5-ALPHA5-INSTRUMENTS.md#alpha51-校准到期提醒)

「DCS Studio → PI/UFL 分析」进入工程资料工作台的同名标签。表格预览、字段映射、质量统计、诊断、趋势和 UFL 定义复用一个工作区。趋势样本表提供实际数值和原文行。 [操作](../V5-ALPHA5-HISTORIAN.md#工程师操作)

## alpha.5.5 / alpha.5.6 工程知识检索

「工程资料」文件名检索区下方提供「工程文档正文检索」。需要当前项目和关键词，后台运行可取消。每批最多扫描 100 份文档并保留所有定位，结果窗和搜索页均可继续。查询或工程切换后重新开始。结果显示来源、摘录、词项及 SHA-256，并可定位原件。alpha.5.5 和 alpha.5.6 已在三个 DPI 下运行原生验收。 [操作边界](../V5-ALPHA5-KNOWLEDGE.md)

## alpha.5.7 工程截图与证据

截图助手 `screen-evidence` 包含项目、截图模式和尺寸、可拖选预览、键盘坐标、标注工具、关联项、复制和归档。验证工作台的测试执行与证据库保留文件归档入口，并提供截图及导出证据。现场事件可预填关联取证，或打开该事件的归档证据列表 `incident-evidence`。 [入口与交互](../V5-ALPHA5-SCREEN-EVIDENCE.md)

## 现场事件照片与视频

当前事件列表 `project-incident-list` 与详情 `incident-detail` 共享选中 ID。影像数量和预览在 `incident-selected-media`、`incident-selected-photo`。事件编辑器 `incident-editor` 宽窗并排、紧凑时保留两个页签。文件表格 `incident-media-list` 区分待存和已归档。查看器 `incident-media-viewer` 可从事件或关联证据打开。[入口](NAVIGATION-MAP.md#现场事件影像) · [错误处理](ERROR-STATES.md#现场事件影像)

iPhone 的 `IncidentEditor` 在现场调查和处理措施之间显示 `IncidentMediaPanel`。入口包括 `incident.photo-library`、`incident.files`、`incident.view-photo` 和 `incident.view-video`。待存行显示 `incident.discard`，已归档行显示 `incident.export`。按钮按宽度重排，保留系统相册、Quick Look 和「文件」的原生操作。

## alpha.5.8 故障案例库

现场工程增加 `incident-case-library`，含关键词与状态筛选、分页、详情、仪表／证据反查和恢复。`incident-case-review-confirm` 显示事件 ID 与版本，由操作者确认。 [操作、数据和验收](../V5-ALPHA5-FAULT-CASES.md)

## alpha.5.9 工程日报与周报

项目中心增加工具栏动作 `project-work-report-open`。窗口 `project-work-report` 包含周期、日期、生成、预览、Word 保存、取消和关闭。 [取数口径与验收](../V5-ALPHA5-WORK-REPORTS.md)

## alpha.6.1 项目报告计划

自动化中心工具栏的 `project-report-plan-open` 打开 `project-report-plan-dialog`。原生窗口提供周期、时间、启用、保存、刷新、恢复及回执。 [计划及权限](../V5-ALPHA6-REPORT-SCHEDULES.md)
## alpha.6.2 项目工作流

自动化中心包含项目工作流创建表单、流程目录、节点参数、预演／运行／取消、回执下拉框及全局流程入口。 [操作与接口](../V5-ALPHA6-PROJECT-WORKFLOWS.md)

## alpha.6.3 项目文件触发

自动化中心节点参数区增加启停、实际监听状态和确认窗口。回执显示文件触发预演及相对路径。 [操作与接口](../V5-ALPHA6-FILE-TRIGGERS.md)

### Recovery R1.5 智能桌面详情

主窗 `page-desktop` 仍通过同一文件板浏览真实目录。标题旁的 `desktop-toggle-details` 可通过键盘或指针展开项目、待办及文件预览。旧配置的 `ReferenceDesktopDetails` 为空时，根据文件工作区的可用逻辑宽度（1040 为分界）响应窗口变化。用户手动选择后，下一次启动恢复该选择。右键文件的“预览”可从收起状态直接打开详情。工程模式与桌面模式仍调用原有文件服务。[操作与截图](../RECOVERY-ACCEPTANCE.md#recovery-r15)
