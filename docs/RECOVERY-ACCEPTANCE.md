# DeskBox Recovery 验收

## Recovery R0

R0 从 `codex/deskbox-v5-p0` 的 `7758d5d` 建立独立恢复分支。旧版 Windows 可运行基准是 `612bf2b` 的 5.0.0-alpha.6.4。比较只使用临时目录、合成项目和公开历史产物。 [R0 问题记录](RECOVERY-AUDIT.md) · [功能对照](RECOVERY-FUNCTION-MATRIX.md)

## 构建身份

| 候选 | 源码 | Windows 检查 |
| --- | --- | --- |
| 原 V5 alpha.6.4 | `612bf2b0c7707d0c00c11cc61911589f0d2f8bd2` | [已验收运行](https://github.com/zong-technology/DeskBox/actions/runs/47004815346) |
| Recovery R0.1 | `af876da80f36bf9563efc9136cfc88778d701b14` | 原生功能、三档 DPI 及安装回退均通过。 [Windows 运行](https://github.com/zong-technology/DeskBox/actions/runs/47074222405) |
| Recovery R0.2 | `cfb5ad33218d4f5925c19928a116020f6fa9e481` | 增加目录筛选编辑保护、真实文件夹打开和浅色路由对照。 [Windows 运行](https://github.com/zong-technology/DeskBox/actions/runs/47127016557) |

在 Windows Server 2025 Datacenter build 26100 隔离环境，R0.2 安装、实际启动、回退与卸载 85 项通过。运行路径和 EXE 的 SHA-256 与对应构建一致。原生应用 138 项、AI/MCP 回环协议及独立 stdio 76 项、离线 TIA 186 项、工程数据 74 项、验证 71 项及备份恢复 18 项通过。完整日志还覆盖移动和云同步夹具、仪表、历史数据、工作流和场景截图。 [Windows 原生运行](https://github.com/zong-technology/DeskBox/actions/runs/47127016557) · [安装日志与截图](https://github.com/zong-technology/DeskBox/actions/runs/47127016557/artifacts/15733407327)

重新下载后独立计算安装包、便携包、程序和外层 ZIP 的 SHA-256，并核对安装日志、运行记录和包内清单。便携包包含相同的已验收 EXE，单独从便携目录启动仍待测试。 [下载 R0.2 ZIP](https://github.com/zong-technology/DeskBox/actions/runs/47127016557/artifacts/15734880760) · [SHA-256](V5-BUILD-PROVENANCE.md#recovery-r02-候选-sha-256)

程序集运行时使用 WinForms / .NET Framework 4.8。R0.2 Linux 上交叉编译有 5 个既有警告、0 个错误，工程上下文非界面回归通过 32 项。ECO 草案 10 项进程内契约测试通过，`protocol/` 和接口规范与基准一致。 [草案与验收范围](INTERFACE_SPEC.md#eco--deskbox-统一通信协议-v10-草案)

## 操作场景与退出条件

每次键盘组合键、点击或双击计一次动作。文本输入、应用加载和证据准备单独记录。历史动作来自实际版本的源码和截图核对。运行脚本调用真正的 WinForms 控件及业务入口，测试数据为合成。

| 工作场景 | 历史操作及结果 | R0 操作及结果 |
| --- | --- | --- |
| 从桌面找到并打开真实目录 | V2、V4 与 alpha.6.4 均可从文件板双击目录。在参考桌面 Ctrl+F 指向隐藏输入，鼠标点击可见输入才可筛选。 | 从文件板按 Ctrl+F、输入目录名，选中目录后 Enter 进入，再按 Backspace 返回。筛选文本的 Backspace、Ctrl+A、Delete 不触发文件动作。R0.2 用 Windows 原生控件实测通过，确认进入真实目录、编辑框焦点和返回后路径。 |
| 查找工程资料 | V2 大窗从顶栏输入加 Enter 到文件中心。alpha.6.4 在 1366×768、150% 需先进入知识库，顶栏入口隐藏。 | 核对同一工程范围中真实文件名和正文命中，以来源和项目边界确认。小窗口全局入口仍列 DBX-U01。 |
| 切项目、打开今日任务或事件 | alpha.6.4 从驾驶舱选中行、按 Enter 后跳转列表，需重新选择目标。标题完全相同时还需核对其他字段。 | 选中行、按 Enter 后定位原记录，省掉目标页重新选择。原 ID、刷新后的选中项及切项目后的数据归属均有回归。工程桌面用两个项目验证文件和待办刷新。 |
| 在 AI 新对话输入，再查证执行结果 | alpha.6.4 点新对话后，鼠标还需点底部输入框才能确定焦点。历史上下文中执行状态和工具回执入口分开。 | 点新对话后立即可输入。Shift+Enter 换行，Enter 执行合成本地 4–20 mA 计算，50% 工程结果出现。验证切换会话保留各自未发文字。一般的工具失败汇总问题列 DBX-A02。 |
| 通过 AI 查询已授权资料 | V2 有文档工具和文本工具卡。V5 进程内 Runtime 多步骤读取与网关加入授权、取消、来源及持久化。 | 已配置起用的合成回环模型与 MCP 测试按真实协议走权限和工具。无模型附件只查文件名的缺口列 DBX-A03；商业模型在真实工程中的请求和结果待人工验收。 |
| TIA 离线分析与计算工具 | V4.3 用导出资料打开工作台，选择工程树对象、查看实际来源和变量。V5 保留各状态。 | 导出文件、工程树、程序、变量、硬件、网络和离线诊断用合成夹具核对。项目权限改变时须重验范围。计算结果以确定性工具核对。真实 V20 和 S7 客户工程仍待授权测试。 |
| 安装升级、关闭、重新启动和回退 | 从公开 V2/V4 安装和 V5 验收报告分别查各自实际范围。 | 用 Windows 安装器检查正式安装路径、应用进程、历史配置和数据保留、失败回退、卸载。备份恢复使用项目原有测试。旧版私有和物理 Windows 部署仍需现场回归。 |

## Windows 原生界面

12 个一级页面由原生程序通过键盘入口逐个进入，记录实际 DPI、客户区尺寸、标头和导航边界。1366×768、1600×900 和 1920×1080 的 96、120、144 DPI 探测对应 100%、125%、150%。以原图观察可读性、路由和焦点。基础项目另以浅色预设启动复查。每档深色通过 239 项上下文操作和入口断言，每档浅色通过 88 项核心与路由断言。手工复看 1366×768 / 150% 的两套 12 页原图及操作对照。高 DPI 标签截断、全局搜索在小窗口收起、阶段图可读性和浅色流程文字反差继续列在审查单。

[AI 与驾驶舱操作对照](recovery-evidence/r0-workflows.jpg) · [12 页深色实测](recovery-evidence/r0-routes-dark.jpg) · [12 页浅色实测](recovery-evidence/r0-routes-light.jpg) · [原始 PNG 和六份运行日志](https://github.com/zong-technology/DeskBox/actions/runs/47127016557/artifacts/15734580382)

安装归档中的 1600×900、96 DPI 场景另行复看 AI、智能桌面、驾驶舱和知识库。安装的同一程序二进制另经过 96、120、144 DPI 的 TIA 输入检查。上述截图均来自软件运行。 [安装原图](https://github.com/zong-technology/DeskBox/actions/runs/47127016557/artifacts/15733407327)

2560×1440 和 3840×2160 请求在现有 Windows 单屏运行器不受支持。192 DPI 与多屏、用户现场的操作时长和实际 DPI 仍待单独验证。R0 的实际界面输出及 R3 的设计预览分别在[证据与布局约束](RECOVERY-ROADMAP.md#页面方案的任务与布局约束)记录。

## 同一 Windows 机器的性能观察

`tools/recovery-perf-accept.cs` 在同一台 GitHub Windows runner 以新建隔离资料运行旧源码与恢复源码。新进程启动点到主窗体能处理窗口消息。首开页面和重复页面分开量化。精确文件名搜索完整绑定结果，扫描目录加载 5,000 项，长历史装载 400 条消息。后台索引任务和空闲都用实际 Windows UI 计时器评估最长调度间隔，空闲 CPU 采样两秒。重复项目用三次中位数。物理磁盘冷缓存、长期 CPU／内存及真实模型端到端延迟尚缺现场计时。

| 观测项 | alpha.6.4 `612bf2b` | Recovery R0.2 `cfb5ad3` |
| --- | ---: | ---: |
| 新进程至可响应主窗体，3 次中位数 | 557 ms | 534 ms |
| 两版各自第 1 次启动 | 716 ms | 1,414 ms |
| 搜索页首次打开／3 次中位数 | 519／220 ms | 474／219 ms |
| 桌面／AI／TIA／任务页切换中位数 | 32／47／39／44 ms | 30／37／39／47 ms |
| 5,000 个文件夹条目加载中位数 | 131 ms | 124 ms |
| 5,001 条索引中精确查找中位数 | 14 ms | 13 ms |
| 400 条会话历史打开中位数 | 335.5 ms | 335.2 ms |
| 后台索引重建至发布 | 282 ms | 274 ms |
| 后台索引期间 UI 消息最长间隔 | 49 ms | 63 ms |
| 空闲 UI 消息最长间隔 | 63 ms | 63 ms |
| 工作集，启动中位数／会话打开后 | 74.13／102.44 MiB | 74.26／101.85 MiB |
| 两秒空闲 CPU，占整机 4 个逻辑 CPU | 0.39% | 0.20% |

基础样本同机先测旧版、再测恢复候选。R0.1 与 R0.2 的首个候选样本均约 1.4 秒，后续两次接近旧版。用相反执行顺序及更长采样进一步定位这项差异。交互首开搜索约半秒、400 条消息打开约 0.44 秒，后续优先复测这两条路径。 [测量入口](../tools/recovery-perf-accept.cs) · [保留的逐次样本](recovery-evidence/r0-performance.tsv) · [Windows 原始性能日志](https://github.com/zong-technology/DeskBox/actions/runs/47127016557/artifacts/15734580382)

## 补充实测与边界

- 历史 V2.1 原生安装，V4.3 的 TIA 离线实测，以及 V5 alpha.6.4 的安装、导航、三档 DPI 和窗口证据已按版本归档。独立 V3、V4.0 及用户旧机备份的实际安装和计时尚缺可验证来源。 [版本证据](RECOVERY-FUNCTION-MATRIX.md#版本定位)
- 从 `612bf2b` 源码重新交叉编译，在 Linux .NET 8 兼容宿主运行 TIA 无界面入口，63 项通过。包含 XML、AML、CSV、SCL、LAD/FBD 引用和来源位置。此轮观察范围为离线源文件及项目边界。 [历史 Windows TIA 报告](TIA-V43-MCP.md)
- 模型真实性与结果状态依靠原生界面、协议和任务持久化分别检查。R0 留待付费模型、授权工程、持证 TIA Portal V20、真实 DeltaV 资料及 iOS 真机的实测。
- 现有 WinForms、数据格式、安装备份及回退机制继续使用。Recovery 候选的安装、便携包和 Windows 日志以同一受测源码匹配。独立便携包启动和物理机器强制退出后 Explorer 图标恢复需后续实测。

## Recovery R1

从 R0.2 源码 `cfb5ad3` 继续整改。`e24a74e` 的 R1.1 首次原生回归在 144 DPI 发现 AI 回复上缘截断，未通过包发布门禁。`c23ef261a4bc6e25619bfea03d070c5371b83c1f` 调整消息区域后重跑。功能通过范围、截图及仍未验收的真实环境见下。 [R1.1 失败运行](https://github.com/zong-technology/DeskBox/actions/runs/47247267071) · [R1.2 Windows 运行](https://github.com/zong-technology/DeskBox/actions/runs/47248093470)

R1.2 在文件夹内选中文件后未收到测试进程标记，阻挡候选交付。R1.3 增加可见的 Shell 错误与接受状态，脚本读取同类日志时选中了文件库的路径记录，仍未通过。R1.4 用结构化文件历史和程序回执，证实实际启动。随后一次重启检查发现脚本在第一次关闭前切换到了经典桌面。将两套 Shell 一致性检查放到重启验证之后，最终在源码 `6d3682f7eb66f845d3beb08904236808fbbbd04e` 上通过。 [R1.3 结果](https://github.com/zong-technology/DeskBox/actions/runs/47249607714) · [R1.4 文件启动检查](https://github.com/zong-technology/DeskBox/actions/runs/47250361129) · [R1.4 受测运行](https://github.com/zong-technology/DeskBox/actions/runs/47250980540)

### 分项证据

| 验收 | 结果 |
| --- | --- |
| 原生 Windows 工程上下文 | 100%、125%、150% 各通过 200 项，涉及真实本机程序启动、单项目搜索、同名项目切换、AI 草稿、已授权正文与回执、验证与工程台账、项目工作流。 |
| 原生界面独立验收 | 深浅两主题分别在三档 DPI 通过 62 项/组。逐页检查 1366×768、1600×900 和 1920×1080 的路由、窗体尺寸、导航边界、输入与控件可见性。图像审查记录独立保留。 |
| 桌面恢复 | 两次独立进程复核旧设置、真实目录、过滤后的可执行文件启动、历史返回、保存后重启和经典桌面偏好。Explorer 场景验证正常退出、强制结束、人工显示、预先隐藏、重启 Explorer 和恢复图标可见状态。`HideIcons` 原值未改变。 [真实桌面日志](https://github.com/zong-technology/DeskBox/actions/runs/47250980540/artifacts/15801696210) |
| AI/MCP | 本地确定性与独立回环 HTTP／stdio 的 86 项协议任务测试。覆盖未配置模型、项目外附件、权限拒绝、超时、取消、真正完成和部分完成。沿用原生附加合成文件和工具回执核对。 |
| 既有功能与安装 | R1.4 原生 138 项、安装、升级、回退、卸载 85 项，离线 TIA 186 项，工程数据 74 项，验证 71 项通过。安装升级及回退用隔离资料与不同哈希的旧程序夹具。真实用户机器上的更新待复验。 [安装日志与原图](https://github.com/zong-technology/DeskBox/actions/runs/47250980540/artifacts/15802960949) |
| 兼容构建和契约 | Linux 交叉编译 0 错误及 5 个既有编译警告，核心上下文无界面 32 项。ECO 草案 10 项测试通过，协议文件和业务契约与 R0.2 一致。 |
| 高保真设计 | A/B 分别渲染 36 个视图，覆盖十二页 1920×1080 和六个重点页面 1366×768、深浅两主题。编辑文件和操作原型单独交付。 |

[十二页 UI 审查](RECOVERY-R1-UI-REVIEW.md) · [产品功能符合度](RECOVERY-R1-CONFORMANCE.md) · [窗口、实际任务及截图归档](https://github.com/zong-technology/DeskBox/actions/runs/47250980540/artifacts/15801860942)

下载安装器和便携版后复算 SHA-256，核对内置 EXE、已安装程序、构建提交和原生验收报告一致。便携包内程序字节与安装版一致，便携目录独立启动仍待验证。实际用户验收使用此候选。 [安装器和便携版](https://github.com/zong-technology/DeskBox/actions/runs/47250980540/artifacts/15801946128) · [SHA-256 与源码](V5-BUILD-PROVENANCE.md#recovery-r14-候选-sha-256)

### 用户操作对照

一次点击、双击或组合键计一次。界面切换到可响应、程序启动、文本录入分开。历史操作从 R0.2 同一分支和 R0 源码证据确认。端到端人工计时待用户实机复核。

| 场景 | R0.2 | R1.4 实际路径及依据 |
| --- | --- | --- |
| 1. 进入智能桌面 | 主窗打开驾驶舱，点智能桌面。 | 保持相同入口。原生路由、普通和项目工作区均可打开。 |
| 2. 打开目录和文件 | 经桌面文件板按 Enter 或双击；Backspace 返回。 | 换行后的控制区保持同路由。Windows 在隔离目录实际进入、筛选、启动选中的程序并记录，返回能定位上一个工作目录。 |
| 3. 启动已配置的工程软件 | 驾驶舱点启动台再点程序，共两次。从桌面出发还需去驾驶舱。 | 驾驶舱和桌面均为一次点击。桌面原生 Enter 启动了四个真实本机测试程序并记录了可验证标记。 |
| 4. 全局查文件及正文 | 宽窗有顶栏输入，小窗需要打开知识库再点输入。 | Ctrl+Shift+F 直接聚焦。输入一次关键词，Enter 查询，原生验证正确唯一文件。正文使用项目内知识检索，显示出处。 |
| 5. 切换项目 | 切换后按项目刷新资料和会话。 | 继续使用顶栏。已验证同名 A/B 的任务、附件、检索范围及迟到结果。 |
| 6. 新对话 | 点击新对话后输入区获得焦点。 | 保留一次动作。测试切换后恢复未提交草稿、Shift+Enter 及发送焦点。 |
| 7. 读取授权附件 | 无服务商时附件提示会落入文件名检索，未读取正文。 | 添加附件后以资料分析方式发送，在本机读取；项目外文件拒绝。核对实际正文、行号、来源和 SHA-256。 |
| 8. 执行与核对 | 工具详情和执行记录可打开，最终回复文本可被误读成已完成。 | 单条确定性本地计算实际完成，右栏显示任务 ID，执行记录列出工具和耗时。失败、拒绝、等待确认、超时及取消用回环和 stdio 测试。 |
| 9. TIA 离线资料 | 绑定项目，选中导出资料或工程树对象。 | 相同入口核对工程对象、变量、硬件、网络和诊断。批量处理项目范围的准确边界单列；真实 V20 仍待持证环境。 |
| 10. 工程计算 | 现场工程工具、命令菜单和本地显式命令。 | 4–20 mA 确定性工具结果 50%，原生回执可查。工程桌面的计算器入口保留。 |
| 11. 管理工作任务 | 选中驾驶舱任务后按 Enter 定位。 | 按稳定记录 ID 定位同名任务，切到另一工程显示该工程的任务。工具调用路径传入当前项目服务，模板创建任务的真机表单仍待复测。 |
| 12. 重启与数据恢复 | 继续读取已保存项目，参考桌面模式和分类恢复不一致。 | 用新进程恢复相同模式、分类与视图后切换经典桌面。验证桌面图标接管和独立恢复，保持 Explorer 原有显示偏好。 |

### 同机性能观察

同一 GitHub Windows 单屏运行器，96 DPI、4 个逻辑 CPU。先测 R0.2，再测 R1.4。三次取中位数，每版第一次另列。新进程启动测到窗口可响应，沿用系统文件缓存。索引、目录和长对话使用同一规模夹具。CPU、工作集及后台消息间隔均是本次短时样本。

| 观测项 | R0.2 | R1.4 |
| --- | ---: | ---: |
| 新进程启动至可响应，第 1 次／中位数 | 553／434 ms | 1035／443 ms |
| 知识库首次打开／三次中位数 | 361／150 ms | 352／155 ms |
| 桌面／AI／TIA／任务切换中位数 | 25／27／29／33 ms | 25／34／166／35 ms |
| 5,001 条索引精确查询中位数 | 10.0 ms | 10.1 ms |
| 5,000 条目录加载中位数 | 90.1 ms | 87.7 ms |
| 400 条会话历史打开中位数 | 439.3 ms | 439.5 ms |
| 后台索引重建／期间 UI 消息最长间隔 | 193／52.68 ms | 187／54.93 ms |
| 工作集，启动中位数／打开长会话后 | 74.09／102.57 MiB | 74.26／102.89 MiB |
| 两秒空闲 CPU，占整机 | 0.00% | 0.39% |

本次首个候选进程约 1.03 秒，后两次约 0.44 秒。基线的 TIA 页三次为 281、29、29 ms，候选为 209、28、166 ms。TIA 重复切换存在间歇性延迟，R1.2 同机样本两版中位数均约 39 ms。反转测量顺序、增加采样次数及长时间运行后再定位原因。 [逐次样本](recovery-evidence/r1-performance.tsv) · [测量脚本](../tools/recovery-perf-accept.cs)

### 等待用户验收的条件

- 物理 Windows 的 2K、4K、200% 缩放及多屏，业务人员拖放、批量选择及回收站操作的完整闭环。
- 真实商业模型、多家供应商、第三方 MCP 服务及 OAuth。外部资料发送依照项目授权。
- 持证 TIA Portal V20、授权 DeltaV 导出样本和 iPhone 真机。
- 选择整体视觉方向后，再在一级页面逐模块落地并对比真实操作。 [设计评审](../design/recovery-r1/README.md)

## Recovery R1.5

在隔离 Windows 单屏上，以合成资料对受测提交 `b1d7b3916e26bb9b801c0a86cbfae88f5d90ac05` 验收。工作流使用 GitHub 托管运行器。归档中可直接查看安装及便携启动回执。 [Windows 运行](https://github.com/zong-technology/DeskBox/actions/runs/47295972360) · [安装与便携包](https://github.com/zong-technology/DeskBox/actions/runs/47295972360/artifacts/15823011464) · [哈希](V5-BUILD-PROVENANCE.md#recovery-r15-候选-sha-256)

| 场景 | 操作及结果 |
| --- | --- |
| 保留已有数据文件 | 在已指定的数据目录预置带内容的 `.write-probe`。运行此前交付的 R1.4 归档后该文件消失，R1.5 两次启动后原文件与 SHA-256 均保留；另有服务测试核对目录只剩原文件。 [旧版实测回执](recovery-evidence/r15-portable-previous.json) · [新版实测回执](recovery-evidence/r15-portable-candidate.json) |
| 便携版独立使用 | 在含空格的新目录解压，从不同工作目录启动。按进程 ID 找到窗口并核验可用的智能桌面按钮，正常关闭，再次启动并正常退出。核对指定目录中的两条启动记录、保留的文件夹和主题、源提交及实际 EXE 路径。两个版本各两次启动。同批重新下载的新版 ZIP 包含可选文档依赖脚本，已与源码核对。 |
| 文件与项目详情 | 首次使用按实际窗口 DPI 布局。键盘收起与展开、文件区域宽度、AI 标签、独立进程恢复手选状态、文件实际启动及 Explorer 接管恢复通过。 [桌面日志](https://github.com/zong-technology/DeskBox/actions/runs/47295972360/artifacts/15822676136) · [截图复看](RECOVERY-R1-UI-REVIEW.md#r15-智能桌面实测) |
| 安装和既有业务 | 安装、升级、回退及卸载通过 85 项，原生检查 138 项。三档 DPI 各完成 205 项工程上下文检查，深浅色十二个一级页面各 DPI 独立通过路由及布局检查。 [安装记录](https://github.com/zong-technology/DeskBox/actions/runs/47295972360/artifacts/15822476237) · [原生截图与日志](https://github.com/zong-technology/DeskBox/actions/runs/47295972360/artifacts/15821379416) |
| 交叉构建与本地回归 | Linux .NET Framework 4.8 交叉构建完成，保留 5 项已有警告。工程上下文 33 项通过，HTTP/SSE 与 stdio 测试 86 项通过，ECO 草案契约 10 项通过。 |

首次 Windows 候选截图暴露了 150% 下默认侧栏仍展开的问题。便携测试最初也无法稳定识别窗口，后续复用安装验收的原生窗口定位，并同时按可访问名称或 ID 检查真实按钮。两次未通过的工作流留档。 [初版运行](https://github.com/zong-technology/DeskBox/actions/runs/47293142264) · [第二次运行](https://github.com/zong-technology/DeskBox/actions/runs/47294452963)

现场 Windows 工程电脑、2K／4K、200%、多屏、持证 TIA 和真实 DeltaV 仍待验。安装包为未签名候选。

## Recovery R1.6

在 PLC Studio 打开项目内的 SCL 导出文件，从工程树选中程序块。在下方“诊断”选中记录，按 Enter 或点“定位所选”。工程树同步选中来源块，“程序分析”上方给出项目内路径和行列，正文选中触发诊断的字符。双击诊断行也进入同一位置。再次导入文件即可查看改动后的检查结果。

原生操作使用两个目录下同名的 `Sample.scl`，每份文件都包含 `Header` 和 `FB_Review`，分别采用 LF 和 CRLF 换行。在工作台确认“程序分析”绑定，打开一个块作为 SCL 草稿，留下未发送需求，使用筛选框隐藏目标，再依次定位另一程序块的两条警告。验收核对文件路径、工程树选中项、导入原文、所选字符、诊断行可见范围和焦点。第二份文件在定位前已被另一项操作改写，定位时仍可核对导入的原文，后来写入的文件内容也得到保留。

紧凑窗口可在“查看引用”和“返回正文”之间切换。用“输入工程需求”回到未发送文字，收起输入后继续编辑 SCL。高度很低时从“编辑工具”打开原有命令。窗口高度充足时，正文和引用上下排列，可同时查看。

Windows 受测源码为 `32d959fe8de87ce0afb9de52f5496d09539225fc`。1366×768、96／120／144 DPI 的工程上下文分别通过 225／228／228 项。每档深浅两主题的独立一级页面路由各通过 65 项。首次候选在 96 DPI 下未通过原文可见性检查，后续调整纵向布局、收起输入后的焦点和来源标签。 [首次运行](https://github.com/zong-technology/DeskBox/actions/runs/47469325168) · [最终运行](https://github.com/zong-technology/DeskBox/actions/runs/47502093260) · [控件尺寸与截图](RECOVERY-R1-UI-REVIEW.md#r16-已绑定的-plc-工作区)

Linux 上使用项目的 .NET Framework 4.8 参考程序集交叉构建，0 个错误、5 项已有警告。对同一解析源码独立检查了 LF 和 CRLF 两份同名资料的第 1011 行、第 13 列、导入后文件改写及本地定位字段的序列化边界。ECO 草案按仓库固定的测试依赖复跑，10 项通过。本批使用合成工程导出文件，原生 TIA V20 的发现与读取仍需持证环境验证。

Windows 还通过了 186 项离线 TIA 专项、138 项原生程序检查和 85 项安装回归，涵盖升级、回退及卸载。最终便携 ZIP 在新目录解压后启动并正常退出两次。重新下载的归档、安装器、便携 ZIP 与程序哈希均已核对。 [安装包与回执](https://github.com/zong-technology/DeskBox/actions/runs/47502093260/artifacts/15925187958) · [SHA-256 清单](V5-BUILD-PROVENANCE.md#recovery-r16-候选-sha-256)

## Recovery R3.1

R3.1 将十二个一级页面放在同一套工程导航内。宽窗口按工作空间、工程与验证、分析与自动化、协同与设置分组。窄窗口保留图标和短名称。可用上下方向键移动，按 Enter 进入页面。手动选定侧栏宽度后会保存偏好，从顶部“工具”可恢复随窗口调整。

工程驾驶舱先显示当前项目到期及未来七日的任务、未关闭现场问题与阶段进度，再列出可直接打开的待办和事件。选择记录后展开全文。智能桌面和驾驶舱均可直接启动已配置的工程软件。

项目中心在窄窗口先展示目录，点“风险与交付”可查看所选项目的风险与交付信息。AI 工程中心把当前会话和输入区留在中间，窄窗口默认收起历史，可用“会话历史”展开。切换侧栏保留输入草稿。

工程知识库先显示查询和结果。目录、筛选条件及所选文件预览可分别展开，宽窗口可在列表旁预览文件。验证中心的需求、测试用例、执行记录、证据和偏差各自显示当前项目的记录数和最近更新时间。双击台账或按回车可打开对应分区。阶段列表显示实际进度和计划结束日期，并可切换到流程图。

[同一窗口的改版对照](recovery-evidence/r31-layout-comparison.jpg) · [十二页深色](recovery-evidence/r31-routes-dark.jpg) · [十二页浅色](recovery-evidence/r31-routes-light.jpg) · [已录入阶段与需求的验证中心](recovery-evidence/r31-validation.png)

Windows 以 `9eeec2c7d67cdfe9ae7d890c4fe149625ba8e04b` 构建候选。在 1366×768、1600×900、1920×1080 三种窗口尺寸下逐页切换，覆盖深浅两种主题及三档缩放，共取得 216 张一级页面截图。按 100%、125%、150% 的顺序，功能回归分别通过 240、242、242 项。每种主题的页面导航测试分别通过 93、94、95 项。

实测操作包括保存导航偏好、恢复自动宽度、预览文件、保留 AI 输入草稿、查看项目详情、切换项目台账和阶段流程图。首次实测发现窄窗口的导航文字会被截断，随后调整了短标签宽度和滚动条占位。项目切换测试使用了三个工程，分别覆盖已有需求记录、需求为空但已有阶段进度、尚未录入阶段的情况。

原生程序通过 138 项检查。另有 85 项检查覆盖安装、升级、回退和卸载。交付的便携 ZIP 解压后独立启动两次并正常退出。本批使用单屏 Windows 和合成工程数据。2K、4K、200% 缩放及跨显示器移动窗口仍待实机验证。候选安装器未签名。 [首次实测](https://github.com/zong-technology/DeskBox/actions/runs/48549181038) · [通过的 Windows 运行](https://github.com/zong-technology/DeskBox/actions/runs/48684228003) · [原图与日志](https://github.com/zong-technology/DeskBox/actions/runs/48684228003/artifacts/16474815829) · [安装器与便携包](https://github.com/zong-technology/DeskBox/actions/runs/48684228003/artifacts/16474566014) · [哈希](V5-BUILD-PROVENANCE.md#recovery-r31-候选-sha-256)

## Alpha DBX-T02

受测源码 `1eee70bccb2a44be93883c0caa68239df73522b1`。本轮在隔离目录创建合成工程，使用实际 Windows 主窗口的项目选择器、PLC Studio 输入框和 AI 环境切换验证草稿。Linux 上使用 DeskBox.Build.csproj 交叉构建 .NET Framework 4.8 主程序，0 错误，5 个警告与基线相同。[Windows 运行](https://github.com/zong-technology/DeskBox/actions/runs/48784462134)

| 操作 | 实际结果 |
| --- | --- |
| 在 B 打开离线资料并输入需求，切换到 A，在 A 输入不同的需求 | A 的输入框最初为空。返回 B 时仅出现 B 的文字，先前的工程快照和编程绑定均为空。 |
| 在 B 切换本地与网络 AI 环境并分别输入，返回原环境，再返回 A | 两个环境各自保留输入。A 的需求恢复到可继续编辑的输入框。 |
| 用同名项目、未绑定范围及旧格式文件检验应用服务 | 三个范围分别读取。清空草稿后旧文件字节一致，明确保存后新会话读取更新值。 |

| 实测 Windows DPI | 工程上下文与 UI 回归 | 操作记录 |
| --- | --- | --- |
| 96 / 100% | 250 项通过，0 失败 | `context-accept-96.log` |
| 120 / 125% | 252 项通过，0 失败 | `context-accept-120.log` |
| 144 / 150% | 252 项通过，0 失败 | `context-accept-144.log` |

三个日志均有以上草稿及项目隔离断言。已从 Windows 产物核对 150% 截图原件，窗口尺寸为 1920×1008，SHA-256 为 `0224815a5796a33107cb56c6f821756e2b537a6640f3814f23c2b923f537058b`。下方输入框显示恢复的 A 项文字，工程保持未加载、未绑定。该截图是 Alpha 功能证据，最终设计原图仍待补件。[原生截图](recovery-evidence/alpha-plc-requirement-restore-dpi144.png) · [三档原图与完整日志](https://github.com/zong-technology/DeskBox/actions/runs/48784462134/artifacts/16522815882) · [最终设计验收范围](UI-DESIGN-V5/UI-ACCEPTANCE-CRITERIA.md)

本次 Windows 原生流水线已通过。安装、升级、回退和卸载 85 项通过，备份恢复 18 项通过。单显示器运行器在 200% 缩放报告不支持，175%、多屏及完整 Beta/RC 矩阵仍待相应环境验收。[安装回归](https://github.com/zong-technology/DeskBox/actions/runs/48784462134/artifacts/16522394934) · [构建校验](V5-BUILD-PROVENANCE.md#alpha-dbx-t02-验收构建)

## Alpha DBX-T07

2026-12-12 在单屏 Windows Server 2025 运行器验证源码 `1f4e929acafd2eb2ee46440bd08295a5fbb4e37f`。测试使用临时工程及合成 FHX 文件。Linux 交叉构建 .NET Framework 4.8 主程序和两个验收程序通过，主程序保留 5 个原有警告。[原生运行](https://github.com/zong-technology/DeskBox/actions/runs/48963747081) · [截图与完整日志](https://github.com/zong-technology/DeskBox/actions/runs/48963747081/artifacts/16611679759)

| Windows 实际 DPI | 工程上下文与 UI 回归 | 深色 / 浅色一级页面回归 |
| --- | --- | --- |
| 96 / 100% | 288 项通过，0 失败 | 各 96 项通过 |
| 120 / 125% | 290 项通过，0 失败 | 各 97 项通过 |
| 144 / 150% | 289 项通过，0 失败 | 各 98 项通过 |

每档缩放分别核对 DCS 资料在 900×700、800×700、1366×768、1600×900、1920×1080 五种窗口中的实际边界和截图尺寸。深浅主题的一级页面回归使用后三种尺寸。以下为从同一 Windows 归档直接复制的 PNG。

| 操作与观察 | 原生截图 |
| --- | --- |
| 在 900×700 选择长中文文件名。名称按列宽换行，扩展名及修改时间完整显示。 | [文件列表 · 150%](recovery-evidence/alpha-dcs-files-compact-dpi144.png) |
| 按 Enter 打开导出资料。自动解码失败后选 GB18030，原文恢复中文且源行范围仍为第 1–5 行。返回列表时焦点回到原行。 | [原文 · 125%](recovery-evidence/alpha-dcs-source-compact-dpi120.png) |
| 缩窄到 800×700，顶栏分行，12 个导航入口在状态栏上方完整显示。将光标移到末尾并滚动，末字符进入可见区域。 | [窄窗口 · 150%](recovery-evidence/alpha-dcs-source-800x700-dpi144.png) |
| 放大窗口，文件列表和同一份原文并排显示。各尺寸均检查顶栏和操作按钮边界、工作模式文字宽度与导航行高。 | [并排核对 · 150%](recovery-evidence/alpha-dcs-source-1600x900-dpi144.png) |
| 进入“解析与比较”，核对模块与测点后预览 Tag 映射。760 像素宽的窗口内，来源文件和 SHA-256 分行显示，末位可见。成功重读会同步原文编码，未应用的选择不生效。切换项目后清空旧原文、来源和编码选择。 | [Tag 预览 · 150%](recovery-evidence/alpha-dcs-structured-tag-preview-dpi144.png) |

首轮 UI 断言按小写编码名匹配，Windows 返回 `GB18030`。修正大小写比较后，复看截图又发现来源详情需横向滚动、125% 顶栏工作模式被省略、150% 窄窗底部导航只显示半行。三处均已修复并补充对应的原生断言。[首次运行](https://github.com/zong-technology/DeskBox/actions/runs/48929280635) · [验收用例](../tools/v5-context-accept.cs)

工程数据专项 96 项通过，覆盖 UTF-8、UTF-16 LE/BE 有无 BOM、GB18030、Windows-1252 的原文、解析与摘录对照，以及预览限额、换行、取消、越权和错误处理。原生程序 138 项、安装与升级回退 85 项通过，便携版独立启动及正常退出两次。[工程数据用例](../tools/v5-engineering-data-accept.cs) · [安装回归](https://github.com/zong-technology/DeskBox/actions/runs/48963747081/artifacts/16612178391) · [构建校验](V5-BUILD-PROVENANCE.md#alpha-dbx-t07-验收构建)

运行器的实际屏幕为 1920×1080，2K 和 4K 请求均返回 -2，200% 缩放超出可选范围。175%、多屏、Windows 10/11 工程机以及带厂商版本标识的获授权 DeltaV 样本仍待验证。

## Alpha DBX-T01

2026-12-12 在 Windows 运行 [48969811336](https://github.com/zong-technology/DeskBox/actions/runs/48969811336) 核对 `d6c9a87647510425e7e0a8039c7a44270e70631f`。工程上下文和操作回归在 96、120、144 DPI 分别通过 319、321、320 项，各 0 失败。原生程序 138 项、安装和升级回退 85 项通过，便携包完成独立启动验证。[截图及日志](https://github.com/zong-technology/DeskBox/actions/runs/48969811336/artifacts/16614873338) · [包校验](V5-BUILD-PROVENANCE.md#alpha-dbx-t01-验收构建)

- 旧版隔离档由 V4.3 `1930b40` 与受测版本相同的编程存储源码生成，两者文件对象均为 `24aea43b04305545b0a0ca5702bf5aec9901084d`。按旧目录及 JSON 格式另写入需求和离线错误回执。所有数据均在临时目录，未启用 TIA、连接设备或使用真实客户项目。尚未用真实 V4.3 工程电脑的完整配置升级。
- 同名且 B 嵌套于 A 时，各自只能选择本范围记录。混合来源、错误项目 ID、与步骤不一致的输入均被排除。全局可查未归属的需求。取消、项目或 AI 环境变化、原始字节改变均阻止本次关联。再次启动后校验已确认的归属，损坏时不覆盖。核对原始 BOM 字节、历史时间与备份的关联文件。
- 从实际 PLC 工具栏按键打开，在 700×590 窗口逐档测量列表、说明、按钮与只读正文边界。待确认时仅有来源和完整哈希，确认后可纵向滚动阅读正文与证据。刷新清除旧正文，关闭后未提交的需求、工程绑定和作业状态不变。[150% 确认前](recovery-evidence/alpha-plc-legacy-preview-dpi144.png) · [150% 确认后](recovery-evidence/alpha-plc-legacy-review-dpi144.png) · [用例](../tools/v5-context-accept.cs)

## Alpha DBX-T05

2026-12-12 在 Windows 运行 [48994246005](https://github.com/zong-technology/DeskBox/actions/runs/48994246005) 验证 `88ac978d729cbe8c3fa1b8313973a4eacc09c667`。工程上下文和操作回归在 96、120、144 DPI 分别通过 387、389、388 项，各 0 失败。十二个一级页面分深浅主题独立检查，每个主题分别通过 96、97、98 项。[384 张运行截图及日志](https://github.com/zong-technology/DeskBox/actions/runs/48994246005/artifacts/16624667850)

| 操作与结果 | Windows 原始截图 |
| --- | --- |
| 从“现场工程”用 Enter 进入“工程工具”。同组导航保留焦点，方向键能切换分类。宽窗显示左侧列表。输入 DB12.DBX7.3，核对地址和位号。将寄存器 0x3F80 与 0 按 ABCD 解码，结果为 FLOAT32 = 1。 | [宽窗 · 150%](recovery-evidence/alpha-tools-plc-1920-dpi144.png) |
| 从 1920×1080 依次缩到 1600×900、1366×768、900×700、800×700。每档保留分类和输入，只显示一个分类选择控件。按实际字体核对正文折行高度、按钮文字宽度、相邻控件及父容器边界，工具区没有横向滚动。窄窗使用纵向滚动阅读下方内容。 | [窄窗 · 100%](recovery-evidence/alpha-tools-plc-800-dpi96.png) · [窄窗 · 150%](recovery-evidence/alpha-tools-plc-800-dpi144.png) |
| 量程 0–100 时，滑块右移一步将 12 mA 调到 12.16 mA，结果为 51。直接输入 16 mA 后回车得到 75。旧入口分别回到量程与 PLC / Modbus。切换分类、工程 A → B → A，验证临时输入和编辑中的验证正文互相隔离且能续编。通信诊断打开后保持待机。 | [量程换算](recovery-evidence/alpha-tools-range-dpi144.png) · [通信诊断](recovery-evidence/alpha-tools-communications-dpi144.png) |
| PLC Studio 在 1366×768、1600×900、1920×1008 分别测量七个标签及需求区三个按钮。切到“工程对比”时标签位置不变，左右方向键在“工程对比”和“测试验证”间往返，目标正文可见、旧页隐藏。700×590 的旧版记录窗口能读到完整来源哈希的最后一位。 | [PLC 标签与输入区 · 150%](recovery-evidence/alpha-plc-legacy-tabs-dpi144.png) |

三次未通过的运行保留在记录中。[首次](https://github.com/zong-technology/DeskBox/actions/runs/48992145595)在 Enter 抬起前释放了导航按钮，改为复用同组控件。[第二次](https://github.com/zong-technology/DeskBox/actions/runs/48992601093)在窗口缩小时保留了旧滚动宽度，改为按可见区域重新计算。[第三次](https://github.com/zong-technology/DeskBox/actions/runs/48993241386)发现多行标签只移动原生焦点，安装版仍停在“程序分析”。补上焦点到选中页的同步，并分别在[操作回归](../tools/v5-context-accept.cs)和[安装版回归](../tools/DeskBoxInstallCapture.cs)检查选中状态。

最终安装版加载标记为测试资料的五份导出，逐页核对程序分析、硬件组态、网络拓扑、变量管理、工程对比和测试验证。六张 1920×1080 截图分别显示对应内容。静态检查、等待批准的行差异和未运行的仿真分别展示。该版本仍可见机架模块名和表格长路径被省略，[后续复测](#alpha-plc-硬件与拓扑)记录了修复情况。原生程序 138 项、安装与升级回退 85 项通过。便携版两次独立启动、正常退出并保留原有配置。[安装操作及截图](https://github.com/zong-technology/DeskBox/actions/runs/48994246005/artifacts/16624877968) · [安装器和便携包校验](V5-BUILD-PROVENANCE.md#alpha-dbx-t05-验收构建)

本次使用单屏 Windows Server 2025，实际屏幕 1920×1080。2K、4K 请求均返回 -2，200% 缩放不可用。175%、多屏、Windows 10/11 工程机、持证 TIA V20 和真实工程升级待验。仅使用隔离数据和离线导出，未执行现场网络诊断、连接生产设备或批准工程变更。

## Alpha PLC 硬件与拓扑

2026-12-12 在 [Windows 运行 49009880538](https://github.com/zong-technology/DeskBox/actions/runs/49009880538) 核对 `dcf490a9d502b0e1ec0cf4476a92e54a0cdae644`。工程上下文和交互在 96、120、144 DPI 分别通过 409、411、410 项，各 0 失败。每档包括 22 项硬件与拓扑检查，以及 8 张机架、拓扑和滚动后详情的原始截图。十二个一级页面分深色和浅色主题复测，每种主题在三档分别通过 96、97、98 项。[完整的 408 张截图与日志](https://github.com/zong-technology/DeskBox/actions/runs/49009880538/artifacts/16631663719) · [原生交互用例](../tools/v5-context-accept.cs)

| 场景 | 操作结果 | Windows 原始截图 |
| --- | --- | --- |
| 机架和清单 | 导入隔离的 CAx AML。未登记槽位的模块名称保留中文末字。选中后清单和设备属性指向同一模块。滚动到来源文件名最后一个字符，核对它在正文和外层可见区域以内。 | [1366×768 · 125%](recovery-evidence/alpha-plc-rack-1366-dpi120.png) · [属性 · 150%](recovery-evidence/alpha-plc-rack-details-1366-dpi144.png) |
| 宽工作区 | 画布与清单并排显示，清单按实际标题和每列内容分配宽度。超宽表格和工程树可水平滚动，完整端点路径也可在详情中阅读。 | [1920×1008 · 100%](recovery-evidence/alpha-plc-topology-1920-dpi96.png) |
| 窄工作区 | 画布、清单、详情上下排列。选中连接后，长节点名仍在画布和外层可见区内，两个端点按钮互不遮挡。滚动到完整端点路径的最后一个字符，两个按钮的屏幕位置不变。 | [1366×768 · 150%](recovery-evidence/alpha-plc-topology-1366-dpi144.png) · [滚动后 · 150%](recovery-evidence/alpha-plc-topology-details-1366-dpi144.png) |

[首轮](https://github.com/zong-technology/DeskBox/actions/runs/48995765560)通过控件边界检查。复看原图发现窄画布仍会裁去部分节点，补充按视窗宽度分行、上下布局和可见区检查。[第二轮](https://github.com/zong-technology/DeskBox/actions/runs/48996576514)在 1600×900 用鼠标点击端点 A，命中了下方的输出框。定位操作随后移到滚动区外，原有[鼠标命中及跳转用例](../tools/tia-engineer-accept.cs)保留。

最终复测在 1600×900 用鼠标点选端点 A，成功定位到导出记录中的所属硬件。返回拓扑后连接选择仍在。无归属的子网端点保留来源并禁用跳转。1920×1080 的安装版重新载入五份隔离测试文件，原来显示省略号的模块名称、所属设备和端点路径均已展开。来源列很长时仍需水平滚动或选中后看详情。[安装版机架](recovery-evidence/alpha-installed-tia-hardware.png) · [安装版拓扑](recovery-evidence/alpha-installed-tia-topology.png) · [鼠标交互日志](https://github.com/zong-technology/DeskBox/actions/runs/49009880538/job/150746190539)

原生程序 138 项、安装升级与回退 85 项通过。便携版独立启动、正常退出两次，测试配置保留。已核对安装和便携包校验值及启动回执。[构建来源](V5-BUILD-PROVENANCE.md#alpha-plc-硬件与拓扑验收构建)

本轮为单屏 Windows Server 2025，实际显示器 1920×1080。2K、4K 请求返回 -2，200% 缩放不可用。175%、多屏和 Windows 10/11 工程电脑未覆盖。采用隔离的离线导出文件，未连接生产设备，未进行持证 TIA V20 实机验收。

## Alpha Agent 执行回执

2026-12-12，[Windows 运行 49042342479](https://github.com/zong-technology/DeskBox/actions/runs/49042342479) 对 `85f0a356c9b290ad51bbf871ec507fc3e82f10ef` 进行验收。工程场景在 96、120、144 DPI 分别通过 458、460、459 项，各 0 失败。其中逐档核对 48 项会话操作和 9 张新截图。十二个一级页面的深浅主题每种分别通过 96、97、98 项。[共 435 张原生截图和日志](https://github.com/zong-technology/DeskBox/actions/runs/49042342479/artifacts/16645627171) · [操作脚本](../tools/v5-context-accept.cs) · [构建来源](V5-BUILD-PROVENANCE.md#alpha-agent-执行回执验收构建)

| 场景 | 验证结果 | Windows 运行截图 |
| --- | --- | --- |
| 停止本地计算 | 在本地计算步骤落盘后暂停测试线程。查看历史运行不能停止当前任务。刷新保留历史选中项。选回活动任务并用键盘停止，列表、详情和会话先显示请求，解除暂停后收到同一任务的取消终态。 | [运行中 · 125%](recovery-evidence/alpha-agent-live-dpi120.png) · [请求取消 · 150%](recovery-evidence/alpha-agent-stop-pending-dpi144.png) · [取消终态 · 150%](recovery-evidence/alpha-agent-stop-receipt-dpi144.png) |
| 长名称和工具正文 | 滚动读到长模型名末字。按回车展开本机读取的隔离文本，翻页后按 End 可见第 180 行、末尾标记和下一条消息。会话保存长度仍有上限，超过时说明节选。 | [800×768 · 150%](recovery-evidence/alpha-agent-model-compact-dpi144.png) · [回执末行 · 150%](recovery-evidence/alpha-agent-long-receipt-dpi144.png) |
| 会话设置 | 在 800、1366、1920 像素宽度检查按钮与提示的文字尺寸、相交区域、完整输入区在各级父容器中的可见范围。可滚至安全提示最后一行。 | [小窗口 · 150%](recovery-evidence/alpha-agent-options-800-dpi144.png) · [提示末尾 · 150%](recovery-evidence/alpha-agent-guidance-dpi144.png) · [宽窗口 · 125%](recovery-evidence/alpha-agent-options-1920-dpi120.png) |
| 历史与草稿 | 打开历史自动收起窄窗设置，搜索文字与光标可见。草稿、回复末行和署名完整可读。返回设置后插入 OQ 提示，保留未选中文字并返回编辑框。 | [历史侧栏 · 150%](recovery-evidence/alpha-agent-history-compact-dpi144.png) |

[首轮](https://github.com/zong-technology/DeskBox/actions/runs/49012565833)断言通过，复查截图发现停止请求未及时刷新列表行，窄窗底栏也有截断。[96 DPI 复测](https://github.com/zong-technology/DeskBox/actions/runs/49013369493)发现子控件触发重排后标签宽度被重置。[150% 复测](https://github.com/zong-technology/DeskBox/actions/runs/49014245775)发现设置挤占快捷键区域，125% 原图可见底部按钮被裁。改由父容器决定高度并按字体分配宽度。[下一轮](https://github.com/zong-technology/DeskBox/actions/runs/49015191955)确认按钮完整，150% 加侧栏后正文只剩 75–77 像素。最终在短窗优先保留完整回复末行、署名和至少两行输入，翻页保留上下文。超出视窗的长内容需滚动阅读。

[无界面回归](../tools/v5-runtime-accept.cs)在回环 HTTP/SSE 和独立 stdio 测试服务上通过 97 项，包括拒绝、授权、部分失败、取消、MCP 回执和项目隔离。未使用外部模型、第三方生产服务或真实设备。原生程序通过 138 项，安装、升级和回退通过 85 项，解压便携包两次启动并正常退出，测试配置保留。

环境为 Windows Server 2025 单屏 1920×1080。2K、4K 显示请求返回 -2，200% 不可用。175%、跨屏与 Windows 10/11 工程电脑尚待复测。以上均为 Alpha 运行记录，两张已确认设计图的[原件登记](UI-DESIGN-V5/references/README.md)单独维护。

## Alpha 跨系统 Tag 核对

在隔离目录创建测试项目和资料，走实际 WinForms、台账、文件读取与本机 Agent 路径。界面里的系统、位号和任务来自测试数据。测试不接入 PLC、DCS 或实际生产系统。没有由图二的示意状态生成执行记录。

### 复现与修正

- [首轮核对](https://github.com/zong-technology/DeskBox/actions/runs/49043423272)与[会话转入](https://github.com/zong-technology/DeskBox/actions/runs/49044320739)在三档缩放通过。复看 150% 截图发现本机回复中的换行被合并，命令编辑框下沿只显示部分文字。随后按整行分配编辑高度，本机回复按原文显示，首次展开从判定开始阅读。
- [来源联合用例](https://github.com/zong-technology/DeskBox/actions/runs/49045245652)在提交预览时中止。[分段诊断](https://github.com/zong-technology/DeskBox/actions/runs/49045589318)确认 XML 已生成一条无阻塞错误的预览，随后原摘要复核失败。新实现按固定顺序计算预览值的摘要并从已校验的私有副本写入。保留预览的项目、原件 SHA-256、诊断、映射、字段及并发版本校验。测试没有降低导入条件。
- [首次加载来源](https://github.com/zong-technology/DeskBox/actions/runs/49068577820)已通过 122 项离线工程数据检查，窗口测试在 96 DPI 第一次选择位号后发现来源菜单禁用。填充首行时工具栏整体仍处于加载状态。现从列表选中对象建立来源菜单，单条命令先返回所选记录与双方取值，随后给出全表统计。

### Windows 实测与操作

2026-12-13 受测源码 `5c08a4b8e7215528f96693d66131468f8ac00495`。[原生运行 49069056727](https://github.com/zong-technology/DeskBox/actions/runs/49069056727) · [全部工程 UI 截图和日志](https://github.com/zong-technology/DeskBox/actions/runs/49069056727/artifacts/16657800274) · [安装与便携测试包](https://github.com/zong-technology/DeskBox/actions/runs/49069056727/artifacts/16656609414) · [构建校验](V5-BUILD-PROVENANCE.md#alpha-跨系统-tag-核对验收构建) · [操作指南](UI-HANDOFF/USER-FLOWS.md#跨系统-tag-核对)

| 实际操作 | 检查结果 | Windows 原图 |
| --- | --- | --- |
| 当前项目选择 A、B 两个系统，比较 105 个测试位号 | 字段差异 1，资料不足 1，仅 A 101，仅 B 1，可比字段相同 1。首批显示 100 个，下一页 5 个。切换系统或筛选为空时清除旧详情。 | [1180×748，125%](recovery-evidence/alpha-tag-comparison-1180-dpi120.png) |
| 缩到 600×470 后选中长位号，按 Enter 查看详情 | 系统、筛选、翻页、转入会话、列表和统计各有可用空间。列表可横向滚动，详情可换行、复制，用键盘可到达末位。 | [窄窗，150%](recovery-evidence/alpha-tag-comparison-600-dpi144.png) |
| 选择 A、B 的不同来源，先查记录，再核验原件 | 记录只显示来源元数据。核验后显示所选文件和行号。切换来源清空旧摘录，文件发生变化时再次核验撤下先前的结果。 | [来源记录](recovery-evidence/alpha-tag-comparison-source-dpi144.png) · [核验结果](recovery-evidence/alpha-tag-comparison-proof-dpi144.png) |
| 从所选行转到 AI 核对，切回原会话，再打开核对草稿 | 未发附件受保护。原草稿可继续编辑，新命令未自动发送。输入框可读最后一行，长命令可滚动。 | [待发送，150%](recovery-evidence/alpha-tag-comparison-draft-dpi144.png) |
| 手动提交受限命令，核对回执 | 本机工具生成任务 ID 与执行结果。回执从判定和双方取值开始，长位号保留原文。未调用模型。 | [本机回执，150%](recovery-evidence/alpha-tag-comparison-answer-dpi144.png) |

| 缩放 | 工程上下文 | 其中跨系统 Tag / AI 交互 | 一级页面深色 / 浅色 |
| --- | --- | --- | --- |
| 100%（96 DPI） | 489 通过 | 31 / 48 | 96 / 96 通过 |
| 125%（120 DPI） | 491 通过 | 31 / 48 | 97 / 97 通过 |
| 150%（144 DPI） | 490 通过 | 31 / 48 | 98 / 98 通过 |

每档工程上下文均为零失败。Tag 与 AI 是其中的操作子集，不重复累加。工程 UI 归档共 453 张 PNG，其中跨系统核对 18 张。上表的六张操作原图由该归档逐字节复制。截图反映隔离测试下的实际 WinForms 窗口，与[两张设计基准图的原件登记](UI-DESIGN-V5/references/README.md)分开维护。

- [离线工程数据](../tools/v5-engineering-data-accept.cs)通过 122 项，包含 516 行双系统核对、项目范围、取消、备份只读、原始台账字节不变、导入预览篡改，以及 PLC XML 和 DeltaV FHX 的来源复核。
- [Agent 与 MCP](../tools/v5-runtime-accept.cs)在回环 HTTP/SSE 和独立 stdio 测试服务上通过 103 项，覆盖受限命令、单项查询、快照失效、参数约束与模型访问边界。
- 原生程序通过 138 项，安装、升级和回退通过 85 项。解压便携包后在程序目录外启动两次，均正常退出并保留测试配置。此构建未正式发布。

本次为 Windows Server 2025 单屏 1920×1080。请求 2560×1440 与 3840×2160 均返回 -2，200% 缩放不可用。175%、多屏、Windows 10/11 工程电脑和实际工业环境仍待验证。各窗口尺寸是本次运行的布局用例，不能代替完整显示矩阵。

### 补充字段组合复核

在 Linux 上使用 .NET 8 加载上述 Windows 包内 `DeskBox.exe` 的托管程序集，仅调用内存判定与文本生成逻辑。独立按字段计算缺项和差异集合，并交换两侧重新核对每个结果。每侧 648 种输入来自以下取值的笛卡尔积。

- 类型为空、BOOL、Bool 或 DINT。单位为空、kPa 或 KPa。信号为空、AI 或 ai。设备编号为空、P01 或 p01。
- 上下限取均空、只有下限 0、只有上限 1、0 至 1、0.000 至 1.00 或 0 至 2。

419,904 组配对中，296,424 组字段差异、122,895 组资料不足、585 组可比字段相同。另测 1,296 条单侧记录。含中文与特殊符号的 512 字符位号在详情和本机结果中均完整保留，本机结果未带出测试地址和自由描述。该项补充检查不涉及 Windows 绘制、设备在线状态或生产数据。

## Alpha 全局命令定位位号

从工作台「命令」和 Ctrl+K 进入，与原有统一工程 Tag 台账、跨系统核对共用项目上下文。搜索只使用本地台账，打开记录时再次按项目、TagId、系统、名称和修订读取。[操作指南](UI-HANDOFF/USER-FLOWS.md#全局命令定位位号) · [接口](UI-HANDOFF/SERVICE-CONTRACTS.md)

### 输入、跳转与截图检查

原命令面板在复合控件外层监听文本变更，实际输入位于内部 TextBox，导致键入后旧命令仍可被选中。现从原生输入事件更新结果。位号查找期间隐藏通用 AI 提问候选，避免回车抢先切换会话。已选对象可在下方全文框中复制。详细用例见 [Windows 操作测试](../tools/v5-context-accept.cs) 和[工程数据测试](../tools/v5-engineering-data-accept.cs)。

[首轮窗口测试](https://github.com/zong-technology/DeskBox/actions/runs/49070646673)在 96 DPI 的命令窗口截图阶段失败。旧检查只比对左上角、中心、右下角三个像素，无法区分纯色空白和列表留白。新检查排除边框后在窗口内部按行采样，至少五行、三十处出现明显局部对比才接受截图。补充复查使用同一判据读取上轮工程 UI 的 453 张 PNG，全部通过，纯色与只有边框的输入均被拒绝。该检查用于发现空白截图，文字和操作仍以控件边界、键盘用例和原图复核为准。

[第二轮](https://github.com/zong-technology/DeskBox/actions/runs/49071127856)确认可从 AI 编辑框通过 Ctrl+K 打开查找。Esc 用例在模态按键回调内立即检查窗口可见性时失败。现由窗口统一处理 Esc 并立即撤销在途查找。用例发送 Windows 按键，等待取消结果，返回编辑器后检查命令窗口已退出、草稿原文未变。

[第三轮](https://github.com/zong-technology/DeskBox/actions/runs/49071546850)三档均通过，复看 462 张工程 UI 归档内的命令窗口时发现两条风险。六张命令窗口截图在旧检查的三个位置确实同色，窗口内部仍可见列表和正文。另有少量结果时，列表下方的空白挤占了详情，窄窗最后一行只显示上半部分。单条定位后的台账同样保留了半屏列表。后续按实际缩放和行高分配空间，检查末字符底部、单条来源摘要和再次查找后的分隔位置。

### 大批量位号排序检查

在 Linux / .NET 8 隔离内存用例中，提取本轮 [SearchNames 与 Locate](../src/Application/TagCenter.cs) 方法，使用程序的数据类型并以内存列表代替磁盘读取。构造 100,007 条记录，包含前缀、子串、同名不同系统、中文、标点和长名称。按 14 个关键词、3 种区域设置（zh-CN、en-US、tr-TR）、6 个返回数量边界逐项对照独立排序，共 252 组。查找 `PT-1` 匹配 10,003 条，末尾插入的两条完整匹配按系统顺序排在最前。原始顺序不变，取消、身份不符、版本变化和备份标记符合预期。这项补充检查不衡量 Windows 磁盘或窗口性能。

### Windows 操作与原图

受测源码 `b241cfe8ea85f9337cc85b31729ac5a73de896a4`。[完整复跑 49073026732](https://github.com/zong-technology/DeskBox/actions/runs/49073026732) · [界面归档](https://github.com/zong-technology/DeskBox/actions/runs/49073026732/artifacts/16659316264) · [测试包](https://github.com/zong-technology/DeskBox/actions/runs/49073026732/artifacts/16659366494) · [构建校验](V5-BUILD-PROVENANCE.md#alpha-全局命令定位位号验收构建)

| Windows 缩放 | 工程上下文 | 命令窗口 | 缩窄后 | 所选位号详情 |
| --- | --- | --- | --- | --- |
| 100%（96 DPI） | 513 通过 | [720×520](recovery-evidence/alpha-command-tag-normal-dpi96.png) | [560×420](recovery-evidence/alpha-command-tag-compact-dpi96.png) | [976×669](recovery-evidence/alpha-command-tag-ledger-dpi96.png) |
| 125%（120 DPI） | 515 通过 | [900×650](recovery-evidence/alpha-command-tag-normal-dpi120.png) | [560×420](recovery-evidence/alpha-command-tag-compact-dpi120.png) | [978×677](recovery-evidence/alpha-command-tag-ledger-dpi120.png) |
| 150%（144 DPI） | 514 通过 | [1080×780](recovery-evidence/alpha-command-tag-normal-dpi144.png) | [560×420](recovery-evidence/alpha-command-tag-compact-dpi144.png) | [982×686](recovery-evidence/alpha-command-tag-ledger-dpi144.png) |

三档均为零失败。每档的工程上下文结果包含 19 项命令检查、31 项跨系统位号检查和 48 项 AI 检查。另测一级页面深色和浅色，每种主题在三档分别通过 96、97、98 项。上表九张截图从本次归档的 462 张 Windows 原图中逐字节复制。使用隔离项目和合成测试记录。

1. 在 AI 编辑框输入草稿，发送 Windows Ctrl+K 按键，输入限定查询并在等待期间按 Esc。窗口关闭后草稿保持不变。另从顶栏进入，原生文本框键入跨系统关键词后，首行更新为对应功能。
2. 105 条匹配只展示前 20 条并提示总数。快速改词后，空结果不会留下先前位号。普通关键词和限定查询均能选中两个系统中的相同长位号。查找期间提前按回车不会提交 AI。
3. 用方向键从 DCS-B 选到 PLC-A。缩窄后保留选择，列表可缩略，全文区完整呈现位号、系统、修订和 TagId。150% 下末行 Y 为 144，行距为 24，全文可读高度为 168 像素。回车后仅定位所选系统的记录。台账 SHA-256 末行 Y 为 301，行距为 20，可读高度为 361 像素。两处均在滚动前核验。更长内容可滚动和复制。
4. 上下拖动台账分隔条，再次查找，分隔位置保留。通过命令直接打开跨系统核对时，系统列表加载完成，未自动启动比较。
5. 离线工程数据通过 132 项，Agent 与 MCP 回环通过 103 项，原生应用通过 138 项，安装、升级及回退通过 85 项。便携包从解压目录独立启动两次，均正常退出并保留配置。

[同一源码的首次运行](https://github.com/zong-technology/DeskBox/actions/runs/49072378889)通过了上述界面检查，在独立桌面测试中未能在时限内确认 Explorer 重启后的新图标窗口。[完整复跑的桌面记录](https://github.com/zong-technology/DeskBox/actions/runs/49073026732/artifacts/16658374061)通过了接管、恢复和偏好保持。该差异按 DBX-D04 间歇故障继续跟踪，不能仅凭复跑成功判为已修复。

环境为 Windows Server 2025 单屏 1920×1080。2560×1440、3840×2160 的显示请求返回 -2。200% 不受支持，175% 未运行。Windows 10/11、多屏及工业实机仍待验证。

## Alpha DBX-D04 桌面恢复

### 复现范围

同一受测源码 `b241cfe` 在[第一次运行](https://github.com/zong-technology/DeskBox/actions/runs/49072378889)通过正常退出、意外结束、手动显示与预先隐藏检查，但在 Explorer 重启后未能在 25 秒内确认 DeskBox 持有新窗口。[第二次运行](https://github.com/zong-technology/DeskBox/actions/runs/49073026732)完整通过。旧日志没有记录每次视图状态，无法唯一确定首次失败的触发时序。

检查[旧实现](https://github.com/zong-technology/DeskBox/blob/b241cfe8ea85f9337cc85b31729ac5a73de896a4/src/Native/DesktopIconTakeover.cs)时发现一条会漏掉接管的路径。新 Explorer 图标列表句柄可以先于其父视图可见。若第一次观察时不可见，以后再变为可见，但进程和句柄都没变，旧代码不会重新判定。

### 恢复边界

- 仅在用户启用接管、旧视图曾被 DeskBox 接管、Explorer 进程已更换时等待新视图。同一视图须在相邻两次观察时可见。沿用 350 毫秒的检查间隔，单个替换视图最多等 5 秒。未发现窗口时不会实施操作。
- 原视图首次不可见就不接管。人工显示后释放标记，同一 Explorer 进程即使重建视图也不抢回。系统偏好关闭、不可读取或等待超时，本视图停止尝试。
- 保留已有进程归属、窗口标记、退出与停止检查。测试没有修改 Windows `HideIcons` 偏好，也没有放宽真实系统验收的等待上限。记录中将等待新进程、等待视图、可见和持有状态分开。常规使用不需要重启 Explorer。[用户操作](UI-HANDOFF/USER-FLOWS.md#桌面图标接管与恢复)
- [就绪判定](../src/Native/ExplorerViewReadiness.cs)可脱离系统窗口单独测试。[确定性用例](../tools/desktop-readiness-accept.cs)覆盖首屏、延迟、可见性抖动、缺失视图、直接更换进程、更换窗口、人工显示、偏好不允许或不可读、超时。独立的[原生集成测试](../tools/recovery-desktop-accept.cs)仅在一次性 GitHub 托管 Windows 会话执行。

### 原生窗口取证

[首次复测](https://github.com/zong-technology/DeskBox/actions/runs/49095837900)的受测源码为 `7937ecf`。96 DPI 已读到同一事件关联的原图和标注副本，但现场证据窗口的 `PrintWindow` 抓取未通过空白帧检查。工程上下文停在 469 项通过和 1 项失败，桌面集成步骤没有运行。这次结果不计入通过。

[验收程序调整](https://github.com/zong-technology/DeskBox/commit/b50ea53b2084400567d37f4f8e4e65db96ab308c)增加了表格可见性和两条完整记录的检查。空白帧只允许在同一可见窗口重绘后再采集两次，逐次记录。窗口换柄、关闭、系统调用失败或连续三次空白均中止。没有改变原有的内部对比度、有效行数和边缘数量门槛。原始失败帧未写入有效证据，无法从上一轮的图片推断该帧具体内容。

### Windows 桌面与原始观察记录

源码 `b50ea53` 的[原生运行](https://github.com/zong-technology/DeskBox/actions/runs/49096557897)在 Windows Server 2025 的独立会话完成。11 项就绪条件检查及真实 Explorer 流程通过。[桌面日志](https://github.com/zong-technology/DeskBox/actions/runs/49096557897/artifacts/16668523831)显示，本次在启动替换进程后记录到以下变化。时间从开始观察计算，指采样时刻，不作为延迟承诺。

| 经过时间 | 观察到的图标窗口 |
| --- | --- |
| 1 毫秒 | 已有新窗口，尚不可见，无匹配的接管标记 |
| 89 毫秒 | 可见 |
| 518 毫秒 | 由 DeskBox 持有 |

退出后新窗口恢复可见，前后 `HideIcons` 值相同。意外终止、已隐藏的图标、手动显示和跨进程读取桌面偏好均通过。三份[窗口日志及原图](https://github.com/zong-technology/DeskBox/actions/runs/49096557897/artifacts/16668444113)依次在 96、120、144 DPI 通过 514、516、515 项，均无失败及空白重试。

### 独立复核和范围

原生检查 138 项、安装升级与回退 85 项通过。便携包在应用目录外分别启动和正常退出两次，保留已有设置和探针文件。经 GitHub 归档摘要、包内清单、可执行文件和便携版逐项核验。[测试包](https://github.com/zong-technology/DeskBox/actions/runs/49096557897/artifacts/16669361943) · [受测源码和 SHA-256](V5-BUILD-PROVENANCE.md#alpha-dbx-d04-桌面恢复验收构建)

在 Linux 上用 .NET 8 从上述 Windows 包内的 `DeskBox.exe` 读取实际托管类型，独立检查 `ExplorerViewReadiness`。这是判定逻辑复核，真实窗口结果以 Windows 日志为准。

- 初态取首次窗口、直接更换 Explorer、先失去窗口再更换进程、手动显示后同进程重建四种。采样间隔取 350 或 1251 毫秒。连续六次观察，逐次枚举可见或不可见与偏好打开、关闭、不可读的组合。
- 首次窗口仅首样本可符合条件。手动释放的同进程不应符合。更换进程后，独立按完整序列查找 5 秒内的第一对连续可见样本，在首次不允许或偏好未知时停止。
- 共核验 373,248 条序列、2,239,488 个采样点，21,934 条序列恰有一次符合条件，其余均为零次。未发现不一致。

Windows Server 2025 单屏，1920×1080。2560×1440、3840×2160 的显示请求返回 -2。175% 未执行，200% 不受支持。Windows 10/11、多屏、混合 DPI、长时运行与工业实机环境仍待验证。测试仅使用独立夹具，未发布正式版本。

## Alpha 现场证据核对

### 可复现的问题

此前[150% 缩放的证据窗口](recovery-evidence/alpha-evidence-before-dpi144.png)中，六列平分宽度。[原始构建](https://github.com/zong-technology/DeskBox/actions/runs/49096557897/artifacts/16668444113)的受测源码为 `b50ea53`。文件名和 SHA-256 在表格内显示为省略号。下方可以逐条查看全文，但无法直接核对两行。

[首次调整](https://github.com/zong-technology/DeskBox/actions/runs/49096900649)给文件名和哈希列更多宽度，并启用原生换行。96 DPI 在 473 项通过后有 1 项失败。缩小窗口后切换到第二行，明细、复制内容与位置的联合断言未通过。[原图与日志](https://github.com/zong-technology/DeskBox/actions/runs/49096900649/artifacts/16668559654)还显示，默认宽度下连续哈希已超出单元格，原生行高仍仅为 20 像素。单看行高和换行开关无法判定全文可读。

[第二次运行](https://github.com/zong-technology/DeskBox/actions/runs/49098102099)在 96 DPI 全部通过，120 DPI 有 478 项通过、1 项失败。最小窗口的表格宽度为 617 像素，六列实际宽度为 84、196、48、48、48、197 像素，合计 621 像素。[原生截图](https://github.com/zong-technology/DeskBox/actions/runs/49098102099/artifacts/16669841475)可见横向滚动条。这次保留了完整哈希，但窄窗仍需调整。

[列宽复测](https://github.com/zong-technology/DeskBox/actions/runs/49098689569)的源码为 `ceda49c`。三档工程上下文分别通过 534、536、535 项。125% 的 617 像素表格中，实际列宽合计降到 614 像素，横向滚动条消失。逐张复看[证据窗口](https://github.com/zong-technology/DeskBox/actions/runs/49098689569/artifacts/16669184418)时，125% 常规尺寸下标注副本的扩展名只剩一个字母换到下一行。随后增加了文件后缀保留检查。

### 修正和复测方法

- 按当前列宽与字体测量文件名和 SHA-256，在完整文本元素之间为显示值插入换行。保留原始记录、排序依据、原件和连续的复制值。仅证据表按可见内容自动调整行高。
- 按表头、实际字体和代表性短字段为类型、阶段、版本及状态留出宽度。仅文件名和 SHA-256 分配余下空间。复测保留列宽总和检查，并要求横向滚动条不可见。
- 末尾有足够的行宽时，保持 `original.png` 或 `annotated.png` 连续显示。较长后缀优先保持扩展名完整。宽度不足时可继续按文本元素分行。
- [验证工作台](../src/UI/ValidationCenterForm.cs)在当前单元格变化后再更新明细，避免选区变化时读到上一行。选中记录后核对记录 ID、文件名和 SHA-256。用独立断言分别检查明细、剪贴板数据与布局。
- [Windows 操作测试](../tools/v5-context-accept.cs)通过系统热键采集隔离夹具的窗口区域，添加标注并关联项目内的测试执行和现场事件。从事件打开关联证据，检查原图和副本，缩至最小窗口后选第二行，再放大核对选择。测量每行显示宽度和总行高，拼回原值，核对原生表格生成的复制内容，不向用户剪贴板写入测试记录。

### Windows 复测和原图

[受测源码](https://github.com/zong-technology/DeskBox/commit/81c3c28d909a6a408a07711ecff5bbe139ed1c17)为 `81c3c28d909a6a408a07711ecff5bbe139ed1c17`。[运行 49099480821](https://github.com/zong-technology/DeskBox/actions/runs/49099480821)的[完整截图与操作日志](https://github.com/zong-technology/DeskBox/actions/runs/49099480821/artifacts/16669394723)包含每档 26 条证据检查。下表统计各档的全部工程上下文检查，均为零失败。尺寸和行高单位均为像素。表格数据取最小窗口选中标注副本时的日志。

| 缩放 | 工程上下文 | 常规窗口 · 原图行 | 最小窗口 · 副本行 | 表格宽度 / 六列合计 | 可见行高 / 所需行高 |
| --- | --- | --- | --- | --- | --- |
| 100%（96 DPI） | 537 通过 | [1011×699](recovery-evidence/alpha-evidence-dpi96.png) | [635×425](recovery-evidence/alpha-evidence-compact-dpi96.png) | 619 / 616 | 29 / 29 |
| 125%（120 DPI） | 539 通过 | [1013×707](recovery-evidence/alpha-evidence-dpi120.png) | [635×425](recovery-evidence/alpha-evidence-compact-dpi120.png) | 617 / 614 | 51 / 51 |
| 150%（144 DPI） | 538 通过 | [1017×716](recovery-evidence/alpha-evidence-dpi144.png) | [635×425](recovery-evidence/alpha-evidence-compact-dpi144.png) | 613 / 584 | 83 / 83 |

- 三档复核均未出现横向滚动条或空白帧重试。六张图片直接复制自 Windows 归档并逐字节比对。在 125% 常规窗口中，副本名末尾的 `annotated.png` 已完整放在同一行。
- 在 150% 最小窗口中，选中行的文件名与 64 位哈希均分为四行，类型和状态各占一行。此处需要纵向滚动查看另一条记录与更长的明细。放大后选中记录保持不变。已逐图核对小窗下两行工具栏的按钮标签、表头以及明细与表格的边界。
- 每档核对首次进入、切换到第二行和恢复窗口后的原始文件名、连续 SHA-256、当前证据 ID 和明细。表格复制结果通过 WinForms 原生 `GetClipboardContent` 读取。校验的是原件与副本各自的记录，未推断业务验证通过。
- 在本地另用确定性宽度模型检查同一断行方法。157 个标识符分别使用 16 种可用宽度，合计 2,512 组，包含中文、组合字符、补充平面字符和文件扩展名。检查逐行宽度、文本元素边界和还原原值。字体实际效果以 Windows 图为准。

本轮同时复测 [DBX-D04](#alpha-dbx-d04-桌面恢复)。在[独立桌面日志](https://github.com/zong-technology/DeskBox/actions/runs/49099480821/artifacts/16669518942)中，开始观察后第 3 毫秒尚未找到替换视图，第 81 毫秒可见，第 534 毫秒已接管。退出归还成功且 Windows 图标可见性偏好未改变。

### 构建和环境边界

[Windows 验收包](https://github.com/zong-technology/DeskBox/actions/runs/49099480821/artifacts/16669888399) · [文件、归档和 SHA-256 清单](V5-BUILD-PROVENANCE.md#alpha-现场证据核对验收构建)

- Windows Server 2025，单屏 1920×1080，采用隔离的合成项目。已核验原生检查 138 项、安装升级与回退 85 项、便携包从应用目录外两次启动并正常退出。保留既有测试配置与探针文件。安装包、便携包和程序文件的校验值与清单一致。
- 证据服务相关业务沿用原数据格式。Windows 验证模块 71 项通过，使用合成工程资料和原生文件读写。此结果只表示软件测试通过。工程图、测试记录和证据均来自隔离夹具，不能用于真实项目验收或合规声明。
- 工程上下文归档包含 465 张原生截图，逐张通过空白检查。单独复看上表六张证据窗口图，另核对 Ctrl+K、跨系统 Tag、Agent 回执和桌面恢复记录。对新包中的桌面就绪判定重复[同一组序列复核](#独立复核和范围)，结果一致。
- 请求 2560×1440 和 3840×2160 时系统返回 -2。175% 未执行，200% 在该显示器上不受支持。Windows 10/11、物理多屏、混合 DPI、长时运行、工业实机与 iPhone 真机仍待各自环境验收。未发布正式版本。

## Alpha 现场事件照片与视频

2026-12-15，受测源码 `4024159a5b045a0543e45bcf48eae6e0b5237271`，Windows 运行 [49256208134](https://github.com/zong-technology/DeskBox/actions/runs/49256208134) 第 2 次构建。[操作说明](V5-INCIDENT-MEDIA.md) · [现场事件原图及操作日志](https://github.com/zong-technology/DeskBox/actions/runs/49256208134/artifacts/16830787380) · [工程 UI 归档](https://github.com/zong-technology/DeskBox/actions/runs/49256208134/artifacts/16831896866) · [下载与 SHA-256](V5-BUILD-PROVENANCE.md#alpha-现场事件照片与视频验收构建)

[宽窗待保存](recovery-evidence/alpha-media-edit-wide-dpi96.png) · [窄窗多行文件名](recovery-evidence/alpha-media-files-compact-dpi144.png) · [1366×768 列表](recovery-evidence/alpha-media-list-compact-dpi144.png) · [恢复大窗口](recovery-evidence/alpha-media-list-dpi144.png) · [视频定位](recovery-evidence/alpha-media-video-paused-dpi96.png) · [关联证据](recovery-evidence/alpha-media-evidence-dpi96.png)

### 已操作的现场流程

1. 在隔离工程内新建现场事件，同时加入一张长文件名照片和一个视频。来回切换编辑与附件页签、调整大小，拒绝丢弃文字草稿。原件在选中后发生改变时，窗口明确显示文字已存，附件未归档。修复原件再保存，只有一个事件和一个文字版本。
2. 移走项目内的源文件后重开记录，核对关联数量、缩略图和正文。换选其他事件清空旧图，返回时恢复原图。缩至 1366×768 后仍有附件入口、可读描述和不相交的操作按钮。放大时恢复照片，选中项和文字保持不变。
3. 从附件和关联证据两处打开归档照片，按原名筛选证据。用 Windows Media Foundation 播放 320×180、6 秒、72 帧的合成 H.264 MP4。暂停后发出四次 Page Down，核对播放器返回的定位时间，继续播放确认时钟推进，重播确认回到开头。另将截图中的彩条区域与 FFmpeg 解码的 72 帧比较，按 RGB 平均绝对差独立寻找最接近的源帧。三档缩放的暂停截图均匹配 2.5 秒处的第 30 帧（从零计）。该结果不覆盖所有 HEVC、MOV 编码及精确逐帧定位。
4. 截图及证据服务共 63 项通过。包括 JPG / JPEG、PNG、HEIC / HEIF、MP4 / M4V、MOV 的相关检查，拒绝超过 512 MiB 的单文件、错误格式及越界来源。核对重复导入、事件版本变化、取消回滚、原件导出和备份恢复。附件不改变文字同步负载。HEIC / HEIF 保留原件，在兼容程序中查看。

### 原生窗口与缩放

| Windows 缩放 | 工程上下文通过项 | 专项路由通过项（深 / 浅） | 大窗缩略图 / 正文 / 行高（px） | 暂停定位 / 片长 |
| --- | --- | --- | --- | --- |
| 100% | 593 | 104 / 104 | 189 / 446 / 17 | 00:02 / 00:06 |
| 125% | 595 | 105 / 105 | 190 / 336 / 22 | 00:02 / 00:06 |
| 150% | 594 | 106 / 106 | 149 / 246 / 26 | 00:02 / 00:06 |

- 专项路由在 1366×768、1600×900、1920×1080 三种窗口尺寸中检查。统计值对应各自日志，包含已有页面回归。已选项目时独立显示设备位号，项目名称仍见顶栏与详情。事件描述按行高换行，超过两行的全文可在详情中滚动查看。现场归档中 66 张 PNG 均核对归档字节、有效图像和明暗范围。本节链接的九张图直接取自该 Windows 运行，已经逐字节复核。
- [浅色事件页](recovery-evidence/alpha-media-light-dpi144.png) · [深色驾驶舱](recovery-evidence/alpha-media-dashboard-populated-dpi96.png)。山景是依据预览配色制作的独立应用素材。正文、表格和证据保留实色背景。按 sRGB 相对亮度计算，cyber 与 daylight 的正文相对阅读面分别为 13.07∶1、13.78∶1，辅助文字分别为 8.11∶1、6.75∶1。仅核对内置配色的指定色对。两张设计原件尚待提供，[完整双模式](UI-DESIGN-V5/VISUAL-BASELINE.md)留待 Beta 验收。
- [Windows 验收包](https://github.com/zong-technology/DeskBox/actions/runs/49256208134/artifacts/16832355412) · [桌面恢复记录](https://github.com/zong-technology/DeskBox/actions/runs/49256208134/artifacts/16830633074)。Windows Server 2025，单屏 1920×1080，隔离的合成资料。原生 138 项、安装升级与回退 85 项通过。便携包两次在应用目录外启动、正常退出，测试配置与探针保留。没有验证用户现场设备、受监管项目或 iPhone 真机，也没有发布正式版本。
- 云桌面请求 2560×1440 和 3840×2160 返回 -2。175% 未执行，200% 在该显示器上不可用。待测 Windows 10/11、物理多屏、混合 DPI 和长时运行。

### 排障与复测

- [49125990728](https://github.com/zong-technology/DeskBox/actions/runs/49125990728)、[49126132345](https://github.com/zong-technology/DeskBox/actions/runs/49126132345)、[49126777815](https://github.com/zong-technology/DeskBox/actions/runs/49126777815) 分别暴露编译重载、模态框返回时序和异步预览等待问题。已修正并保留重试与等待检查。
- [49127275062](https://github.com/zong-technology/DeskBox/actions/runs/49127275062) 记录旧播放器不可解码时的明确提示和导出入口。[49128622802](https://github.com/zong-technology/DeskBox/actions/runs/49128622802) 发现 150% 下缩略图隐藏。[49185158959](https://github.com/zong-technology/DeskBox/actions/runs/49185158959) 改用 MFPlay 并确认三档均能显示缩略图与本机播放画面。
- [49186475985](https://github.com/zong-technology/DeskBox/actions/runs/49186475985) 有画面但取不到总时长。依据 MFPlay 合约分别处理无符号时长和有符号播放位置。[49187369623](https://github.com/zong-technology/DeskBox/actions/runs/49187369623) 三档均确认暂停定位、继续和重播。
- [49187763640](https://github.com/zong-technology/DeskBox/actions/runs/49187763640) 和 [49189367351](https://github.com/zong-technology/DeskBox/actions/runs/49189367351) 的两个独立窗口流程均在打开事件编辑器时超时。已移除调尺寸时反复切换滚动样式的处理。改为原生文本控件管理滚动后，再次验证了[缩窄后的长错误提示](recovery-evidence/alpha-media-error-compact-dpi144.png)可滚动、先前选择保留和 HEIF 待存提示。
- [49253939388](https://github.com/zong-technology/DeskBox/actions/runs/49253939388) 操作通过，复看发现缩放后长错误通知的末行只露出一部分。现将失败原因排在文件名前，按实际编辑字体为提示预留三行。实测三档行高依次为 19、21、25 px，可读区域高 57、63、75 px，均能完整显示三行并滚动到文件名最后一字。

## Alpha 现场事件窗口复测

2026-12-18，Windows 源码 `984ee2c7bc2436732060c73ab1a2d1153e49e8ac`，运行 [50203675737](https://github.com/zong-technology/DeskBox/actions/runs/50203675737)。[安装器与便携包](https://github.com/zong-technology/DeskBox/actions/runs/50203675737/artifacts/17186028322) · [Windows 截图与操作日志](https://github.com/zong-technology/DeskBox/actions/runs/50203675737/artifacts/17185562731) · [构建与校验值](V5-BUILD-PROVENANCE.md#alpha-现场事件窗口复测构建)

[待存的照片与视频](recovery-evidence/alpha-field-edit-wide-dpi144.png) · [归档照片与完整哈希](recovery-evidence/alpha-field-archive-dpi144.png) · [窄窗失败提示](recovery-evidence/alpha-field-error-compact-dpi120.png)

复看[上一版](#alpha-现场事件照片与视频)的 150% 编辑窗口时，发现附件路径与文件名重复，滚动区域还露出半行校验信息。调整后，表格保留原名，下方四行按实际字体排版，待存显示来源路径，归档显示完整可复制的 SHA-256。调查与处置输入区随高度调整。测试用长文件名和摘要在初始宽窗中完整显示。超长内容仍可滚动查看。

| 缩放 | 工程上下文通过项 | 专项通过项（深 / 浅） | 附件行高 / 可读高度（px） | 暂停截图匹配源帧 / 时间 |
| --- | --- | --- | --- | --- |
| 100% | 597 | 104 / 104 | 19 / 76 | 30 / 2.5 s |
| 125% | 599 | 105 / 105 | 21 / 84 | 30 / 2.5 s |
| 150% | 598 | 106 / 106 | 25 / 100 | 30 / 2.5 s |

- 三档缩放均在保存前、归档后检查项目、现象、根因和处理措施输入区同时完整可见，并核对路径或 SHA-256 的首尾位置。窄窗继续检查草稿、附件切换、三行错误提示、末字可达及按钮无相交。
- 逐字节核对 66 张归档 PNG。帧号从零计，沿用上次合成短片与解码对照方法。截图和证据服务 63 项、原生程序 138 项、安装升级及回退 85 项通过。便携包在应用目录外启动两次并正常退出，测试设置保留。
- Windows Server 2025 单屏，使用合成项目和本机媒体。窗口覆盖 1366×768、1600×900、1920×1080。Windows 10/11 工程电脑、175% 和 200%、2K 和 4K、物理多屏及长时间运行仍待验收。
