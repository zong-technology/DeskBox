# DeskBox Recovery R0 审查

R1 沿用下面的 28 项 R0 编号与历史取证。当前功能、原生界面、入口及剩余缺口分别在 [产品功能符合度](RECOVERY-R1-CONFORMANCE.md) 与 [十二页 UI 审查](RECOVERY-R1-UI-REVIEW.md) 维护。历史描述对应各行的来源版本。

## 结论

已登记 28 项整改问题，高 15 项、中 13 项。R0 处理 4 项高严重度缺陷和 1 项下载说明问题，23 项进入后续阶段。包含证实的路径退化、当前产品缺陷及可定位的继承技术债。现有证据能确认部分工作步骤加长、操作对象丢失和工程上下文不一致。历史版本同机耗时仍待采样。

- 对照基线为远端 `codex/deskbox-v5-p0` 的 `7758d5d`，Windows 原始受测源码为 `612bf2b`，产品版本为 `5.0.0-alpha.6.4`。默认分支为 `bc9f0ed`。2026-12-03 核对了 39 个远端标签和 39 条发布记录，其中 33 条为 Windows V2/V4。最新公开 Windows Release 是 V4.3 alpha.3，V5 Windows 候选通过 Actions 交付。
- 对照源码、分支和可取回的 Windows 产物。V2.1 比较已安装 .1 和后续 .13 的源码、报告及语音画面。V3 复查最早导入提交、经典布局实现和其后版本实际绘制的三场景。V4.1 审查导出稿与源代码映射，V4.2/4.3 查实可下载的原生 TIA 证据。V5 对照 alpha.1–alpha.6.4 各阶段提交及关键验收。 [功能矩阵](RECOVERY-FUNCTION-MATRIX.md)
- 本轮云端没有访问用户工程电脑，无法确定照片中的安装 SHA、显示缩放、运行数据或旧版私有备份。比较截图采用隔离项目。原始 V3 和 V4.0 独立安装版、在线 Figma 原型连线及缺失的历史日志明确列为缺证。

## 产品偏离的来源

1. 参考 Shell 把原先默认就能使用的工程启动台移到了工程驾驶舱的下一层。主导航改成按业务模块分类。部分旧入口仍使用原路由，工程台账增加后也缺少按使用频率组织的二级入口。见 DBX-D02、DBX-T04、DBX-U03。
2. 工程项目范围在业务和数据层逐步升级，桌面、工作记录及工程工具仍有自行取数的旧路径。列表激活只传页面名时，用户需要重新定位具体记录。见 DBX-D01、DBX-T06、DBX-R01。
3. V5 继续复用早期 WinForms Shell、宽度固定的手绘控件及同步装载。既有截图证明紧凑高 DPI 下入口和标签受限。同步 I/O 的强度以同机测量解释。见 DBX-U01/U02、DBX-P01/P02。
4. AI 增加任务编排和日志，但回复界面仍从对话文本推断好坏。部分可直接执行的本地任务缺少入口或能力与配置反馈。见 DBX-A02/A03/A05。
5. README 将历史预览、下载与开发来源同时称作最新，用户可能取得早于 V5 的软件。见 DBX-R02。

高严重度涉及核心路径失效、项目边界、误判或数据/工作丢失风险。中严重度涉及额外步骤、信息可读性、联动不一致或已定位但仍待量化的影响。截图、源码和现场等待测项以各行说明为准。

## 直接影响日常操作的问题

| 编号 | 模块及严重度 | 历史与当前表现 | 原因和出处 | 整改与验收 |
| --- | --- | --- | --- | --- |
| DBX-R01 | 驾驶舱记录定位 · 高 | V4 默认工作台展示工程启动入口。V5 驾驶舱增加到期任务、未关闭事件和最近工作；alpha.6.4 按 Enter 跳往目标页面，失去已选项。最近文件也只转到搜索页。 | 点击只带 route，目标页默认选择首项。 [基线实现](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceEngineering.cs#L42-L55) | R0 通过当前项目和稳定记录 ID 选中原任务或事件，最近文件复核授权路径后打开。用同名第二条、刷新、切项目验证。 |
| DBX-R02 | 版本与下载 · 中 | alpha.6.4 已通过 Windows 候选验收。README 一处指向 alpha.5.1，另两处称 V4.2 或 V2.13 为当前安装入口，并指向历史语音分支。 | 文档在多次交付后累积历史入口。 [原 README](https://github.com/zong-technology/DeskBox/blob/7758d5d/README.md) | R0 分清已验收 V5、公开 V4 预发行、Recovery 候选及审查分支，包与 Windows 受测 SHA 按验收记录核对。 |

## 实施状态

R1 优先处理启动、显示设置、安全回执和紧凑窗交互。12 个一级页面已独立复看深浅主题与高 DPI 界面。R1.1 原生回归发现 150% 下 AI 最后一条回复裁切，R1.2 调整后通过。最终 R1.4 有实际目录与文件启动、两次独立进程恢复偏好、Explorer 接管恢复及原生安装回退证据。 [R1 原生证据](RECOVERY-ACCEPTANCE.md#recovery-r1) · [符合度](RECOVERY-R1-CONFORMANCE.md)

| 问题 | R1 改动与已核实证据 |
| --- | --- |
| DBX-D02、DBX-T04 | 驾驶舱、智能桌面直接提供 TIA Portal、WinCC、DeltaV、Kepware，配置沿用。工具矩阵进入实际启动台。桌面从真实本机测试进程检验启动与正确映射。 [启动器](../src/UI/ReferenceProjects.cs) · [截图对照](recovery-evidence/r1-launch-search.jpg) |
| DBX-D03 | 按用户最后选择保留桌面／工程模式、分类和视图，两套 Shell 共享明确设置；旧存储字段缺省时原默认值生效。原生重启结果见阶段报告。 [设置字段](../src/Core/Models.cs) · [入口](../src/UI/MainForm.cs) |
| DBX-D04 | 由独立进程维护 Explorer 图标显示。仅恢复接管前可见且被标记的原窗口；系统显示偏好只读。实际恢复环境在验收里单列。 [图标管理](../src/Native/DesktopIconTakeover.cs) · [隔离测试](../tools/recovery-desktop-accept.cs) |
| DBX-U01、DBX-U02 | `Ctrl+Shift+F`、自适应搜索入口、按字体计算的桌面操作条和知识检索按钮。原生全项目查询命中实际文件。 [全局搜索](../src/UI/ReferenceWorkspace.cs) · [文件检索](../src/UI/Views/SearchView.cs) |
| DBX-U04、DBX-U05 | 按字体设置阶段图高度、滚动多项阶段，校正浅色流程文字。 [进度](../src/UI/ReferencePortfolio.cs) · [流程控件](../src/UI/Views/ValidationFlowControl.cs) |
| DBX-A02 至 DBX-A05 | 聊天、资料分析和任务执行有独立状态；本机附件读取返回原文位置及哈希，模型受限时提前说明；工具状态对应持久化任务 ID。150% 修复原图和实际回执保留。 [执行服务](../src/Application/AgentRuntime.cs) · [会话控件](../src/UI/Views/ChatView.cs) · [对照](recovery-evidence/r1-ai-receipts.jpg) |
| DBX-T03、DBX-T06 | 提示授权工程范围；工具矩阵在提交验证任务时传入当前项目服务，按稳定 ID 存取。历史绑定、草稿和 FHX 编码继续跟踪。 [TIA 工作台](../src/UI/Views/TiaEngineerView.cs) · [工具矩阵](../src/UI/ReferenceToolStudio.cs) |

R0 已提交 DBX-D01、DBX-D05、DBX-A01、DBX-R01 的定向修复，并更新 DBX-R02 的下载文档。回归结论以[验收记录](RECOVERY-ACCEPTANCE.md)为准。其余问题按 [R1–R4 路线](RECOVERY-ROADMAP.md)处理。

## 智能桌面、文件操作、工作台与搜索

### 版本与证据范围

| 标签 | 核对结果 | 运行证据 |
| --- | --- | --- |
| V2.1 | 检查 `v2.1.0-hologram.1`（`b88773b`）与 `v2.1.0-hologram.13`（`aea5454`）源码。后者的程序集版本实际为 `2.1.0-hologram.13`。 | 下载并读取 .13 的 [安装报告](https://github.com/zong-technology/DeskBox/releases/download/v2.1.0-hologram.13/INSTALL-TEST-REPORT.md)。报告注明隔离环境运行安装 EXE，核验其哈希与正常退出，并检查 96 DPI 的 1600×900、1280×800、1024×768 和键盘导航。对应 [Windows 运行](https://github.com/zong-technology/DeskBox/actions/runs/44266074496) 的制品接口返回 0 项，原生截图未取得。 |
| V3 界面 | 远端没有 V3 tag。最早可达导入 `bc9f0ed` 含实际 `ReferenceWorkspace`、`ReferenceDashboard`、`MainForm`、`IconBoard` 实现以及 `docs/V3-0.6.0-STATUS.md` 和 `tools/patch-mainform-v3.js`。此导入包含后续设计，无法按 SHA 把它定为独立 0.6.0 安装版。 | V3 状态文档记载 `shots/v3-review` 和私有交付目录中的已安装机截图。对应文件未纳入该提交。三种主页的 `docs/visual-targets/*.png` 是视觉目标。逐像素或操作时间对照待补。 |
| V4.0–V4.3 | 未找到独立 V4.0 tag 和可定位到本次工作区的安装证据。V4.1 以 `bc9f0ed` 的实际 WinForms 路由和 29 张设计稿对应页核对。V4.2 检查 `3308e29`（`4.2.0-tia.3`）以及 `b46b2b6`（`4.2.2-ui.11-evidence`）；V4.3 检查 `b1fcfd7`（`4.3.0-alpha.3`）至 `1930b40`（V5 开发前的 `4.3.0-alpha.7`）。 | 从 [V4.1 预览 ZIP](https://github.com/zong-technology/DeskBox/blob/b1fcfd73fbbd98d10695be3379014f8b29fdbf03/design/DeskBox-V4.1-29-Previews-Final.zip) 实看 01 智能桌面、02 工程工作区、06 文件中心，均为设计稿。可下载 V4.3 [安装报告与 TIA 截图](https://github.com/zong-technology/DeskBox/releases/tag/v4.3.0-alpha.3)。这些 TIA 证据未覆盖桌面真实文件操作。 |
| V5 alpha.6.4 | 已验收源码 `612bf2b`，基线文档 `7758d5d`。对照中运行截图来自 [Windows 安装验收 ZIP](https://github.com/zong-technology/DeskBox/actions/runs/47004815346/artifacts/15672455620)。 | 实看已安装 1600×900、96 DPI 下的 `desktop.png`、`home.png`、`search.png`，来自隔离合成项目。该组合用于核对控件入口和真实布局。跨历史版本同机耗时、实机用户数据、多屏和 2K 仍需重测。 |

### 问题记录

| 编号 | 模块与严重等级 | 历史与当前表现 | 原因及源码 | 整改与验收 |
| --- | --- | --- | --- | --- |
| DBX-D01 | 智能桌面项目边界 · 高 | V2 参考桌面没有全局项目隔离合同。V5 已建立稳定项目范围，任务与检索承诺随项目切换。alpha.6.4 智能桌面右侧换项目后可能保留旧数据，最近文件列表可列出另一个项目文件，按 Enter 可直接打开。具有唯一历史项目名称的任务在任务页能查到，桌面待办却缺失。问题可直接从数据来源和事件回调复现。 | `612bf2b:src/UI/MainForm.cs:791–797,876–906,1534–1576`。最近文件读取全局 `_library.Recent`，激活直接打开；任务比较原始 `task.Project` 与项目 ID；切换回调没有刷新桌面右栏。边界服务已支持 `CanAccessPath`、`IncludesTask` 和嵌套项目隔离。 | R0 已改为在选中项目的工程模式过滤最近文件并在打开前重验路径，任务沿用 `IncludesTask`，项目切换立即刷新。Windows 桌面模式继续提供全局历史。使用 A 项目及其目录内的 B 项目，验证 A/B、合法历史任务、切换模式、陈旧条目拦截及数据格式兼容。 |
| DBX-D02 | 软件启动与工程工具 · 中 | V2.1.0-hologram.13 和 V4.3 参考 Shell 以工程工作区启动，可直接按 TIA Portal、WinCC、DeltaV 或 Kepware。V5 alpha.6.4 开到工程驾驶舱，先点击「工程启动台」再点软件。已配置软件的默认启动路径从 1 次点击增至 2 次，启动能力保留。 | `aea5454:src/UI/ReferenceWorkspace.cs:53,108`、`src/UI/ReferenceOperationsDesk.cs:30–60`，V4.3 路由沿用历史入口。当前 `612bf2b:src/UI/ReferenceWorkspace.cs:279–280` 将驾驶舱和启动台分开，`src/UI/ReferenceEngineering.cs:21–26` 提供跳转。当前安装截图可见跳转按钮。 | R1 给软件启动及常用确定性计算一个直接入口，避免再复制一套应用配置；保留原启动台与命令面板。以已配置的非生产测试程序核验一次点击成功运行真实进程，并记录同机首开与二次启动时间。 |
| DBX-D03 | 桌面模式与分类偏好 · 中 | V2、V4 和 alpha.6.4 均有两种行为。经典桌面经持久设置控制工程分组与侧栏，参考 Shell 用临时字段切换。重启后参考桌面回到工程分组与默认折叠分类，用户需再切换。历史继承缺陷。 | `aea5454:src/UI/MainForm.cs:358,692,696` 与 `612bf2b:src/UI/MainForm.cs:329–375,708,735–748`。经典调用 `IconBoard.SetEngineeringMode` 和 `SaveSettingsOnly`；参考页面的切换只设置 `_referenceEngineering`、`_referenceCategories`。 | R1 复用现有兼容配置或定义明确的每模式偏好，合并状态来源。验证改成列表、切普通桌面与分类后重启，配置与恢复保持一致，旧 JSON 和旧版回退仍可读。 |
| DBX-D04 | Explorer 图标接管恢复 · 高 | V2 和 alpha.6.4 的正常退出均有恢复路径。强制终止 DeskBox 时恢复机制未建立；源码无法保障 Explorer 的图标重新出现。V2 安装报告只验证正常退出。当前安装测试显式关闭图标接管。暂无实际强退重现，列为高影响机制缺口。 | `aea5454:src/Program.cs:132–145`，`612bf2b:src/Program.cs:145–159`，`src/UI/MainForm.cs:2030–2066,2197–2223`，`src/Native/Win32.cs:199–208`。通过 `ShowWindow` 改的是 Explorer 所属窗口。正常退出后恢复，未处理异常回调只记录日志。 `tools/setup-accept.ps1:54` 的 `TakeoverIcons=$false`。 | R1 或 R4 在隔离 Windows 桌面验证正常退出、强杀进程、Explorer 重启、再次启动与用户原先隐藏图标设置。设计恢复时记录接管前状态，确认只恢复 DeskBox 接管造成的改变。 |
| DBX-D05 | 智能桌面 Ctrl+F · 高 | 经典模式能定位筛选框。V2、V4 和 alpha.6.4 的参考 Shell 都有可见的目录筛选框，但 Ctrl+F 仍聚焦隐藏的经典控件；输入框聚焦时，窗体还可能截获 Delete 和 Backspace 等编辑按键。历史继承缺陷。 | `612bf2b:src/UI/MainForm.cs:750–762,930–943,2400–2418`。目录过滤的两个输入用事件同步数据，前台焦点没有随 Shell 切换。V2/V4 同名事件处理亦固定指向 `_search`。 | R0 使 Ctrl+F 在参考桌面聚焦可见过滤框并全选文本。目录筛选输入编辑时，Backspace 和 Delete 交给输入框，桌面画板聚焦时 Ctrl+A 仍可全选文件。用真实按键验证焦点、选区、文件路径与画板选中状态。 |

## AI、语音、MCP 和 ECO

下列发现以 Windows 验收源码 `612bf2b` 为基线。历史以版本标签与文件内容为准。V2.1.0-hologram.13 的 [发布页](https://github.com/zong-technology/DeskBox/releases/tag/v2.1.0-hologram.13) 提供 `INSTALL-TEST-REPORT.md` 和 800×500、90 帧的原生语音动图，带合成任务请求字幕。安装报告对应 `aea5454` 和 [Windows 运行](https://github.com/zong-technology/DeskBox/actions/runs/44266074496)。历史运行目前无可下载 Actions 截图库，文字 AI 比较以源码为主。导入提交 `bc9f0ed` 的 `docs/design-qa-legacy-three-layouts.md` 记录 V3 三布局所用的原生截图路径及视觉阻塞，其中列出的 `shots/visual-review/v30-home-*.png` 不在该提交树中。`docs/visual-targets/*.png` 与 `design/DeskBox-V4.1-29-Previews-Final.zip` 的 05-AI 页是参考稿。V4.3.0-alpha.3 的发布截图可核对博图语音和操作布局。V5 原生图来自 [alpha.6.4 安装验收](https://github.com/zong-technology/DeskBox/actions/runs/47004815346) 的 `ui-qa-*/requested-dpi-96-1600x900/ai.png` 和三档 DPI 上下文验收的 `ai-compose-*.png`。图片中的数据是测试夹具。

| 编号 | 模块与严重度 | 历史表现与当前证据 | 原因 | 整改与验收 |
| --- | --- | --- | --- | --- |
| DBX-A01 | AI 首次操作 / 高 / P0 | V2 源码将编辑器停靠底部，顶端“智能中枢”还可点按聚焦。`612bf2b` 版进入页面会聚焦，点“新对话”只创建会话，光标仍取决于当前焦点。已安装 1600×900 画面里引导在中间区顶部，输入框位于底部，两处相隔大段空白。现有测试显式调用 `input.Focus()`，未从“新对话”验证焦点。 [V2 ChatView](https://github.com/zong-technology/DeskBox/blob/aea5454/src/UI/Views/ChatView.cs#L298-L306) · [V5 ChatView](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/ChatView.cs#L319-L329) · [V5 按钮](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceServices.cs#L38-L53) | 启动态和有回复态共享固定底栏，空态另占据输出面板。新建按钮缺少明确焦点交接。同项目切换前后共用输入框，旧稿可能呈现在另一个会话。 | R0/R1 让空会话直接可输入，首次发送后正文位于输入框上方，草稿跟随会话。原生验收从“新对话”按 Enter 触发，直接输入，不显式用测试调用聚焦修饰结果。核对 Shift+Enter、历史切换、跨项目、96/120/144 DPI 与短窗口。 |
| DBX-A02 | AI 执行回执 / 高 / P0 | V2 的工具执行卡已有成败，V5 进一步持久化分步任务。R0 用回环 SSE Fixture 复现工具因权限被拒绝后模型输出最终文字。实际任务为 `partial/tool_failed`，工具卡有失败记录，最后一条 assistant 消息无 Error。依据当前 UI 分支，这组数据会显示“回复完成”。失败回执实测于 Linux／Mono，原生条幅效果是源码推导。 [AgentRuntime](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Application/AgentRuntime.cs#L212-L241) · [ChatService](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Ai/ChatService.cs#L408-L445) · [ChatView](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/ChatView.cs#L399-L425) | UI 以最近的 assistant 文字推导终态，未使用持久化任务结论。 | R2 在会话内显示对应 run ID、步骤和终态。拒绝后有最终文字仍显示工具未执行或部分完成，保留实际失败结果；涵盖成功、拒绝、超时、取消、重启后查看和两项目隔离。 |
| DBX-A03 | 无模型时的附件操作 / 高 / P0 | V2 未配置提供方会直接引导前往设置，已配置时源码用模型与工具调用。V5 无模型增加了确定性本地文件名检索和工具。当前选择有效附件后统一写入 `doc.read` 自然语言提示称“点击发送后开始读取”。R0 用真实合成 .txt、同一附加路径与提示、项目授权打开，未设置模型时得到 `local/succeeded/file-name-index`，未读取已知正文标记。历史没有证据表明 V2 聊天曾承诺同一离线附件功能。 [历史提示](https://github.com/zong-technology/DeskBox/blob/aea5454/src/Ai/ChatService.cs#L300-L310) · [V5 选择附件](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/ChatView.cs#L462-L475) · [V5 本地分发](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Application/AgentRuntime.cs#L282-L314) | 附件动作只填充对话内容，分发器按文本走文件名查询。当前运行模式与可用工具未在输入前说明。 | R2 复用授权读取服务提供明确本地查看动作，区分直接读取、文件名检索和依赖模型的分析。复验同名文件跨项目、无模型文件正文、拒绝访问、取消和禁止外发。 |
| DBX-A04 | 会话模型可发现性 / 中 / P1 | V2 工程 shell 对已启用服务商一键选择，另有直接设置入口。当前常用模型从输入区“选择模型”打开菜单再选，最少两次操作，项目未允许外部模型时也会列出所有已启用项。后端仍会阻断外发并以本地模式处理。 [V2 工程页](https://github.com/zong-technology/DeskBox/blob/aea5454/src/UI/ReferenceServices.cs#L26-L37) · [当前菜单](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/ChatView.cs#L283-L305) · [执行边界](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Application/AgentRuntime.cs#L46-L72) | 模型配置、会话选择和实际允许运行的模式是分开的状态。菜单减少占宽，也隐藏了可用性和设置入口。 | R2 明确展示当前实际可运行的模式、使用的模型和受阻原因。记录零／一／多服务商切换步骤。项目未授权时不出网并在发送前告知限制。 |
| DBX-A05 | 聊天、工程分析、任务执行语义 / 中 / P0 | V2 文字和语音已能调用真实注册工具，文字依赖工具代码块。V5 逐步实现运行记录、只读 MCP 探测和授权调用。当前对话共用 Send 路径，执行记录在历史栏底部单独打开；模型文字协议依旧解析代码块。 `AiClient` 读取文本 delta，原生 `tool_calls` 未在此处理。未发现商业提供方通过同类交互的可复跑对比。 [历史工具调用](https://github.com/zong-technology/DeskBox/blob/aea5454/src/Ai/ChatService.cs#L395-L425) · [当前文字流](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Ai/AiClient.cs#L403-L441) · [运行记录入口](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/ChatView.cs#L124-L136) | 用户意图未建模为显式交互方式，执行授权与结果提示主要发生在发送以后。 | R2 用明确流程区分聊、分析、执行。读结果须可追溯，任务未执行时给出直接说明。保留明确许可、Schema、项目和使用环境边界。仅在产品用例证实需要时增加原生工具协议并验证各提供方。 |

## TIA、DCS 与工程工具

审查了首个 TIA 工作台 6259515、V4.2.0 3308e29、V4.2.1 58bb4eb、V4.2.2 cfc0a28、V4.3 alpha.3 b1fcfd7、alpha.7 21e89d7 至 1930b40、V5 alpha.1 ae5c28e、alpha.3 f83fb71 和 V5 alpha.6.4 受测 612bf2b。所获历史未发现可独立核对的 V4.0／4.1 TIA 构建或截图。首个可定位的 TIA 源码快照标为 4.2.0-tia.1。 [最早版本字段](https://github.com/zong-technology/DeskBox/blob/6259515/src/AssemblyInfo.cs) · [最早工作台](https://github.com/zong-technology/DeskBox/blob/6259515/src/UI/Views/TiaEngineerView.cs)

打开 V4.3 alpha.3、V4.3 alpha.7 和 V5 alpha.6.4 三版已安装进程的六种状态原图，包括需求输入、分析、机架、拓扑、环境检查与助手收起。三组对照均使用 1920×1080、96 DPI。V4.3 alpha.7 改用底部需求区，V5 保留其五区域布局。三组带数据画面均可见工程树、机架与网络端点。实际安装 125%／150% 的证据覆盖主工作台和物理输入、中文粘贴；持证工程、拼音复合输入、2560×1440 与深浅色完整矩阵未验证。 [V4.3 alpha.3 安装截图](https://github.com/zong-technology/DeskBox/releases/download/v4.3.0-alpha.3/installed-tia-screenshots.zip) · [V4.3 alpha.7 安装构建](https://github.com/zong-technology/DeskBox/actions/runs/45555072419/artifacts/14994824519) · [V5 安装验证](https://github.com/zong-technology/DeskBox/actions/runs/47004815346/artifacts/15672455620)

| 编号 | 等级 | 历史表现与当前问题 | 位置与直接原因 | 整改及验收 |
| --- | --- | --- | --- | --- |
| DBX-T01 | 高 | V4.3 可在同一台电脑的 TIA 页找到显式保存的需求、编程历史及作业回执。升级到 V5 且保持已选项目时原资料仍在磁盘，项目 TIA 页仅查新的项目目录。退出项目回到全局工作区才可访问旧记录，界面缺少提示。 | V4.3 读 AppPaths，V5 改为稳定项目 ID 目录。全局模式保留原来的目录。 [V4 需求读写](https://github.com/zong-technology/DeskBox/blob/1930b40/src/UI/Views/TiaEngineerView.cs#L613-L635) · [V4 历史](https://github.com/zong-technology/DeskBox/blob/1930b40/src/UI/Views/TiaEngineerView.Programming.cs#L297-L319) · [V5 读写](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/TiaEngineerView.cs#L614-L636) · [V5 回执及路径](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/TiaEngineerView.cs#L1381-L1444) | 明示旧记录入口。有明确来源的历史经人工确认归属并只读核对，保留原字节与哈希。用旧版隔离测试档升级，A 可定位本项目旧记录，B 不能引用，无法判属的资料保留全局。 |
| DBX-T02 | 高 | V4.3 切工作区时保留同一 TIA 视图，未提交的输入还在。V5 切项目销毁视图，回原项目只读显式保存的需求。未保存文字与本次工作状态无法恢复。 | 草稿只在视图实例按 AI 环境保留，切换和同项目权限变更会失效。 [V4 主窗体](https://github.com/zong-technology/DeskBox/blob/1930b40/src/UI/MainForm.cs#L1444-L1456) · [V5 切换](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/MainForm.cs#L1534-L1575) · [V5 草稿](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/TiaEngineerView.cs#L614-L636) | 按 ProjectId 和 AI 环境隔离保留未提交文字。A 输入后切 B，无文字串入；再切回 A 恢复。旧后台操作继续取消，不能恢复未经重新授权的工程绑定。 |
| DBX-T03 | 高 | V4.3 alpha.7 枚举本机打开的独立 .ap20。V5 正确限定当前项目，但仅有异项目打开时仍报告「V20 无打开工程」并要求用户打开工程。 | 已授权范围过滤后的计数仍用全局状态文案。源码可复现，持证实测待办。 [枚举](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Engineering/Tia/TiaOpenness.cs#L511-L553) · [状态](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/TiaEngineerView.cs#L830-L857) | 区分无实例、当前范围无匹配及发现错误，提供工程绑定和离线导出入口。用夹具核对文案和不暴露异项目路径，持证 V20 另验实际附加及授权拒绝。 |
| DBX-T04 | 中 | V4.3 的「工程工具 → 软件启动台」直接进入实际软件启动台。V5 相同操作进入工程驾驶舱，用户需再点「工程启动台」。启动能力仍在。 | 原入口指向 home，真实启动台已移至 operations。 [旧菜单](https://github.com/zong-technology/DeskBox/blob/1930b40/src/UI/ReferenceToolStudio.cs#L59-L66) · [旧分发](https://github.com/zong-technology/DeskBox/blob/1930b40/src/UI/ReferenceWorkspace.cs#L111-L118) · [当前分发](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceWorkspace.cs#L275-L292) | 修正入口目标，用键盘与鼠标直达同一启动台。原本机路径可用，缺失及未配置状态明确。 |
| DBX-T05 | 中 | 经典工程工具可切换信号、PLC／Modbus、通信诊断及验证模板。现「现场工程 → 计算与诊断」只露出信号计算。通信诊断仍可从同级「工程工具 → 通信诊断」访问。V4.3 同名参考工作区已隐藏模式选择，现二级导航的名称使两条路径重复并误导。 | 备用工作区启用参考布局而隐藏原模式选择，未提供新的入口。 [工具切换](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/EngineeringToolkitView.cs#L24-L61) · [备用工作区](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceDashboard.cs#L54-L56) · [导航](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/EngineeringNavigation.cs#L24-L29) | 合成一个实际工具目录，旧路由映射对应分类。验收从现场工程进入 PLC／Modbus 及通信诊断。网络测试仅用回环服务。 |
| DBX-T06 | 高 | V4.3 的验证模板用系统名保存任务。V5 引入项目稳定 ID 和项目范围，「现场工程 → 工程工具 → 验证与记录 → 创建验证任务」仍写系统名，成功保存的条目可能在当前项目列表不可见。系统名碰巧等于另一项目启用兼容的旧名称时还存在误归属。 | 主工具目录直接构造控件，缺少当前项目服务注入，任务回落到系统名。 [构造](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceToolStudio.cs#L14-L23) · [归属](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/EngineeringToolkitView.cs#L274-L285) · [范围](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Engineering/ProjectContext.cs#L81-L91) | 复用正确工厂或补上下文注入。项目 A 下分别用与 A 不同及与 B 同名的系统名称创建，记录均属于 A ID，仅 A 可见。无项目时旧行为兼容。 |
| DBX-T07 | 中 | V5 新增 DeltaV 分析支持手工选 GB18030／Windows-1252，DCS 原文预览对同一份兼容导出可能报读取失败。属于 V5 实现一致性缺陷。 | 预览固定严格 UTF-8 加 BOM 检测，结构化解析有独立编码选择。 [原文](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceEngineering.cs#L485-L546) · [结构解析](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Application/EngineeringDocuments.cs#L208-L238) | 复用编码决策，显示编码、原文位置及预览限制。用 BOM、UTF-8、GB18030、1252 夹具对照原文和结构记录，厂商兼容仅用授权样本验收。 |

## 界面证据与全量一级页面盘点

本轮采用仓库 UI/UX Pro Max v2.15.0 的目标定位、可见焦点和可操作标签准则。现场照片用于理解用户报告，保持在原会话内。版本比较使用 Git 源码与隔离 Windows 截图归档。旧版本和 V5 的截图状态、数据量及实际 DPI 不同的场景只做定性比较。

| 历史或当前证据 | R0 实际核对 |
| --- | --- |
| V2 `v2.1.0-hologram.1/b88773b`、`v2.1.0-hologram.13/aea5454` | 两个标签的发布和源码可检查。下载 `.1` 的安装检查归档并核对 SHA-256 `70f5b7c2fe03683371a39f6ef08a092b44ca2c8b7a245c3de4c274dff3d776aa`。打开 1600×900／96 DPI 的 `home.png`、`desktop.png`、`ai.png`、`search.png` 与 1024×768 的 `projects.png`。已核对可见左栏名称、文件搜索、工作台入口、项目阶段、与旧三种风格相关的真实运行结果。 [V2 安装归档](https://github.com/zong-technology/DeskBox/actions/runs/43732494072/artifacts/14168239002) · [V2.13 Release](https://github.com/zong-technology/DeskBox/releases/tag/v2.1.0-hologram.13) |
| V3 / V4.0–4.1 | 远端未发现 `v3*`、`v4.0*`、`v4.1*` 标签。导入提交 `bc9f0ed` 的 `src/UI/Views/EngineerHomeView.cs`、`src/UI/ReferenceWorkspace.cs`、`src/UI/ReferenceOperationsDesk.cs` 与 `tools/render-v4-ui.cs` 可查。V2 和 V5 安装检查归档分别含各自运行二进制绘出的 `v30-home-{mission,focus,system}.png`、`v4-engineering-home.png` 与 `v4-aisi.png`。原始 V3/V4.0 独立安装二进制与 `shots/v3-review` 未发现。V4.1 ZIP 的 29 张图均能解码，复看前 12 页拼图。智能桌面以文件为主，工程工具以输入→结果为主，自动化把关系放在画布，任务提醒使用列表与月历。与三张经典布局目标图一并列为设计证据。旧报告记录在线 Figma 套餐限额。此次核对仓库导出稿，在线原型连线、Frame 版本及变量待核实。 [V3 历史记录](V3-0.6.0-STATUS.md) · [V4.1 映射](V4.1-IMPLEMENTATION.md) · [29 张预览](../design/DeskBox-V4.1-29-Previews-Final.zip) · [经典布局对照记录](design-qa-legacy-three-layouts.md) |
| V4.2–4.3 | 当前可见 Windows Releases 最新为 `v4.3.0-alpha.3/b1fcfd7`。逐页检查发布的 `tia-workbench-1600.png`，文件实测 1600×900，画面包含离线资料树、SCL 编辑器、等待审核和本地草稿回执。旧图使用已导入资料，V5 集合中的 TIA 一级入口截图使用未加载工程的状态，画面差异不说明编辑功能丢失。 [V4.2 前后对照](https://github.com/zong-technology/DeskBox/releases/tag/v4.2.2-ui.11-evidence) · [V4.3 原生图](https://github.com/zong-technology/DeskBox/releases/download/v4.3.0-alpha.3/tia-workbench-1600.png) |
| V5 alpha.6.4 `612bf2b` | 核对原生归档 SHA-256 `1d55281f1fa60a32f4a6d083209d28f297f23a16b3980ac4ddc3acb4a724477c`。108 张一级视图的文件尺寸与文件名前缀相符。手工复看 1366×768/144 DPI 及 1920×1080/96 DPI 各 12 页，按定性问题查看原图。安装归档用于对比同为 1600×900/96 DPI 的 V2 和 V5 窗口渲染。现有资料均为深色，三档 DPI 的 2560×1440 与 3840×2160 捕获被运行器 1920×1080 实际显示空间限制。 [当前原生界面与日志](https://github.com/zong-technology/DeskBox/actions/runs/47004815346/artifacts/15672152265) · [安装验收](https://github.com/zong-technology/DeskBox/actions/runs/47004815346/artifacts/15672455620) |

### 一级页面证据及高保真布局提案清单

截图均可在上方当前原生归档以 `1366x768-dpi144-<路由>.png` 和 `1920x1080-dpi96-<路由>.png` 找到。两种画面内容为已运行软件。下表末列是供 R3 高保真预览的验证重点，最终风格待选定。

| 路由 | 画面可复核内容 | 后续布局验证重点 |
| --- | --- | --- |
| `home` 工程驾驶舱 | 工程进度、近期任务、事件。短高窗口需滚动到最近文件及工作记录。 | 当前事项与源记录优先，次要服务摘要精简。分别展示空状态、正常项目和多任务。 |
| `desktop` 智能桌面 | 实际文件夹与工程文件，切换模式和文件操作栏。150% 下多项短动作出现省略号。 | 文件区域优先。视图、返回、上一级与筛选一眼区分，右侧工作辅助可折叠。 |
| `projects` 项目中心 | 项目选择、列表、统计和进度。150% 下八阶段名称与数值重叠。 | 把阶段表和详细面板置于可读布局，支持窄窗和长项目名。 |
| `tia` PLC Studio | 离线未加载状态、提示、工程需求及诊断，短高窗口中编辑器纵向空间有限。 | 分别预览未绑定、离线导出装载、诊断失败和处理中，保留工程树与编辑器的连续关系。 |
| `dcs` DCS Studio | 解析、设置源目录、PI/UFL 分析入口，本项目无 DeltaV 导出文件。 | 离线文件目录与选中记录是主区域，实测缺目录、合法导出、未知结构。 |
| `validation` 验证中心 | 项目阶段图、工作台入口及资料配置，滚动可继续阅读长图。 | 确定实际工作起点，历史进度图作独立视图，用有任务或无任务的项目验证。 |
| `incidents` 现场工程 | 状态汇总、两条记录与调查详情，紧凑尺寸下处理动作被截为「查看／处…」「关联仪…」等。 | 工作流视图以选中记录、责任和处理动作优先，事件服务维持。 |
| `ai` AI 工程中心 | 合成项目中的真实本地确定性回复、输入区、历史及上下文。 | 分别预览聊天、项目工程分析和运行任务，清楚标识权限和真实回执。 |
| `search` 工程知识库 | 当前项目、真实搜索结果、目录和预览区域。150% 下「工程文档正文检索」显示为「工程文档正…」。 | 让正文与文件名搜索可辨，长名称与源定位可用，保留预览空间。 |
| `automation` 自动化中心 | 持久化工作流、预演节点、执行结果和文件触发配置。 | 按预演→确认→结果展示，区分后台运行、失败与真实写入。 |
| `mobile` 移动协同 | LAN 离线、云未登录、待上传数、设备列表。 | 先展示连接原因与下一步，再放信任设备与配对。 |
| `settings` 系统设置 | 主题下拉、颜色、图标尺寸和行为配置。 | 明确系统主题跟随、手动主题覆盖与预览，保留隐私、数据和安装入口。 |

### 已定位的界面问题

| 编号 | 模块／严重度 | 历史和当前表现、原因与证据 | 整改与验收 |
| --- | --- | --- | --- |
| DBX-U01 | 全局搜索／高（P0） | V2 安装归档 1024×768/96 的查询字段可见，V2 和 V4.3 的旧 Shell 固定宽度的搜索字段可查。V5 的 `1366x768-dpi144-desktop.png` 等所有一级截图中全局字段隐藏，1920×1080/96 则可见。剩余宽度不足 415 逻辑像素时直接隐藏，项目选择器占用余下空间。页面搜索和命令面板仍可访问。证据支持当前高 DPI 路径退化，缺少同档旧图。 [历史 Shell](https://github.com/zong-technology/DeskBox/blob/b88773b/src/UI/ReferenceWorkspace.cs#L73) · [当前 Shell](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceWorkspace.cs#L140) | 紧凑顶栏始终提供可见的「搜索」控制，宽窗可直接输入，加一个明确键盘直达路径。1366×768/150% 在任意主页面启动搜索，输入一次关键词便能查看作用域内实际文件，验证切换项目后清空或重新限定旧查询。记录鼠标与键盘两条路径和耗时。 |
| DBX-U02 | 智能桌面与工具栏／高（P0） | V2 安装归档 1600×900/96 的「工程模式」「桌面模式」「返回」「上一级」「隐藏项」均可辨。当前 `1366x768-dpi144-desktop.png` 同行显示「工程…」「桌面…」「返…」「上…」「隐…」。同档事件和文件搜索也有被省略的关键动作。桌面动作使用 51–78 像素固定宽度，其他工具栏长期使用固定宽度配合尾部省略。150% 时字体变大但留给文字的宽度不足。操作仍有业务入口；此处为发现性和可读性缺陷。 [桌面动作](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/MainForm.cs#L732) · [按钮绘制](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/UiKit.cs#L74) · [检索布局](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/SearchView.cs#L55) | 按文字测量主要动作，手势固定为直接、键盘与鼠标可走通。对齐主题、DPI 后查看「返回」「上一级」「工程/桌面模式」「正文检索」完整标签，低频命令归入明确命名的更多菜单。1366×768/150 打开真实合成目录并返回，键盘可提交本地正文检索。 |
| DBX-U03 | 场景布局与主导航／中 | V3 经典 `EngineerHomeView` 设计、V2 和 V5 安装归档同尺寸的 `v30-home-focus.png` 等显示三个真实布局。V5 默认参考 Shell 的四个「工程工作模式」实际为跳页下拉，不能在驾驶舱直接切看上述布局。三种原布局可经「工具 → 切换经典模式」访问。工具菜单内的「经典项目总览」是独立的项目摘要页。V2 默认参考 Shell 为文字导航，V5 默认折叠，仅图标与工具提示。 [经典布局代码](https://github.com/zong-technology/DeskBox/blob/bc9f0ed/src/UI/Views/EngineerHomeView.cs#L154) · [V5 模式](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceWorkspace.cs#L131) · [现有入口](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceWorkspace.cs#L401) | 画面区分工作模式和页面跳转，高频工作台保留明确文字。预览三种受益场景和窄窗密度方案供选择。依次切换场景、验证各自布局和保持稳定的当前工程 ID，重启后验证用户选择。 |
| DBX-U04 | 项目阶段可读性／中 | V2 实际项目截图 1024×768/96 中八条名称和百分比分行可查。V5 `1366x768-dpi144-projects.png` 把八阶段画进不足两行文字高的区域，名称重叠、数值不可辨。两个版本已经使用同一剩余高度算法。当前基线纵向加入分区导航及更高字体时触发，结论限于实际复看的窗口状态。 [可用高度计算](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferencePortfolio.cs#L141) · [阶段绘制](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferencePortfolio.cs#L239) | 保证每行至少有效字体高度，空间不足时用同数据的滚动表或明确可展开入口。1366×768/150 使用同一项目样本逐一读取八条阶段及数值，正常、空数据和长项目名实测。 |
| DBX-U05 | 主题与实测矩阵／中，能力与证据缺口 | 手动 `daylight` 和三种深色选项存在。设置仅写入具体主题，`AppSettings` 默认 cyber，当前工作台未找到跟随 Windows 系统主题的读取和切换路径。历史归档以深色为主。R0.2 的实际浅色图显示验证流程的节点文字在白底反差偏低。流程渲染沿用浅亮强调色。当前缺证支持旧版自动跟随 Windows 的路径。 [浅色原生对照](recovery-evidence/r0-routes-light.jpg) · [流程绘制](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/ValidationFlowControl.cs#L61-L70) [主题设置](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/SettingsCenterView.cs#L348) · [调色板](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Palette.cs#L15) | 高保真阶段预览两种主题。原生 Windows 复测系统跟随、手动覆盖、重启及 12 页的空状态、文字对比、焦点和滚动。记录 2560×1440 以及尚不可用的缩放与安装实测矩阵格。 |

### 可复现对照路径

- 全局工程检索。V2 96 DPI 从默认工作台在顶栏点击输入框、输入、Enter。V5 1366×768/150% 的顶栏路径缺失，可点击知识库图标、点击页面输入框、输入、Enter。对应一次额外页面切换。此为源码与画面确认的路径，手工完成时间待同机录制。
- 经典布局保留核验。安装检查中 V2 与 V5 均可渲染 Mission、Focus、System，V5 默认访问经典布局增加工具菜单层。对照的画面由旧路由的真实 WinForms 控件产生，录制脚本使用隔离测试项目及测试任务。
- 所有后续历史版本计时统一记录触发点、结束点、稳定版本、主题及显示缩放，选中相同的合成项目及文件，再记录相同输入的结果和错误。

## 性能和架构审查

以下四项区分可复现的执行路径与待量化的用户影响。V2 以实际 Windows 发布标签 `v2.1.0-hologram.13` 为参照，V4 以 `v4.3.0-alpha.3` 为参照，V5 受验源码为 `612bf2b`。共同存在的瓶颈列为技术债。R0 已在同一 Windows runner 测量 alpha.6.4 与 R0.2。V2/V3/V4 的同机整应用性能基准仍缺证。 [性能记录](RECOVERY-ACCEPTANCE.md#同一-windows-机器的性能观察)

| 编号 | 模块 / 严重级 | 历史版本与当前证据 | 原因与整改 | 场景验收 |
| --- | --- | --- | --- | --- |
| DBX-P01 | 智能桌面大目录 / 高 | V2.1.0-hologram.13 和 alpha.6.4 的 `DesktopScanner.cs` 字节相同。V4.3 与 V5 均从目录导航、监视器刷新、打开主窗体同步调用 `LoadItems`。Linux/Mono 上独立扫描 5,000 项观测到 131–190 ms，UI 绑定和原生 Shell 绘制另计。 [V2 实现](https://github.com/zong-technology/DeskBox/blob/v2.1.0-hologram.13/src/Core/DesktopScanner.cs#L49-L93) · [V5 调用](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/MainForm.cs#L401-L439) | UI 线程枚举目录并逐项读取元数据、计算两个 ID，随后绑定桌面板、分类和组件。R1 将扫描从 UI 分离，合并刷新触发，发布结果前重验当前目录和项目代次。沿用稳定 ID 和历史隐藏标记迁移。 | 在 1,000/5,000 项本地夹与授权重定向目录中进入、搜索、返回、刷新和多选，记录首屏可用时间及 UI 最大消息间隔。快速切换目录时，旧快照不得覆盖新目录。 |
| DBX-P02 | 全局与项目文件检索 / 高 | V2 的 `SearchView.DoSearch` 已同步调用索引并写历史。V5 的工程 Shell 进入搜索页会激活、绑定项目、刷新目录树并显式再次搜索。全局命令候选同样同步检索。历史限时值与界面显示的计时均只覆盖部分操作。 [V2](https://github.com/zong-technology/DeskBox/blob/v2.1.0-hologram.13/src/UI/Views/SearchView.cs#L234-L266) · [V5 搜索](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/SearchView.cs#L296-L335) · [V5 页面重载](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceServices.cs#L126-L138) · [索引计算](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Fs/FileIndex.cs#L148-L237) | 同步复制索引快照、按条目过滤打分和排序，显示上限在排序后才生效。选区过滤、控件绑定和 JSONL 追加发生在标题计时结束后。R1 统一搜索请求、保留项目边界、把查询工作移至后台并合并重复触发。正文检索已有后台批次，继续独立使用。 | 在真实 5,000 条和大于 50,000 条的离线索引上比对首次与重复查询，记录输入至首个可操作结果的完整耗时，验证空词、通用词、精确词、取消、切项目、按 Enter 打开原文件。 |
| DBX-P03 | 长对话渲染 / 中 | V2 已采用 UI 定时器更新流式消息并遍历历史。V5 有内容高度缓存和 80 ms 合并更新，切会话、流式更新、绘制仍遍历整个会话，尺寸变化会清空缓存。没有已取得的 V2/V4 同机场景数据能证明长对话速度退化。 [V2](https://github.com/zong-technology/DeskBox/blob/v2.1.0-hologram.13/src/UI/Views/ChatView.cs#L747-L799) · [V5 状态与布局](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/ChatView.cs#L809-L864) · [V5 绘制](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/Views/ChatView.cs#L907-L933) | 每批 delta 重算总高，每次绘制再逐项测量至可视窗口。R2 先测量长历史打开、滚动和流式输入间隔。确认为高耗时后，局部更新流式气泡，按可视范围绘制并有效维护缓存。 | 400 条含长回复的会话切换与窗口缩放保持最终回复可见，滚动和停止仍可操作。将本地流出间隔、渲染开销与授权模型网络时间分别测量。 |
| DBX-P04 | 启动与页面切换 / 中 | V4.3 的 `Program` 已有预加载 Store、工作流配置和监控采样。V5 延续这些同步动作，构造主窗体时始终建立传统 Shell，参考 Shell 启用时再创建参考工程工作区。参考切页会逐页设置可见性，调用目标重载并重新计算任务和问题摘要。 [V4 启动](https://github.com/zong-technology/DeskBox/blob/v4.3.0-alpha.3/src/Program.cs#L93-L142) · [V5 启动](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/Program.cs#L99-L151) · [V5 主窗体](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/MainForm.cs#L75-L87) · [参考 Shell](https://github.com/zong-technology/DeskBox/blob/612bf2b/src/UI/ReferenceWorkspace.cs#L269-L315) | 启动同步读状态和扫描目录，首开创建界面，回访仍执行页面重载。R4 用冷启分段采样判断 WMI、磁盘、Shell 初始化的比例，逐步延后非必要工作与按版本缓存摘要。在同场景数据可用后评估 Shell 合并范围。 | 记录新进程至可交互窗口、首次与重复导航、空闲 CPU 与工作集，以及磁盘操作时 UI 消息最大间隔。差异能关联具体路径，保留传统 Shell 回退。 |

### 已执行的有限性能测量

Linux x64、Mono 6.12.0.199，使用 alpha.6.4 的 .NET Framework 4.8 交叉构建。5,000 个真实本地合成文件，使用相同目录重复三次，没有清理系统页缓存。独立调用的秒表范围与 WinForms 操作响应时间分别记录。

| 测量范围 | 第 1 次 | 第 2 次 | 第 3 次 |
| --- | ---: | ---: | ---: |
| 桌面扫描，5,000 项 | 190.14 ms | 134.28 ms | 131.33 ms |
| 索引重建、写入和发布，5,000 项 | 101.23 ms | 115.71 ms | 120.32 ms |
| 精确文件名搜索，命中 1 项 | 8.12 ms | 6.09 ms | 6.30 ms |
| 通用词搜索，命中 5,000 项、保留 150 项 | 5.74 ms | 5.56 ms | 5.32 ms |

alpha.6.4 已归档的 Windows 日志有交互断言和界面截图。Windows 批次总耗时包含编译、打包、截图和测试，不能据此判断应用启动或页面切换速度。 [alpha.6.4 Windows 安装与验收证据](https://github.com/zong-technology/DeskBox/actions/runs/47004815346)

### 可复跑的 Windows 原生比较

`tools/recovery-perf-accept.cs` 由 Recovery 分支的 GitHub 托管 Windows 作业编译运行。作业在同一计算机独立构建 `612bf2b` 和当前候选，用各自的新临时项目目录和同一数据规模记录结果。两份原始日志包括源码提交、EXE SHA-256、系统、逻辑 CPU、显示大小和窗口实际 DPI。短时测量属于描述性证据。

- 启动样本每次启动新的 DeskBox.exe 进程，使用独立已初始化配置目录和单文件桌面。计时终点是主窗体已显示且响应 Win32 消息。系统文件缓存和硬盘预热状态由 Windows 管理。
- 首次与两次重复切换桌面、搜索、AI、TIA、任务。从驾驶舱进入并处理原生窗口绘制消息。每次确认实际路由。该路径测量页面代码，人工操作步数另行记录。
- 使用 5,000 个真实生成的文件和当前项目作用域，记录索引发布、打开大目录和精确搜索结果展示。目录与搜索结果均核对条目。
- 用 400 条本地合成消息验证会话加载和消息板渲染。原生模型流式延迟、模型响应质量与取消仍需独立复验。
- Windows UI 线程以 25 ms 计时器测索引期间与空闲时的最大实际消息间隔。记录带长会话空闲时的进程工作集和归一化 CPU 占比。Windows 计时器分辨率及构建机调度会影响读数。
- V2/V3/V4 的实机性能、物理磁盘冷缓存、授权 OneDrive/UNC 重定向、百千级文件、长时间内存趋势以及真实模型尚欠同机证据。

### R1.5 新发现

| 编号 | 模块与严重度 | R1.4 的依据 | 整改及验收条件 |
| --- | --- | --- | --- |
| DBX-D06 | 数据目录，高 | `DataPaths.IsWritable` 写入并删除固定文件 `.write-probe`。同一合成文件，R1.4 程序调用后目录剩余 0 个文件。 | 独占创建一次性文件，关闭时移除。两次从解压目录启动后核对预置文件哈希。 |
| DBX-U06 | 智能桌面，中 | 原生 1366×768、144 DPI 截图右栏一直占用约三分之一宽度，“打开 AI 助手”标签被截断。切到桌面模式后标题仍是工程桌面。 | 小窗默认收起，可用键盘展开及收起并保存，AI 入口随可用宽度调整，标题跟随模式。 |
| DBX-R03 | 便携交付，中 | R1.4 归档只有程序、两份说明和内嵌清单。说明中列出的 `tools/install-document-skills.ps1` 缺失。 | 两个打包入口包含该脚本，并对交付 ZIP 解压启动；依赖安装由使用者按需执行。 |

[实现与验收记录](RECOVERY-ACCEPTANCE.md#recovery-r15)

## R3.1 后的 Alpha 业务修复

DBX-T01 已补充人工归属与只读核对。项目页依据本地文件、项目边界和原始记录核对，确认后只保存独立关联。单独的需求文本没有项目证据，保留在“未绑定工程 · 全局工具”。同名、嵌套项目和过期选择已用隔离记录回归。[服务](../src/Application/TiaLegacyRecords.cs) · [Windows 验收](RECOVERY-ACCEPTANCE.md#alpha-dbx-t01)

DBX-T02 的未提交需求已按当前桌面会话、ProjectId 及 AI 环境隔离。窗体重建时仅恢复对应输入。离开项目继续取消旧工作并丢弃原工程绑定。显式保存使用原有文件名及格式。[实现](../src/Application/TiaRequirementDrafts.cs) · [回归用例](../tools/v5-context-accept.cs)

DBX-T07 已实现项目范围内的有界原文读取。文件预览、FHX 解析与来源摘录共用编码判定。文件列表与原文按可用宽度并排或单独展开，切换工程清除旧资料。[读取服务](../src/Application/EngineeringDocuments.cs) · [离线编码回归](../tools/v5-engineering-data-accept.cs) · [原生交互回归](../tools/v5-context-accept.cs)

DBX-T05 已将信号换算、PLC / Modbus、通信诊断和验证记录接入同一现场工程工具目录。原 `calculator` 与 `tool-workspace` 分别直达量程与 PLC / Modbus。窗口变窄时切换成顶部分类选择，输入与正文按宽度分行。同组导航复用控件，避免在键盘事件内销毁当前按钮。[入口与工具](../src/UI/ReferenceToolStudio.cs) · [操作回归](../tools/v5-context-accept.cs) · [Windows 验收](RECOVERY-ACCEPTANCE.md#alpha-dbx-t05)

DBX-A02 后续已将执行记录和会话绑定到同一持久化任务。将取消请求与终态分开，工具发送后未获确定结果时提示核对服务端。短窗口输入区按可用空间和字体留出行高，长工具输出可展开翻页。[状态判定](../src/Application/AgentRunStatus.cs) · [受测范围与截图](RECOVERY-ACCEPTANCE.md#alpha-agent-执行回执)

DBX-D04 后续发现 Explorer 重启时可能先产生窗口、后显示图标。现单独检查新视图就绪条件，初始隐藏和手动显示不参与重试。首次失败的日志无法还原全部时序，后续保留实际观测记录。[复现、判据与原生验收](RECOVERY-ACCEPTANCE.md#alpha-dbx-d04-桌面恢复)
