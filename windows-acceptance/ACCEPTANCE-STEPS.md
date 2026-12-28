# DeskBox 候选 B · Windows 原生回归

2026-12-27 受测源码 `0ed700f`，[Windows 运行 52076098687](https://github.com/zong-technology/DeskBox/actions/runs/52076098687/job/161021737147) 结论为 `failure`。主程序和 13 组均编译成功，12 组通过。[首跑](https://github.com/zong-technology/DeskBox/actions/runs/51962177194)的编译参数问题已修复，[第二轮](https://github.com/zong-technology/DeskBox/actions/runs/52018208885)失败的 `v5-runtime-accept` 使用短临时路径后通过 103 项。

- `backup-restore-accept` 先报告证据与元数据校验失败，随后在 [CheckValidationBackup](../tools/backup-restore-accept.cs#L82-L87) 读取备份中的 `.bin` 文件时抛出 `System.IO.PathTooLongException`。那次运行中，该组使用输出目录下的 `tmp`。复验时核对备份路径长度、校验结果和最终汇总。
- 主窗口等待 45 秒超时，未取得截图和 UI Automation 记录。脚本因一组失败退出 1，窗口取证单独判定。人工场景和 DPI 待测。安装升级、整套 12 页视觉回归及发布签名另行验收。

**修复后复验记录。** 据交接资料，`698267c` 的[Windows 运行 52080358993](https://github.com/zong-technology/DeskBox/actions/runs/52080358993)已通过 13/13 组。此结论仅覆盖该版自动化回归。截图、人工交互、DPI 与[后续安装候选](../docs/PROJECT_STATE.md)分别核验。 Linux 上 PowerShell 解析通过，Mono 抽查 5 组共 253 项通过。下列步骤适用于修复后的脚本，以上首次备份路径失败属于 `0ed700f`。

## 一键构建和测试

在可还原的隔离 Windows x64 虚拟机中使用普通测试账号。准备 Windows PowerShell 5.1、.NET Framework 4.8（含 C 盘 Framework64 的 csc.exe）和已有的本机 Python 3（预装 pymupdf、openpyxl、pypdf）。允许本机回环 HTTP/SSE 和子进程，断开外网，不登录云账号，不连接工业设备。用空白桌面及合成资料，确认没有其他 DeskBox 进程或历史数据。检查 D 盘和系统临时盘剩余空间。

把**整个候选工作区**放在短路径，如 D:\DB。复现上述运行时使用 `agent/codex/p0-d2-candidate-b` 的 `0ed700f`，包含本目录与全部测试入口。验证后续修复时另记实际受测 SHA。

在仓库根目录的 Windows PowerShell 执行下列命令。若 PATH 中没有可用的 python.exe，在第一行末尾追加 `-Python 'D:\Python311\python.exe'` 并替换为实际路径。脚本不安装依赖。

```powershell
powershell.exe -NoProfile -File .\windows-acceptance\build-and-test.ps1
$LASTEXITCODE
```

- 从控制台复制本轮 Output 路径，位于 `dist\ui-qa-candidate-b\日期时间毫秒\`。保留 `summary.log`、`inputs.sha256`（C# 源码、测试入口、夹具和脚本）、`build.log`、每组的 `*-build.log` 和运行日志。记录 Windows 版本、框架、Python 版本、源码 HEAD（无 Git 时注明来源）、工作区变更及 DeskBox.exe SHA-256。不同轮次分开归档。
- 退出码 0、脚本列出的 13 组都有 PASS 汇总且末尾显示全部通过才算自动通过。运行时组使用本机 Python 和 stdio 夹具。按日志抄录实测数量，Windows 有额外的工程权限断言。历史 Linux 的 309 项不作本轮结果。
- 上下文、项目工作流、报告计划、运行时和备份恢复组分别使用 `dist` 下独立的随机短目录作为 TEMP 和 TMP。每组结束即还原并清理，日志仍在 Output。核对 `summary.log` 中各组的 `temp=`、`length=` 和 `max=`。若在 `<组名>-temp` 阶段超限，缩短检出路径。备份恢复组为同秒生成的第二份恢复前快照预留 200 个字符，临时目录最长 39 个字符。按上述 Windows 运行的目录结构推算，38 字符的短目录加最长后缀共 238 字符。
- 主程序构建或前置检查失败会中止。单组失败继续其余组，最终返回 1。先在控制台或 `summary.log` 查找 `FAIL` 行的 `phase=`，再到对应日志核对首个错误及行号。编译或运行返回非零、通过汇总缺失时，脚本会摘录日志末尾最多 16 行。缺依赖、执行策略限制、空间不足或未完成记 BLOCKED，断言不符记 FAIL。修复环境后整轮重跑。不要启动旧目录下的 EXE 补测。

## 自动取证与人工启动

套件循环结束后，即使有单组失败，脚本也会检查同会话已有的 DeskBox 进程。发现已有实例时记录 PID 并停止取证，避免唤起其他版本。否则用独立的 `ui-home` 和 `ui-temp` 启动当轮 DeskBox.exe，最多等待 45 秒。仅接受该 PID 下唯一可见、标题精确为 `DeskBox` 的 WinForms 顶层窗口，允许有隐藏所有者。

- 在 `summary.log` 核对会话、进程存活、句柄、退出码、是否强制结束及 SCREENSHOT、UIA 结果。在 `windows.log` 检查窗口变化、所有者、可见性、类名和标题。进程提前退出时可能还未生成窗口日志，另查 `DeskBox.stderr.log` 和 `ui-home` 下的应用日志。空 stderr 不能证明启动成功。
- PrintWindow 失败时会尝试复制整个虚拟桌面，请仅在空白隔离会话执行。另用 UI Automation 记录控件类型和名称。每次采集限时 15 秒，结束后关闭本次进程。人工核对 `DeskBox.png`、`controls.txt` 和对应日志。无交互桌面、会话断开或其他窗口遮挡都可能影响取证，`interactive=True` 也不能保证画面有效。取证独立于套件判定。

将下方第一行替换为本轮 Output 绝对路径。在同一个 PowerShell 窗口执行，之后每次重启仅重复最后一行。检查数据目录可写，若出现旧项目或数据落到默认路径，立即停止并检查隔离环境。

```powershell
$run = 'D:\DB\dist\ui-qa-candidate-b\替换为本轮目录'
$env:DESKBOX_HOME = (New-Item -ItemType Directory -Path "$run\manual").FullName
$env:DESKBOX_DOCUMENT_PYTHON = (Get-Command python.exe).Source
New-Item -ItemType Directory -Path "$run\A","$run\B","$run\evidence"
Set-Content "$run\A\probe.txt" 'ONLY-A-731' -Encoding UTF8
Set-Content "$run\B\probe.txt" 'ONLY-B-952' -Encoding UTF8
Get-FileHash "$run\DeskBox.exe","$run\A\probe.txt","$run\B\probe.txt"
Start-Process -FilePath "$run\DeskBox.exe" -WorkingDirectory $run -PassThru
```

若使用了 -Python，将第三行的赋值改为相同的 Python 绝对路径。检查任务管理器中进程路径、PID 和 EXE 哈希。重启均从托盘右键退出并等原 PID 消失，关闭窗口可能只会最小化。只读核对 manual 下的 `engineering-workspaces.json` 中 Id、Name、Root 和 `engineering-current.json` 中 CurrentId、Unbound。首次未绑定可能尚无状态文件。

每个编号、缩放和窗口组合单独记录一行。截图或录屏放在 evidence 下，文件名用「编号-缩放-窗口-序号」。记录实际提示全文、复现顺序和证据相对路径。只保留合成内容。未执行填待测，禁止用自动 PASS 代替点击结果。

| 时间 / 测试人 | 编号 | 系统缩放 / 实测 DPI / 窗口像素 | PID / 模式 | 操作前后 Id 或未绑定 | 实际结果 | PASS / FAIL / BLOCKED | 证据 / 缺陷号 |
|---|---|---|---|---|---|---|---|
| | | | | | | 待测 | |

## 逐项点击

每条入口均从经典驾驶舱开始。若首次已在工程工作区，先执行 N2。以下“项目中心”应显示工程工作区的项目目录、筛选框和「新建项目」，经典右栏消失，无旧项目舱弹窗。每次进入都核对绑定状态未被导航改变。

| 编号 | 操作 | 预期 | 记录 |
|---|---|---|---|
| N1 | 在经典侧栏点击「项目舱」，按 Tab、Shift+Tab 到项目筛选框，输入关键词再按 Esc | 打开项目中心，焦点可见且无遮挡，Esc 清空关键词 | 入口、焦点截图及按键顺序 |
| N2 | 打开工作区顶栏「工具」，点「切换经典模式」 | 回到经典驾驶舱，侧栏可用，项目状态保持 | 菜单展开和返回后截图 |
| N3 | 按 Ctrl+K，输入「项目中心」，选中同名命令并按 Enter | 命令面板关闭，进入同一项目中心，仅切换一次 | 命令选中和目标页截图 |
| N4 | 重做 N2，在主窗按一次 Ctrl+Shift+P | 直接进入项目中心，无残留菜单或重复窗口 | 从按键前到目标页的录屏 |
| A1 | 顶部选择「未绑定工程 · 全局工具」，进「AI 工程中心」，输入草稿，点「添加附件」，再用 Tab 回输入框继续输入 | 显示「请先绑定项目，再选择并发送附件。」不弹文件框、不添加或发送文件，草稿可继续编辑 | 提示、草稿、焦点和待发状态截图 |
| A2 | 到项目中心点「新建项目」，选本轮 A 目录，名称填「泵站」，类型 PLC，同步选「否」。在设置的「文件与隐私」启用 AI 文件访问 | 本地新增一项，当前项目指向 A，未启动账号同步 | 记录 A 的 Id、Root、当前选择和权限 |
| A3 | 回 AI 工程中心，确认已绑定 A。点「添加附件」先选 B 下的 probe.txt，再选 A 下的 probe.txt | 跨目录被拒，提示选择当前项目目录内文件。正确选择后只待发 1 个文件，输入框可继续输入 | 两次提示、待发数量及焦点 |
| A4 | 保持本机读取，勿勾选模型分析，输入「读取所选附件」并点发送，等回执完成 | 实际返回 ONLY-A-731、文件出处及匹配的 SHA-256，无 B 标记。发送后待发清空，无外发 | 保存消息、回执及 Get-FileHash 对照，只有“已选择”不能通过 |
| R1 | 绑定 A 后在工程模式托盘退出并重启 | 新 PID 仍为工程模式且当前 Id 为 A，不要求恢复同一子页 | 退出前后模式、PID、CurrentId |
| R2 | 执行 N2，托盘退出并重启，再依次执行 N1、N2、N3、N2、N4 | 重启为经典驾驶舱，三条入口在已绑定时仍保持 A | 两次启动路径、模式和各入口前后 Id |
| P1 | 新建项目选 B 目录，仍填「泵站」，看到提示后改为「泵站乙」，同步选「否」。再尝试新建并选择 A 目录 | 重名提示「项目名称已存在，请换一个名称。」重复目录也被拒。改名后仅有 A、B 两个不同 Id | 两条提示和 Id、Root 对照 |
| P2 | 托盘退出。复制 manual 到同级 twins，仅在副本的 engineering-workspaces.json 中把 B 的 Name 改为「泵站」，保持两者 Number 相同、Id 和 Root 各异，保存 UTF-8。设 `$env:DESKBOX_HOME = "$run\twins"` 再启动 | 历史同名记录均可加载，顶部选择菜单用完整根目录区分两项 | 菜单截图及副本两条 Id、Root |
| P3 | 从顶部按路径切 A、B，分别发送各自 probe.txt。项目中心单击预览另一项，再双击打开，重启复核 | 每次勾选、CurrentId、回执标记与目录一致，项目会话互不串用。单击只预览，双击切换，重启保留最后选择 | 按切换顺序保存 Id、回执和重启后截图 |
| C1 | 保持首个窗口运行，最小化后再次执行同一 Start-Process，快速重复两次 | 原窗口唤起或出现已运行提示，短暂启动进程退出，最终只有原 PID、一个托盘实例，项目未重复 | 任务管理器前后 PID、路径、项目总数和当前 Id |
| C2 | 打开本轮 v5-candidate-b-accept.log，查找两次 both processes completed、stale writer retains both projects 和 overlapping batches retain all projects | 两个独立写入进程均正常结束。顺序写保留 2 项并选 B0，交叠写共 18 个不同 Id，末选 C7 或 D7。另核对 independent changes on the same ID merge 通过 | 抄录 PASS 行号及 summary.log 退出码。单实例唤起不能证明并发写入成功 |

## 实际 DPI 矩阵

每档在 Windows「设置 → 系统 → 显示」更改主屏缩放，按系统要求注销再登录，重新启动进程。每档使用独立空白资料副本，从 N1 到 A4 重做一次，再在各窗口复测三入口、返回、筛选与附件操作。可在每档开始前还原到启动前的虚拟机快照，先导出上一档证据。C2 属于服务检查，只需本轮一次。

| 缩放 | 目标 DPI | 1024×768 | 1280×800 | 1600×900 |
|---|---|---|---|---|
| 100% | 96 | 待测 | 待测 | 待测 |
| 150% | 144 | 待测 | 待测 | 待测 |
| 200% | 192 | 待测 | 待测 | 待测 |

每格用现有窗口检查工具核对实际窗口像素和窗口 DPI，附系统缩放截图及全窗原图。检查中文标签、首末行、滚动、菜单边缘、焦点框、提示和发送按钮均可见可点，鼠标命中与显示位置一致。遇裁切、遮挡或错误缩放记 FAIL 并截局部图。分辨率不足或无法核实 DPI 记 BLOCKED，不能用图片缩放代替。结束后托盘退出，归档证据，关闭测试终端并还原虚拟机。
