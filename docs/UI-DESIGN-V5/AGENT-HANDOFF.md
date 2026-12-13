# Beta.1 UI 交接包

功能冻结后，由产品负责人按原型质量和技术兼容性确认实际负责人。暂定 ChatGPT 负责产品、UX 及高保真设计，Figma 承载视觉、组件与交互规范，Claude Code 负责最终表现层架构与实现，Gemini 独立审查视觉和交互，Codex 维护核心业务、回归、构建与验收。本规范登记未来分工。

| 交接物 | 现有入口与冻结时应补齐的内容 |
| --- | --- |
| 全部功能、页面、组件、用户路径 | 按实际入口、前置权限与测试结果核对状态。补齐 24 页的逐项映射与高保真稿。[功能](../UI-HANDOFF/FEATURE-INVENTORY.md) · [页面](PAGE-INVENTORY.md) · [导航](../UI-HANDOFF/NAVIGATION-MAP.md) · [组件](../UI-HANDOFF/COMPONENT-INVENTORY.md) · [操作流程](../UI-HANDOFF/USER-FLOWS.md) |
| 服务接口、数据模型、命令、事件、状态机 | 按受测版本列出输入输出、线程、取消、ID、顺序与终态，标出尚需新增的精细阶段。[服务](../UI-HANDOFF/SERVICE-CONTRACTS.md) · [模型](../UI-HANDOFF/DATA-MODELS.md) · [命令](../UI-HANDOFF/COMMANDS.md) · [事件](../UI-HANDOFF/EVENTS.md) · [状态](../UI-HANDOFF/UI-STATES.md) |
| 权限与项目隔离 | 列明项目文件授权、AI 环境、外部模型与工具审批、角色/审核，以及切换项目和撤销的处理。[约束](../UI-HANDOFF/DESIGN-CONSTRAINTS.md) · [架构](../ARCHITECTURE.md) |
| 错误、测试用例、已知问题 | 保留用户可见错误、恢复动作、同场景的旧/新证据、失败与阻塞，标出独立 Windows、持证 TIA、iPhone 的覆盖。[错误](../UI-HANDOFF/ERROR-STATES.md) · [验收记录](../RECOVERY-ACCEPTANCE.md) · [技术债](../V5-TECHNICAL-DEBT.md) · [架构障碍](ARCHITECTURE-REVIEW.md) |
| 原始参考图片、设计规范、选型报告 | 逐张核对原件字节与来源，交付设计系统、交互与页面稿。Beta.1 补测各候选技术并记录决定。[原图清单](references/README.md) · [设计索引](DESIGN-VISION.md) · [选型方案](TECH-STACK-EVALUATION.md) |
| 安装、升级、备份及回滚 | 写明受测 SHA、包校验、环境和步骤。在副本中复现安装/回退并检查旧数据。[Windows 安装](../WINDOWS-INSTALL.md) · [构建与回滚证据](../V5-BUILD-PROVENANCE.md) · [恢复回归](../../tools/backup-restore-accept.cs) |

交接验证选取一条授权资料分析或验证追踪流程，由新表现层复用同一服务运行，核对返回 DTO、项目范围、真实回执与错误处理。旧入口仍用同一测试资料回归。Alpha 变更随业务提交维护 UI-HANDOFF。冻结时将实际源码 SHA、报告、原图接收情况和剩余项一起移交。[交接入口](../UI-HANDOFF/PRODUCT-OVERVIEW.md)

可复用[跨系统 Tag 核对](../UI-HANDOFF/USER-FLOWS.md#跨系统-tag-核对)作为演练。分别在两侧资料面板定位来源、更改测试副本验证过期提示、保留先前草稿。用同一项目的当前台账发起一次本机命令，核实草稿、回执和结果所属的会话。窗口缩小时应能读到位号末尾和摘要最后一位，重新展开后保持所选记录。
