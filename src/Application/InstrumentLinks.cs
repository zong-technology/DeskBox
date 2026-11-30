using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Core;
using DeskBox.Data;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Sync;

namespace DeskBox.AppServices
{
    public sealed partial class InstrumentService
    {
        public const string IncidentTarget = "incident";
        public const string ValidationTarget = "validation";
        private readonly string dataDirectory;

        public static bool SupportsValidationLink(Type type)
        {
            return type == typeof(ValidationRequirement) || type == typeof(TestCase) || type == typeof(TestExecution)
                || type == typeof(Evidence) || type == typeof(Deviation);
        }

        public InstrumentLinks ReadLinks(ProjectContext project, string assetId, CancellationToken token)
        {
            string id = Scope(project, null);
            var result = store.Access(id, token, path =>
            {
                var register = InstrumentStore.Load(path, id);
                RequireAsset(register, assetId);
                var data = InstrumentStore.LoadLinks(LinkPath(path), id);
                return new InstrumentLinks { ProjectId = id, Recovered = data.Recovered || register.Recovered, LinkBackup = data.Recovered,
                    Rows = data.Links.Where(link => link.AssetId == assetId).Select(link => new InstrumentLinkView { Link = link }).ToList() };
            });
            foreach (var target in ReadTargets(project, IncidentTarget, token).Concat(ReadTargets(project, ValidationTarget, token)))
                result.Candidates.Add(target);
            var sources = result.Candidates.ToDictionary(target => Tuple.Create(target.Kind, target.Id));
            foreach (var row in result.Rows)
            {
                token.ThrowIfCancellationRequested();
                sources.TryGetValue(Tuple.Create(row.Link.TargetKind, row.Link.TargetId), out row.Target);
            }
            return result;
        }

        public List<string> AssetsLinkedTo(ProjectContext project, string targetKind, string targetId, CancellationToken token)
        {
            string id = Scope(project, null);
            if (!ReadTargets(project, targetKind, token).Any(target => target.Id == targetId)) return new List<string>();
            return store.Access(id, token, path =>
            {
                var data = InstrumentStore.LoadLinks(LinkPath(path), id);
                if (data.Recovered)
                    throw new InvalidOperationException("仪表关联已回退到上一版，请从仪表台账中的关联记录窗口恢复。");
                return data.Links.Where(link => link.TargetKind == targetKind && link.TargetId == targetId && link.WithdrawnAt == 0)
                    .Select(link => link.AssetId).ToList();
            });
        }

        public InstrumentLink AddLink(ProjectContext project, string assetId, string targetKind, string targetId, CancellationToken token)
        {
            string id = Scope(project, null);
            var target = ReadTargets(project, targetKind, token).SingleOrDefault(row => row.Id == targetId);
            if (target == null) throw new InvalidOperationException("当前项目没有此可关联记录，请重新读取。");
            return store.Access(id, token, path =>
            {
                RequireAsset(Writable(path, id), assetId);
                string file = LinkPath(path);
                var data = WritableLinks(file, id);
                var link = data.Links.SingleOrDefault(row => row.AssetId == assetId && row.TargetKind == targetKind
                    && row.TargetId == targetId && row.WithdrawnAt == 0);
                if (link != null) return link;
                link = new InstrumentLink { Id = Guid.NewGuid().ToString("N"), ProjectId = id, AssetId = assetId,
                    TargetKind = targetKind, TargetId = targetId, TargetRevisionAtLink = target.Revision,
                    RecordedAt = Now(), RecordedBy = ValidationService.CurrentActor };
                data.Links.Add(link);
                InstrumentStore.SaveLinks(file, data, token, true);
                return link;
            });
        }

        public InstrumentLink WithdrawLink(ProjectContext project, string assetId, string linkId, CancellationToken token)
        {
            string id = Scope(project, null);
            return store.Access(id, token, path =>
            {
                RequireAsset(Writable(path, id), assetId);
                string file = LinkPath(path);
                var data = WritableLinks(file, id);
                var link = data.Links.SingleOrDefault(row => row.AssetId == assetId && row.Id == linkId);
                if (link == null) throw new InvalidOperationException("当前仪表没有此关联记录。");
                if (link.WithdrawnAt != 0) return link;
                link.WithdrawnBy = ValidationService.CurrentActor;
                link.WithdrawnAt = Math.Max(Now(), link.RecordedAt);
                InstrumentStore.SaveLinks(file, data, token, true);
                return link;
            });
        }

        public void RestoreLinks(ProjectContext project, CancellationToken token)
        {
            string id = Scope(project, null);
            store.Access(id, token, path =>
            {
                string file = LinkPath(path);
                var data = InstrumentStore.LoadLinks(file, id);
                if (!data.Recovered) return false;
                token.ThrowIfCancellationRequested();
                if (File.Exists(file)) File.Copy(file, file + ".damaged-" + Guid.NewGuid().ToString("N"));
                InstrumentStore.SaveLinks(file, data, token, false);
                return true;
            });
        }

        private List<InstrumentLinkTarget> ReadTargets(ProjectContext project, string kind, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (kind == IncidentTarget) return IncidentTargets(project.Id, token);
            if (kind != ValidationTarget) throw new ArgumentException("关联类型无效。", "kind");
            var snapshot = evidence.Read(project, token);
            var targets = new List<InstrumentLinkTarget>();
            if (snapshot.Recovered) return targets;
            var executions = snapshot.All<TestCase>().ToDictionary(item => item.Id, item => item.Number);
            foreach (var row in snapshot.Records)
            {
                token.ThrowIfCancellationRequested();
                if (!SupportsValidationLink(row.GetType()) || row.ProjectId != project.Id || row.Status == "withdrawn"
                    || row.Status == "voided" || (row is ValidationRequirement && ((ValidationRequirement)row).Voided)) continue;
                var proof = row as Evidence;
                var run = row as TestExecution;
                string caseNumber = "";
                if (run != null) executions.TryGetValue(run.TestCaseId, out caseNumber);
                string type = row is ValidationRequirement ? "需求" : row is TestCase ? "测试用例" : run != null ? "测试执行"
                    : proof != null ? "归档证据" : "偏差";
                string label = type + " · " + (proof != null ? proof.FileName : run != null
                    ? (caseNumber ?? run.TestCaseId) + " · " + row.Status : (row.Number + " " + row.Title).Trim());
                var source = row.Source;
                targets.Add(new InstrumentLinkTarget { Kind = kind, Id = row.Id, Label = label, Status = row.Status,
                    Revision = row.Revision, Source = source == null ? "" : string.Join(" · ",
                        new[] { source.Document, source.Location, source.Version, source.Sha256 }.Where(value => !string.IsNullOrEmpty(value))) });
            }
            return targets;
        }

        private List<InstrumentLinkTarget> IncidentTargets(string projectId, CancellationToken token)
        {
            var targets = new List<InstrumentLinkTarget>();
            string path = SyncStore.RecordPath(dataDirectory);
            if (!File.Exists(path)) return targets;
            List<SyncRecord> records;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            using (var reader = new StreamReader(stream))
                records = Json.FromJson<List<SyncRecord>>(reader.ReadToEnd());
            if (records == null) throw new InvalidDataException("无法读取现场事件存储。");
            foreach (var record in records)
            {
                token.ThrowIfCancellationRequested();
                if (record == null || record.EntityType != IncidentTarget || record.Deleted || record.Version < 1) continue;
                var incident = Json.FromJson<IncidentDto>(record.Json);
                if (incident == null || incident.ProjectId != projectId || string.IsNullOrWhiteSpace(record.Id) || incident.Id != record.Id) continue;
                var detail = (incident.Description ?? "").Trim();
                if (detail.Length > 140) detail = detail.Substring(0, 140) + "…";
                targets.Add(new InstrumentLinkTarget { Kind = IncidentTarget, Id = record.Id,
                    Label = ((incident.Equipment ?? "") + " " + detail).Trim(), Status = incident.Status,
                    Source = "现场事件 / " + record.Id, Revision = record.Version });
            }
            return targets;
        }

        private static string LinkPath(string path) { return Path.ChangeExtension(path, "links.json"); }

        private static InstrumentStore.LinkData WritableLinks(string path, string id)
        {
            var result = InstrumentStore.LoadLinks(path, id);
            if (result.Recovered) throw new InvalidOperationException("当前为关联备份只读状态，请先恢复。");
            return result;
        }
    }
}
