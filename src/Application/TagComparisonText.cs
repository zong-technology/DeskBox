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
            AddFields(text, row, true);
            text.AppendLine("按位号配对。地址和描述仅供参考，未核验现场设备或工程连接。");
            text.AppendLine((report.Recovered ? "备份快照 " : "台账快照 ") + report.LedgerStamp);
            AddSource(text, "A", row.Left);
            AddSource(text, "B", row.Right);
            return text.ToString().TrimEnd();
        }

        // Project queries only need the compared fields and the current source reference.
        // Keep free-text descriptions, address and the full source history in the ledger.
        internal static string QueryResult(TagMatch row)
        {
            var text = new StringBuilder();
            text.AppendLine(OneLine(row.Name) + " · " + State(row.State));
            if (row.Changed.Count + row.Missing.Count > 0) text.AppendLine(Findings(row));
            AddFields(text, row, false);
            AddReference(text, "A", row.Left);
            AddReference(text, "B", row.Right);
            return text.ToString().TrimEnd();
        }

        private static void AddFields(StringBuilder text, TagMatch row, bool includeReference)
        {
            // List differences first so an engineer can see the decision in a small detail pane.
            var fields = row.Changed.Concat(row.Missing).Concat(TagCenter.Fields).Distinct();
            foreach (string field in fields)
            {
                string label;
                switch (field)
                {
                    case "DataType": label = "数据类型"; break;
                    case "SignalType": label = "信号类型"; break;
                    case "EngineeringUnit": label = "工程单位"; break;
                    case "RangeLow": label = "量程下限"; break;
                    case "RangeHigh": label = "量程上限"; break;
                    case "EquipmentId": label = "设备编号"; break;
                    case "TagName": if (!includeReference) continue; label = "原始位号"; break;
                    case "Address": if (!includeReference) continue; label = "参考地址"; break;
                    default: continue;
                }
                text.AppendLine(label + " (" + field + ")    A  " + Display(row.Left, field) + "    B  " + Display(row.Right, field));
            }
        }

        private static string OneLine(string value)
        {
            return (value ?? "").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }

        private static void AddReference(StringBuilder text, string side, EngineeringTag tag)
        {
            if (tag == null) return;
            text.AppendLine(side + " · TagId " + tag.TagId + " · 版本 " + tag.Revision);
            if (!string.IsNullOrEmpty(tag.SourceSha256))
            {
                text.AppendLine(OneLine(tag.SourceDocument) + " · " + OneLine(tag.SourceLocation));
                text.AppendLine("SHA-256 " + tag.SourceSha256);
            }
            else text.AppendLine("无来源文件摘要");
        }

        private static string Display(EngineeringTag tag, string field)
        {
            if (tag == null) return "（无此位号）";
            string value = TagCenter.Value(tag, field);
            return string.IsNullOrWhiteSpace(value) ? "（未填）" : OneLine(value);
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
