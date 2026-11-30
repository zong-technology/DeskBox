using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using DeskBox;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;

internal static class HistorianAcceptance
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static ProjectContext a, b;
    private static int checks;

    private static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "db-pi-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        try
        {
            AppPaths.DataDir = Store.DataDir = Directory.CreateDirectory(Path.Combine(root, "app")).FullName;
            var projects = new WorkspaceStore();
            var left = projects.Add("Synthetic PI", Directory.CreateDirectory(Path.Combine(root, "left")).FullName, "DCS");
            var right = projects.Add("Synthetic PI", Directory.CreateDirectory(Path.Combine(root, "right")).FullName, "DCS");
            projects.SetCurrent(left.Id);
            a = projects.Context;
            projects.SetCurrent(right.Id);
            b = projects.Context;
            Quality();
            DatAndTimeZones();
            InvalidInput();
            Ufl();
            LargeStream();
            Console.WriteLine("PASS " + checks + " historian checks using isolated synthetic exports.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private static void Quality()
    {
        string data = "Timestamp,Tag,Value,Quality,Note\r\n" +
            "2026-10-01T00:00:00Z,Flow,1,Good,\"Operator\r\nnote\"\r\n" +
            "2026-09-30T20:00:00-04:00,flow,2,Good,duplicate\r\n" +
            "2026-10-01T00:02:00Z,Flow,,Good,missing\r\n" +
            "2026-10-01T00:01:00Z,Pressure,3,Bad,quality\r\n" +
            "2026-10-01T00:03:00Z,Flow,Shutdown,Uncertain,digital\r\n" +
            "2026-10-01T00:04:00Z,Flow,4,192,unrecognized code\r\n" +
            "2026-10-01T00:09:00Z,Flow,5,Good,outside\r\n" +
            "invalid-time,Flow,8,Good,invalid\r\n" +
            "2026-10-01T00:01:00Z,Flow,1.5,Good,arrived later\r\n" +
            "2026-10-01T00:07:00Z,Flow,9,Good,fixture peak\r\n" +
            "unexpected,width\r\n\r\n";
        var path = Write(a, "historian.csv", data);
        var other = Write(b, "historian.csv", data.Replace("fixture peak", "foreign record fixture"));
        var original = File.ReadAllBytes(path);
        var draft = HistorianService.Preview(a, path, new HistorianFileFormat(), None);
        Check(draft.Source.Document == "historian.csv" && draft.Source.Sha256.Length == 64 &&
            draft.Columns.SequenceEqual(new[] { "Timestamp", "Tag", "Value", "Quality", "Note" }) &&
            draft.Rows[0].Line == 2 && draft.Rows[0].Cells[4].Contains("Operator\nnote") && draft.Rows[1].Line == 4,
            "quoted multiline record preserves real starting physical lines");
        Throws<UnauthorizedAccessException>(() => HistorianService.Preview(a, other, new HistorianFileFormat(), None), "same-name foreign source rejected");
        var options = new HistorianMapping { TimeColumn = 0, SeriesColumn = 1, ValueColumns = new[] { 2 }, QualityColumn = 3,
            From = "2026-10-01T00:00:00Z", To = "2026-10-01T00:07:00Z", ExpectedIntervalSeconds = 90 };
        var report = HistorianService.Analyze(a, draft, options, None);
        Check(report.Rows == 12 && report.MatchedRows == 8 && report.MalformedRows == 1 && report.UnusableTimeRows == 1 &&
            report.BlankRows == 1 && report.OutsideTimeRange == 1, "row counts distinguish empty, malformed, invalid and out-of-range records");
        var flow = report.Series.Single(series => series.Name == "Flow");
        Check(flow.MissingValues == 1 && flow.TextValues == 1 && flow.NumericValues == 5 && flow.TrendEligible == 4 &&
            flow.TrendMin == 1 && flow.TrendMax == 9, "finite values and PI digital text are counted separately");
        Check(flow.Good == 5 && flow.UnknownQuality == 1 && flow.Uncertain == 1 && report.Series.Single(row => row.Name == "Pressure").Bad == 1,
            "numeric quality codes are kept as unclassified and reported");
        Check(report.DuplicateScanComplete && report.DuplicateCheckedSamples == 8 && flow.SuspectedDuplicates == 1 &&
            report.Problems.Single(issue => issue.Code == "duplicate-time").Detail == "首次记录 L2",
            "different offsets representing one UTC sample detect duplicate tag-time");
        Check(report.GapScanComplete && flow.GapCount == 1 && report.Problems.Single(issue => issue.Code == "gap").Line == 12,
            "gap detection sorts actual timestamps and ignores gaps later filled by out-of-order records");
        Check(flow.Trend.Any(point => point.Line == 12 && point.Value == 9) && flow.Trend.All(point => point.Utc.EndsWith("Z")) &&
            report.FirstUtc == "2026-10-01T00:00:00.0000000Z" && report.LastUtc == "2026-10-01T00:07:00.0000000Z",
            "trend points and inclusive UTC boundaries retain source locations");
        Check(HistorianService.Locate(a, report.ProjectId, report.Source, 12, None).Contains("fixture peak"), "source lookup uses the real original line");
        string destination = Path.Combine(a.Root, "quality.json");
        HistorianService.Export(a, report, destination, None);
        var saved = Json.FromJson<HistorianReport>(File.ReadAllText(destination));
        Check(saved.Version == 1 && saved.Source.Sha256 == report.Source.Sha256 && saved.Mapping.TimeColumn == 0 &&
            saved.Series[0].Trend.Any(point => point.Line == 12) && original.SequenceEqual(File.ReadAllBytes(path)), "atomic JSON report has replayable inputs, trace and untouched original");
        Throws<IOException>(() => HistorianService.Export(a, report, destination, None), "export refuses to overwrite a report");
        Throws<UnauthorizedAccessException>(() => HistorianService.Export(b, report, Path.Combine(b.Root, "foreign.json"), None),
            "project B cannot export project A analysis");
        Throws<UnauthorizedAccessException>(() => HistorianService.Analyze(b, draft, options, None), "project B cannot analyze project A preview");
        options.SeriesContains = "pressure";
        Check(HistorianService.Analyze(a, draft, options, None).ExcludedSeriesSamples == 7, "series filter applies after UTC range filter");
        options.From = "2026-10-03T00:00:00Z";
        options.To = "";
        var empty = HistorianService.Analyze(a, draft, options, None);
        Check(empty.MatchedRows == 0 && empty.FirstUtc == "" && empty.Series.Count == 0, "empty filter range does not invent a timestamp or series");
        File.AppendAllText(path, "changed after analysis\r\n");
        Throws<IOException>(() => HistorianService.Analyze(a, draft, options, None), "changed original invalidates preview");
        Throws<IOException>(() => HistorianService.Locate(a, report.ProjectId, report.Source, 12, None), "same-name mutated bytes rejected at original location");
    }

    private static void DatAndTimeZones()
    {
        var file = Write(a, "split.DAT", "30/11/2026 01:00:00|2.5|4.5\r\n30/11/2026 01:01:00|3|7\r\n");
        var draft = HistorianService.Preview(a, file, new HistorianFileFormat { Separator = '|', HasHeader = false }, None);
        var mapping = new HistorianMapping { TimeColumn = 0, ValueColumns = new[] { 1, 2 }, TimestampFormat = "dd/MM/yyyy HH:mm:ss" };
        var needsZone = HistorianService.Analyze(a, draft, mapping, None);
        Check(draft.Rows.First().Line == 1 && needsZone.ProblemCounts["timezone-required"] == 2, "headerless DAT and offset-free timestamps need explicit zone");
        mapping.SourceTimeZoneId = "UTC";
        var report = HistorianService.Analyze(a, draft, mapping, None);
        Check(report.Series.Select(row => row.Name).SequenceEqual(new[] { "列 2", "列 3" }) && report.Series.All(row => row.Trend.Count == 2) &&
            report.FirstUtc == "2026-11-30T01:00:00.0000000Z", "explicit time zone and exact numeric format enable wide DAT comparison");
        mapping.TimestampFormat = "HH:mm:ss";
        Throws<ArgumentException>(() => HistorianService.Analyze(a, draft, mapping, None), "time-only format cannot rely on today's date");

        var localFile = Write(a, "dst.tsv", "Time\tValue\r\n" +
            "2024-11-03 01:30:00\t1\r\n2024-03-10 02:15:00\t2\r\n" +
            "2024-11-03T01:30:00-04:00\t3\r\n2024-11-03T01:30:00-05:00\t4\r\n");
        var local = HistorianService.Preview(a, localFile, new HistorianFileFormat { Separator = '\t' }, None);
        string tz = Environment.OSVersion.Platform == PlatformID.Win32NT ? "Eastern Standard Time" : "America/New_York";
        var evaluated = HistorianService.Analyze(a, local, new HistorianMapping { TimeColumn = 0, ValueColumns = new[] { 1 }, SourceTimeZoneId = tz }, None);
        Check(evaluated.ProblemCounts["ambiguous-local-time"] == 1 && evaluated.ProblemCounts["invalid-local-time"] == 1 &&
            evaluated.Series.Single().SuspectedDuplicates == 0 && evaluated.Series[0].Trend[0].Utc.Contains("T05:30"),
            "DST repeated and nonexistent times are reported while explicit offsets remain distinct");
    }

    private static void InvalidInput()
    {
        string emptyPath = Write(a, "empty.csv", "\r\n");
        var empty = HistorianService.Preview(a, emptyPath, new HistorianFileFormat(), None);
        Check(empty.Columns.Length == 0 && empty.Rows.Count == 0, "empty input does not invent header or records");
        var headerOnly = HistorianService.Preview(a, Write(a, "header.csv", "Time,Value\r\n"), new HistorianFileFormat(), None);
        var mapping = new HistorianMapping { TimeColumn = 0, ValueColumns = new[] { 1 } };
        Check(HistorianService.Analyze(a, headerOnly, mapping, None).Rows == 0, "header-only export yields empty analysis");
        Throws<ArgumentException>(() => HistorianService.Analyze(a, headerOnly,
            new HistorianMapping { TimeColumn = 0, SeriesColumn = 0, ValueColumns = new[] { 1 } }, None), "a column cannot be assigned twice");
        var corrupt = Write(a, "broken.csv", "Time,Value\r\n2026-11-30T00:00:00Z,\"unclosed");
        Throws<InvalidDataException>(() => HistorianService.Preview(a, corrupt, new HistorianFileFormat(), None), "unterminated record reports parse error");
        var binary = Path.Combine(a.Root, "binary.dat");
        File.WriteAllBytes(binary, new byte[] { 0x12, 0x34, 0x05, 0x61 });
        Throws<InvalidDataException>(() => HistorianService.Preview(a, binary, new HistorianFileFormat(), None), "binary DAT is rejected with a text export diagnostic");
        using (var stop = new CancellationTokenSource())
        {
            stop.Cancel();
            Throws<OperationCanceledException>(() => HistorianService.Analyze(a, headerOnly, mapping, stop.Token), "cancelled analysis produces no report");
        }
    }

    private static void Ufl()
    {
        var file = Write(a, "fixture.ini", "[SETTING]\r\nLOG=not-copied-fixture\r\n[FIELD]\r\n" +
            "FIELD(1).NAME=\"Clock\"\r\nFIELD(1).TYPE=DateTime\r\nFIELD(1).FORMAT=\"yyyy-MM-dd HH:mm:ss\"\r\n" +
            "FIELD(2).NAME=\"Reading\"\r\nFIELD(2).TYPE=\"Number\"\r\n[MSG]\r\nMSG(1).NAME=\"Measurement\"\r\n" +
            "[MSG(1)]\r\nMSG(1).FILTER=C1==\"MW*\"\r\nReading=C5-C11\r\n");
        var inspection = HistorianService.InspectConfiguration(a, file, "auto", None);
        Check(inspection.ProjectId == a.Id && inspection.Document.Records.Count == 3 &&
            inspection.Document.Records.Single(row => row.Key == "MSG(1)").Fields["FILTER_LOCATION"] == "L12" &&
            inspection.Document.Issues.Count == 0, "UFL binds field declarations and numbered message section to actual lines");
        var file2 = Write(a, "broken.ufl", "[FIELD]\nFIELD(1).NAME=\"clock\"\nFIELD(1).NAME=\"duplicate\"\n" +
            "FIELD(2).NAME=\"Date\"\nFIELD(2).TYPE=DateTime\n[MSG]\nMSG(1).NAME=missing\nMSG(2).NAME=Known\n[Known]\nKnown.FILTER=\n");
        var bad = HistorianService.InspectConfiguration(a, file2, "auto", None);
        Check(bad.Document.Issues.Count(issue => issue.Blocking) >= 4 &&
            bad.Document.Issues.Any(issue => !issue.Blocking && issue.Message.Contains("日期格式")),
            "UFL diagnostic reports duplicate properties, missing type, format, message and filter");
        var report = Path.Combine(a.Root, "ufl-inspection.json");
        HistorianService.Export(a, inspection, report, None);
        Check(inspection.OtherSourceLines == 2 && !File.ReadAllText(report).Contains("not-copied-fixture") &&
            HistorianService.Locate(a, inspection.ProjectId, inspection.Document.Source, 12, None).Contains("Reading=C5-C11"),
            "unknown configuration remains in original, with provenance but without copying settings into export");
        Throws<UnauthorizedAccessException>(() => HistorianService.InspectConfiguration(b, file, "auto", None), "UFL inspection enforces project source boundary");
    }

    private static void LargeStream()
    {
        var path = Path.Combine(a.Root, "large.csv");
        var time = new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Utc);
        using (var writer = new StreamWriter(path, false, new UTF8Encoding(false), 32768))
        {
            writer.WriteLine("Time,Value,Note");
            string filler = new string('x', 87);
            for (int row = 0; row < 250020; row++)
            {
                writer.Write(time.AddSeconds(row).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
                writer.Write(row == 249500 ? ",12345," : ",1,");
                writer.WriteLine(filler);
            }
        }
        var preview = HistorianService.Preview(a, path, new HistorianFileFormat(), None);
        var data = HistorianService.Analyze(a, preview, new HistorianMapping { TimeColumn = 0, ValueColumns = new[] { 1 },
            ExpectedIntervalSeconds = 1 }, None);
        var series = data.Series.Single();
        Check(preview.Rows.Count == 24 && preview.Source.Bytes > 24L * 1024 * 1024 && data.Rows == 250020, "historians stream past the engineering table row and text caps");
        Check(series.Trend.Count <= 384 && series.Trend.Max(point => point.Value) == 12345 && series.Trend.Last().Line == 250021,
            "bounded trend bins retain actual end and peak points");
        Check(!data.DuplicateScanComplete && data.DuplicateCheckedSamples == 250000 && !data.GapScanComplete,
            "large duplicate and gap checks report index limits instead of claiming full coverage");
    }

    private static string Write(ProjectContext project, string name, string text)
    {
        string path = Path.Combine(project.Root, name);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
        checks++;
    }

    private static void Throws<T>(Action action, string description) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true, description); return; }
        Check(false, description);
    }
}
