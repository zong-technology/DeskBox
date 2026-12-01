using System.Linq;
using System.Threading;
using DeskBox.Ai;
using DeskBox.Core;
using DeskBox.Domain;

namespace DeskBox.AppServices
{
    internal static class AgentFaultCaseTools
    {
        internal const string Name = "incident.cases";
        internal const string Description = "incident.cases {query?,id?,closedOnly?,reviewedOnly?}。检索本工程已记录的故障案例，或按稳定 ID 读取一条。"
            + "按真实返回的事件 ID、版本和引用回答。仅 reviewed 为当前事件版本已人工复核，其他根因仅为事件中录入的内容。不得据此认定新故障根因。";

        internal static ToolResult Run(ToolCall call, ToolContext context, CancellationToken token)
        {
            var project = context.Project;
            if (project == null) return ToolResult.Fail("先选择故障案例所属的工程项目。");
            if (call.Args.Keys.Except(new[] { "query", "id", "closedOnly", "reviewedOnly" }).Any())
                return ToolResult.Fail("故障案例查询仅接受 query、id、closedOnly、reviewedOnly。");
            string id = Get(call, "id");
            var service = new FaultCaseService();
            if (call.Args.ContainsKey("id"))
            {
                if (id.Length == 0 || id.Length > 256 || call.Args.Count != 1)
                    return ToolResult.Fail("读取单条案例只接受一个有效的事件 ID。");
                var detail = service.Read(project, id, token);
                return ToolResult.Success(Json.ToJson(new { ProjectId = project.Id, detail.Recovered, Case = Describe(detail.Case),
                    Instruments = detail.Instruments.Take(12).Select(item => new { item.Id, item.Revision, Title = Short(item.Title, 120) }),
                    Evidence = detail.Evidence.Take(12).Select(item => new { item.Id, item.Revision, item.ParentId, item.Sha256 }),
                    InstrumentCount = detail.Instruments.Count, EvidenceCount = detail.Evidence.Count, SourceIssues = detail.Issues.Count }));
            }
            string query = Get(call, "query");
            bool closed, reviewed;
            if (query.Length > 256 || !ReadFlag(call, "closedOnly", out closed) || !ReadFlag(call, "reviewedOnly", out reviewed))
                return ToolResult.Fail("关键词最多 256 字符，筛选项需要布尔值。");
            var page = service.Search(project, query, closed, reviewed, 0, 8, token);
            return ToolResult.Success(Json.ToJson(new { ProjectId = project.Id, page.Recovered, page.Total, Items = page.Items.Select(Describe) }));
        }

        private static object Describe(FaultCase item)
        {
            return new { item.Id, item.Version, item.Fingerprint, Equipment = Short(item.Equipment, 100), item.OccurredAt,
                item.Status, item.Severity, Description = Short(item.Description, 300), Cause = Short(item.Cause, 200),
                Solution = Short(item.Solution, 200), item.ReviewStatus, item.ReviewId, item.ReviewedVersion };
        }

        private static string Short(string value, int limit) { return EngineeringDocuments.Clip(value, limit); }

        private static string Get(ToolCall call, string key)
        {
            string value;
            return call.Args.TryGetValue(key, out value) ? (value ?? "").Trim() : "";
        }

        private static bool ReadFlag(ToolCall call, string key, out bool flag)
        {
            flag = false;
            return !call.Args.ContainsKey(key) || bool.TryParse(Get(call, key), out flag);
        }
    }
}
