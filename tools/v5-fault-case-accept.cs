using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeskBox;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Engineering.Tia;
using DeskBox.Sync;

internal static class V5FaultCaseAcceptance
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static int passed;

    public static int Main(string[] args)
    {
        string root = Path.Combine(Path.GetTempPath(), "deskbox-fault-cases-" + Guid.NewGuid().ToString("N"));
        Store.DataDir = AppPaths.DataDir = Path.Combine(root, "data");
        try
        {
            var store = new Store();
            store.Save();
            var workspace = new WorkspaceStore();
            var directory = Directory.CreateDirectory(Path.Combine(root, "engineering")).FullName;
            var nested = Directory.CreateDirectory(Path.Combine(directory, "other")).FullName;
            var recordA = workspace.Add("Synonymous synthetic project", directory, "PLC");
            var recordB = workspace.Add("Synonymous synthetic project", nested, "DCS");
            workspace.SetCurrent(recordA.Id);
            var a = workspace.Context;
            workspace.SetCurrent(recordB.Id);
            var b = workspace.Context;
            using (var local = new LocalSyncCoordinator(store, workspace))
            {
                var service = new FaultCaseService();
                Check(service.Search(a, "", false, false, 0, 25, None).Total == 0, "a new project has no fabricated cases");
                var issue = Add(local, a, "case-a", "Pump feedback drift at 12 mA", "closed", "Intermittent feedback connector");
                Add(local, a, "case-open", "Pump startup under investigation", "investigating", "");
                Add(local, a, "case-incomplete", "Closed field finding without recorded root cause", "closed", "");
                Add(local, b, "case-b", "Pump feedback drift at 12 mA", "closed", "Other project root cause");
                CheckSearch(service, a, b, issue.Id);
                CheckReviewAndRecovery(root, service, local, a, b, issue);
                if (args.Length > 0)
                    File.Copy(Path.Combine(a.Root, "reviewed.docx"), Path.Combine(args[0], "fault-case-synthetic-draft.docx"));
            }
            Console.WriteLine("V5 fault case library: PASS " + passed + " / FAIL 0");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Console.WriteLine("V5 fault case library: PASS " + passed + " / FAIL 1");
            return 1;
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ } }
    }

    private static IncidentDto Add(LocalSyncCoordinator local, ProjectContext project, string id, string description, string status, string cause)
    {
        var item = new IncidentDto { Id = id, ProjectId = project.Id, Description = description, Equipment = "PT-101",
            Severity = "S2", Status = status, Cause = cause, Solution = status == "closed" ? "Re-seat connector and verify operation" : "" };
        local.SaveIncident(item, 0);
        return item;
    }

    private static void CheckSearch(FaultCaseService service, ProjectContext a, ProjectContext b, string selected)
    {
        var top = service.Search(a, "pump feedback", false, false, 0, 1, None);
        var second = service.Search(a, "pump feedback", false, false, 1, 1, None);
        Check(top.Total == 2 && top.Items.Single().Id == selected && second.Items.Single().Id == "case-open",
            "rank by matched terms and preserve boundaries across pages");
        Check(service.Search(a, "CASE-OPEN", false, false, 0, 2, None).Items.Single().Id == "case-open", "find by incident ID");
        Check(service.Search(a, "case-b", false, false, 0, 25, None).Total == 0 &&
            service.Search(b, "pump feedback", false, false, 0, 25, None).Items.Single().Id == "case-b",
            "same-named project and identical symptom remain isolated");
        Check(service.Search(a, "", true, false, 0, 100, None).Total == 2, "closed filter follows actual incident state");
        Check(service.Search(a, "", false, true, 0, 100, None).Total == 0, "reviewed filter excludes unreviewed incidents");
        Check(service.Search(a, "zz-irrelevant-query-9811", false, false, 0, 25, None).Total == 0, "unmatched terms return an empty result");
        Expect<UnauthorizedAccessException>(() => service.Read(b, selected, None), "cross-project detail is denied");
        Expect<UnauthorizedAccessException>(() => service.Search(null, "", false, false, 0, 10, None), "unbound query is denied");
        Expect<ArgumentException>(() => service.Search(a, new string('a', 257), false, false, 0, 10, None), "oversize search term rejected");
        Expect<ArgumentException>(() => service.Search(a, "", false, false, 0, 101, None), "out of range page size rejected");
        Expect<OperationCanceledException>(() => service.Search(a, "", false, false, 0, 3, new CancellationToken(true)),
            "cancelled search does not return a page");
    }

    private static void CheckReviewAndRecovery(string root, FaultCaseService service, LocalSyncCoordinator local,
        ProjectContext a, ProjectContext b, IncidentDto issue)
    {
        var instruments = new InstrumentService();
        var asset = instruments.Save(a, new InstrumentAsset { Number = "PT-101", Name = "Loop pressure", Kind = "压力变送器" }, 0, None);
        instruments.AddLink(a, asset.Id, InstrumentService.IncidentTarget, issue.Id, None);
        var first = service.Read(a, issue.Id, None);
        var original = first.Case;
        Check(first.Instruments.Single().Id == asset.Id && !first.Evidence.Any() && !first.Issues.Any(),
            "details resolve the actual linked asset and preserve empty evidence");
        Check(original.ProjectId == a.Id && original.Version == 1 && original.Fingerprint.Length == 64 &&
            original.ReviewStatus == "unreviewed" && original.CanReview, "versioned case carries source and starts unreviewed");
        var empty = service.Read(a, "case-incomplete", None).Case;
        Expect<InvalidOperationException>(() => Review(service, a, empty), "a closed case with no root cause cannot be reviewed");
        var open = service.Read(a, "case-open", None).Case;
        Expect<InvalidOperationException>(() => Review(service, a, open), "open case cannot be reviewed");
        Expect<InvalidOperationException>(() => service.Review(a, original.Id, original.Version, new string('0', 64), None),
            "same revision with different content fingerprint is rejected");
        Expect<UnauthorizedAccessException>(() => Review(service, b, original), "cross-project review denied");

        string draft = Path.Combine(a.Root, "unreviewed.docx");
        service.Export(a, original.Id, original.Version, original.Fingerprint, draft, None);
        string body = DocText(draft);
        Check(body.Contains("待审核草稿") && body.Contains("当前版本待人工复核") && body.Contains(original.Fingerprint)
            && body.Contains(original.Id) && body.Contains(asset.Id) && body.Contains(original.Cause), "Word export is grounded in actual source and marks unreviewed cause");
        byte[] document = File.ReadAllBytes(draft);
        Expect<IOException>(() => service.Export(a, original.Id, original.Version, original.Fingerprint, draft, None),
            "draft export refuses to overwrite");
        Check(document.SequenceEqual(File.ReadAllBytes(draft)), "failed replacement leaves the existing draft intact");
        Expect<UnauthorizedAccessException>(() => service.Export(a, original.Id, original.Version, original.Fingerprint,
            Path.Combine(root, "outside.docx"), None), "draft cannot leave its project root");
        Expect<OperationCanceledException>(() => service.Export(a, original.Id, original.Version, original.Fingerprint,
            Path.Combine(a.Root, "cancelled.docx"), new CancellationToken(true)), "cancelled export stops before publication");
        Check(!File.Exists(Path.Combine(a.Root, "cancelled.docx")), "cancelled export leaves no artifact");

        var outcomes = new FaultCase[2];
        Parallel.Invoke(() => outcomes[0] = Review(service, a, original), () => outcomes[1] = Review(service, a, original));
        var reviewed = new FaultCaseService().Read(a, issue.Id, None).Case;
        Check(reviewed.ReviewStatus == "reviewed" && reviewed.ReviewedBy.Length != 0 && reviewed.ReviewedAt > 0 &&
            reviewed.ReviewId.Length != 0 && outcomes.All(item => item.ReviewId == reviewed.ReviewId) && reviewed.ReviewedVersion == original.Version,
            "concurrent duplicate review is idempotent and the actual actor and version persist");
        Check(service.Search(a, "", false, true, 0, 50, None).Items.Single().ReviewId == reviewed.ReviewId &&
            service.Search(b, "", false, true, 0, 50, None).Total == 0, "review filter reads the current project ledger");

        issue.Cause = "Damaged plug latch confirmed in synthetic fixture";
        local.SaveIncident(issue, original.Version);
        var changed = service.Read(a, issue.Id, None).Case;
        Check(changed.Version == 2 && changed.Fingerprint != original.Fingerprint && changed.ReviewStatus == "stale" &&
            changed.ReviewId == reviewed.ReviewId && changed.CanReview, "incident edit invalidates earlier review while preserving its provenance");
        Expect<InvalidOperationException>(() => Review(service, a, original), "stale selection cannot create a review");
        Expect<InvalidOperationException>(() => service.Export(a, original.Id, original.Version, original.Fingerprint,
            Path.Combine(a.Root, "stale-source.docx"), None), "stale selection cannot publish an obsolete report");
        var latest = Review(service, a, changed);
        Check(latest.ReviewId != reviewed.ReviewId && latest.ReviewedVersion == 2, "new event version records a distinct human review");
        string newerDraft = Path.Combine(a.Root, "reviewed.docx");
        service.Export(a, latest.Id, latest.Version, latest.Fingerprint, newerDraft, None);
        Check(DocText(newerDraft).Contains("人工已复核的记录根因") && DocText(newerDraft).Contains(latest.ReviewId),
            "new draft references the actual version-pinned review");

        string file = Path.Combine(AppPaths.DataDir, "fault-case-reviews", PlcEngineering.Hash(a.Id).Substring(0, 32), "records.json");
        string previous = file + ".bak";
        var backup = DataBackupService.CreateBackup("fault-case-fixture");
        Check(backup.Ok && DataBackupService.ValidateBackup(backup.Directory).Ok && File.Exists(previous), "application backup captures both review generations");
        File.WriteAllText(file, "{damaged-fixture");
        var recovery = service.Read(a, issue.Id, None);
        Check(recovery.Recovered && recovery.Case.ReviewStatus == "stale" && recovery.Case.ReviewId == reviewed.ReviewId &&
            service.Search(a, "", false, true, 0, 20, None).Total == 0, "damaged primary falls back read-only and cannot certify a review");
        Expect<InvalidOperationException>(() => Review(service, a, changed), "read-only fallback blocks new reviews until recovery");
        service.Restore(a, None);
        Check(!service.Read(a, issue.Id, None).Recovered && Directory.GetFiles(Path.GetDirectoryName(file), "records.json.damaged-*").Length == 1,
            "local restore keeps the damaged ledger and reopens writes");
        Check(DataBackupService.ScheduleRestore(backup.Directory).Ok, "valid application backup can be scheduled");
        string message;
        Check(DataBackupService.ApplyPendingRestore(out message) && service.Read(a, issue.Id, None).Case.ReviewId == latest.ReviewId,
            "application restore recovers the second review across service instances");
        File.WriteAllText(file, "{\"Version\":2}");
        Expect<InvalidDataException>(() => service.Read(a, issue.Id, None), "future schema blocks read instead of falling back to an old version");
        Check(DataBackupService.ScheduleRestore(backup.Directory).Ok && !DataBackupService.ApplyPendingRestore(out message) &&
            File.ReadAllText(file).Contains("\"Version\":2"), "older application restore preserves newer-schema data");
    }

    private static FaultCase Review(FaultCaseService service, ProjectContext project, FaultCase item)
    {
        return service.Review(project, item.Id, item.Version, item.Fingerprint, None);
    }

    private static string DocText(string path)
    {
        using (var file = File.OpenRead(path))
        using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
        using (var reader = new StreamReader(zip.GetEntry("word/document.xml").Open()))
            return reader.ReadToEnd();
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        passed++;
        Console.WriteLine("PASS " + label);
    }

    private static void Expect<T>(Action action, string label) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true, label); return; }
        Check(false, label);
    }
}
