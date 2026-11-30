# DeskBox 5.0.0-alpha.5.3 通信资料台账

## 导入和查阅

1. 选择工程，从「现场工程 → 通信资料」进入，也可以在统一工程 Tag 工作台切换到「通信资料」标签。
2. 选择工程目录内的 CSV、TSV 或 XLSX。为每次完整资料快照指定不同版本，XLSX 可选择一张工作表，文本默认自动识别 Unicode 或 UTF-8。需要时显式选择 GB18030 等编码。
3. 点击「预览导入」，查阅来源和逐行诊断。阻塞错误须修正后重新预览。寄存器区间重叠为提示，帮助核对别名或位映射。
4. 点击「确认入册」。已保存的版本可以筛选点位、协议、设备、地址和 Tag ID。选中点位可核对规范化字段和原文位置。「定位来源」会重新校验原件 SHA-256，CSV/TSV 显示对应文本片段，XLSX 显示工作表及行号。
5. 可选较早版本为比较基线，再对当前浏览版本执行「比较版本」。匹配同一 `PointId`，统计新增、删除和修改。差异 JSON 包含双方的位置和哈希。点位 CSV/XLSX 导出包含原始来源、版本 ID 和行号，导出保存在当前工程内的一个新文件。
6. 对已记录字节序的 Modbus FLOAT32 点位，可选择「解码样本」，手动输入已经采集的两个 16 位寄存器值。该值只在窗口中显示。

每次导入作为一份项目资料快照。不同内容范围的快照相互比较时，缺少的点位会在差异中显示删除。台账历史中的原版本可继续查询。

## 表头与识别范围

| 字段 | 要求 |
| --- | --- |
| `PointId`（点位编号）、`Protocol`（协议）、`Device`（设备） | 均必填。点位编号在同一版本内唯一，忽略大小写。同一逻辑点位应跨版本沿用编号。设备是逻辑名称，协议为 Modbus RTU、Modbus TCP 或 OPC UA。 |
| `UnitId`（单元号）、`Table`（寄存器区）、`Offset`（零基偏移）、`Width`（占用数量） | Modbus 必填。RTU 单元号 1–247，TCP 字段范围 0–255。寄存器区为 holding、input、coil 或 discrete。偏移为 0–65535 的十进制整数，数量为连续字或位。传统 4xxxx 文档编号按来源约定先换算到相应区域的零基偏移。 |
| `NodeId`（节点标识） | OPC UA 必填。支持 `i=`、`s=`、`g=`、`b=`，可使用命名空间索引 `ns=` 或 URI `nsu=`。省略命名空间按索引 0 处理，字符串标识保留大小写。索引和 URI 按导出内容分别追踪。 |
| `DataType`（数据类型）、`ByteOrder`（字节序） | 类型可留空。类型为 FLOAT32 时需在 holding 或 input 记录中占用 2 个寄存器，填 ABCD、BADC、CDAB 或 DCBA。其他数据类型的宽度按项目资料列示。 |
| `TagId`（工程TagId）、`Description`（说明） | 可选。填写 Tag ID 时核对当前项目统一 Tag 台账中的稳定 ID。说明保留来源文字。 |

CSV 合成示例：

```csv
PointId,Protocol,Device,UnitId,Table,Offset,Width,NodeId,DataType,ByteOrder,TagId,Description
Pressure,Modbus TCP,Fixture-1,1,holding,0,2,,FLOAT32,CDAB,,Synthetic fixture
Flow,OPC UA,Fixture-2,,,,,ns=2;s=Flow,Double,,,Synthetic fixture
```

## 项目隔离和恢复

确认时重新核验文件字节、项目、预览完整性和台账修订令牌。写入为原子替换，项目台账保存在应用数据的 `communication-catalog/`。显示上一版备份时台账只读，可显式恢复并保留损坏文件。应用备份包含索引和快照，工程来源文件由项目目录备份管理。旧版仍可读取原有 Tag 台账与其他工程数据。

本次范围为离线资料。NodeId 可验证格式，设备的实际地址映射、命名空间注册表和通信连通性需要授权工程环境。当前使用标准化表头和单一工作表，设备厂商特定导出需先转换表头。PI/UFL、GSD/GSDML、其他工业协议资料和已授权的在线诊断留到后续增量。

## 验收

Linux .NET Framework 4.8 交叉构建通过，0 错误、5 项既有警告。Mono 下通过 74 项工程数据和 32 项工程上下文检查。26 项新增业务断言覆盖输入边界、节点格式、重复及重叠、双格式导出、项目隔离、文件变化、并发、备份与恢复，包含 4,000 行 Modbus TCP 合成资料的解析检查。 [工程数据测试](../tools/v5-engineering-data-accept.cs) · [原生入口测试](../tools/v5-context-accept.cs) · [Windows 候选](https://github.com/zong-technology/DeskBox/actions/runs/46382394815)

首轮 Windows 检查在备份恢复断言中失败。新台账和损坏副本采用较短的文件名，修复 Windows 备份暂存目录的路径长度问题。恢复测试的错误输出保留备份服务的具体诊断。通过截图复核发现差异页沿用了点位视图的表头，最终候选使用专用差异列，并验证越界偏移不能确认入册。 [恢复复验](https://github.com/zong-technology/DeskBox/actions/runs/46382679956) · [最终候选](https://github.com/zong-technology/DeskBox/actions/runs/46383132040)

最终候选在原生 Windows 100%、125%、150% 缩放下各通过 142 项界面与工程上下文检查。归档 150 张截图，其中 6 张为通信点位和差异，均已人工核对。合成资料覆盖从现场工程打开、预览拒绝越界地址、确认两个版本、按 SHA-256 查原文和比较偏移。 [截图与原生界面日志](https://github.com/zong-technology/DeskBox/actions/runs/46383132040/artifacts/15359417466)

Windows Server 2025 原生构建通过 74 项工程数据、56 项仪表、72 项 AI／MCP 回环以及 186 项 TIA 离线检查。安装、升级、回滚及卸载通过 85 项。未签名安装包及便携版内的原生程序与验收载荷一致，哈希已复核。 [安装包](https://github.com/zong-technology/DeskBox/actions/runs/46383132040/artifacts/15360071903) · [安装报告](https://github.com/zong-technology/DeskBox/actions/runs/46383132040/artifacts/15359368508) · [业务回归日志](https://github.com/zong-technology/DeskBox/actions/runs/46383132040/artifacts/15359218718) · [版本和哈希](V5-BUILD-PROVENANCE.md#alpha53-离线通信候选-sha-256)
