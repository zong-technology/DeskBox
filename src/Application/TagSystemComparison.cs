using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Domain;
using DeskBox.Engineering;

namespace DeskBox.AppServices
{
    public sealed partial class TagCenter
    {
        // Addresses and free-text descriptions are system-specific. They remain available as evidence.
        private static readonly string[] ComparableFields =
            { "EquipmentId", "DataType", "SignalType", "EngineeringUnit", "RangeLow", "RangeHigh" };

        public string[] SystemIds(ProjectContext project, CancellationToken token)
        {
            var page = Snapshot(project, token);
            token.ThrowIfCancellationRequested();
            return page.Items.Select(tag => tag.SystemId.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public TagSystemComparison CompareSystems(ProjectContext project, string left, string right, CancellationToken token)
        {
            string id = Require(project);
            left = (left ?? "").Trim();
            right = (right ?? "").Trim();
            var comparer = StringComparer.OrdinalIgnoreCase;
            if (left.Length == 0 || right.Length == 0 || comparer.Equals(left, right))
                throw new ArgumentException("请选择两个不同的系统 ID。");

            // Read both sides under one ledger stamp. A paged query can miss a counterpart or mix revisions.
            var report = new TagSystemComparison { ProjectId = id, LeftSystem = left, RightSystem = right };
            var tags = store.Access(id, token, file =>
            {
                var snapshot = store.Load(file, id, out report.Recovered);
                report.LedgerStamp = snapshot.Stamp;
                return snapshot.Tags;
            });
            var pairs = new Dictionary<string, TagMatch>(comparer);
            bool hasLeft = false, hasRight = false;
            foreach (var tag in tags)
            {
                token.ThrowIfCancellationRequested();
                string system = tag.SystemId.Trim();
                bool first = comparer.Equals(system, left);
                if (!first && !comparer.Equals(system, right)) continue;
                string key = tag.TagName.Trim();
                TagMatch pair;
                if (!pairs.TryGetValue(key, out pair)) pairs.Add(key, pair = new TagMatch());
                if ((first ? pair.Left : pair.Right) != null)
                    throw new InvalidDataException("同一系统内位号重复，无法唯一配对。请先核对台账。");
                if (first) { pair.Left = tag; hasLeft = true; }
                else { pair.Right = tag; hasRight = true; }
            }
            token.ThrowIfCancellationRequested();
            if (!hasLeft || !hasRight)
                throw new ArgumentException("当前项目的台账中找不到所选系统。请核对两个系统 ID 及已导入的资料。");
            foreach (var pair in pairs.Values)
            {
                token.ThrowIfCancellationRequested();
                pair.State = ComparePair(pair);
            }
            report.Rows = pairs.Values.OrderBy(row => row.State).ThenBy(row => row.Name, comparer).ToList().AsReadOnly();
            token.ThrowIfCancellationRequested();
            return report;
        }

        private static TagMatchState ComparePair(TagMatch pair)
        {
            if (pair.Left == null) return TagMatchState.RightOnly;
            if (pair.Right == null) return TagMatchState.LeftOnly;
            bool range = pair.Left.RangeLow.HasValue || pair.Left.RangeHigh.HasValue ||
                         pair.Right.RangeLow.HasValue || pair.Right.RangeHigh.HasValue;
            foreach (string field in ComparableFields)
            {
                string a = (Value(pair.Left, field) ?? "").Trim(), b = (Value(pair.Right, field) ?? "").Trim();
                if (a.Length == 0 || b.Length == 0)
                {
                    bool required = field == "DataType" || range &&
                        (field == "EngineeringUnit" || field == "RangeLow" || field == "RangeHigh");
                    if (required || a.Length != b.Length) pair.Missing.Add(field);
                    continue;
                }
                // Units, equipment and signal labels may be case-sensitive. Do not guess type aliases or convert units.
                if (!string.Equals(a, b, field == "DataType" ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    pair.Changed.Add(field);
            }
            if (pair.Changed.Count != 0) return TagMatchState.Different;
            return pair.Missing.Count != 0 ? TagMatchState.Incomplete : TagMatchState.SameFields;
        }
    }
}
