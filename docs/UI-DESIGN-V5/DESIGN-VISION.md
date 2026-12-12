# DeskBox V5.0 · 沉浸式 AI 工程操作系统

**Immersive AI Engineering OS** 面向自动化、PLC、DCS、制药验证、现场工程及日常办公。工程师应能在同一项目中打开授权资料、定位工程对象、处理多项任务，并把当前上下文交给 AI。设计同时追求专业操作效率、高信息密度、沉浸感、长时间使用的舒适性，以及工程电脑上的稳定性。

## 已确认的产品决定

2026-12-11，产品负责人确认专业工程工作空间与沉浸式 AI 指挥中心同时作为最终视觉方向。两种模式共享设计系统、项目上下文、业务命令、运行回执与数据。切换模式只改变工作空间的呈现。变更整体方向需产品负责人确认。2026-12-12 已按产品负责人发来的两张内嵌图逐区核对布局。原始 PNG 的交付与文件校验单独登记。[双模式基准](VISUAL-BASELINE.md) · [原图登记](references/README.md)

Alpha 功能优先，保留 WinForms、.NET Framework 4.8、已有数据格式和人工操作入口。提供可操作全部已实现功能的基础 UI。保留 Recovery 已交付修复，将全量 UI 重构放在 Beta。页面装饰、动画和材质调整不占用当前业务迭代。[当前开发状态](../PROJECT_STATE.md) · [实施路线](IMPLEMENTATION-ROADMAP.md)

## 按任务查阅

| 当前问题 | 规范 |
| --- | --- |
| 工程人员如何搜索、选择对象、并行处理工作？ | [全局交互](UX-PRINCIPLES.md) · [自适应工作空间](ADAPTIVE-WORKSPACE.md) |
| AI 如何展示执行、批准、失败和恢复？ | [AI 交互与真实状态](AI-INTERACTION.md) |
| 页面如何使用材质、主题、背景和动效？ | [设计系统](DESIGN-SYSTEM.md) · [主题](THEME-SYSTEM.md) · [动效](MOTION-SYSTEM.md) · [性能分级](PERFORMANCE-MODES.md) |
| Beta 要设计哪些页面、如何验证？ | [24 页清单](PAGE-INVENTORY.md) · [Windows 验收](UI-ACCEPTANCE-CRITERIA.md) |
| 更换表现层会涉及哪些现有代码？ | [架构核查](ARCHITECTURE-REVIEW.md) · [技术选型验证](TECH-STACK-EVALUATION.md) |
| 何时冻结接口和移交？ | [阶段路线](IMPLEMENTATION-ROADMAP.md) · [交接包](AGENT-HANDOFF.md) · [现行 UI-HANDOFF](../UI-HANDOFF/PRODUCT-OVERVIEW.md) |

本目录描述目标及验收方法。各项功能的已实现范围、实测环境与剩余问题以项目状态、功能矩阵和版本验收记录为准。[功能矩阵](../V5-FUNCTION-MATRIX.md) · [Recovery 验收](../RECOVERY-ACCEPTANCE.md)
