# DeskBox 候选 B · L3 独立审查

2026-12-26 ｜ **结论：暂不通过。** Arthur 已选的方案 B 在两条路由上均符合预期。当前补丁无法编译，另有可复现的项目丢失、跨项目会话混入和日志明文残留问题。建议先修复构建和数据边界，再验收 Windows 实际操作。

## 受测范围

- 本地为 detached HEAD，基线和本地镜像 `origin` 的 `refs/heads/codex/deskbox-v5-recovery` 均为 `900076410c65c41a239c45f76cb0d4f81a5c2d2a`。候选为未提交的 120 个文件，新增 1427 行、删除 626 行。下文行号均按候选工作区。
- `git diff HEAD --binary` 的 SHA-256 为 `3dca48efa8ce50f915ecf77cbc7f30f8874f861a78dd490c1370ee7eb139bc08`。`git diff HEAD --check` 退出码 0。只新增本报告，未修改业务代码、暂存、提交或推送。
- 全量编译、隔离服务实测、静态调用链分别记录。未运行 Windows、WinForms 点击和 DPI 测试，未打包，未调用外部模型。未沿用项目状态文件中其他工作区的通过结论。

## 五项清单

| 检查项 | 判定 | 主要证据 |
| --- | --- | --- |
| 经典模式 `projects` 重定向 | 静态通过，实机阻塞 | `src/UI/MainForm.cs:657-675` 在创建旧视图前返回，`src/UI/ReferenceWorkspace.cs:468` 进入新项目中心。 |
| `ShowLegacy` 守卫 | 静态通过，实机阻塞 | `src/UI/ReferenceWorkspace.cs:708-713` 在构造对话框前拦截，已注册路由不会反复回退。 |
| `WorkspaceStore` 跨进程锁与旧项目绑定 | 部分通过，有高风险问题 | `src/Engineering/WorkspaceStore.cs:76-142,188-204,236-242,385-386`。迁移正例通过，两个进程的新增可相互覆盖。 |
| `ChatService` 项目范围过滤 | 部分通过，有高风险问题 | `src/Ai/ChatService.cs:89-106,209-218,476-483,644-651,687-690`。文件范围收窄有效，未绑定冷启动仍可选中项目会话。 |
| `AppLog` 中央脱敏 | 部分通过，有高风险问题 | `src/Core/Store.cs:169-182,232-251`、`src/Core/Contracts.cs:362-381`。两个实现重复，7 组合成输入中 4 组仍有明文。 |

## 构建阻断 · P0

Ubuntu 24.04 x86_64 的 PATH 中没有 `dotnet`、`mcs`、`mono`、`csc`、`msbuild` 或 `xbuild`。在仓库外的 `/tmp` 临时获取并运行工具。Mono 包按 Ubuntu 签名索引核验，Roslyn 来自 NuGet 的 `Microsoft.Net.Compilers.Toolset 4.8.0`。

| 实际检查 | 结果 |
| --- | --- |
| Tree-sitter 0.27.0 + tree-sitter-c-sharp 0.25.1 | 239 个 `src` 文件和 17 个改动的 `tools` 文件，共 256 个，覆盖全部 115 个改动的 C# 文件。未发现 ERROR 或缺失节点，故意损坏的对照输入报错。该语法检查不限定 C# 5。 |
| Mono JIT / mcs 6.8.0.105 | 按 `DeskBox.Build.csproj:3-6` 和 `build.ps1:15-40`，使用 `-langversion:5 -target:winexe -nostdlib -noconfig`、Mono 4.8-api 引用、项目图标及六项资源。同配置下从 Git 读取基线源码编译成功，17 个警告。候选全部 239 个源码文件编译退出 1，首轮 4 错误、0 警告。 |
| Roslyn 4.8.0-7.23558.1 | 在 Mono 下以同一引用集编译候选，`csc.exe` 退出 1，先报 `ProjectPicker` 缺失。再用 `CSharpCompilation.GetDiagnostics()` 对全部源码按 C# 5、WindowsApplication 检查，得到 8 个文件共 11 处错误，含 mcs 首轮的 4 处。 |

| 诊断 | 文件与行号 | 原因及修复方向 |
| --- | --- | --- |
| CS0246 ×2 | `src/UI/ReferenceWorkspace.cs:41,214` | 找不到 `ProjectPicker`。补齐控件及其编译输入。 |
| CS0103 ×2 | `src/UI/UiKit.cs:89,125` | 找不到 `WorkspaceIcon`。补齐绘图实现及其编译输入。 |
| CS1061 ×3 | `src/Core/Store.cs:212,225`、`src/Core/Weather.cs:304` | `Json` 解析到各自的 `JavaScriptSerializer` 字段（`src/Core/Store.cs:20`、`src/Core/Weather.cs:81`）。应明确引用 `DeskBox.Core.Json.SaveTextAtomic`（`src/Core/Contracts.cs:77`）。 |
| CS0136 ×3，mcs 同报 | `src/Automation/WorkflowRunner.cs:267`、`src/Fs/FileLibrary.cs:438`、`src/Program.cs:145` | 嵌套 catch 的 `ex` 分别与同文件第 262、430、139 行的外层变量或参数重名。给内层变量改名。 |
| CS8026 ×1，mcs 为 CS1644 | `src/Ai/RealtimeVoiceSettings.cs:82` | 异常筛选器 `catch … when` 超出 C# 5。保留原异常范围，改用兼容语法。 |

## 路由核对

1. **经典入口。** 侧栏“项目舱”（`src/UI/MainForm.cs:487,511`）、命令“项目中心”（`:1361`）、Ctrl+Shift+P（`:2612`）均调用 `SwitchView("projects")`。经典模式先启用新工作空间再导航，已启用时直接导航。两条路径均提前返回，绕过 `:694-700` 的旧视图缓存和 `:1141-1144` 的 `WorkspaceView` 工厂分支。旧分支仍存在，未发现当前生产入口直达该分支。
2. **守卫与返回。** `src/UI/EngineeringNavigation.cs:12,26,32` 注册了 `projects`。`src/UI/ReferenceWorkspace.cs:54,451-468,489-505,708-713` 使守卫转入 `BuildPortfolio()` 或复用已缓存页面，跳过旧工厂、配置回调和模态框。目标页见 `src/UI/ReferencePortfolio.cs:15-23,302`。未发现需要 `projects` 配置回调的调用方。
3. **模式持久化。** `src/UI/MainForm.cs:1032-1046` 会保存 `ReferenceUi=true`，影响下次启动（`:85`）。从 `src/UI/ReferenceWorkspace.cs:703` 的“切换经典模式”可返回经典首页。按已选方案 B 记录此行为。构建恢复后应实点上述三个入口与返回菜单，核对重启模式、焦点、项目 ID 和无旧弹窗。

## 服务问题与复现

### W1 · 高 · 跨进程写入会丢项目

构造器在命名互斥量内读取列表、迁移和读取选择（`src/Engineering/WorkspaceStore.cs:76-100`），但 `:194-204,385-386` 只在发布整份内存列表时取得跨进程锁。加锁后没有重读或校验磁盘版本。`:226-242` 的选择文件写入只受实例锁保护，新增项目时也已释放列表锁。单文件原子替换（`src/Core/Contracts.cs:56-73`）无法防止陈旧快照覆盖。

**实测** 两个独立 Mono 进程指向同一空目录，都先构造并读到 0 项。依次放行 A 新增 A、等待退出，再放行 B 新增 B。两者均退出 0，第三个进程重载仅见 B。两次写入没有时间重叠，排除了同时抢写才会触发的解释。基线已有整表覆盖风险，本补丁的锁未解决。建议在同一跨进程锁内重读、按 ID 合并或拒绝版本冲突、发布列表与选择，并处理两次发布间的失败。回归时还要核对两实例交替切换和重启后的选择。

### W2 · 中 · 旧项目补 ID 成功，后续保存仍有兼容缺口

- **通过。** `src/Engineering/WorkspaceStore.cs:102-142` 在过滤之前按原行补 ID，优先沿用非空 `ProjectId`，拒绝与已有 ID 冲突的迁移，保留独立 `.pre-id-*.bak`。实测旧记录 `ProjectId=B` 配合 `CurrentId=B` 保持选中 B，首次迁移保留扩展字段。现有用例见 `tools/v5-context-accept.cs:77-127`。
- **后续写入丢字段。** `src/Engineering/WorkspaceStore.cs:86-87,134-142,385-386` 改用强类型列表整表保存。对上述 B 执行一次 `Touch` 后，合成字段 `Extra` 和旧键 `ProjectId` 从主文件消失，稳定 `Id` 仍在。建议保留未识别字段，并在普通保存后验证兼容性。
- **已有重复 ID 漏检。** `src/Engineering/WorkspaceStore.cs:104-106,116,130,151-164` 只检查待迁移 ID 的冲突。两条已有 `Id=A` 的记录实测同时载入，按 ID 查询只取第一条。建议加载时校验全表唯一性，对歧义记录提示恢复，避免自动改绑。
- **目录比较不一致。** `src/Engineering/WorkspaceStore.cs:45-48,191-198` 与 `src/Engineering/ProjectContext.cs:32-33,61-68,111-120` 对尾部分隔符处理不同。Mono 实测同一目录带与不带尾斜杠可生成两个 ID，随后当前项目对自身根目录的 `CanAccessPath` 返回 false。建议统一路径规范化并保留卷根语义，Windows 需复测。

### C1 · 高 · 未绑定冷启动混入项目会话，基线已有

`src/Ai/ChatService.cs:209-218,805-820` 加载全局与项目会话后，从全部会话中选最新一条。`src/UI/MainForm.cs:618-626,1652-1659` 应用未绑定状态时，`src/Ai/ChatService.cs:89-106` 因新旧项目均为 null 提前返回。虽然 `:179` 的列表按项目过滤，`Current` 可脱离该列表。`src/UI/Views/ChatView.cs:999-1012,1043` 分别使用两者。

**实测** 保存显式未绑定，令项目 A 会话最新，重新构造服务并应用持久化上下文。结果为 `Project == null`、`Current.ProjectId == A`、`Sessions.Contains(Current) == false`。调用 `BuildContext`（`src/Ai/ChatService.cs:738-749`）可在全局提示中找到 A 的合成消息。未发送到外部。建议构造时按范围选会话，早退和发送前校验会话归属，覆盖仅有项目历史和全局与项目混合两种重启情形。

### C2 · 中 · 未绑定时附件可选可发，实际读取必被拒绝

**通过。** `src/Ai/ChatService.cs:476-483,644-651,687-690` 对工具和提示使用同一项目边界。实测父级授权收窄到 A，嵌套 B 和项目外文件均被过滤。未绑定时根与文件授权均清空，工具侧拒绝生效。

**新增不一致。** `src/UI/Views/ChatView.cs:905-922` 和 `src/Ai/ChatService.cs:109-124,352-375` 仍允许未绑定选择和发送。开启文件访问并提供可信父目录后，实测 `AttachPath`、`Send` 都返回 true，待发列表被清空，最终回执为 `0/1`、`permission`，建议添加授权目录也无法解决。执行链见 `src/Application/AgentRuntime.cs:151-169`、`src/Ai/DocumentSkills.cs:84-88`、`src/Ai/ToolRegistry.cs:138-165`。建议保留未绑定默认拒绝，在选择与发送前明确提示先绑定项目。

### L1 · 高 · 两套脱敏逻辑相同，常用格式漏处理

**通过。** 文本日志两处 `Write` 和 `Store.Log` 均对消息调用脱敏，AI 结构化日志也已接入（`src/Ai/ProviderStore.cs:571-584`）。但 `src/Core/Store.cs:235-243` 与 `src/Core/Contracts.cs:365-373` 各维护一份正则。AI 请求失败会拼入错误文本（`src/Ai/AiClient.cs:220-221,941-945`）。

| 合成输入 | 两份 Redact 的实测输出 |
| --- | --- |
| `Bearer TEST_SAMPLE`、`api_key=TEST_SAMPLE`、`sk-TEST_SAMPLE` | 分别为 `Bearer ***`、`api_key=***`、`sk-***` |
| `{"token":"TEST_SAMPLE"}` | 原样保留 |
| `password="TEST_SAMPLE"` | 原样保留 |
| `Authorization: Basic TEST_SAMPLE` | `Authorization=*** TEST_SAMPLE` |
| `Bearer ABC+/TEST_SAMPLE==` | `Bearer ***+/TEST_SAMPLE==` |

通过 `DeskBox.Core.AppLog.Write` 写入隔离的 `deskbox.log`，7 行中 4 行仍含标记。建议共享单一实现，对敏感 JSON 字段和认证头整体清除值，对带引号的键值做回归，并分别检查两种日志的落盘内容。

## 隔离实测的边界

完整候选构建失败后，单独验证了服务。隔离测试程序集取候选的 `src/Engineering/WorkspaceStore.cs`、`src/Engineering/ValidationProgress.cs`、`src/Core/Contracts.cs`、`src/Ai/ChatService.cs`、`src/Ai/ToolRegistry.cs`、`src/Ai/DocumentSkills.cs`、`src/Application/AgentRuntime.cs` 七个原文件，其他应用源码取自基线，使用候选的 `tools/v5-context-accept.cs` 作为入口。基线文件通过内存文件描述符传给编译器，未替换工作区文件。

无参数首跑通过 15 项后因缺少编码 54936 中断。在临时工具目录补齐 Mono CJK 组件后复跑，得到 `V5 context: PASS 80 / FAIL 0`，退出码 0。上述额外探针使用该隔离程序集及临时合成目录。日志比较另从候选 `Store.cs:235-243` 原样提取方法在内存中编译，实际落盘测试限于候选 `Core.AppLog`。这些结果仅证明对应服务路径，完整候选仍未通过构建。
