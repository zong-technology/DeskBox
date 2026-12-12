using System;
using System.Linq;
using DeskBox.AppServices;
using DeskBox.Domain;

namespace DeskBox.UI
{
    internal static class AgentTaskText
    {
        internal static string Summary(AgentTask task, bool stopping)
        {
            string summary = TaskState(task, stopping);
            return task.Steps.Any(step => step.McpOutcomeUnknown == true)
                ? summary + " · MCP 远端结果未知，请核对服务端" : summary;
        }

        private static string TaskState(AgentTask task, bool stopping)
        {
            switch (AgentRunStatus.Phase(task, stopping))
            {
                case AgentRunPhase.CancellationRequested: return "正在请求取消";
                case AgentRunPhase.Retrieving: return task.Steps.Last().Kind == "local.search" ? "正在检索文件名" : "正在读取附件";
                case AgentRunPhase.ModelRequest: return "模型请求中";
                case AgentRunPhase.ToolRequest: return "正在处理工具请求";
                case AgentRunPhase.Executing: return "正在执行本地工具";
                case AgentRunPhase.Failed:
                    if (task.ErrorKind == "no_tool") return "仅生成分析 · 无工具执行回执";
                    break;
                case AgentRunPhase.Partial:
                    if (task.Steps.Any(step => step.State == "failed" &&
                        (step.ErrorKind == "permission" || step.ErrorKind == "policy"))) return "部分完成 · 有操作被拒绝";
                    if (task.Steps.Any(step => step.ErrorKind == "timeout")) return "部分完成 · 有步骤超时";
                    break;
                case AgentRunPhase.Completed:
                    if (task.Steps.Any(step => step.Kind == "local.search")) return "文件名检索完成";
                    if (task.Steps.Any(step => step.Kind == "attachment.read")) return task.Mode == "model" ? "本机模型分析完成" : "附件读取完成";
                    if (task.Steps.Any(step => step.Kind == "tool.call" || step.Kind == "local.tool")) return "工具执行完成";
                    return "文字回复完成";
            }
            return State(task.State, task.ErrorKind);
        }

        internal static string Step(AgentStep step, bool detailed)
        {
            bool finished = !AgentRunStatus.IsActive(step.State) && step.State != "interrupted";
            string line = (detailed ? step.Kind + " · " : "") + step.Name + " · " + State(step.State, step.ErrorKind);
            if (finished) line += " · " + step.ElapsedMs + " ms";
            if (!string.IsNullOrEmpty(step.ErrorKind)) line += " · " + step.ErrorKind;
            if (!string.IsNullOrEmpty(step.ReceiptId)) line += "\r\nMCP 回执 " + step.ReceiptId;
            if (step.McpOutcomeUnknown == true) line += "\r\n远端结果未知，请核对服务端。";
            if (!detailed) return line;
            if (step.HttpStatus > 0) line += " · HTTP " + step.HttpStatus;
            if (step.Attempts > 0) line += " · " + step.Attempts + " 次请求";
            if (step.InputTokens.HasValue || step.OutputTokens.HasValue)
                line += " · Tokens " + (step.InputTokens.HasValue ? step.InputTokens.ToString() : "未知") + "/" +
                    (step.OutputTokens.HasValue ? step.OutputTokens.ToString() : "未知");
            if (step.Kind == "model.stream" && finished) line += " · " + (step.TerminalFrame ? "收到结束帧" : "未收到结束帧");
            return line;
        }

        private static string State(string value, string kind)
        {
            switch (value)
            {
                case "running": return "运行中";
                case "awaiting_approval": return "等待人工确认";
                case "succeeded": return "完成";
                case "partial": return "部分完成";
                case "cancelled": return "已取消";
                case "interrupted": return "运行中断";
                case "failed":
                    if (kind == "timeout") return "执行超时";
                    if (kind == "permission" || kind == "policy") return "未获授权";
                    if (kind == "model_unavailable") return "模型不可用";
                    if (kind == "no_tool") return "无工具执行回执";
                    return "失败";
                default: return string.IsNullOrEmpty(value) ? "状态未知" : value;
            }
        }
    }
}
