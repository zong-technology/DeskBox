using System.Linq;
using DeskBox.Domain;

namespace DeskBox.AppServices
{
    // Only phases evidenced by the task journal or a live cancellation request.
    public enum AgentRunPhase
    {
        Unknown, Running, ModelRequest, Retrieving, ToolRequest, Executing, AwaitingApproval,
        CancellationRequested, Completed, Partial, Failed, Cancelled, Interrupted
    }

    public static class AgentRunStatus
    {
        public static bool IsActive(string state)
        {
            return state == "running" || state == "awaiting_approval";
        }

        public static AgentRunPhase Phase(AgentTask task, bool cancellationRequested = false)
        {
            if (task == null) return AgentRunPhase.Unknown;
            if (cancellationRequested && IsActive(task.State)) return AgentRunPhase.CancellationRequested;
            switch (task.State)
            {
                case "succeeded": return AgentRunPhase.Completed;
                case "partial": return AgentRunPhase.Partial;
                case "failed": return AgentRunPhase.Failed;
                case "cancelled": return AgentRunPhase.Cancelled;
                case "interrupted": return AgentRunPhase.Interrupted;
                case "awaiting_approval": return AgentRunPhase.AwaitingApproval;
                case "running": break;
                default: return AgentRunPhase.Unknown;
            }
            var step = task.Steps == null ? null : task.Steps.LastOrDefault();
            if (step == null || step.State != "running") return AgentRunPhase.Running;
            switch (step.Kind)
            {
                case "attachment.read":
                case "local.search": return AgentRunPhase.Retrieving;
                case "model.stream": return AgentRunPhase.ModelRequest;
                // A model's tool request is recorded before permissions and arguments are checked.
                case "tool.call": return AgentRunPhase.ToolRequest;
                case "local.tool": return AgentRunPhase.Executing;
                default: return AgentRunPhase.Running;
            }
        }
    }
}
