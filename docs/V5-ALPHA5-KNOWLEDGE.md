# DeskBox 工程知识检索增量

此增量复用既有 `skills/documents/worker.py` 解析器、`DocumentSkills` 运行时和 `ProjectContext`，增加独立 `KnowledgeSearchService` 及「工程资料 → 工程文档正文检索」入口。未新增索引数据库或更改用户数据格式。

## 操作

1. 在顶部选择当前工程。
2. 在工程资料页的搜索框输入一个或多个词，多个词以空格隔开。
3. 选择「工程文档正文检索」。解析在后台运行，可取消。切换当前项目会取消旧请求，并丢弃迟到结果。
4. 选中命中项查看相对路径、原文位置、摘录、匹配词及 SHA-256；「定位原文件」只在资源管理器中选中源文件，不自动打开 Office 文档。

也可由 AI 文档工具 `doc.search` 调用相同解析器。AI 工具仍须通过原有文件授权；解析器不主动调用模型，但 Agent 工具的实际输出会依 Agent Runtime 现有项目外发授权返回给对应模型。

## 支持范围和判定

- PDF：提取文本页码；扫描件需要单独 OCR，全文检索不执行 OCR。
- DOCX：段落及表格行定位。
- XLSX/XLSM：工作表和行定位，沿用公式显示为公式、不求值的解析行为。
- TXT、Markdown、CSV、TSV、日志、JSON、XML、SCL 等文本：行号定位；其余可搜索类型沿用文档运行时白名单。
- 以空格切分词项，在同一页/段/表格行/文本行内统计匹配；按覆盖词数、完整查询短语和出现次数进行确定性排序。不是向量搜索或 AI 语义排名。
- 每份文档最多返回 3 个位置。每批最多扫描 100 个支持格式文件，应用工作台每批接收 300 条命中以覆盖该批全部位置。若调用方主动设置较低结果数并发生命中截断，结果置 `HitsTruncated`，不返回续页游标；调用方应提高 limit 后从头搜索，避免漏掉本批命中。仅当 `Incomplete=true` 且 `HitsTruncated=false` 时返回续页游标。应用服务向 UI 返回的不透明游标绑定项目 ID、规范化根目录、查询词及嵌套项目范围；UI 应原样传回，不解析或修改。它不是签名、授权凭据或目录快照。Agent `doc.search` 使用本机 worker 的 `NextCursor`/`cursor` 契约，仅能续查当前调用已授权的根目录。资料在分页期间移动、删除或新增时可能使游标失效或改变后续结果。单文件沿用 64 MB 与文本提取上限，整个子进程沿用 30 秒取消/超时边界。
- 对产生命中的文件计算 SHA-256，并检查读取前后的长度和修改时间。文件在搜索期间变化时不返回该文件命中，报告读取错误。哈希是来源核对值，不是不可篡改存储或合规签名。
- 非法、损坏或依赖缺失的文件列为可见读取错误；其他文件继续检索。每个结果经 C# 服务再次校验项目路径，嵌套其他项目目录排除。相对路径用于显示，完整路径仅由本地定位动作使用。

解析使用本机 Python 和已有文档依赖。未配置运行时或 PDF/Excel 解析依赖时返回明确错误；纯文本搜索不要求 PDF、Excel 可选依赖。没有持久全文索引，所以检索会实时扫描目录，资料过多时会出现上限标记。

## 服务契约

`KnowledgeSearchService.Search(ProjectContext project, string root, string query, int limit, CancellationToken cancellation)` 开始搜索；分页重载额外接收 `cursor`。查询必须是 1–256 字符。服务拒绝越界、重解析路径、空项目上下文及不匹配当前工程/根目录/查询/嵌套项目范围的游标。输出绑定 ProjectId，包含本批扫描数、`Incomplete`、`HitsTruncated`、不透明下一页游标、命中和逐文件问题；命中带项目相对路径、原始路径、引用位置、摘录、哈希、词项及分数。若调用方结果上限小于本批总命中，标记 `HitsTruncated` 且不提供续页游标；需提高 limit 从头检索。界面必须在异步返回时再次核对 `SameScope`。资料在批次间变化时，失效游标返回错误并要求重新搜索，不会回退为第一页或伪报完成。

适配器调用 `DocumentSkills.Run` 的本地子进程解析。没有单独添加持久化数据；搜索不改变项目资料、验证记录或原文件。

## 验收

`tools/knowledge-search-accept.cs` 使用两个嵌套合成项目和 205 份合成文档测试：原有多词检索、排序、定位、哈希、损坏文件诊断、隔离、越界拒绝、取消及切换，加上百份边界、跨页无重复、完整取回、越界游标、错误查询/项目重用游标和游标失效。`tools/knowledge-worker-accept.py` 验证 Windows 管道的 UTF-8 BOM 输入、来源定位和 SHA-256。`tools/v5-context-accept.cs` 检查当前工程选择后检索入口存在、启用且作用域正确。Windows GitHub Workflow 编译并运行知识服务验收，也会在原生 UI 验收步骤检查该入口。

各项运行环境、源码提交、Windows UI 与安装包 SHA 以[版本证据](V5-BUILD-PROVENANCE.md)及下方更新的验收章节为准。未完成 Windows 原生运行时不得将 Linux 交叉构建描述为 Windows 实测。

## alpha.5.5 Windows 验收

alpha.5.5 的原生验收基线为受测源码 `622dd33d1a4d441a9cebfd9527c1cd8bab2efb40`，Windows 工作流 [46472474963](https://github.com/zong-technology/DeskBox/actions/runs/46472474963) 成功。该版知识检索服务 10/10、UTF-8 BOM 管道请求、来源引用和 SHA-256 夹具通过；分页续查是 alpha.5.6 增量，等待新的 Windows 候选验收。alpha.5.5 工程上下文原生 UI 在 96、120、144 DPI（100%、125%、150% 缩放）各通过 152 项，安装/升级/回滚/卸载 85 项、原生应用检查 138 项。

已从工作流归档下载并重新校验安装器、便携 ZIP、原生程序及逐文件校验清单：程序 SHA-256 `4c84ae94ab536891ac9a6f264ea734787191124c3601a6e931717ea7efa2eeab`，安装器 `cf7dc253bb6f3abb1349acce986f6c5da1e6ec59edb0a9ccdd045fba9511647a`，便携 ZIP `01c830fd973e0377b5a575e0c0df101ab2d842e7ecf006ef8b4125af349b89e6`。安装报告和清单中的程序、便携 ZIP 内的程序及原生归档程序字节一致。该流程验证包内容与已安装程序一致，但**没有单独启动便携 ZIP**。

UI 归档含 159 张 PNG。[搜索页截图（1600×900，96 DPI）与验收日志](https://github.com/zong-technology/DeskBox/actions/runs/46472474963/artifacts/15402389907) 显示选定项目、检索入口、命中结果、原文摘录和来源路径均可见，未发现遮挡或截断。该自动化运行器只有 1920×1080 物理显示器，2K/4K 捕获请求记录为阻塞；不得将其称为 2K/4K 实屏验收。

alpha.5.5 的成功运行还包含既有 alpha.4 验证、备份恢复及安装/TIA 离线回归归档；本次只对报告中实际列出的范围作结论。持证 TIA Portal V20、真实 DeltaV 样本、便携独立启动、200% DPI、多屏和 2K/4K 实屏仍未验证。alpha.5.5 产物归档及 SHA 见[版本证据](V5-BUILD-PROVENANCE.md#alpha55-工程知识检索候选-sha-256)。

## alpha.5.6 分批续查增量

对超过首批 100 份文档的工程，应用服务向工作台返回绑定当前搜索范围的不透明续页令牌。工作台显示「继续扫描下一批」操作；每批扫描最多 100 份、最多返回 300 个位置（每个文件最多 3 个），确保扫描游标不会越过未返回的命中。点击继续会关闭当前结果窗并启动后台批次；主搜索按钮可取消，切换工程会取消并丢弃旧批次。关闭结果窗后，搜索页按钮仍可继续当前批次。修改搜索词会重新从第一页执行。

续页不持久化数据。应用层游标为不透明范围令牌，校验项目、根目录、原查询和嵌套项目边界后才会交给解析器；UI 不应解码、编辑或拼接。解析器重新找到上批末尾文件后才继续。末尾文件缺失、游标越界或工程目录变化时明确报错，不会将失效游标静默重置到开头。Agent `doc.search` 对外返回 worker 级目录相对游标；每次调用仍执行当前项目路径授权。游标不是快照，分页跨批次没有文件树快照，新增且排在游标之前的文件不会出现在当前续查结果中；若要求全量一致结果，应在资料稳定后从头重跑。每批独立进行 SHA-256 与读取期间变更检测。

## alpha.5.6 Windows 验收

Windows 工作流 [46559361964](https://github.com/zong-technology/DeskBox/actions/runs/46559361964) 基于源码 `334f955c460caa7e3a8d80880f231238aefd2e74` 成功完成。工程知识服务验收 **18/18**，Worker 管道验收通过；原生工程上下文 UI 在 96、120、144 DPI（100%、125%、150%）各 **160 项**通过。原生 UI 验收使用 105 个合成 TXT 文件及既有离线夹具，实际打开结果窗，检查每批命中数、继续操作、查询修改后从第一页重启；运行没有访问生产工程资料。安装、升级、回滚和卸载 **85 项**，安装程序上的原生应用检查 **138 项**均通过。工作流还完成既有 PLC/FHX、PI/UFL、验证、仪表等离线回归步骤。

原生截图归档共 165 张 PNG，其中分页结果包括首批和末批在 96/120/144 DPI 下的 6 张截图。 [原生 UI 截图与日志](https://github.com/zong-technology/DeskBox/actions/runs/46559361964/artifacts/15444274932) · [Windows 安装、便携包与 SHA-256 清单](https://github.com/zong-technology/DeskBox/actions/runs/46559361964/artifacts/15444618275) · [安装/升级验收日志](https://github.com/zong-technology/DeskBox/actions/runs/46559361964/artifacts/15445416697) · [验证回归日志](https://github.com/zong-technology/DeskBox/actions/runs/46559361964/artifacts/15445131276) · [原生程序与回归证据](https://github.com/zong-technology/DeskBox/actions/runs/46559361964/artifacts/15444738051)

| Windows 文件 | SHA-256 |
| --- | --- |
| `DeskBox.exe` | `aec1d5df14e09245d3a8f5c33fede86be95f68a03472a0f6be4b4bbaa35a8570` |
| `DeskBox-5.0.0-alpha.5.6-Setup.exe` | `6be3401172d1def01f2d121e2ec287f230b30f0df3a4e93e1d2a54e1f65d9e02` |
| `DeskBox-5.0.0-alpha.5.6-Portable.zip` | `e2e31ad18245bfb9540444d99aa77d8775643d52c4c81d4914a514e8e862b1c4` |

以上摘要已对下载归档中的文件重新计算并与 Windows `SHA256SUMS.txt`、构建清单和安装报告交叉核对；便携包内的程序与已验证安装程序字节相同。**便携 ZIP 未单独启动验证**。GitHub 托管运行器物理显示为 1920×1080，2560×1440、3840×2160 实屏及 200% DPI 仍未验证。工作流记录桌面主版本控件在 2K/4K 的截图请求被阻止；分页对话框截图按实际窗口尺寸捕获。
