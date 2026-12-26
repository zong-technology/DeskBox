using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using DeskBox;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Engineering.Tia;
using DeskBox.Sync;

internal static class V5WorkReportAcceptance
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("QA UTC+08", TimeSpan.FromHours(8), "QA UTC+08", "QA UTC+08");
    private static readonly DateTimeOffset AsOf = new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Monday = new DateTime(2026, 11, 30);
    private static int passed;

    public static int Main(string[] args)
    {
        var root = Path.Combine(Path.GetTempPath(), "deskbox-work-report-" + Guid.NewGuid().ToString("N"));
        Store.DataDir = AppPaths.DataDir = Path.Combine(root, "data");
        try
        {
            var projects = new WorkspaceStore();
            var aRoot = Directory.CreateDirectory(Path.Combine(root, "project")).FullName;
            var bRoot = Directory.CreateDirectory(Path.Combine(aRoot, "other")).FullName;
            var aRecord = projects.Add("Duplicate synthetic name", aRoot, "PLC");
            var bRecord = projects.Add("Duplicate synthetic name", bRoot, "DCS");
            projects.SaveContext(aRecord.Id, "FAT", "", "", "", "R03", "", false);
            projects.SetCurrent(aRecord.Id);
            var a = projects.Context;
            projects.SetCurrent(bRecord.Id);
            var b = projects.Context;
            var report = new ProjectWorkReportService();
            Check(report.Build(a, false, Monday, Zone, AsOf, None).Preview.Contains("本期完成任务（0 项）"), "missing ledgers are a genuine empty project");
            var store = new Store();
            SeedTasks(store, a, b);
            var sync = new SyncStore();
            Incident(sync, a, "ev-pump", "Synthetic recurring pump issue", "investigating", "S2", AsOf.AddDays(-2));
            Incident(sync, a, "ev-closed", "Synthetic closed in period", "closed", "S1", AsOf.AddDays(-2));
            Incident(sync, b, "foreign-event", "Foreign incident isolated", "open", "S1", AsOf.AddDays(-2));
            CheckDates(report, a, b);
            CheckExport(root, report, a, b, store, args.Length == 0 ? null : args[0]);
            CheckValidation(report, a, b);
            CheckStorage(report, a, store);
            Console.WriteLine("V5 project work report: PASS " + passed + " / FAIL 0");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Console.WriteLine("V5 project work report: PASS " + passed + " / FAIL 1");
            return 1;
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ } }
    }

    private static void SeedTasks(Store store, ProjectContext a, ProjectContext b)
    {
        var boundary = new DateTimeOffset(2026, 11, 29, 16, 0, 0, TimeSpan.Zero);
        store.Tasks.AddRange(new[]
        {
            Done(a.Id, "before-midnight", boundary.AddMilliseconds(-1)),
            Done(a.Id, "start", boundary),
            Done(a.Id, "end", boundary.AddDays(1).AddMilliseconds(-1)),
            Done(a.Id, "next-midnight", boundary.AddDays(1)),
            Done(a.Id, "future-clock", AsOf.AddMilliseconds(1)),
            Done(b.Id, "foreign-task", boundary),
            Done(a.Name, "ambiguous-legacy", boundary),
            Done("", "global-task", boundary),
            new TaskItem { Id = "untimed", Title = "Old completed row", Project = a.Id, Done = true },
            new TaskItem { Id = "overdue", Title = "Check actuator", Project = a.Id, Due = "2026-11-30", Priority = "high" },
            new TaskItem { Id = "tuesday-plan", Title = "Finish sensor checks", Project = a.Id, Due = "2026-12-01", Owner = "Test engineer" },
            new TaskItem { Id = "next-week", Title = "Retest loop", Project = a.Id, Due = "2026-12-07" },
            new TaskItem { Id = "reopened", Title = "Reopened task", Project = a.Id, Due = "12/02/26", DoneAt = boundary.ToUnixTimeMilliseconds() }
        });
        store.Save();
    }

    private static TaskItem Done(string projectId, string id, DateTimeOffset timestamp)
    {
        return new TaskItem { Id = id, Project = projectId, Title = "Synthetic " + id, Done = true, DoneAt = timestamp.ToUnixTimeMilliseconds() };
    }

    private static void Incident(SyncStore sync, ProjectContext project, string id, string description, string status, string severity, DateTimeOffset stamp)
    {
        var incident = new IncidentDto { Id = id, ProjectId = project.Id, Description = description, Status = status,
            Severity = severity, OccurredAt = stamp.AddDays(-1).ToUnixTimeMilliseconds(), UpdatedAt = stamp.ToUnixTimeMilliseconds() };
        sync.UpsertLocal("incident", id, Json.ToJson(incident), "synthetic-report-acceptance", 0);
    }

    private static void CheckDates(ProjectWorkReportService report, ProjectContext a, ProjectContext b)
    {
        var daily = report.Build(a, false, Monday, Zone, AsOf, None);
        Check(daily.ProjectId == a.Id && daily.FromDate == Monday && daily.ThroughDate == Monday && daily.TimeZoneId == Zone.Id &&
            daily.Preview.Contains("工程日报 · 待审核草稿") && daily.Preview.Contains("FAT · 工程版本 R03"), "daily draft pins project, dates, zone and recorded phase");
        string completed = Section(daily, "本期完成任务");
        Check(completed.Contains("（2 项）") && completed.Contains("00:00 +08:00 · Synthetic start") &&
            completed.Contains("23:59 +08:00 · Synthetic end") && !completed.Contains("before-midnight") && !completed.Contains("next-midnight"),
            "daily dataset includes both local day boundaries and excludes adjacent instants");
        Check(daily.Preview.Contains("1 项已完成任务缺少可用完成时间") &&
            Section(daily, "当前未完成任务").Contains("Reopened task [任务 ID reopened] · 截止日期未设置或无效") &&
            !completed.Contains("reopened"), "reopened and untimed historic tasks cannot inflate period completions");
        Check(Section(daily, "本期现场事件更新").Contains("ev-closed / v1") &&
            Section(daily, "当前未关闭现场事件").Contains("ev-pump / v1") &&
            !Section(daily, "当前未关闭现场事件").Contains("ev-closed") &&
            daily.Preview.Contains("逾期待办 2 项 · 高严重度未关闭事件 1 项"), "recorded updates, unresolved items and follow-up indicators stay distinct");
        string plan = Section(daily, "下期到期待办");
        Check(plan.Contains("2026-12-01") && plan.Contains("tuesday-plan") && !plan.Contains("next-week") &&
            daily.Preview.Contains("人工补充计划 · 待填写"), "next-day candidates are the actual due tasks");
        var weekly = report.Build(a, true, Monday.AddDays(2), Zone, AsOf, None);
        Check(weekly.Weekly && weekly.FromDate == Monday && weekly.ThroughDate == Monday.AddDays(6) &&
            Section(weekly, "本期完成任务").Contains("（3 项）") && Section(weekly, "本期完成任务").Contains("next-midnight") &&
            !weekly.Preview.Contains("future-clock"), "weekly anchor uses Monday through Sunday and clamps recorded activity to generation");
        Check(Section(weekly, "下期到期待办").Contains("2026-12-07 至 2026-12-13") &&
            Section(weekly, "下期到期待办").Contains("next-week") && !Section(weekly, "下期到期待办").Contains("tuesday-plan"),
            "next-week candidates use the following calendar week");
        Check(!weekly.Preview.Contains("global-task") && !weekly.Preview.Contains("ambiguous-legacy") &&
            !weekly.Preview.Contains("foreign-task") && !weekly.Preview.Contains("foreign-event"), "global, ambiguous and nested-project records are excluded");
        var foreign = report.Build(b, false, Monday, Zone, AsOf, None);
        Check(foreign.Preview.Contains("foreign-task") && foreign.Preview.Contains("foreign-event") && !foreign.Preview.Contains("ev-pump"),
            "same-name project report reads only its own tasks and incidents");
        Expect<UnauthorizedAccessException>(() => report.Build(null, false, Monday, Zone, AsOf, None), "report requires a chosen project");
        Expect<ArgumentOutOfRangeException>(() => report.Build(a, true, Monday.AddDays(3), Zone, AsOf, None), "future anchor is rejected");
        Expect<OperationCanceledException>(() => report.Build(a, false, Monday, Zone, AsOf, new CancellationToken(true)), "cancelled build yields no draft");
    }

    private static void CheckExport(string root, ProjectWorkReportService report, ProjectContext a, ProjectContext b, Store store, string output)
    {
        var daily = report.Build(a, false, Monday, Zone, AsOf, None);
        var weekly = report.Build(a, true, Monday, Zone, AsOf, None);
        byte[] tasks = File.ReadAllBytes(Path.Combine(Store.DataDir, "tasks.json"));
        string doc = Path.Combine(a.Root, "daily.docx");
        report.Export(a, daily, doc, None);
        string text = WordText(doc);
        Check(text.Contains("待审核草稿") && text.Contains("Synthetic start") && text.Contains("ev-pump / v1") &&
            text.Contains("人工补充计划") && !text.Contains("foreign-task"), "DOCX contains the preview's scope, facts and draft label");
        string weeklyDoc = Path.Combine(a.Root, "weekly.docx");
        report.Export(a, weekly, weeklyDoc, None);
        Check(WordText(weeklyDoc).Contains("工程周报") && WordText(weeklyDoc).Contains("next-week"), "weekly DOCX preserves its date block and planning candidates");
        Expect<UnauthorizedAccessException>(() => report.Export(b, daily, Path.Combine(b.Root, "from-a.docx"), None), "draft rejects a switched project");
        Expect<UnauthorizedAccessException>(() => report.Export(a, daily, Path.Combine(b.Root, "nested.docx"), None), "nested project path is excluded");
        Expect<UnauthorizedAccessException>(() => report.Export(a, daily, Path.Combine(root, "outside.docx"), None), "export refuses paths outside the project");
        Expect<ArgumentException>(() => report.Export(a, daily, Path.Combine(a.Root, "wrong.txt"), None), "output extension must be DOCX");
        Expect<IOException>(() => report.Export(a, weekly, doc, None), "existing output is protected");
        Expect<OperationCanceledException>(() => report.Export(a, daily, Path.Combine(a.Root, "cancelled.docx"), new CancellationToken(true)),
            "cancelled export does not publish");
        Check(WordText(doc) == text && !File.Exists(Path.Combine(a.Root, "cancelled.docx")) &&
            Directory.GetFiles(a.Root, ".deskbox-export-*").Length == 0 &&
            File.ReadAllBytes(Path.Combine(Store.DataDir, "tasks.json")).SequenceEqual(tasks), "write failures preserve source and output without temporary residue");

        store.Tasks.First(item => item.Id == "start").Title = "Newer fixture title";
        store.SaveTasksOnly();
        string frozen = Path.Combine(a.Root, "saved-preview.docx");
        report.Export(a, daily, frozen, None);
        Check(WordText(frozen) == text && report.Build(a, false, Monday, Zone, AsOf, None).Preview.Contains("Newer fixture title"),
            "draft export reproduces the shown snapshot while regeneration reads new records");
        if (output != null)
        {
            File.Copy(doc, Path.Combine(output, "work-report-synthetic-daily.docx"));
            File.Copy(weeklyDoc, Path.Combine(output, "work-report-synthetic-weekly.docx"));
        }
    }

    private static void CheckValidation(ProjectWorkReportService report, ProjectContext a, ProjectContext b)
    {
        var validation = new ValidationService();
        var test = (TestCase)validation.Save(a, new TestCase { Stage = "FAT", Number = "FAT-QA-01", Title = "Synthetic verification" }, 0, None);
        var foreign = (TestCase)validation.Save(b, new TestCase { Stage = "FAT", Number = test.Number, Title = "Foreign validation" }, 0, None);
        var run = validation.RecordExecution(a, new TestExecution { TestCaseId = test.Id, Status = "running" }, 0, None);
        run = validation.RecordExecution(a, new TestExecution { Id = run.Id, TestCaseId = test.Id, Status = "failed", ResultText = "Fixture did not meet limit" }, run.Revision, None);
        validation.RecordExecution(b, new TestExecution { TestCaseId = foreign.Id, Status = "running" }, 0, None);
        var deviation = (Deviation)validation.Save(a, new Deviation { Stage = "FAT", Number = "DEV-QA", Title = "Investigate actual result",
            TestCaseId = test.Id, ExecutionId = run.Id, Status = "investigating", RiskLevel = "medium" }, 0, None);
        var risk = (RiskAssessment)validation.Save(a, new RiskAssessment { Stage = "FAT", Number = "RISK-QA",
            Title = "Fixture risk review", Level = "high", ResidualRisk = "Pending review" }, 0, None);
        var timestamp = DateTimeOffset.UtcNow;
        var day = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(run.UpdatedAt), Zone).Date;
        var current = report.Build(a, false, day, Zone, timestamp, None);
        string activity = Section(current, "本期验证执行记录");
        Check(activity.Contains("（1 项）") && activity.Contains(run.Id + " / r2") && activity.Contains("失败") &&
            activity.Contains(test.Id + " / r1") && !activity.Contains("执行中") && !current.Preview.Contains("Foreign validation"),
            "validation revisions consolidate to one actual period result with stable citations and no foreign rows");
        Check(Section(current, "当前开放验证偏差").Contains(deviation.Id) && Section(current, "当前已登记风险").Contains(risk.Id),
            "existing validation issues and registered risk are independently reported");
        Check(Section(report.Build(a, false, day.AddDays(-2), Zone, timestamp, None), "本期验证执行记录").Contains("（0 项）"),
            "current validation execution is excluded from a prior local day");

        var path = Path.Combine(AppPaths.DataDir, "validation", PlcEngineering.Hash(a.Id).Substring(0, 32), "records.json");
        var original = File.ReadAllBytes(path);
        File.WriteAllText(path, "{damaged");
        var recovered = report.Build(a, false, day, Zone, timestamp, None);
        Check(recovered.ValidationRecovered && recovered.Preview.Contains("使用可读取的上一版") &&
            !Section(recovered, "当前已登记风险").Contains(risk.Id), "recovered validation source explicitly signals that results can be older");
        File.WriteAllBytes(path, original);
    }

    private static void CheckStorage(ProjectWorkReportService report, ProjectContext a, Store store)
    {
        var file = Path.Combine(Store.DataDir, "tasks.json");
        store.Tasks.Add(store.Tasks[0]);
        store.SaveTasksOnly();
        Expect<InvalidDataException>(() => report.Build(a, false, Monday, Zone, AsOf, None), "duplicate same-project IDs cannot inflate report");
        store.Tasks.RemoveAt(store.Tasks.Count - 1);
        store.SaveTasksOnly();
        var clean = File.ReadAllBytes(file);
        File.WriteAllText(file, "{malformed");
        Expect<InvalidDataException>(() => report.Build(a, false, Monday, Zone, AsOf, None), "corrupt task data reports failure instead of an empty success");
        File.WriteAllBytes(file, clean);
        for (int i = 0; i < 125; i++)
            store.Tasks.Add(new TaskItem { Id = "bulk-" + i.ToString("000"), Project = a.Id, Title = "Bulk fixture " + i, Due = "2026-12-10" });
        store.SaveTasksOnly();
        string pending = Section(report.Build(a, true, Monday, Zone, AsOf, None), "当前未完成任务");
        Check(pending.Contains("（129 项）") && pending.Contains("显示前 100 项，其余 29 项") && pending.Contains("bulk-000") &&
            !pending.Contains("bulk-124"), "large lists include full counts, bounded preview and a truncation notice");
    }

    private static string Section(ProjectWorkReportDraft report, string title)
    {
        return string.Join("\n", report.Paragraphs.SkipWhile(line => !line.StartsWith(title, StringComparison.Ordinal)).TakeWhile(line => line.Length > 0));
    }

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
