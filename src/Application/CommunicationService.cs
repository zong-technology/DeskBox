using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Core;
using DeskBox.Data;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Engineering.Tia;
using DeskBox.Integration;
using DeskBox.Integration.OpcUa;

namespace DeskBox.AppServices
{
    // Captured from the current selection, never stored or shared with remote callers.
    internal sealed class OpcUaSubscriptionConsent
    {
        internal readonly ProjectContext Project;
        internal readonly string RevisionId, PointId, NodeId, Endpoint;
        private int available;

        internal OpcUaSubscriptionConsent(ProjectContext project, string revisionId, string pointId, string nodeId,
            string endpoint, bool confirmed)
        {
            Project = project;
            RevisionId = revisionId;
            PointId = pointId;
            NodeId = nodeId;
            Endpoint = endpoint;
            available = confirmed ? 1 : 0;
        }

        internal void Consume()
        {
            if (Interlocked.Exchange(ref available, 0) != 1)
                throw new UnauthorizedAccessException("请重新确认本次 OPC UA 只读订阅授权。");
        }
    }

    internal sealed class OpcUaUpdate
    {
        internal uint SubscriptionId, SequenceNumber;
        internal DateTime? PublishUtc;
        internal bool MoreNotifications;
        internal UnifiedTag[] Samples;
    }

    /// <summary>Versioned project communication records and explicit one-shot OPC UA diagnostics.</summary>
    public sealed class CommunicationService
    {
        private static readonly string[] Fields = { "PointId", "Protocol", "Device", "UnitId", "Table", "Offset", "Width",
            "NodeId", "DataType", "ByteOrder", "TagId", "Description" };
        private static readonly string[] Orders = { "ABCD", "BADC", "CDAB", "DCBA" };
        private readonly CommunicationStore store;
        private readonly TagCenter tags;

        public CommunicationService() : this(AppPaths.DataDir) { }

        public CommunicationService(string dataDirectory)
        {
            store = new CommunicationStore(dataDirectory);
            tags = new TagCenter(dataDirectory);
        }

        public CommunicationCatalog Read(ProjectContext project, CancellationToken token)
        {
            var id = Scope(project);
            return store.Access(id, token, path => CommunicationStore.Load(path, id));
        }

        public UnifiedTag ReadOpcUa(ProjectContext project, string revisionId, string pointId, string endpoint,
            CancellationToken token, IProgress<UaConnectionState> progress = null)
        {
            return DiagnoseOpcUa(project, revisionId, pointId, endpoint, token, progress, (client, row) =>
                UnifiedTagService.FromOpcUa(project.Id, revisionId, row.Key, row.Fields["TagId"], endpoint,
                    client.Read(row.Fields["NodeId"], token)));
        }

        public UaReference[] BrowseOpcUa(ProjectContext project, string revisionId, string pointId, string endpoint,
            CancellationToken token, IProgress<UaConnectionState> progress = null)
        {
            return DiagnoseOpcUa(project, revisionId, pointId, endpoint, token, progress,
                (client, row) => client.Browse(row.Fields["NodeId"], token));
        }

        internal void SubscribeOpcUa(OpcUaSubscriptionConsent consent, CancellationToken token,
            Action<OpcUaUpdate> receive, IProgress<UaConnectionState> progress = null)
        {
            if (consent == null) throw new UnauthorizedAccessException("缺少 OPC UA 只读订阅授权。");
            consent.Consume();
            if (receive == null) throw new ArgumentNullException("receive");
            token.ThrowIfCancellationRequested();
            DiagnoseOpcUa(consent.Project, consent.RevisionId, consent.PointId, consent.Endpoint, token, progress, (client, row) =>
            {
                client.Subscribe(row.Fields["NodeId"], token, message => receive(new OpcUaUpdate
                {
                    SubscriptionId = message.SubscriptionId, SequenceNumber = message.SequenceNumber,
                    PublishUtc = message.PublishUtc, MoreNotifications = message.MoreNotifications,
                    Samples = message.Values.Select(sample => UnifiedTagService.FromOpcUa(consent.Project.Id,
                        consent.RevisionId, row.Key, row.Fields["TagId"], consent.Endpoint, sample)).ToArray()
                }));
                return true;
            }, consent);
        }

        private T DiagnoseOpcUa<T>(ProjectContext project, string revisionId, string pointId, string endpoint,
            CancellationToken token, IProgress<UaConnectionState> progress, Func<OpcUaReadClient, EngineeringRecord, T> query,
            OpcUaSubscriptionConsent consent = null)
        {
            // Resolve again from the project store. Neither a preview nor Device can supply a network endpoint.
            var catalog = Read(project, token);
            if (catalog.Recovered) throw new InvalidOperationException("请先恢复通信台账。");
            var revision = catalog.Revisions.SingleOrDefault(item => item.Id == revisionId);
            var row = revision == null ? null : revision.Document.Records.SingleOrDefault(item => item.Key == pointId);
            if (row == null || row.Kind != "OPC UA") throw new ArgumentException("请选择当前项目已入册的 OPC UA 点位。");
            if (consent != null && consent.NodeId != row.Fields["NodeId"])
                throw new UnauthorizedAccessException("点位地址已变更，请重新确认订阅。");
            CommunicationAddress.CanonicalNode(row.Fields["NodeId"]);
            using (var client = new OpcUaReadClient(endpoint, 5000, progress))
            {
                client.Connect(token);
                var result = query(client, row);
                client.Close(token);
                token.ThrowIfCancellationRequested();
                return result;
            }
        }

        public CommunicationPreview Preview(ProjectContext project, string path, string version, CancellationToken token,
            string worksheet = "", string encoding = "auto")
        {
            var state = Read(project, token);
            version = (version ?? "").Trim();
            if (version.Length == 0 || version.Length > 128 || version.Any(char.IsControl))
                throw new ArgumentException("请输入 1 至 128 字符且不含控制字符的资料版本。");
            EngineeringSource provenance;
            var table = EngineeringDocuments.ReadTable(project, path, version, worksheet, encoding, token, out provenance);
            var document = new EngineeringDocument { Source = provenance };
            var mapping = Map(table.Headers, document);
            var tagIds = TagIds(project, token, false);
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nodeIds = new HashSet<Tuple<string, string>>();
            if (!document.Issues.Any(issue => issue.Blocking))
            {
                foreach (var input in table.Rows)
                {
                    token.ThrowIfCancellationRequested();
                    var row = new EngineeringRecord { Location = input.Location, StartLine = input.StartLine, EndLine = input.EndLine };
                    foreach (var field in Fields)
                    {
                        int index;
                        string value = mapping.TryGetValue(field, out index) ? input.Fields[EngineeringTables.Index(index)] : "";
                        row.Fields[field] = field == "NodeId" ? value : value.Trim();
                    }
                    try
                    {
                        Validate(row, tagIds);
                        if (!keys.Add(row.Key)) throw new ArgumentException("PointId 重复：" + row.Key);
                        if (row.Kind == "OPC UA" && !nodeIds.Add(Tuple.Create(row.Parent.ToUpperInvariant(), row.Fields["NodeId"])))
                            throw new ArgumentException("同一设备的 NodeId 重复。");
                        document.Records.Add(row);
                    }
                    catch (ArgumentException error) { Issue(document, row.Location, error.Message); }
                }
                if (table.Rows.Count == 0) Issue(document, "表头", "所选表没有资料行。");
                CheckOverlaps(document, token);
            }
            return new CommunicationPreview { ProjectId = project.Id, Document = document, InputPath = Path.GetFullPath(path),
                Stamp = state.Stamp, Hash = PlcEngineering.Hash(Json.ToJson(document)) };
        }

        public CommunicationRevision Commit(ProjectContext project, CommunicationPreview preview, CancellationToken token)
        {
            var id = Scope(project);
            if (preview == null || preview.ProjectId != id) throw new UnauthorizedAccessException("预览超出当前工程范围。");
            string payload = Json.ToJson(preview.Document);
            if (preview.Hash != PlcEngineering.Hash(payload))
                throw new InvalidOperationException("预览已变化，请重新预览。");
            var document = Json.FromJson<EngineeringDocument>(payload);
            if (document == null || document.Records.Count == 0 || document.Issues.Any(issue => issue.Blocking))
                throw new InvalidOperationException("预览已变化或含阻塞错误，请重新预览。");
            var source = document.Source;
            var wanted = new HashSet<string>(document.Records.Select(row => row.Fields["TagId"]).Where(value => value.Length != 0));
            if (wanted.Count > 0 && !wanted.IsSubsetOf(TagIds(project, token, true)))
                throw new InvalidOperationException("关联 Tag 已发生变化，请重新预览。");
            EngineeringSource current;
            // Keep the source handle open through commit so that source identity cannot change on Windows mid-save.
            using (EngineeringFiles.Open(project, preview.InputPath, source.Type, source.Version, 128L * 1024 * 1024, token, out current))
            {
                if (current.Sha256 != source.Sha256) throw new IOException("来源文件已修改，请重新预览。");
                return store.Access(id, token, path =>
                {
                    var state = CommunicationStore.Load(path, id);
                    if (state.Recovered) throw new InvalidOperationException("当前为上一版只读视图，请先恢复通信台账。");
                    if (state.Stamp != preview.Stamp) throw new InvalidOperationException("台账已更新，请重新预览。");
                    if (state.Revisions.Any(item => string.Equals(source.Version, item.Document.Source.Version, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException("资料版本已存在。请为新快照使用不同版本号。");
                    var revision = new CommunicationRevision { ProjectId = id, Id = Guid.NewGuid().ToString("N"), Document = document,
                        Actor = ValidationService.CurrentActor, ImportedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
                    state.Revisions.Add(revision);
                    CommunicationStore.Save(path, state, token, true);
                    return revision;
                });
            }
        }

        public EngineeringDiff Compare(ProjectContext project, string baselineId, string revisedId, CancellationToken token)
        {
            var versions = Read(project, token).Revisions;
            var before = versions.SingleOrDefault(item => item.Id == baselineId);
            var after = versions.SingleOrDefault(item => item.Id == revisedId);
            if (before == null || after == null) throw new ArgumentException("请选择当前项目内的两个历史版本。");
            return EngineeringDocuments.CompareRecords(project.Id, before.Document, after.Document, token);
        }

        public string Locate(ProjectContext project, string revisionId, string pointId, CancellationToken token)
        {
            var revision = Read(project, token).Revisions.SingleOrDefault(item => item.Id == revisionId);
            var row = revision == null ? null : revision.Document.Records.SingleOrDefault(item => string.Equals(item.Key, pointId, StringComparison.OrdinalIgnoreCase));
            if (row == null) throw new ArgumentException("当前项目的该版本没有指定点位。");
            var source = revision.Document.Source;
            return EngineeringDocuments.SourceLocation(project, new TagSourceLink { SourceType = source.Type,
                SourceDocument = source.Document, SourceVersion = source.Version, Sha256 = source.Sha256,
                SourceLocation = row.Location, Encoding = source.Encoding }, token);
        }

        public void Export(ProjectContext project, string revisionId, string path, CancellationToken token)
        {
            var revision = Read(project, token).Revisions.SingleOrDefault(item => item.Id == revisionId);
            if (revision == null) throw new ArgumentException("请选择当前项目内的版本。");
            var kind = EngineeringDocuments.SourceType(path);
            if (kind != "csv" && kind != "xlsx") throw new ArgumentException("请选择 CSV 或 XLSX 导出路径。");
            var source = revision.Document.Source;
            var metadata = new[] { "SourceDocument", "SourceLocation", "SourceVersion", "SourceSha256", "RevisionId" };
            var cells = new[] { Fields.Concat(metadata).ToArray() }.Concat(revision.Document.Records.Select(row =>
                Fields.Select(field => row.Fields[field]).Concat(new[] { source.Document, row.Location, source.Version, source.Sha256, revision.Id }).ToArray()));
            EngineeringFiles.Export(project, path, stream =>
            {
                if (kind == "csv") EngineeringTables.WriteCsv(stream, cells, token);
                else EngineeringTables.WriteWorkbook(stream, cells, token, "Communication");
            }, token);
        }

        public void Restore(ProjectContext project, CancellationToken token)
        {
            var id = Scope(project);
            store.Access(id, token, path =>
            {
                var state = CommunicationStore.Load(path, id);
                if (!state.Recovered) throw new InvalidOperationException("当前通信台账可读，无需恢复。");
                token.ThrowIfCancellationRequested();
                try { if (File.Exists(path)) File.Copy(path, path + ".damaged-" + Guid.NewGuid().ToString("N").Substring(0, 12)); } catch (Exception ex) { AppLog.Write("warn", "data", "损坏文件保留失败: " + ex.Message); }
                state.Recovered = false;
                CommunicationStore.Save(path, state, token, false);
                return true;
            });
        }

        public static float DecodeFloat(EngineeringRecord row, string firstWord, string secondWord)
        {
            string order;
            if (row == null || !row.Kind.StartsWith("Modbus ", StringComparison.Ordinal) ||
                !row.Fields.TryGetValue("ByteOrder", out order) || !Orders.Contains(order))
                throw new ArgumentException("请选择已指定字节序的 Modbus FLOAT32 点位。");
            return EngineeringTools.DecodeModbusFloat(EngineeringTools.ParseRegister(firstWord), EngineeringTools.ParseRegister(secondWord), order);
        }

        private static string Scope(ProjectContext project)
        {
            if (project == null || string.IsNullOrWhiteSpace(project.Id)) throw new UnauthorizedAccessException("请先选择工程项目。");
            return project.Id;
        }

        private HashSet<string> TagIds(ProjectContext project, CancellationToken token, bool requireCurrent)
        {
            var snapshot = tags.Snapshot(project, token);
            if (snapshot.Recovered)
            {
                if (requireCurrent) throw new InvalidOperationException("Tag 台账为备份只读视图，请先恢复。");
                return new HashSet<string>();
            }
            return new HashSet<string>(snapshot.Items.Select(item => item.TagId), StringComparer.Ordinal);
        }

        private static Dictionary<string, int> Map(string[] headers, EngineeringDocument document)
        {
            var mapping = new Dictionary<string, int>();
            string[] aliases = { "点位编号", "协议", "设备", "单元号", "寄存器区", "零基偏移", "占用数量",
                "节点标识", "数据类型", "字节序", "工程TagId", "说明" };
            for (int i = 0; i < Fields.Length; i++)
            {
                var field = Fields[i];
                var matching = Enumerable.Range(0, headers.Length).Where(j =>
                    string.Equals(headers[j], field, StringComparison.OrdinalIgnoreCase) || headers[j] == aliases[i]).ToArray();
                if (matching.Length == 1) mapping.Add(field, matching[0]);
                else if (matching.Length > 1) Issue(document, "表头", "重复字段：" + field);
                else if (i < 3) Issue(document, "表头", "缺少必填列：" + field);
            }
            return mapping;
        }

        private static void Validate(EngineeringRecord row, HashSet<string> tags)
        {
            var values = row.Fields;
            if (values.Values.Any(value => value.Length > 4096) ||
                new[] { "PointId", "Device", "TagId" }.Any(name => values[name].Length > 128 || values[name].Any(char.IsControl)))
                throw new ArgumentException("字段太长或点位标识含控制字符。");
            row.Key = row.Name = values["PointId"];
            row.Parent = values["Device"];
            if (row.Key.Length == 0 || row.Parent.Length == 0) throw new ArgumentException("必须填写 PointId 和 Device。");
            if (values["TagId"].Length > 0 && !tags.Contains(values["TagId"]))
                throw new ArgumentException("TagId 不在当前项目的有效 Tag 台账。");
            string protocol = values["Protocol"].ToUpperInvariant();
            if (protocol == "OPC UA")
            {
                row.Kind = "OPC UA";
                RequireEmpty(values, "UnitId", "Table", "Offset", "Width", "ByteOrder");
                values["NodeId"] = CommunicationAddress.CanonicalNode(values["NodeId"]);
            }
            else if (protocol == "MODBUS RTU" || protocol == "MODBUS TCP")
            {
                row.Kind = protocol == "MODBUS RTU" ? "Modbus RTU" : "Modbus TCP";
                RequireEmpty(values, "NodeId");
                uint unit = CommunicationAddress.Number(values["UnitId"], "UnitId", protocol == "MODBUS RTU" ? 247u : 255u);
                if (protocol == "MODBUS RTU" && unit == 0) throw new ArgumentException("Modbus RTU 单元号须为 1–247。");
                uint offset = CommunicationAddress.Number(values["Offset"], "Offset（零基）", 65535);
                uint width = CommunicationAddress.Number(values["Width"], "Width", 65536);
                if (width == 0 || offset + width > 65536) throw new ArgumentException("点位占用范围超出 0–65535。");
                string table = values["Table"].ToLowerInvariant();
                if (table != "holding" && table != "input" && table != "coil" && table != "discrete")
                    throw new ArgumentException("Table 仅接受 holding、input、coil、discrete。");
                string order = values["ByteOrder"].ToUpperInvariant();
                string type = values["DataType"];
                if (string.Equals(type, "FLOAT32", StringComparison.OrdinalIgnoreCase))
                {
                    if ((table != "holding" && table != "input") || width != 2 || !Orders.Contains(order))
                        throw new ArgumentException("FLOAT32 需要两个连续寄存器及有效字节序。");
                    values["DataType"] = "FLOAT32";
                }
                else if (order.Length != 0) throw new ArgumentException("当前 ByteOrder 字段用于 FLOAT32。");
                values["UnitId"] = unit.ToString(CultureInfo.InvariantCulture);
                values["Offset"] = offset.ToString(CultureInfo.InvariantCulture);
                values["Width"] = width.ToString(CultureInfo.InvariantCulture);
                values["Table"] = table;
                values["ByteOrder"] = order;
            }
            else throw new ArgumentException("Protocol 须为 Modbus RTU、Modbus TCP 或 OPC UA。");
            values["Protocol"] = row.Kind;
        }

        private static void RequireEmpty(Dictionary<string, string> values, params string[] fields)
        {
            if (fields.Any(field => values[field].Length > 0)) throw new ArgumentException("当前协议不适用字段：" + string.Join(" / ", fields));
        }

        private static void CheckOverlaps(EngineeringDocument document, CancellationToken token)
        {
            var groups = document.Records.Where(row => row.Kind != "OPC UA").GroupBy(row =>
                Tuple.Create(row.Kind, row.Parent.ToUpperInvariant(), row.Fields["UnitId"], row.Fields["Table"]));
            foreach (var group in groups)
            {
                EngineeringRecord previous = null;
                uint maxEnd = 0;
                foreach (var row in group.OrderBy(item => uint.Parse(item.Fields["Offset"], CultureInfo.InvariantCulture)))
                {
                    token.ThrowIfCancellationRequested();
                    uint start = uint.Parse(row.Fields["Offset"], CultureInfo.InvariantCulture);
                    uint end = start + uint.Parse(row.Fields["Width"], CultureInfo.InvariantCulture);
                    if (previous != null && start < maxEnd)
                        Issue(document, row.Location, "寄存器区间与 " + previous.Key + "（" + previous.Location + "）重叠，请核对别名或位映射。", false);
                    if (end > maxEnd) { previous = row; maxEnd = end; }
                }
            }
        }

        private static void Issue(EngineeringDocument document, string location, string message, bool blocking = true)
        {
            document.Issues.Add(new EngineeringIssue { Location = location, Message = message, Blocking = blocking });
        }
    }
}
