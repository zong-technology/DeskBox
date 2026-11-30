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
- 每份文档最多返回 3 个位置，结果最多 30 条；工作台请求 20 条。目录最多扫描 100 个支持格式文件，超限显式标记 `Incomplete`。单文件沿用 64 MB 与文本提取上限，整个子进程沿用 30 秒取消/超时边界。
- 对产生命中的文件计算 SHA-256，并检查读取前后的长度和修改时间。文件在搜索期间变化时不返回该文件命中，报告读取错误。哈希是来源核对值，不是不可篡改存储或合规签名。
- 非法、损坏或依赖缺失的文件列为可见读取错误；其他文件继续检索。每个结果经 C# 服务再次校验项目路径，嵌套其他项目目录排除。相对路径用于显示，完整路径仅由本地定位动作使用。

解析使用本机 Python 和已有文档依赖。未配置运行时或 PDF/Excel 解析依赖时返回明确错误；纯文本搜索不要求 PDF、Excel 可选依赖。没有持久全文索引，所以检索会实时扫描目录，资料过多时会出现上限标记。

## 服务契约

`KnowledgeSearchService.Search(ProjectContext project, string root, string query, int limit, CancellationToken cancellation)` 返回 `KnowledgeSearchOutcome`。输入必须是已选项目、项目可访问目录和 1–256 字符查询。拒绝越界、重解析路径及空项目上下文。输出绑定 ProjectId，包含扫描数、是否完整、命中和逐文件问题；命中带项目相对路径、原始路径、引用位置、摘录、哈希、词项及分数。界面必须在异步返回时再次核对 `SameScope`。

适配器调用 `DocumentSkills.Run` 的本地子进程解析。没有单独添加持久化数据；搜索不改变项目资料、验证记录或原文件。

## 验收

`tools/knowledge-search-accept.cs` 使用合成的两个嵌套项目测试：本地多词检索、排序、行位置、原始哈希、相对路径、损坏文件诊断、嵌套项目隔离、越界拒绝、预先取消及工程切换，共 10 条。`tools/knowledge-worker-accept.py` 验证 Windows 管道的 UTF-8 BOM 输入、来源定位和 SHA-256。`tools/v5-context-accept.cs` 检查当前工程选择后检索入口存在、启用且作用域正确。Windows GitHub Workflow 编译并运行知识服务验收，也会在原生 UI 验收步骤检查该入口。

各项运行环境、源码提交、Windows UI 与安装包 SHA 以[版本证据](V5-BUILD-PROVENANCE.md)及下方更新的验收章节为准。未完成 Windows 原生运行时不得将 Linux 交叉构建描述为 Windows 实测。
