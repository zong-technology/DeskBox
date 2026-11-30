using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using DeskBox.Domain;

namespace DeskBox.Integration
{
    internal static class UflConfiguration
    {
        private static readonly Regex Heading = new Regex(@"^\[([^\[\]""\r\n]+)\]\s*(?:[;'].*)?$");
        private static readonly Regex Declaration = new Regex(@"^(FIELD|MSG)\(([0-9]+)\)\.([A-Za-z]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly HashSet<string> KnownFieldProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "NAME", "TYPE", "FORMAT" };

        private sealed class Block
        {
            internal int Line;
            internal readonly Dictionary<string, int> Filters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        internal static void Read(TextReader reader, UflInspection inspection, CancellationToken token)
        {
            var document = inspection.Document;
            var blocks = new Dictionary<string, Block>(StringComparer.OrdinalIgnoreCase);
            var records = new Dictionary<string, EngineeringRecord>(StringComparer.OrdinalIgnoreCase);
            string section = "", raw;
            Block current = null;
            int line = 0;
            while ((raw = reader.ReadLine()) != null)
            {
                token.ThrowIfCancellationRequested();
                line++;
                if (raw.Any(ch => ch < 32 && ch != '\t')) throw new InvalidDataException("配置包含二进制字符，位置 L" + line + "。");
                string text = raw.Trim();
                if (text.Length == 0 || text[0] == ';' || text[0] == '\'' || text[0] == '#') continue;
                var header = Heading.Match(text);
                if (header.Success)
                {
                    section = header.Groups[1].Value.Trim();
                    if (section.Length == 0) { AddIssue(document, line, "分区名称为空。", true); current = null; }
                    else if (blocks.TryGetValue(section, out current))
                        AddIssue(document, line, "分区重复，首次定义在 L" + current.Line + "。", true);
                    else { current = new Block { Line = line }; blocks.Add(section, current); }
                    continue;
                }

                int assignment = text.IndexOf('=');
                string key = assignment < 1 ? text : text.Substring(0, assignment).Trim();
                if (section.Equals("FIELD", StringComparison.OrdinalIgnoreCase) || section.Equals("MSG", StringComparison.OrdinalIgnoreCase))
                {
                    var match = Declaration.Match(key);
                    int index;
                    if (!match.Success || !match.Groups[1].Value.Equals(section, StringComparison.OrdinalIgnoreCase) ||
                        !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out index) || index < 1 || assignment < 1)
                    {
                        AddIssue(document, line, "声明应使用当前分区的带编号属性。", true);
                        continue;
                    }
                    bool field = section.Equals("FIELD", StringComparison.OrdinalIgnoreCase);
                    string property = match.Groups[3].Value.ToUpperInvariant();
                    if (!(field ? KnownFieldProperties.Contains(property) : property == "NAME"))
                    { inspection.OtherSourceLines++; continue; }
                    string recordKey = (field ? "FIELD" : "MSG") + "(" + index + ")";
                    EngineeringRecord row;
                    if (!records.TryGetValue(recordKey, out row))
                    {
                        if (records.Count == 4096) throw new InvalidDataException("UFL 声明超过 4096 项，请分开检查。");
                        row = new EngineeringRecord { Kind = field ? "Field" : "Message", Key = recordKey, Parent = field ? "FIELD" : "MSG",
                            StartLine = line, EndLine = line, Location = "L" + line };
                        records.Add(recordKey, row);
                        document.Records.Add(row);
                    }
                    if (row.Fields.ContainsKey(property))
                    { AddIssue(document, line, recordKey + "." + property + " 重复。", true); continue; }
                    string value = text.Substring(assignment + 1).Trim();
                    if (property == "FORMAT") row.Fields[property] = value;
                    else
                    {
                        if (value.StartsWith("\"", StringComparison.Ordinal))
                        {
                            int end = value.IndexOf('"', 1);
                            if (end < 0 || (value.Substring(end + 1).TrimStart().Length > 0 &&
                                !value.Substring(end + 1).TrimStart().StartsWith(";", StringComparison.Ordinal)))
                            { AddIssue(document, line, recordKey + "." + property + " 的引号格式有误。", true); continue; }
                            value = value.Substring(1, end - 1);
                        }
                        else value = value.Split(';')[0].TrimEnd();
                        row.Fields[property] = value;
                    }
                    row.EndLine = line;
                }
                else if (current != null && assignment > 0 && key.EndsWith(".FILTER", StringComparison.OrdinalIgnoreCase))
                {
                    if (text.Substring(assignment + 1).Trim().Length == 0)
                        AddIssue(document, line, "消息过滤器表达式为空。", true);
                    else if (current.Filters.ContainsKey(key))
                        AddIssue(document, line, "消息过滤器重复。", true);
                    else current.Filters.Add(key, line);
                }
                else inspection.OtherSourceLines++;
            }
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in document.Records)
            {
                token.ThrowIfCancellationRequested();
                string fieldValue;
                if (!row.Fields.TryGetValue("NAME", out fieldValue) || string.IsNullOrWhiteSpace(fieldValue))
                    AddIssue(document, row.StartLine, row.Key + " 缺少名称。", true);
                else
                {
                    row.Name = fieldValue;
                    if (!names.Add(row.Parent + ":" + row.Name)) AddIssue(document, row.StartLine, "同类声明名称重复：" + row.Name, true);
                }
                if (row.Kind == "Field")
                {
                    if (!row.Fields.TryGetValue("TYPE", out fieldValue) || string.IsNullOrWhiteSpace(fieldValue))
                        AddIssue(document, row.StartLine, row.Key + " 缺少类型。", true);
                    else if (fieldValue.Equals("DateTime", StringComparison.OrdinalIgnoreCase) &&
                        (!row.Fields.TryGetValue("FORMAT", out fieldValue) || string.IsNullOrWhiteSpace(fieldValue.Trim('"'))))
                        AddIssue(document, row.StartLine, row.Key + " 未显式声明日期格式，请核对 UFL 默认行为。", false);
                    continue;
                }
                Block block;
                if (!blocks.TryGetValue(row.Name, out block) && !blocks.TryGetValue(row.Key, out block))
                    AddIssue(document, row.StartLine, row.Key + " 缺少对应的消息分区。", true);
                else
                {
                    row.Fields["MESSAGE_SECTION"] = "L" + block.Line;
                    int filterLine;
                    if (block.Filters.TryGetValue(row.Name + ".FILTER", out filterLine) ||
                        block.Filters.TryGetValue(row.Key + ".FILTER", out filterLine))
                        row.Fields["FILTER_LOCATION"] = "L" + filterLine;
                    else AddIssue(document, block.Line, row.Key + " 缺少对应的消息过滤器。", true);
                }
            }
            if (document.Records.Count == 0) AddIssue(document, 1, "未识别到 UFL 的 FIELD 或 MSG 声明。", true);
        }

        private static void AddIssue(EngineeringDocument document, int line, string message, bool blocking)
        {
            if (document.Issues.Count >= 4096) throw new InvalidDataException("UFL 诊断超过 4096 项，最后读取到 L" + line + "。");
            document.Issues.Add(new EngineeringIssue { Location = "L" + line, Message = message, Blocking = blocking });
        }
    }
}
