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
using DeskBox.Sync;

namespace DeskBox.AppServices
{
    public sealed class FaultCaseService
    {
        private readonly string dataDirectory;
        private readonly FaultCaseReviewStore reviews;
        private readonly InstrumentService instruments;
        private readonly ScreenEvidenceService evidence;

        public FaultCaseService() : this(AppPaths.DataDir) { }

        public FaultCaseService(string dataDirectory)
        {
            this.dataDirectory = Path.GetFullPath(dataDirectory);
            reviews = new FaultCaseReviewStore(this.dataDirectory);
            instruments = new InstrumentService(this.dataDirectory);
            evidence = new ScreenEvidenceService(this.dataDirectory);
        }

        public FaultCasePage Search(ProjectContext project, string query, bool closedOnly, bool reviewedOnly,
            int offset, int limit, CancellationToken token)
        {
            string projectId = Scope(project);
            query = (query ?? "").Trim();
            if (query.Length > 256) throw new ArgumentException("搜索词最多 256 个字符。");
            if (offset < 0 || limit < 1 || limit > 100) throw new ArgumentException("分页参数无效，每页可读取 1 至 100 条。");
            var terms = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var ledger = reviews.Access(projectId, token, (path, data) => data);
            var latest = ledger.Reviews.GroupBy(record => record.IncidentId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Last(), StringComparer.Ordinal);
            var ranked = LocalIncidentRecords.Read(dataDirectory, projectId, token)
                .Where(row => !closedOnly || row.Key.Status == "closed")
                .Select(row => new { Row = row, Score = Score(row.Key, query, terms) })
                .Where(hit => terms.Length == 0 || hit.Score > 0)
                .Where(hit => !reviewedOnly || (!ledger.Recovered && IsReviewed(hit.Row, FindReview(latest, hit.Row.Key.Id))))
                .OrderByDescending(hit => hit.Score).ThenByDescending(hit => hit.Row.Key.UpdatedAt)
                .ThenBy(hit => hit.Row.Key.Id, StringComparer.Ordinal).ToArray();
            token.ThrowIfCancellationRequested();
            return new FaultCasePage { Total = ranked.Length, Offset = offset, Recovered = ledger.Recovered,
                Items = ranked.Skip(offset).Take(limit).Select(hit => Describe(hit.Row, FindReview(latest, hit.Row.Key.Id), ledger.Recovered)).ToList() };
        }

        public FaultCaseDetails Read(ProjectContext project, string incidentId, CancellationToken token)
        {
            string projectId = Scope(project);
            var result = reviews.Access(projectId, token, (path, data) =>
            {
                var source = RequireIncident(projectId, incidentId, token);
                return new FaultCaseDetails { Case = Describe(source, Latest(data, incidentId), data.Recovered), Recovered = data.Recovered };
            });

            ReadReferences(result, "仪表", () =>
            {
                var ids = instruments.AssetsLinkedTo(project, InstrumentService.IncidentTarget, incidentId, token);
                if (ids.Count == 0) return;
                var register = instruments.Read(project, token);
                var known = register.Assets.ToDictionary(asset => asset.Id);
                foreach (var id in ids)
                {
                    token.ThrowIfCancellationRequested();
                    InstrumentAsset asset;
                    if (known.TryGetValue(id, out asset))
                        result.Instruments.Add(new FaultCaseReference { Id = id, Title = asset.Number + " · " + asset.Name, Revision = asset.Revision,
                            Source = string.IsNullOrWhiteSpace(asset.TagId) ? "仪表台账" : "Tag ID " + asset.TagId });
                    else result.Issues.Add("仪表关联目标缺失 · " + id);
                }
                if (register.Recovered) result.Issues.Add("仪表台账来自可读备份。");
            });
            ReadReferences(result, "证据", () =>
            {
                var snapshot = evidence.ReadIncidentEvidence(project, incidentId, token);
                foreach (var item in snapshot.All<Evidence>())
                {
                    token.ThrowIfCancellationRequested();
                    result.Evidence.Add(new FaultCaseReference { Id = item.Id, Title = item.FileName, Revision = item.Revision,
                        ParentId = item.ParentEvidenceId, Source = item.Source.Document + " · " + item.Source.Location, Sha256 = item.Sha256 });
                }
                if (snapshot.Recovered) result.Issues.Add("验证证据索引来自可读备份。");
            });
            RequireCurrent(projectId, incidentId, result.Case.Version, result.Case.Fingerprint, token);
            return result;
        }

        private static void ReadReferences(FaultCaseDetails result, string label, Action load)
        {
            try { load(); }
            catch (IOException error) { result.Issues.Add(label + "关联读取失败 · " + error.Message); }
            catch (InvalidDataException error) { result.Issues.Add(label + "关联读取失败 · " + error.Message); }
            catch (InvalidOperationException error) { result.Issues.Add(label + "关联读取失败 · " + error.Message); }
            catch (UnauthorizedAccessException error) { result.Issues.Add(label + "关联读取失败 · " + error.Message); }
        }

        public FaultCase Review(ProjectContext project, string incidentId, long expectedVersion, string expectedFingerprint, CancellationToken token)
        {
            string id = Scope(project);
            return reviews.Access(id, token, (path, data) =>
            {
                if (data.Recovered) throw new InvalidOperationException("当前复核台账为备份只读状态，请先恢复。");
                var source = RequireCurrent(id, incidentId, expectedVersion, expectedFingerprint, token);
                var current = Describe(source, Latest(data, incidentId), false);
                if (current.ReviewStatus == "reviewed") return current;
                if (!current.CanReview) throw new InvalidOperationException("仅可复核已关闭且已记录根因和措施的事件。");
                var review = new FaultCaseReview { Id = Guid.NewGuid().ToString("N"), IncidentId = incidentId, Version = source.Value,
                    Fingerprint = expectedFingerprint, ReviewedBy = ValidationService.CurrentActor, ReviewedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
                data.Reviews.Add(review);
                FaultCaseReviewStore.Save(path, data, token, true);
                return Describe(source, review, false);
            });
        }

        public void Restore(ProjectContext project, CancellationToken token)
        {
            reviews.Access(Scope(project), token, (path, data) =>
            {
                FaultCaseReviewStore.Restore(path, data, token);
                return true;
            });
        }

        public void Export(ProjectContext project, string incidentId, long expectedVersion, string expectedFingerprint,
            string destination, CancellationToken token)
        {
            var data = Read(project, incidentId, token);
            var item = data.Case;
            if (item.Version != expectedVersion || item.Fingerprint != expectedFingerprint) throw Changed();
            if (!string.Equals(Path.GetExtension(destination), ".docx", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("故障报告草稿需要 .docx 文件名。");
            EngineeringFiles.Export(project, destination, stream =>
            {
                ValidationWord.Write(stream, Report(project, data), token);
                RequireCurrent(project.Id, incidentId, expectedVersion, expectedFingerprint, token);
            }, token);
        }

        private static IEnumerable<string> Report(ProjectContext project, FaultCaseDetails data)
        {
            var item = data.Case;
            yield return "故障案例报告 · 待审核草稿";
            yield return "项目  " + project.Name + " [" + project.Id + "]";
            yield return "系统  " + OrEmpty(project.System);
            yield return "现场事件  " + item.Id + " · 版本 " + item.Version.ToString(CultureInfo.InvariantCulture);
            yield return "事件内容 SHA-256  " + item.Fingerprint;
            yield return "发生时间 UTC  " + Utc(item.OccurredAt);
            yield return "事件更新时间 UTC  " + Utc(item.UpdatedAt);
            yield return "生成时间 UTC  " + DateTimeOffset.UtcNow.ToString("u", CultureInfo.InvariantCulture);
            yield return "设备 / 位号  " + OrEmpty(item.Equipment);
            yield return "严重程度  " + OrEmpty(item.Severity);
            yield return "事件状态  " + StatusLabel(item.Status);
            yield return "负责人  " + OrEmpty(item.Owner);
            yield return "故障现象与原事件描述";
            yield return OrEmpty(item.Description);
            yield return item.ReviewStatus == "reviewed" ? "人工已复核的记录根因" : "记录根因（当前版本待人工复核）";
            yield return OrEmpty(item.Cause);
            yield return "记录的处理措施";
            yield return OrEmpty(item.Solution);
            yield return "复核状态  " + ReviewLabel(item.ReviewStatus);
            if (item.ReviewId.Length > 0)
                yield return "复核记录  " + item.ReviewId + " · 对应事件版本 " + item.ReviewedVersion.ToString(CultureInfo.InvariantCulture)
                    + " · " + item.ReviewedBy + " · " + Utc(item.ReviewedAt);
            if (data.Recovered) yield return "复核台账使用上一份只读备份，当前记录需重新核对。";
            yield return "关联仪表";
            if (data.Instruments.Count == 0) yield return "未获取到活动仪表引用。";
            foreach (var asset in data.Instruments)
                yield return asset.Title + " · ID " + asset.Id + " · 版本 " + asset.Revision + " · " + asset.Source;
            yield return "归档证据引用（摘要来自归档记录）";
            if (data.Evidence.Count == 0) yield return "未获取到活动证据引用。";
            foreach (var proof in data.Evidence)
                yield return proof.Title + " · ID " + proof.Id + " · 版本 " + proof.Revision + " · " + proof.Source + " · SHA-256 " + proof.Sha256
                    + (string.IsNullOrEmpty(proof.ParentId) ? "" : " · 原图 ID " + proof.ParentId);
            foreach (var issue in data.Issues) yield return "来源提示  " + issue;
        }

        private KeyValuePair<IncidentDto, long> RequireIncident(string projectId, string incidentId, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(incidentId)) throw new ArgumentException("请选择一条现场事件。");
            var matches = LocalIncidentRecords.Read(dataDirectory, projectId, token).Where(row => row.Key.Id == incidentId).Take(2).ToArray();
            if (matches.Length == 0) throw new UnauthorizedAccessException("事件已移出当前项目、已删除或不存在。");
            if (matches.Length != 1) throw new InvalidDataException("现场事件 ID 重复，请检查源台账。");
            return matches[0];
        }

        private KeyValuePair<IncidentDto, long> RequireCurrent(string projectId, string incidentId, long expectedVersion, string expectedFingerprint,
            CancellationToken token)
        {
            var source = RequireIncident(projectId, incidentId, token);
            if (source.Value != expectedVersion || Fingerprint(source.Key) != expectedFingerprint) throw Changed();
            return source;
        }

        private static InvalidOperationException Changed() { return new InvalidOperationException("现场事件已变化，请重新读取当前版本。"); }

        private static string Scope(ProjectContext project)
        {
            if (project == null || string.IsNullOrWhiteSpace(project.Id)) throw new UnauthorizedAccessException("先选择故障案例所属的工程项目。");
            return project.Id;
        }

        private static int Score(IncidentDto row, string query, string[] terms)
        {
            if (terms.Length == 0) return 0;
            if (string.Equals(query, row.Id, StringComparison.OrdinalIgnoreCase)) return terms.Length * 2 + 1;
            var fields = new[] { row.Id, row.Equipment, row.Description, row.Cause, row.Solution, row.Owner, row.Severity, StatusLabel(row.Status) };
            return terms.Count(term => fields.Any(field => (field ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private static string Fingerprint(IncidentDto row)
        {
            return PlcEngineering.Hash(Json.ToJson(new object[] { row.Id, row.ProjectId, row.Equipment, row.Description, row.Cause, row.Solution,
                row.Status, row.Severity, row.Owner, row.OccurredAt, row.UpdatedAt, row.AttachmentIds }));
        }

        private static FaultCaseReview Latest(FaultCaseReviewStore.Ledger ledger, string id)
        { return ledger.Reviews.LastOrDefault(item => item.IncidentId == id); }

        private static FaultCaseReview FindReview(Dictionary<string, FaultCaseReview> latest, string id)
        {
            FaultCaseReview review;
            return latest.TryGetValue(id, out review) ? review : null;
        }

        private static bool IsReviewed(KeyValuePair<IncidentDto, long> row, FaultCaseReview review)
        { return review != null && review.Version == row.Value && review.Fingerprint == Fingerprint(row.Key); }

        private static FaultCase Describe(KeyValuePair<IncidentDto, long> row, FaultCaseReview review, bool recovered)
        {
            var item = row.Key;
            var fingerprint = Fingerprint(item);
            return new FaultCase { Id = item.Id, ProjectId = item.ProjectId, Version = row.Value, Fingerprint = fingerprint,
                Equipment = item.Equipment ?? "", Description = item.Description ?? "", Cause = item.Cause ?? "", Solution = item.Solution ?? "",
                Status = item.Status ?? "", Severity = item.Severity ?? "", Owner = item.Owner ?? "", OccurredAt = item.OccurredAt, UpdatedAt = item.UpdatedAt,
                ReviewStatus = review == null ? "unreviewed" : !recovered && review.Version == row.Value && review.Fingerprint == fingerprint ? "reviewed" : "stale",
                ReviewId = review == null ? "" : review.Id, ReviewedBy = review == null ? "" : review.ReviewedBy,
                ReviewedAt = review == null ? 0 : review.ReviewedAt, ReviewedVersion = review == null ? 0 : review.Version };
        }

        public static string ReviewLabel(string status)
        { return status == "reviewed" ? "当前版本已人工复核" : status == "stale" ? "复核待更新" : "未复核"; }

        public static string StatusLabel(string status)
        {
            switch (status)
            {
                case "open": return "待处理";
                case "investigating": return "调查中";
                case "resolved": return "已解决";
                case "closed": return "已关闭";
                default: return OrEmpty(status);
            }
        }

        private static string OrEmpty(string value) { return string.IsNullOrWhiteSpace(value) ? "未记录" : value; }

        private static string Utc(long value)
        {
            if (value <= 0) return "未记录";
            try { return DateTimeOffset.FromUnixTimeMilliseconds(value).ToString("u", CultureInfo.InvariantCulture); }
            catch (ArgumentOutOfRangeException) { return "时间记录无效"; }
        }
    }
}
