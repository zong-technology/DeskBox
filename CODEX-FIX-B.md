# DeskBox 候选 B · L4 修复与复测

2026-12-26 ｜ [L3 审查](CODEX-REVIEW-B.md)列出的 11 处编译错误和 W1、W2、C1、C2、L1 均已修复。**Linux 交叉编译与隔离服务回归通过**。Windows 原生操作和 DPI 尚待验收。工作区未暂存、未提交、未推送。

## 受测版本与差异

- detached HEAD 与本地镜像 `origin` 的 `refs/heads/codex/deskbox-v5-recovery` 在修复前后均为 `900076410c65c41a239c45f76cb0d4f81a5c2d2a`。保留候选原有修改及 L3 报告。未切换分支，未替换为基线源码。
- 修复前 `git diff HEAD --binary` 的 SHA-256 为 `3dca48efa8ce50f915ecf77cbc7f30f8874f861a78dd490c1370ee7eb139bc08`，与审查一致。修复后为 `857edd53e8fc72d7b54755692b895f34013ddfe3a8cd14c65b2438f620919198`。这两个值仅覆盖已跟踪文件。
- 含补齐控件的全部受测源码清单 SHA-256 为 `3ab076fa3da90b025c29364afc31a057f8ddd2818f73254fadc833fbd4da35f5`。复核命令为 `find src -name '*.cs' | LC_ALL=C sort | xargs sha256sum | sha256sum`。

| 统计范围 | 文件 | 新增行 | 删除行 |
| --- | ---: | ---: | ---: |
| 审查时的候选相对 HEAD，已跟踪 | 120 | 1427 | 626 |
| 修复后相对 HEAD，已跟踪 | 121 | 1682 | 702 |
| 本轮相对修复前工作区，应用源码含两个新控件 | 15 | 516 | 121 |
| 本轮新增专项测试 | 1 | 234 | 0 |
| 本轮状态、变更记录及 UI 交接 | 5 | 12 | 1 |
| **本轮增量合计，不含本报告** | **21** | **762** | **122** |

本轮增量用修复前快照逐文件执行 `git diff --no-index --numstat`，另计新文件。两个控件和专项测试共 461 行，目前均未跟踪。计入这三项后，整个候选相对 HEAD 共 124 个文件，新增 2143 行、删除 702 行，未计两份 CODEX 报告。`git diff HEAD --check` 退出 0，暂存区为空。

## 修复内容

| 项目 | 实现与验证要点 |
| --- | --- |
| 构建 | 从指定的 `~/workspace/isolated/DeskBox/src/UI/` 原样补齐 `ProjectPicker.cs` 和 `WorkspaceIcon.cs`，分别核对两份副本与来源 SHA-256 一致。现有源码通配已覆盖，消除 4 处缺失引用。`Store` 和 `Weather` 的 3 处原子写入使用完整类型名。`WorkflowRunner`、`FileLibrary`、`Program` 的 3 个内层 catch 变量改名。`RealtimeVoiceSettings` 将 1 处异常筛选器改为 C# 5 类型检查，其他异常原样抛出。 |
| W1 | `WorkspaceStore.Mutate` 在同一锁内重读列表与选择，按 ID 应用本次变更并发布，锁外通知。Windows 沿用命名互斥量，Unix 补充固定同目录文件的字节锁，避免原子替换改变锁定文件。写入失败恢复内存快照。新增列表已发布但选择失败时保留新增项目并明确报告部分成功。两个 JSON 各自原子发布，跨文件没有断电事务保证。 |
| W2 | 载入和每次写入前校验已有 ID，忽略大小写检测重复，冲突时停止并保留原件。迁移后按原行更新本次涉及的字段，保留 `ProjectId`、扩展对象及未显示行。目录匹配、创建、验证和访问边界复用 `ProjectContext.NormalizePath`，保留卷根和按平台区分大小写的规则。 |
| C1 | `ChatService.Load` 仅从当前范围选最近会话，缺少全局历史时创建空会话。相同上下文早退、发送与重新生成均校验当前会话归属，构造提示时再次拒绝项目不匹配。 |
| C2 | 聊天选择框、桌面转入 AI、附件授权、发送和重新生成均检查绑定。未绑定时提示先绑定项目，拒绝文件和目录，保留被拒绝发送的草稿。会话工具和模型提示同步说明绑定要求。 |
| L1 | 两个 AppLog 入口共用 `DeskBox.Core.AppLog.Redact`。覆盖 JSON 键、带引号和转义的值、Basic、带 `+/=` 的 Bearer 及既有格式，检查两个文本入口、Store.Log 和 AiLog 的实际落盘结果。 |

方案 B 的经典模式项目重定向和 `ShowLegacy` 守卫保持原路径。已更新 `CHANGELOG.md`、项目状态及 UI-HANDOFF 的接口、状态和用例。

## 全量编译

Ubuntu 24.04 x86_64，复用审查时仓库外临时工具。每次编译直接输入当前工作区全部 241 个 `src/**/*.cs` 文件。按 `DeskBox.Build.csproj` 和 `build.ps1` 使用 Mono 4.8-api 的 mscorlib 和脚本中的 12 个引用，项目图标及六项嵌入资源，参数含 `-noconfig -nostdlib -langversion:5 -target:winexe -optimize+ -platform:anycpu`。

| 编译器 | 退出码 | 错误 | 警告 | 本次临时 EXE 的 SHA-256 |
| --- | ---: | ---: | ---: | --- |
| Mono mcs 6.8.0.105 | 0 | 0 | 17 | `0891f47430092cfde25ad91b3f0c1dbfcd48a8a96940a741d3d845f90db7cdc9` |
| Mono 上运行 Roslyn 4.8.0-7.23558.1 | 0 | 0 | 5 | `2274e180c6c7b586822938130f5116eb3cf9ccf54d79aace59095576755f55fa` |

警告涉及未使用的变量、字段或事件，mcs 另有一项 System.IO.Compression 引用匹配警告。未生成发布包或 Windows 候选包。

## 隔离服务实测

每个测试按上述全量源码、引用和资源独立编译为控制台程序，另加对应 `tools/v5-*-accept.cs` 和 `-main` 入口。仅在临时目录使用合成数据。除运行时测试外均无参数启动。下列各项最终编译、运行退出码均为 0。

| 测试 | 入口 | 通过 | 失败 |
| --- | --- | ---: | ---: |
| v5-candidate-b-accept | CandidateBAccept | 44 | 0 |
| v5-context-accept | V5ContextAcceptance | 80 | 0 |
| v5-project-workflow-accept | V5ProjectWorkflowAcceptance | 25 | 0 |
| v5-work-report-accept | V5WorkReportAcceptance | 30 | 0 |
| v5-report-plan-accept | V5ReportPlanAcceptance | 27 | 0 |
| v5-runtime-accept | V5RuntimeAccept | 103 | 0 |
| **合计** | | **309** | **0** |

- 双进程先读同一空目录，依次放行 A、B，重启后两项都在且选中 B。再同时放行 C、D 各新增 8 项，重载共 18 个唯一 ID。另测两实例交替选择、同一项目不同字段更新、删除后旧实例 Touch、选择文件被目录占用时的部分成功。专项测试在开发中追加 10 轮均通过，最终由 mcs 和 Roslyn 分别编译运行，各通过 44 项，合计只计一次。Mono 不在 PATH 时需设置 `MONO_EXECUTABLE` 为运行时绝对路径。
- 旧记录在 Touch、更新、保存上下文及归档后仍有旧键、扩展对象及隐藏行。重复 ID 在构造和后续写入均被拒绝，原文件保持不变。同目录带与不带尾分隔符得到相同 ID，自身根可访问，子项目仍隔离。
- 仅项目历史和混合历史两种未绑定冷启动均未混入项目消息，强制错选会话后发送被拒绝。可信父目录不能绕过绑定要求。重新绑定后可选择项目附件，运行时测试验证本机读取、回执恢复和越界拒绝。
- 11 组脱敏样本覆盖审查全部 7 组及扩展格式。`deskbox.log` 和 `logs.jsonl` 各检查 22 行，行数正确、均有掩码，无合成明文标记。
- 过程记录：工程上下文初次复测发现列表路径被同名目录占用时会误读旧备份，已改为明确失败并复测通过。专项子进程首次启动无法从 Mono 取得有效宿主路径，改用显式环境变量后通过。运行时测试首次被沙箱拒绝创建套接字，经授权在沙箱外使用本机 HTTP/SSE 回环和独立 stdio 测试进程重跑通过。参数为 Python 3 及 `tools/v5-mcp-stdio-fixture.py` 的绝对路径。未请求外部模型或生产服务。

## 尚未覆盖

本轮未运行 Windows 原生 WinForms、真实键鼠操作、DPI 矩阵、Windows 卷根与 UNC 路径实测。应在 Windows 复核经典侧栏、命令、快捷键、返回菜单与重启模式，以及未绑定附件提示、焦点和绑定后实际发送。未进行发布、签名或工业实机操作。
