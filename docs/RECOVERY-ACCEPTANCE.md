# DeskBox Recovery R0 验收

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
| 400 条会话历史打开中位数 | 443 ms | 445 ms |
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
