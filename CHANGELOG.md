# 版本变更记录

本文件记录交付和兼容性变化。受测源码、构建产物和回归报告见[版本证据](docs/V5-BUILD-PROVENANCE.md)。

## 未发布

- 现场事件支持多选或拖入当前工程的照片与视频，按事件归档、预览和导出原件。支持本机视频暂停、时间轴定位、继续与重播。窄窗口保留事件草稿和附件选择。驾驶舱、现场事件和证据窗口使用山景、银蓝与深空蓝紫配色。[现场影像操作说明](docs/V5-INCIDENT-MEDIA.md)
- iPhone 支持通过系统相册和「文件」选择照片或视频，按项目和现场事件在手机本地保存、核对及导出。事件文字协议未变，影像不会自动跨设备传输。[手机操作与移交](docs/V5-INCIDENT-MEDIA.md#在-iphone-添加和导出)

- 修复验证工作台和现场证据窗口切换记录时明细可能滞后的问题。文件名和 SHA-256 按可用宽度折行，复制可取得原始值，放大窗口保留选中项。[最小窗口与三档缩放](docs/RECOVERY-ACCEPTANCE.md#alpha-现场证据核对)

- 修正已接管的 Explorer 重启后，图标窗口延迟显示可能导致遗漏的问题。等待仅适用于替换窗口，最多 5 秒。手动显示后保留用户选择。[桌面图标接管与恢复](docs/UI-HANDOFF/USER-FLOWS.md#桌面图标接管与恢复)

- Ctrl+K 和顶栏命令支持[查找当前项目位号](docs/UI-HANDOFF/USER-FLOWS.md#全局命令定位位号)。修正输入后列表未刷新的问题，允许直接核对系统和版本、查看可复制的完整名称与路径，支持从命令窗口进入跨系统核对。

- 统一工程 Tag 新增[跨系统核对](docs/UI-HANDOFF/USER-FLOWS.md#跨系统-tag-核对)。在同一份项目台账里选择两个系统，按位号查看字段差异、缺项和单侧记录。可直接核验 A/B 来源，或将所选项转到本机受保护的 AI 草稿。手动发送时复查快照，结果按原文换行显示。
- Tag 导入改为核验固定顺序的预览值后写入私有副本，防止正常预览被误拒或提交后改变预览内容。已有台账、来源和备份格式保持兼容。[Windows 操作记录](docs/RECOVERY-ACCEPTANCE.md#alpha-跨系统-tag-核对)

- AI 会话与执行记录同步显示任务、审批、取消请求及终态。MCP 送达结果不确定时保留回执提示。会话设置、历史搜索、输入框和快捷提示按窗口调整，长回执可以展开后用键盘阅读。[操作说明](docs/UI-HANDOFF/USER-FLOWS.md#核对和停止-agent-任务) · [Windows 证据](docs/RECOVERY-ACCEPTANCE.md#alpha-agent-执行回执)

- 按产品负责人提供的两张内嵌图整理专业工程工作空间与沉浸式 AI 指挥中心的视觉基准，补充助手与任务链的真实状态来源、小窗口重排和文字防遮挡用例。[双图对照](docs/UI-DESIGN-V5/VISUAL-BASELINE.md) · [原件接收状态](docs/UI-DESIGN-V5/references/README.md)

- PLC Studio 根据导出资料里的模块名称和端点路径调整机架按钮、清单列宽和拓扑节点。较短的窗口可滚动到设备清单和端点详情。[操作说明](docs/UI-HANDOFF/USER-FLOWS.md#plc-studio-硬件与拓扑)

- PLC Studio 的七个标签按文字宽度换行，选中后保留原位置。左右键和 Windows 辅助功能可切换页面。需求区的发送、停止和更多操作各自留出完整空间。[验收记录](docs/RECOVERY-ACCEPTANCE.md#alpha-dbx-t05)

- “现场工程 → 工程工具”统一了量程、仪表、PLC / Modbus、通信诊断和验证模板的入口。小窗口按宽度换行，调整尺寸保留输入，切换项目隔离临时计算值和验证文档。[操作说明](docs/UI-HANDOFF/USER-FLOWS.md#现场工程工具)

- PLC Studio 增加“旧版记录”。有明确来源的旧编程历史和作业回执可经人工确认归属后只读查看。单独保存的需求留在全局工具。原文件、当前输入、工程绑定和作业权限保持不变。[核对流程](docs/UI-HANDOFF/USER-FLOWS.md#plc-studio-旧版记录)

- DCS Studio 可按实际编码预览和解析同一份项目资料。窄窗口可用键盘在文件列表和原文之间切换，长文件名、原文和来源详情自动换行，标题显示实际编码和源行范围。顶栏工作模式和 DCS 编码选择器按最长选项预留文字与箭头的空间。[操作说明](docs/UI-HANDOFF/USER-FLOWS.md#工程资料与统一-tag)

- PLC Studio 切换项目、AI 环境或重新进入工作台后可续写各自的未发送需求。清空输入和手动保存保留各自语义。[操作与范围](docs/UI-HANDOFF/USER-FLOWS.md)

- 归档 V5.0 最终双模式、24 页设计范围、运行状态、技术验证和 Windows 验收要求。两张已确认原图登记待补。后续 Alpha 继续业务开发。[设计与实施索引](docs/UI-DESIGN-V5/DESIGN-VISION.md)

- Recovery R3.1 重排十二页共用的工程导航。驾驶舱首屏展示待办与现场问题，知识库按需打开筛选和文件预览。窄窗口默认收起项目风险摘要和 AI 会话历史。验证中心直接列出当前项目的五类台账，双击即可打开对应记录列表。 [改版对照](docs/recovery-evidence/r31-layout-comparison.jpg) · [Windows 验收](docs/RECOVERY-ACCEPTANCE.md#recovery-r31)

- Recovery R1.6 改进 PLC Studio 的离线审阅。工程树中的 SCL 对象显示自己的诊断，从诊断行可定位到导入时的文件、程序块和原文字符。紧凑窗口可切换正文与引用、收起需求输入并返回代码。 [操作与验收](docs/RECOVERY-ACCEPTANCE.md#recovery-r16)

- Recovery R1.5 智能桌面按窗口实际 DPI 分配文件与项目详情的宽度，恢复手动偏好并完整显示 AI 入口。修复数据目录检测可能删除已有 `.write-probe` 文件的问题。便携包补齐文档依赖脚本，增加针对交付 ZIP 的独立启动验收。 [整改与验证](docs/RECOVERY-ACCEPTANCE.md#recovery-r15)

- Recovery R1 恢复驾驶舱和智能桌面的一键工程软件启动、搜索直达键、桌面模式和视图重启恢复。增加独立 Explorer 图标恢复和真实 Shell 打开结果。AI 分开聊天、资料分析、任务执行，经授权在本机读取附件正文并显示来源，用实际任务 ID 展示执行步骤和终态。150% 缩放的回复裁切已修复。 [原生验收](docs/RECOVERY-ACCEPTANCE.md#recovery-r1) · [12 页及 A/B 预览](docs/RECOVERY-R1-UI-REVIEW.md)

- Recovery R0.2 在独立分支暂停原定新增功能。AI 新对话可立即输入，驾驶舱定位所选任务或事件，工程桌面按项目显示最近文件。Ctrl+F 聚焦桌面筛选，输入中的文本编辑与文件快捷键按焦点处理。已核对 Windows 安装、回退和深浅色页面。 [R0 审查](docs/RECOVERY-AUDIT.md) · [验收和下载](docs/RECOVERY-ACCEPTANCE.md)

- alpha.6.4 修复实机反馈中的 AI 输入区和工程驾驶舱。按窗口高度保留多行输入和回复空间，空任务区按内容收缩，长事件可在页面内阅读。每档原生 DPI 的检查日志须通过后才开始打包。 [三档 DPI 日志与截图](https://github.com/zong-technology/DeskBox/actions/runs/47004815346/artifacts/15672152265)

- alpha.6.3 支持项目本机文件变化触发检索预演。显式启停、合并连续变化，并在回执显示触发来源。 [项目文件触发](docs/V5-ALPHA6-FILE-TRIGGERS.md)

- alpha.6.2 增加项目工作流、文件清单预演和人工执行、按项目隔离的持久化回执。 [操作与验收](docs/V5-ALPHA6-PROJECT-WORKFLOWS.md)

- alpha.6.1 支持项目授权的定时日报、周报草稿和真实回执。计划按固定项目目录出件，处理同一周期去重、文件冲突、应用中断及损坏回退。Windows 专项 28 项及旧工作流回归 23 项通过。 [使用与验收](docs/V5-ALPHA6-REPORT-SCHEDULES.md)

- alpha.5.9 在项目中心新增工程日报与周报草稿。按当地日历日或自然周汇总实际任务完成时间、现场事件更新、验证执行及当前风险，预览后保存 Word。Windows 专项通过 30 项，三档 DPI 的工程上下文各通过 197 项。 [操作与验收](docs/V5-ALPHA5-WORK-REPORTS.md)

- alpha.5.8 增加项目内故障案例搜索、版本绑定的人工复核、仪表及归档证据反查、Word 报告草稿和本地 AI 只读查询。复核随事件修订失效，台账支持上一版和应用备份恢复。Windows 运行 `46600890914` 验证案例 39 项、三档 DPI 下工程上下文各 185 项。 [操作与验收](docs/V5-ALPHA5-FAULT-CASES.md) · [包与哈希](docs/V5-BUILD-PROVENANCE.md#alpha58-故障案例库候选-sha-256)

- alpha.5.7 增加工程截图、区域圈选、矩形／箭头／步骤编号／文字和遮挡，复用验证证据库保存原图与独立标注副本。支持测试执行和现场事件关联、剪贴板复制、哈希校验及证据导出。Windows 运行 `46574887332` 通过截图 34 项、三档 DPI 原生工程上下文各 172 项和安装回退 85 项。 [产物与哈希](docs/V5-BUILD-PROVENANCE.md#alpha57-工程截图证据候选-sha-256)

- alpha.5.6 扩展本地工程文档检索：超过100份资料时支持项目范围内安全游标续查，完整保留每批全部命中；结果窗和搜索页均可继续，续查支持取消、工程隔离及失效游标诊断。Windows 运行 `46559361964` 通过服务 18/18、96/120/144 DPI 原生 UI 各 160 项，以及安装与回退 85 项；构建和 SHA-256 见 `docs/V5-BUILD-PROVENANCE.md`。

- alpha.5.5 Windows 工作流 `46472474963` 对应源码 `622dd33` 全部通过：知识检索服务 10/10、三个 DPI 下上下文 UI 各 152 项、安装与原生检查 85/138 项。安装器、便携 ZIP 和内置程序 SHA-256 已复核并写入构建证据；便携 ZIP 独立启动和 2K/4K 屏幕保持未验收。

- alpha.5.5 增加项目内本地工程文档正文检索，支持空格分隔多词的确定性排序、页/段落/表格/行引用、摘录、文件 SHA-256、异步取消和项目隔离。
- 修复 Windows 文档解析子进程对 UTF-8 BOM 请求的兼容，增加真实 stdin 管道夹具验证。
- 修复选择当前工程后正文检索入口仍保持禁用的问题，并由原生 UI 上下文验收覆盖。
- 更新 Windows 安装说明和 alpha.5.5 发布说明；原生安装验收通过后生成便携 ZIP、清单及包含 EXE/安装器/便携包的 SHA-256 文件。
- alpha.5.4 新增 PI/UFL 离线分析。支持历史数据分隔文本预览、列与时区映射、数据质量和趋势样本、UFL 定义静态检查及带来源的报告。
- alpha.5.3 新增离线通信资料台账。Modbus RTU/TCP 寄存器资料和 OPC UA NodeId 支持导入校验、工程 Tag 引用、来源定位、版本差异及恢复。
- alpha.5.2 支持仪表与同项目现场事件、验证需求、测试用例、执行记录、归档证据及偏差建立双向查询。关联保存来源 ID、建立时的版本和撤回历史，支持备份及恢复。
- alpha.5.1 加入当前工程的校准到期提醒。通知实时汇总 30 天内到期、今日到期和逾期，保留清理状态并可直接打开筛选后的台账。

- 增加 alpha.5 首批仪表资产功能，接通项目仪表台账、Tag 关联、手册、校准维护、证明附件核验、到期筛选、双格式导出及恢复。 [仪表指南](docs/V5-ALPHA5-INSTRUMENTS.md)
- 新增 ECO × DeskBox 通信协议 V1.0 草案、JSON Schema、示例与进程内契约测试。正式传输与双方联调待确认。
- 增补 DeskBox 长期持续开发规范 V1.0，记录独立操作、工程安全及 ECO 可选接入的接口现状、缺口与验收顺序。本次变更范围为项目文档。
- 将通用软件开发规范 V2.0、DeskBox 项目边界与后续上下文索引纳入仓库。此项只涉及文档。

## 5.0.0-alpha.4

- 新增验证计划、需求导入和修订、RTM、风险和测试方案。测试执行保留当时的用例和步骤版本。
- 新增按项目归档的证据、衍生版本、SHA-256 校验与恢复，以及偏差、复验和人工审核。通过复验后原执行的开放偏差继续保留在 RTM。
- 新增基线、变更影响、业务统计及 XLSX／DOCX 草稿输出。验证查询在本机运行。既有验证进度及工程资料服务继续保留。
- [验证指南](docs/V5-ALPHA4-GUIDE.md) · [Windows 原生验收](docs/V5-ALPHA4-VERIFICATION.md)

## 5.0.0-alpha.3

- 新增 PLC 与 FHX 离线资料分析、统一 Tag 与工程差异，以及按权限联动的 Agent/MCP 调用。 [验收](docs/V5-ALPHA3-VERIFICATION.md)

## 5.0.0-alpha.2

- 独立 Agent Runtime、第三方 MCP Gateway、任务状态、项目隔离与受控权限。 [验收](docs/V5-ALPHA2-VERIFICATION.md)

## 5.0.0-alpha.1

- 增量建立 V5 工程上下文、导航和工程入口，覆盖安装回退和主要页面。 [验收](docs/V5-P0-VERIFICATION.md)
