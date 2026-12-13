using System;
using System.Linq;
using System.Text;
using DeskBox.Domain;

namespace DeskBox.AppServices
{
    internal static class TagComparisonText
    {
        internal static string State(TagMatchState state)
        {
            switch (state)
            {
                case TagMatchState.Different: return "字段差异";
                case TagMatchState.Incomplete: return "资料不足";
                case TagMatchState.LeftOnly: return "仅 A";
                case TagMatchState.RightOnly: return "仅 B";
                case TagMatchState.SameFields: return "可比字段相同";
                default: throw new ArgumentOutOfRangeException("state");
            }
        }

        internal static string Summary(TagSystemComparison report)
        {
            var counts = report.Rows.GroupBy(row => row.State).ToDictionary(group => group.Key, group => group.Count());
            return (report.Recovered ? "主文件不可用，以下为备份快照 · " : "") + "位号 " + report.Rows.Count + " · " +
                string.Join(" · ", Enum.GetValues(typeof(TagMatchState)).Cast<TagMatchState>().Select(state =>
                    State(state) + " " + (counts.ContainsKey(state) ? counts[state] : 0)));
        }

        internal static string Findings(TagMatch row)
        {
            var parts = new[] { row.Changed.Count == 0 ? "" : "差异 " + string.Join("、", row.Changed),
                row.Missing.Count == 0 ? "" : "待补 " + string.Join("、", row.Missing) };
            return string.Join(" · ", parts.Where(part => part.Length > 0));
        }

        internal static string Details(TagSystemComparison report, TagMatch row)
        {
            var text = new StringBuilder();
            text.AppendLine(row.Name + " · " + State(row.State));
            if (row.Changed.Count + row.Missing.Count > 0) text.AppendLine(Findings(row));
            text.AppendLine("A  " + report.LeftSystem + "    B  " + report.RightSystem);
            foreach (string field in TagCenter.Fields.Where(name => name != "SystemId" && name != "Description"))
                text.AppendLine(field + "    A  " + Display(row.Left, field) + "    B  " + Display(row.Right, field));
            text.AppendLine("按位号配对。地址和描述仅供参考，未核验现场设备或工程连接。");
            text.AppendLine((report.Recovered ? "备份快照 " : "台账快照 ") + report.LedgerStamp);
            AddSource(text, "A", row.Left);
            AddSource(text, "B", row.Right);
            return text.ToString().TrimEnd();
        }

        private static string Display(EngineeringTag tag, string field)
        {
            if (tag == null) return "（无此位号）";
            string value = TagCenter.Value(tag, field);
            return string.IsNullOrWhiteSpace(value) ? "（未填）" : value;
        }

        private static void AddSource(StringBuilder text, string side, EngineeringTag tag)
        {
            if (tag == null) return;
            text.AppendLine().AppendLine(side + " · " + tag.SystemId + " · TagId " + tag.TagId + " · 版本 " + tag.Revision);
            if (!string.IsNullOrWhiteSpace(tag.Description)) text.AppendLine(tag.Description);
            if (tag.Sources.Count == 0) text.AppendLine("手工记录 · 无来源文件");
            foreach (var source in tag.Sources)
            {
                text.AppendLine(source.SourceDocument + " · " + source.SourceLocation + " · " + source.SourceVersion);
                text.AppendLine("SHA-256 " + source.Sha256);
            }
        }
    }
}
