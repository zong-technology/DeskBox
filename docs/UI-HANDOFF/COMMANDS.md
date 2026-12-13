# 命令与动作

## 全局命令

Ctrl+K 进入命令窗口。普通查询保留功能、项目、任务和文件入口，至少两个字符时在当前项目补充位号结果。使用 `Tag 关键词` 或 `位号：关键词` 限定为台账位号。此时不生成 AI 提问、文件或创建任务候选。↑↓ 选中，Enter 打开，Esc 关闭。[定位操作](USER-FLOWS.md#全局命令定位位号)

## AI

- 发送消息。Enter 发送，Shift+Enter 换行。任务运行时使用「停止」。
- 重生成从当前会话最后一条用户消息启动新的 Agent 任务。历史记录保留原任务元数据。
- `本地查找 关键词` 明确走本地文件索引，即使已配置模型。没有可用模型时也可直接输入文件名关键词，或者 `查找：关键词`。
- `工具 {"name":"eng.scale_4_20","args":{"mA":12,"low":0,"high":100}}` 执行工程换算。另支持 `eng.s7_address` 的 `address`、`eng.modbus_float` 的 `register1`、`register2` 和可选 `order`。
- `工具 {"name":"incident.cases","args":{"query":"PT-101","closedOnly":true}}` 查询当前工程案例。单条详情仅传入 `id`。工具范围仅包含读取。 [故障案例](../V5-ALPHA5-FAULT-CASES.md#ai-查询)
- 「执行记录」打开当前工程与 AI 环境的任务列表。刷新保留所选任务，只有与活动任务及其会话匹配的记录能请求停止。等待终态期间不能重复停止。
- 消息区获得焦点后，Enter 展开或收起当前可见的最后一个工具结果。Home / End 直达首尾，Page Up / Page Down 分页。输入框仍按 Enter 发送。
- 设置中的「测试连接」保留普通请求检查。「检测文本流」发送一条固定的短模型探针。

## MCP

- 注册或编辑服务，按操作系统输入 HTTP 端点或可信本机可执行文件及参数。
- 选择服务后启用，输入可选令牌，点击「检测并发现工具」。需要重新连接时再次检测。
- 对照真实 Schema 和服务文档，授予选中的只读工具权限。撤销菜单列出已保存的授权，服务断开后仍可撤销。
- 在参数框输入 JSON 对象，点击「人工调用」并确认。取消正在等待的调用后，核对回执的发送标志。
- 「调用记录」展示当前所选服务的持久化回执。
- 「检测 MCP 协议」是本机 TIA 私有服务的独立检测。PLC Studio 中的作业由当前项目和工程策略授权。

[流程](USER-FLOWS.md) · [接口](SERVICE-CONTRACTS.md)

## alpha.3 命令

- `engineering.compare {before,after,worksheet?,encoding?}` 在当前项目和已授权路径查找两份资料，返回可追溯差异。路径支持工程相对或绝对。
- `engineering.tags {query?,system?}` 查询当前项目 Tag 台账，返回记录数、稳定 TagId、真实字段和来源。
- `mcp.read {server,tool,arguments}` 仅可申请本轮公布的工具。arguments 是 JSON 对象，按实际 Schema 校验。调用前请求人工确认。
- 资料工作台的「映射并预览」只读，「导入／补充来源」和「确认更新映射字段」才写入。选择不同项目会撤下当前操作范围。

## 跨系统 Tag 命令

可在工程会话手动输入下面的本地命令，将括号内的占位文本换为当前台账中的值。也可以直接从[核对页](USER-FLOWS.md#跨系统-tag-核对)准备命令。

```text
工具 {"name":"engineering.compare_tags","args":{"left":"<系统 A 的 ID>","right":"<系统 B 的 ID>","tag":"<完整位号>"}}
```

`left` 和 `right` 必须是两个不同的系统 ID。省略 `tag` 返回两系统统计和按判定排序的前 10 项以内明细，超过正文上限时进一步减少整条数量。指定 `tag` 时只列出该完整位号的明细，全表统计仍覆盖两个系统。界面生成的命令还包含 `snapshot`，执行前重读台账，快照不同则终止。未知参数被拒绝。

核对返回当前记录的字段值、TagId、修订以及可用的来源位置和摘要。不会重新读取原始文件、解析自由描述或展开全部来源链。验证来源文件请在核对页手动操作。

该命令本机执行，无需配置模型。经模型申请的同名工具只向本机模型提供。核对会话复用本地资料外发限制。不能把工具执行完成解释成所有位号相同。

## alpha.4 业务动作

- **录入和修订** 保存需求、验证资料、计划和测试设计。提交时传入预期版本。
- **导入预览和确认** 选择当前项目的 Excel、CSV 或 Word 资料，核对字段映射、定位和重复项后确认正式写入。Word 提取候选可按原文复核。
- **关联、执行、归档** 按记录 ID 建立关系。执行或重测时填写实际结果、人员及关联。选中证据后可验证文件或定位原件。
- **工程截图** Ctrl+Alt+Shift+S 截取前台窗口可见范围，Ctrl+Alt+Shift+D 截取所有屏幕。从托盘或工作台可截取单屏。手工确认归档后返回证据 ID。 [命令及操作](../V5-ALPHA5-SCREEN-EVIDENCE.md#操作入口)
- **人工审核** 按当前审核许可提交审核结论。关闭偏差时读取关联复验及审核记录。
- **导出** 从项目记录生成 RTM、执行结果、交付清单或报告草稿。显式选定目标，新文件名保留历史输出。
- **AI 查找** `validation.query {view,query?,id?,stage?,system?,equipment?,tag?,risk?,fromRevision?,toRevision?}` 从当前项目查询需要的记录。可用视图为 `requirements`、`testcases`、`rtm`、`uncovered`、`evidence`、`missing-evidence`、`open-deviations`、`history`、`tags`、`impact`、`deliverables` 和 `summary-draft`。本机回环模型可调用，也可通过「工具」显式提交查询 JSON。
