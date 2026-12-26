using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeskBox;
using DeskBox.AppServices;
using DeskBox.Automation;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Engineering.Tia;

internal static class V5ReportPlanAcceptance
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("QA +08", TimeSpan.FromHours(8), "QA +08", "QA +08");
    private static readonly DateTimeOffset Slot = new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero);
    private static int passed;

    public static int Main(string[] args)
    {
        string root = Path.Combine(Path.GetTempPath(), "deskbox-report-plan-" + Guid.NewGuid().ToString("N"));
        Store.DataDir = AppPaths.DataDir = Path.Combine(root, "data");
        try
        {
            var projects = new WorkspaceStore();
            var a = Add(projects, Path.Combine(root, "a"));
            var b = Add(projects, Path.Combine(a.Root, "nested"));
            projects.SetCurrent(a.Id);
            a = projects.Context;
            projects.SetCurrent(b.Id);
            var app = new Store();
            app.Tasks.Add(new TaskItem { Id = "source-a", Project = a.Id, Title = "Synthetic local report task", Done = true,
                DoneAt = Slot.AddHours(-9).ToUnixTimeMilliseconds() });
            app.Tasks.Add(new TaskItem { Id = "source-b", Project = b.Id, Title = "Synthetic foreign report task", Done = true,
                DoneAt = Slot.AddHours(-9).ToUnixTimeMilliseconds() });
            app.Save();
            var service = new ProjectReportScheduleService(projects, AppPaths.DataDir);
            CheckPlans(a, b, service);
            CheckFailureAndRecovery(a, service);
            CheckMoveAndCatchUp(root, projects, service);
            CheckCancellation(root, projects, service);
            if (args.Contains("--clock")) CheckClock(root, projects, app, service);
            var output = args.FirstOrDefault(argument => argument != "--clock");
            if (output != null)
            {
                var weekly = service.Read(a, true, None).History.Single(run => run.State == "succeeded" && run.ReportDate == "2026-12-06");
                File.Copy(Path.Combine(Output(a), weekly.FileName), Path.Combine(output, "scheduled-weekly-synthetic.docx"));
                File.WriteAllText(Path.Combine(output, "scheduled-weekly-synthetic-receipt.json"), Json.ToJson(weekly));
            }
            Console.WriteLine("V5 report scheduling: PASS " + passed + " / FAIL 0");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine(error);
            Console.WriteLine("V5 report scheduling: PASS " + passed + " / FAIL 1");
            return 1;
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ } }
    }

    private static ProjectContext Add(WorkspaceStore projects, string path)
    {
        var record = projects.Add("Synthetic same name", Directory.CreateDirectory(path).FullName, "PLC");
        projects.SetCurrent(record.Id);
        return projects.Context;
    }

    private static void CheckPlans(ProjectContext a, ProjectContext b, ProjectReportScheduleService service)
    {
        Check(!service.Read(a, false, None).Enabled && !service.Read(a, true, None).Enabled
            && service.RunDue(a, false, Slot, Zone, None) == null && !Directory.Exists(Output(a)),
            "unconfigured projects default to no scheduled writes");
        var before = Slot.AddHours(-3);
        var daily = service.Configure(a, false, 0, true, 480, before, None);
        Check(daily.CanRunIn(a) && !daily.CanRunIn(b) && daily.Revision == 1 &&
            service.RunDue(a, false, Slot.AddMilliseconds(-1), Zone, None) == null, "explicit authorization and local-time boundary enforced");
        Expect<InvalidOperationException>(() => service.Configure(a, false, 0, false, 480, before, None),
            "stale plan revision cannot replace current settings");
        Expect<ArgumentOutOfRangeException>(() => service.Configure(a, false, 1, true, 1440, before, None), "invalid wall-clock minute rejected");
        Expect<OperationCanceledException>(() => service.RunDue(a, false, Slot, Zone, new CancellationToken(true)), "pre-cancelled trigger cannot claim a slot");
        var results = new ProjectReportRun[2];
        // The currently selected project is B. The stored authorization belongs to A.
        Parallel.Invoke(() => results[0] = service.RunDue(a, false, Slot, Zone, None), () =>
            results[1] = new ProjectReportScheduleService(new WorkspaceStore(), AppPaths.DataDir).RunDue(a, false, Slot, Zone, None));
        var run = results.Single(item => item != null);
        string path = Path.Combine(Output(a), run.FileName);
        string word = WordText(path);
        Check(run.State == "succeeded" && run.SlotDate == "2026-12-07" && run.ReportDate == "2026-12-06" &&
            run.FileName == "daily-2026-12-06.docx" && run.FinishedAt >= run.StartedAt, "single durable daily receipt binds local slot to previous calendar day");
        Check(word.Contains("工程日报 · 待审核草稿") && word.Contains("source-a") && !word.Contains("source-b") &&
            !Directory.Exists(Output(b)), "generated DOCX contains only its scheduled project source material");
        Check(new ProjectReportScheduleService(new WorkspaceStore(), AppPaths.DataDir).RunDue(a, false, Slot.AddHours(3), Zone, None) == null &&
            Directory.GetFiles(Output(a), "*.docx").Length == 1, "cross-instance restart does not publish the same slot twice");
        var weekly = service.Configure(a, true, 0, true, 480, before, None);
        Check(weekly.Weekly && service.RunDue(a, true, Slot.AddMilliseconds(-1), Zone, None) == null,
            "Monday weekly boundary is independent from the daily plan");
        var endWeek = service.RunDue(a, true, Slot, Zone, None);
        Check(endWeek.State == "succeeded" && WordText(Path.Combine(Output(a), endWeek.FileName)).Contains("2026-11-30 至 2026-12-06"),
            "weekly schedule exports the previous complete Monday-to-Sunday report");
        Check(service.RunDue(a, true, Slot.AddDays(6), Zone, None) == null && service.Read(b, false, None).History.Count == 0,
            "next weekly slot waits until Monday and same-name project has no foreign history");
    }

    private static void CheckFailureAndRecovery(ProjectContext a, ProjectReportScheduleService service)
    {
        string conflict = Path.Combine(Output(a), "daily-2026-12-07.docx");
        File.WriteAllText(conflict, "existing synthetic file must remain");
        var run = service.RunDue(a, false, Slot.AddDays(1), Zone, None);
        Check(run.State == "failed" && File.ReadAllText(conflict) == "existing synthetic file must remain" &&
            service.RunDue(a, false, Slot.AddDays(1).AddHours(1), Zone, None) == null, "filename conflict preserves the original and records a single failure");
        var forecast = service.Read(a, false, None);
        string ledger = Path.Combine(AppPaths.DataDir, "project-report-plans", PlcEngineering.Hash(a.Id).Substring(0, 32), "daily.json");
        var envelope = Json.Load<Envelope>(ledger, null);
        if (envelope == null || envelope.Version != 1) throw new InvalidDataException("Fixture plan envelope could not be read.");
        var interrupted = Json.FromJson<ProjectReportPlan>(envelope.Payload);
        interrupted.History[0].State = "running";
        interrupted.History[0].FinishedAt = 0;
        envelope.Payload = Json.ToJson(interrupted);
        envelope.Sha256 = PlcEngineering.Hash(envelope.Payload);
        Json.Save(ledger, envelope);
        Check(service.Read(a, false, None).History[0].State == "interrupted" &&
            service.RunDue(a, false, Slot.AddDays(1).AddHours(2), Zone, None) == null, "a claimed slot with missing finish receipt never executes again");
        var backup = DataBackupService.CreateBackup("report-plan-fixture");
        string backedUp = Path.Combine(backup.Directory, "project-report-plans", Path.GetFileName(Path.GetDirectoryName(ledger)), "daily.json");
        Check(backup.Ok && File.ReadAllBytes(backedUp).SequenceEqual(File.ReadAllBytes(ledger)), "existing application backup includes schedule ledger");
        var disabled = service.Configure(a, false, forecast.Revision, false, 480, Slot.AddDays(1).AddHours(2), None);
        Check(!disabled.Enabled && service.RunDue(a, false, Slot.AddDays(2), Zone, None) == null, "saved disable revokes next scheduled write");
        File.WriteAllText(ledger, "{partial ledger");
        var recovered = service.Read(a, false, None);
        Check(recovered.Recovered && !recovered.CanRunIn(a) && service.RunDue(a, false, Slot.AddDays(3), Zone, None) == null,
            "backup loading cannot reactivate previous enabled settings");
        Expect<InvalidOperationException>(() => service.Configure(a, false, recovered.Revision, true, 480, Slot.AddDays(2), None),
            "restoring a damaged plan requires the explicit disabled recovery");
        var restored = service.RecoverDisabled(a, false, None);
        Check(!restored.Recovered && !restored.Enabled && restored.Revision > disabled.Revision &&
            Directory.GetFiles(Path.GetDirectoryName(ledger), "daily.json.damaged-*").Length == 1,
            "recovery disables the plan and preserves damaged input");
        var bytes = File.ReadAllBytes(ledger);
        File.WriteAllText(ledger, "{\"Version\":2}");
        Expect<InvalidDataException>(() => service.Read(a, false, None), "newer schedule schema is protected and cannot fall back to an older grant");
        File.WriteAllBytes(ledger, bytes);
    }

    private static void CheckMoveAndCatchUp(string root, WorkspaceStore projects, ProjectReportScheduleService service)
    {
        var original = Add(projects, Path.Combine(root, "old-root"));
        service.Configure(original, false, 0, true, 480, Slot.AddMinutes(1), None);
        Check(service.RunDue(original, false, Slot.AddHours(3), Zone, None) == null, "authorizing after the slot never retroactively runs it");
        var next = service.RunDue(original, false, Slot.AddDays(3).AddHours(1), Zone, None);
        Check(next != null && next.ReportDate == "2026-12-09" && Directory.GetFiles(Output(original), "*.docx").Length == 1,
            "after an interruption only the most recent missed slot runs");
        var current = projects.Current;
        var moved = Directory.CreateDirectory(Path.Combine(root, "moved-root")).FullName;
        projects.SaveValidation(current.Id, ValidationProgress.Create(), "", "", "", moved);
        var replaced = projects.Context;
        var stale = service.Read(replaced, false, None);
        Check(!stale.CanRunIn(replaced) && service.RunDue(replaced, false, Slot.AddDays(4), Zone, None) == null &&
            !Directory.Exists(Output(replaced)), "project directory change pauses the old authorization");
        Expect<UnauthorizedAccessException>(() => service.RunDue(original, false, Slot.AddDays(4), Zone, None), "stale scope cannot trigger after the project root changes");
        service.Configure(replaced, false, stale.Revision, true, 480, Slot.AddDays(4).AddMinutes(1), None);
        var fresh = service.RunDue(replaced, false, Slot.AddDays(5), Zone, None);
        Check(fresh != null && fresh.State == "succeeded" && File.Exists(Path.Combine(Output(replaced), fresh.FileName)),
            "explicitly reauthorizing the new directory permits the next slot");
    }

    private static void CheckCancellation(string root, WorkspaceStore projects, ProjectReportScheduleService service)
    {
        var project = Add(projects, Path.Combine(root, "cancel-running"));
        service.Configure(project, false, 0, true, 480, Slot.AddMinutes(-1), None);
        var hash = PlcEngineering.Hash(project.Id).Substring(0, 32);
        var validation = Path.GetFullPath(Path.Combine(AppPaths.DataDir, "validation", hash));
        if (Path.DirectorySeparatorChar == '\\') validation = validation.ToUpperInvariant();
        var ledger = Path.Combine(AppPaths.DataDir, "project-report-plans", hash, "daily.json");
        using (var blocked = new Mutex(false, "DeskBox.Validation." + PlcEngineering.Hash(validation)))
        using (var cancellation = new CancellationTokenSource())
        {
            blocked.WaitOne();
            var attempt = Task.Run(() => service.RunDue(project, false, Slot, Zone, cancellation.Token));
            try
            {
                bool claimed = false;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (watch.Elapsed < TimeSpan.FromSeconds(6) && !attempt.IsCompleted)
                {
                    if (File.Exists(ledger + ".bak") && ClaimPresent(ledger)) { claimed = true; break; }
                    Thread.Sleep(20);
                }
                if (attempt.IsFaulted) throw attempt.Exception.GetBaseException();
                Check(claimed, "slot claim is durable while validation storage is busy");
                cancellation.Cancel();
                Check(attempt.Wait(TimeSpan.FromSeconds(6)) && attempt.Result.State == "cancelled" &&
                    !Directory.Exists(Output(project)), "running schedule cancels while waiting on validation data, before any publication");
                Check(service.Read(project, false, None).History.Single().State == "cancelled" &&
                    service.RunDue(project, false, Slot.AddHours(1), Zone, None) == null, "cancelled slot remains durably recorded and suppressed");
            }
            finally { cancellation.Cancel(); blocked.ReleaseMutex(); }
        }
    }

    private static bool ClaimPresent(string ledger)
    {
        try
        {
            using (var stream = new FileStream(ledger, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
            {
                var envelope = Json.FromJson<Envelope>(reader.ReadToEnd());
                return envelope != null && envelope.Payload.Contains("\"State\":\"running\"");
            }
        }
        catch (IOException) { return false; }
    }

    private static void CheckClock(string root, WorkspaceStore projects, Store app, ProjectReportScheduleService service)
    {
        var clock = Add(projects, Path.Combine(root, "real-clock"));
        var before = DateTimeOffset.UtcNow.AddDays(-2);
        service.Configure(clock, false, 0, true, 0, before, None);
        var engine = new WorkflowEngine(app, projects);
        engine.StartScheduler();
        try
        {
            bool finished = SpinWait.SpinUntil(() => service.Read(clock, false, None).History.Any(item => item.State == "succeeded"),
                TimeSpan.FromSeconds(44));
            Check(finished && Directory.GetFiles(Output(clock), "*.docx").Length == 1, "actual desktop workflow scheduler timer publishes a project DOCX");
        }
        finally { engine.StopScheduler(); }
    }

    private sealed class Envelope
    {
        public int Version = 1;
        public string Payload, Sha256;
    }

    private static string Output(ProjectContext project) { return Path.Combine(project.Root, ProjectReportScheduleService.OutputDirectory); }

    private static string WordText(string path)
    {
        using (var file = File.OpenRead(path))
        using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
        using (var reader = new StreamReader(zip.GetEntry("word/document.xml").Open()))
            return reader.ReadToEnd();
    }

    private static void Check(bool value, string label)
    {
        if (!value) throw new InvalidOperationException(label);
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
