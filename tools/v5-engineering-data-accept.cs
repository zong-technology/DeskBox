using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using DeskBox;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Engineering.Tia;
using DeskBox.Integration;

public static class EngineeringDataAcceptance
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static int checks;
    private static ProjectContext a, b;
    private static string root;

    public static int Main()
    {
        root = Path.Combine(Path.GetTempPath(), "deskbox-v5-data-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            AppPaths.DataDir = DeskBox.Store.DataDir = Path.Combine(root, "data");
            var projects = new WorkspaceStore();
            var pa = projects.Add("Shared label", Directory.CreateDirectory(Path.Combine(root, "A")).FullName, "PLC");
            var pb = projects.Add("Shared label", Directory.CreateDirectory(Path.Combine(root, "B")).FullName, "DCS");
            projects.SetCurrent(pa.Id);
            a = projects.Context;
            projects.SetCurrent(pb.Id);
            b = projects.Context;
            TestFhx();
            TestTextPreview();
            TestPlc();
            TestTags();
            TestSystemComparison();
            TestComparisonSources();
            TestCommunications();
            Console.WriteLine("PASS " + checks + " engineering data checks using isolated offline engineering-format fixtures.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private static void TestFhx()
    {
        var original = @"/* Sample written for parser acceptance; offline. */
AREA NAME=""Line 1"" {
  MODULE_INSTANCE NAME=""Pump-A"" DESCRIPTION=""Tank {A} \""check\"""" {
    ATTRIBUTE_INSTANCE NAME=""PV"" DATA_TYPE=REAL {
      VALUE { CV=12.5 }
      ENG_UNITS=""kPa""
    }
    ALARM NAME=""High"" LIMIT=45
    {
      TEXT=""Greater than 45""
    }
    TAG NAME=""P101"" SYSTEM_ID=PLC-A DATA_TYPE=REAL ENG_UNITS=kPa ADDRESS=""AI/01"" {}
    VENDOR_EXTENSION Code=1 { VALUE { CV=2 } }
  }
  MODULE_CLASS NAME=""PumpFamily"" {}
  PHASE_CLASS NAME=""Start"" {}
  RECIPE_DEFINITION NAME=""Mix"" {}
}
";
        var file = Write(a, "scope.fhx", original, Encoding.Unicode);
        var same = Write(b, "scope.fhx", original.Replace("Pump-A", "Different"), Encoding.Unicode);
        var document = EngineeringDocuments.Read(a, file, "v1", None);
        Check(document.Source.Encoding == "utf-16" && document.Source.Sha256.Length == 64 && document.Records.Count == 11, "FHX UTF-16 hash, complete hierarchy and object list");
        Check(new[] { "Area", "Module", "Parameter", "Alarm", "Tag", "ModuleClass", "Phase", "Recipe" }
            .All(kind => document.Records.Any(record => record.Kind == kind && record.Recognized)), "recognized FHX grammar objects");
        var parameter = document.Records.Single(item => item.Kind == "Parameter");
        Check(parameter.Parent.Contains("Pump-A") && parameter.Fields["ENG_UNITS"] == "kPa" && parameter.StartLine == 4 && parameter.EndLine == 7,
            "nested parameter carries true source span and source fields");
        Check(document.Records.Any(item => item.Kind == "VENDOR_EXTENSION" && !item.Recognized && item.Fields["Code"] == "1"), "unknown FHX fields and object retained");
        Check(EngineeringDocuments.Excerpt(a, document.Source, parameter.StartLine, 7, None).Contains("ATTRIBUTE_INSTANCE NAME=\"PV\""), "exact source excerpt");
        var reopened = EngineeringDocuments.Read(a, file, "v1-copy", None);
        Check(reopened.Source.Version == "v1-copy" && reopened.Records.Count == document.Records.Count && reopened.Source.Document == "scope.fhx", "cached parse binds current source metadata");
        var foreign = EngineeringDocuments.Read(b, same, "b", None);
        Check(foreign.Source.Sha256 != document.Source.Sha256 && foreign.Records.Any(item => item.Name == "Different"), "same file name isolated by project");
        Throws<UnauthorizedAccessException>(() => EngineeringDocuments.Read(b, file, "b", None), "foreign source rejected");

        var newer = Write(a, "updated.fhx", original.Replace("LIMIT=45", "LIMIT=47").Replace("CV=12.5", "CV=13.5")
            .Replace("  RECIPE_DEFINITION NAME=\"Mix\" {}\r\n", "").Replace("  RECIPE_DEFINITION NAME=\"Mix\" {}\n", "")
            .Replace("PHASE_CLASS NAME=\"Start\" {}", "PHASE_CLASS NAME=\"Start\" {}\n  PHASE_CLASS NAME=\"Stop\" {}"));
        var diff = EngineeringDocuments.Compare(a, file, newer, None);
        Check(diff.Added == 1 && diff.Removed == 1 && diff.Modified == 2 && diff.Unclassified > 0 &&
            diff.Changes.Any(item => item.Field == "LIMIT" && item.Before == "45" && item.After == "47"), "FHX adds, removals and deterministic field-level diffs");
        var report = Path.Combine(a.Root, "fhx-diff.json");
        EngineeringDocuments.ExportDiff(a, diff, report, None);
        Check(File.ReadAllText(report).Contains(diff.Before.Sha256) && File.ReadAllText(report).Contains("L8"), "report carries source hashes and positions");
        Throws<IOException>(() => EngineeringDocuments.ExportDiff(a, diff, report, None), "cannot overwrite an existing report or original");

        var broken = Write(a, "broken.fhx", "MODULE_INSTANCE NAME=\"Broken\" {\n VALUE { CV=45 }\n");
        var failure = EngineeringDocuments.Read(a, broken, "", None);
        Check(failure.Issues.Any(issue => issue.Blocking && issue.Location.StartsWith("L1")), "unbalanced FHX keeps diagnostic line");
        Check(EngineeringDocuments.Compare(a, file, broken, None).Changes.Count == 0, "no difference conclusion from broken FHX");
        var duplicate = Write(a, "duplicate.fhx", "MODULE_INSTANCE NAME=\"D\" {}\nMODULE_INSTANCE NAME=\"D\" {}");
        Check(EngineeringDocuments.Read(a, duplicate, "", None).Issues.Any(issue => issue.Blocking && issue.Message.Contains("重复")), "ambiguous duplicate FHX identity diagnosed");
        try
        {
            var invalid = Path.Combine(a.Root, "bad-encoding.fhx");
            File.WriteAllBytes(invalid, new byte[] { 0xc0, 0xff, 0xe1 });
            Throws<InvalidDataException>(() => EngineeringDocuments.Read(a, invalid, "", None), "invalid encoding produces a real error");
            using (var token = new CancellationTokenSource())
            {
                token.Cancel();
                Throws<OperationCanceledException>(() => EngineeringDocuments.Read(a, file, "", token.Token), "cancelled read never serves cached results");
            }
        }
        finally { }
        var many = new StringBuilder();
        for (int i = 0; i < 12000; i++) many.AppendLine("MODULE_INSTANCE NAME=\"UNIT_" + i + "\" SYSTEM=\"Archive\" { VALUE { CV=12 } }");
        var large = Write(a, "large.fhx", many.ToString());
        Check(EngineeringDocuments.Read(a, large, "bulk", None).Records.Count == 24000, "stream parser processes 24000 nested objects");
    }

    private static void TestTextPreview()
    {
        var gb = Encoding.GetEncoding(54936);
        foreach (var codec in new Encoding[] { new UTF8Encoding(false), new UTF8Encoding(true),
            new UnicodeEncoding(false, true), new UnicodeEncoding(true, true),
            new UnicodeEncoding(false, false), new UnicodeEncoding(true, false), gb, Encoding.GetEncoding(1252) })
        {
            string name = codec.CodePage == 1252 ? "Café débit" : "循环泵流量";
            string body = "/* Offline fixture */\r\nMODULE_INSTANCE NAME=\"" + name + "\" {}\r\n";
            string selected = codec.GetPreamble().Length > 0 ? "windows-1252" :
                codec.CodePage == 1252 || codec.CodePage == gb.CodePage ? codec.WebName : "auto";
            string path = Write(a, "preview.fhx", body, codec);
            var preview = EngineeringDocuments.PreviewText(a, path, selected, None);
            var parsed = EngineeringDocuments.Read(a, path, "", None, selected);
            var record = parsed.Records.Single();
            Check(preview.Text == body && !preview.Truncated && preview.LastLine == 2 &&
                preview.Encoding == codec.WebName && preview.Encoding == parsed.Source.Encoding && record.Name == name &&
                EngineeringDocuments.Excerpt(a, parsed.Source, record.StartLine, 1, None).Contains(name),
                "raw preview, structured object and source excerpt agree for " + codec.WebName + " / BOM bytes " + codec.GetPreamble().Length);
        }
        string legacy = Write(a, "legacy.fhx", "MODULE_INSTANCE NAME=\"循环泵\" {}", gb);
        Throws<InvalidDataException>(() => EngineeringDocuments.PreviewText(a, legacy, "auto", None), "automatic decoding reports an invalid legacy source");
        Throws<UnauthorizedAccessException>(() => EngineeringDocuments.PreviewText(b, legacy, "gb18030", None), "raw preview rejects a foreign project file");
        Throws<OperationCanceledException>(() => EngineeringDocuments.PreviewText(a, legacy, "auto", new CancellationToken(true)), "raw preview honors cancellation");
        var binary = Write(a, "binary.dat", "prefix of a binary file\0tail");
        Throws<InvalidDataException>(() => EngineeringDocuments.PreviewText(a, binary, "utf-8", None), "binary NUL is not presented as source text");
        string utf32 = Write(a, "old-preview.fhx", "MODULE_INSTANCE NAME=\"待复核\" {}", new UTF32Encoding(true, true));
        Check(EngineeringDocuments.PreviewText(a, utf32, "auto", None).Text.Contains("待复核"), "existing BOM-marked UTF-32 raw preview");
        Throws<InvalidDataException>(() => EngineeringDocuments.Read(a, utf32, "", None), "structured parser preserves its UTF-32 format boundary");

        const int limit = 64 * 1024;
        string prefix = new string('a', limit - 1);
        foreach (string suffix in new[] { "", "x", "xy", "\r\ntail", "\U0001F600tail" })
        {
            string body = prefix + suffix;
            string file = Write(a, "prefix.txt", body);
            var read = EngineeringDocuments.PreviewText(a, file, "auto", None);
            string expected = suffix == "xy" ? prefix + "x" : body.Length > limit ? prefix : body;
            Check(read.Text == expected && read.Truncated == (body.Length > limit) && read.LastLine == 1,
                "64 Ki character boundary preserves complete Unicode and line endings / suffix length " + suffix.Length);
        }
        foreach (string source in new[] { "", "a\r\nb\rc\n", "a\rb\nc" })
        {
            string file = Write(a, "lines.txt", source);
            var preview = EngineeringDocuments.PreviewText(a, file, "auto", None);
            Check(preview.Text == source && preview.LastLine == (source.Length == 0 ? 0 : 3), "physical source line count for " + source.Length + " characters");
        }
    }

    private static void TestPlc()
    {
        var txt = "ORGANIZATION_BLOCK OB_Main\nBEGIN\nEND_ORGANIZATION_BLOCK\nFUNCTION_BLOCK FB_Drive\nBEGIN\nEND_FUNCTION_BLOCK\n" +
            "FUNCTION FC_Diagnostic : Void\nBEGIN\nEND_FUNCTION\nDATA_BLOCK DB_Data\nBEGIN\nEND_DATA_BLOCK\n";
        var path = Write(a, "logic.scl", txt);
        var newer = Write(a, "logic-v2.scl", txt.Replace("FC_Diagnostic : Void\nBEGIN", "FC_Diagnostic : Void\nBEGIN\n#Reading := #Previous;"));
        var result = EngineeringDocuments.Read(a, path, "r1", None);
        Check(new[] { "OB", "FB", "FC", "DB" }.All(kind => result.Records.Any(row => row.Kind == kind && row.StartLine > 0)), "existing SCL reader exposes four block kinds and locations");
        Check(EngineeringDocuments.Compare(a, path, newer, None).Changes.Any(row => row.Key.Contains("FC_Diagnostic") && row.Field == "Fingerprint" &&
            row.BeforeLocation.StartsWith("L") && row.AfterLocation.StartsWith("L")), "SCL program change trace identifies block and file location");
        var diagnostics = Write(a, "compile-export.json", Json.ToJson(new[] { new PlcDiagnostic { Source = "logic.scl", Severity = "Error", Line = 7, Column = 2,
            Message = "Isolated diagnostic fixture" } }));
        Check(EngineeringDocuments.Read(a, diagnostics, "", None).Records.Single().Location.Contains("logic.scl:7"), "compile diagnostics retain supplied source location");
        var receiptFile = Write(a, "result.json", Json.ToJson(new TiaResult { CompileState = "Offline fixture error",
            Diagnostics = new List<PlcDiagnostic> { new PlcDiagnostic { Source = "logic.scl", Severity = "Error", Line = 7, Message = "isolated" } } }));
        var receipt = EngineeringDocuments.Read(a, receiptFile, "", None);
        Check(receipt.Records.Count == 1 && receipt.Issues.Any(issue => issue.Message.Contains("Offline fixture error")),
            "native TIA receipt shape can be reviewed offline without representing it as a fresh compilation");
        var xml = Write(a, "tags.xml", "<Document><SW.Tags.PlcTagTable><AttributeList><Name>Tags</Name></AttributeList><ObjectList>" +
            "<SW.Tags.PlcTag><AttributeList><Name>P101</Name><LogicalAddress>%ID10</LogicalAddress><DataTypeName>Real</DataTypeName>" +
            "</AttributeList></SW.Tags.PlcTag></ObjectList></SW.Tags.PlcTagTable></Document>");
        var plc = EngineeringDocuments.Read(a, xml, "io", None);
        Check(plc.Records.Any(row => row.Kind == "PlcTag" && row.Name == "P101" && row.Fields["Address"] == "%ID10"), "Siemens offline XML variable reuses actual adapter");
        var xxe = Write(a, "bad.xml", "<!DOCTYPE a [<!ENTITY b SYSTEM 'file:///missing'>]><Document>&b;</Document>");
        Throws<System.Xml.XmlException>(() => EngineeringDocuments.Read(a, xxe, "", None), "PLC adapter rejects XML external declarations");
    }

    private static void TestTags()
    {
        var service = new TagCenter();
        var v1 = Write(a, "io.csv", "名称,系统,单位,类型,low,high,说明\nP101,PLC-A,kPa,REAL,0,50,\"first\nmultiline\"\nP101,PLC-B,kPa,REAL,0,50,second\n");
        var v2 = Write(a, "io-v2.csv", "名称,系统,单位,类型,low,high,说明\nP101,PLC-A,bar,REAL,0,75,changed\nP102,PLC-A,kPa,REAL,0,50,new\n");
        var separate = Write(b, "io.csv", "名称,系统,单位,类型\nP101,PLC-A,L/min,REAL\n");
        var mapping = TagCenter.DefaultMapping(EngineeringDocuments.Headers(a, v1, "", "auto", None));
        mapping["Description"] = 6;
        var pending = service.Preview(a, v1, "r1", "", None, mapping);
        Check(pending.Rows.Count == 2 && pending.Rows[1].Value.SourceLocation == "L4" && !pending.Issues.Any(issue => issue.Blocking),
            "actual CSV multiline source rows, explicit field mapping and duplicate names across systems");
        Throws<UnauthorizedAccessException>(() => service.Commit(b, pending, false, None), "pending A import cannot commit to B");
        var first = service.Commit(a, pending, false, None);
        Check(first.Added == 2 && first.TagIds.Distinct().Count() == 2, "one operation adds two stable system-scoped identities");
        var bReport = service.Commit(b, service.Preview(b, separate, "b", "", None), false, None);
        Check(bReport.TagIds[0] != first.TagIds[0] && service.Query(b, "", "", "name", false, 0, 100, None).Items.Single().EngineeringUnit == "L/min",
            "same project label and source file name never share Tag rows");
        var current = service.Query(a, "P101", "PLC-A", "system", false, 0, 1, None).Items.Single();
        var proposal = service.Preview(a, v2, "r2", "", None, mapping);
        Check(proposal.Rows.Any(row => row.State == "conflict") && proposal.Issues.Any(issue => issue.Message.Contains("工程单位")),
            "preview flags mapped unit and range conflict");
        var link = service.Commit(a, proposal, false, None);
        var linked = service.Query(a, "P101", "PLC-A", "name", false, 0, 10, None).Items.Single();
        Check(link.Linked == 1 && link.Added == 1 && linked.TagId == current.TagId && linked.EngineeringUnit == "kPa" && linked.Sources.Count == 2,
            "default import adds source link and keeps existing data");
        var applied = service.Commit(a, service.Preview(a, v2, "r2", "", None, mapping), true, None);
        var updated = service.Query(a, "P101", "PLC-A", "name", false, 0, 10, None).Items.Single();
        Check(applied.Updated == 1 && updated.TagId == current.TagId && updated.EngineeringUnit == "bar" && updated.RangeHigh == 75 &&
            updated.Revision == 3, "explicit confirmation updates mapped fields and preserves stable ID");
        Check(service.CompareRevisions(a, updated.TagId, 1, 3, None).Changes.Any(row => row.Field == "EngineeringUnit" && row.Before == "kPa" && row.After == "bar"),
            "Tag versions support field-level diff");
        var versionDiff = EngineeringDocuments.Compare(a, v1, v2, None, beforeMapping: mapping, afterMapping: mapping);
        Check(versionDiff.Added == 1 && versionDiff.Removed == 1 && versionDiff.Modified == 1 && versionDiff.Changes.Any(row => row.Field == "RangeHigh"),
            "two IO List versions compare across field mapping");

        var xml = Path.Combine(a.Root, "tags.xml");
        var fhx = Path.Combine(a.Root, "scope.fhx");
        service.Commit(a, service.Preview(a, xml, "PLC R1", "PLC-A", None), false, None);
        service.Commit(a, service.Preview(a, fhx, "DCS R1", "DeltaV", None), false, None);
        var joint = service.Query(a, "P101", "PLC-A", "name", false, 0, 10, None).Items.Single();
        Check(joint.TagId == current.TagId && new[] { "xml", "fhx", "csv" }.All(kind => joint.Sources.Any(source => source.SourceType == kind)),
            "PLC, DeltaV and IO List references are linked to the same project Tag");
        Check(EngineeringDocuments.SourceLocation(a, joint.Sources.Last(), None).Contains("TAG NAME"), "cross-module source opens with original hash");

        var workbook = Path.Combine(a.Root, "real-export.xlsx");
        var csv = Path.Combine(a.Root, "real-export.csv");
        service.Export(a, workbook, None);
        service.Export(a, csv, None);
        var readback = service.Preview(a, workbook, "roundtrip", "", None, worksheet: "Tags");
        Check(readback.Rows.Any(row => row.Value.TagName == "P101" && row.Value.EngineeringUnit == "bar") &&
            readback.Rows.All(row => row.Value.SourceLocation.StartsWith("Tags!L")) && File.ReadAllText(csv).Contains("SourceSha256"), "real XLSX and CSV export carry source and worksheet coordinates");
        Throws<IOException>(() => service.Export(a, v1, None), "Tag export preserves source file");

        var duplicate = Write(a, "duplicate.csv", "Tag,system,datatype,low,high\nD,S,real,1,2\nD,S,real,3,2\nE,,GARBAGE,x,2");
        var bad = service.Preview(a, duplicate, "bad", "", None);
        Check(bad.Issues.Count(issue => issue.Blocking) >= 3 && bad.Issues.Any(issue => issue.Message.Contains("自定义")),
            "duplicate, malformed range, missing system and unknown datatype reported");
        Throws<InvalidOperationException>(() => service.Commit(a, bad, true, None), "blocking import rolls back all rows");
        foreach (var issue in bad.Issues) issue.Blocking = false;
        Throws<InvalidOperationException>(() => service.Commit(a, bad, true, None),
            "changing the displayed diagnostics cannot override the sealed findings");

        var latest = service.Preview(a, v2, "repeat", "", None, mapping);
        service.Save(a, new EngineeringTag { TagName = "Manual", SystemId = "QA", DataType = "REAL" }, 0, None);
        Throws<InvalidOperationException>(() => service.Commit(a, latest, false, None), "previews detect concurrent ledger writes");
        var changed = Write(a, "pending.csv", "Tag,system,type\nX,S,REAL\n");
        var plan = service.Preview(a, changed, "", "", None);
        File.AppendAllText(changed, "Y,S,REAL\n");
        Throws<IOException>(() => service.Commit(a, plan, false, None), "source mutation after preview blocks commit");
        using (var cancellation = new CancellationTokenSource())
        {
            var ready = service.Preview(a, changed, "", "", None);
            cancellation.Cancel();
            Throws<OperationCanceledException>(() => service.Commit(a, ready, false, cancellation.Token), "cancelled commit makes no project writes");
        }
        string dataPath = Path.Combine(AppPaths.DataDir, "engineering-tags", PlcEngineering.Hash(a.Id) + ".json");
        File.WriteAllText(dataPath, "{\"Version\":1,\"Payload\":\"bad\",\"Sha256\":\"forged\"}");
        Check(service.Query(a, "", "", "name", false, 0, 100, None).Recovered, "checksum failure loads only the backup");
        Throws<InvalidOperationException>(() => service.Save(a, new EngineeringTag { TagName = "Hold", SystemId = "QA" }, 0, None), "backup view blocks writes until explicit restore");
        service.Restore(a, None);
        Check(!new TagCenter().Query(a, "", "", "name", false, 0, 100, None).Recovered &&
            Directory.GetFiles(Path.GetDirectoryName(dataPath), "*.damaged-*").Length == 1, "restore is atomic and preserves damaged bytes");
        Check(service.Query(b, "", "", "name", false, 0, 100, None).Total == 1, "repair cannot change unrelated project data");

        File.WriteAllText(dataPath, "{\"Version\":42}");
        Throws<InvalidDataException>(() => service.Query(a, "", "", "name", false, 0, 100, None), "future store version is protected");
        var badDisk = Path.Combine(root, "file-instead-of-data-path");
        File.WriteAllText(badDisk, "held");
        Throws<IOException>(() => new TagCenter(badDisk).Save(a, new EngineeringTag { TagName = "X", SystemId = "S" }, 0, None),
            "storage I/O error prevents mutation");
        Check(File.ReadAllText(badDisk) == "held", "storage error retains existing bytes");
    }

    private static void TestSystemComparison()
    {
        var directory = Path.Combine(root, "comparison");
        var service = new TagCenter(directory);
        var csv = new StringBuilder("Tag,system,type,unit,low,high,Address\n");
        csv.AppendLine("TEMP-01,ALPHA,REAL,°C,0,10,%ID10");
        csv.AppendLine("temp-01,BETA,Real,°C,0.000,10.00,OTHER");
        csv.AppendLine("FLOW,ALPHA,REAL,mA,0,10,");
        csv.AppendLine("FLOW,BETA,REAL,MA,,20,");
        csv.AppendLine("INCOMPLETE,ALPHA,,,,,");
        csv.AppendLine("INCOMPLETE,BETA,,,,,");
        csv.AppendLine("LIMIT,ALPHA,INT,,0,,");
        csv.AppendLine("LIMIT,BETA,INT,,0,,");
        csv.AppendLine("P-1,ALPHA,BOOL,,,,");
        csv.AppendLine("P1,BETA,BOOL,,,,");
        csv.AppendLine("IGNORE,OTHER,BOOL,,,,");
        for (int i = 0; i < 510; i++) csv.AppendLine("OFF_" + i + ",ALPHA,INT,,,,");
        csv.AppendLine("OFF_509,BETA,DINT,,,,");
        var path = Write(a, "system-tags.csv", csv.ToString());
        var added = service.Commit(a, service.Preview(a, path, "rev-01", "", None), false, None);
        service.Save(b, new EngineeringTag { SystemId = "BETA", TagName = "P-1", DataType = "BOOL" }, 0, None);
        Check(service.SystemIds(a, None).SequenceEqual(new[] { "ALPHA", "BETA", "OTHER" }) &&
            service.SystemIds(b, None).SequenceEqual(new[] { "BETA" }), "system choices are distinct, ordered and project scoped");
        string file = Path.Combine(directory, "engineering-tags", PlcEngineering.Hash(a.Id) + ".json");
        var bytes = File.ReadAllBytes(file);
        var result = service.CompareSystems(a, " alpha ", "beta", None);
        Check(result.ProjectId == a.Id && !result.Recovered && result.LedgerStamp.Length > 0 &&
            result.Rows.Count == 516 && result.Rows.All(row => row.Name != "IGNORE"), "comparison uses only the selected systems in one snapshot");
        var match = result.Rows.Single(row => row.State == TagMatchState.SameFields);
        Check(match.Name == "TEMP-01" && match.Left.TagId != match.Right.TagId && match.Left.Revision == 1 &&
            match.Right.SourceSha256 == added.Source.Sha256 && match.Left.SourceLocation != match.Right.SourceLocation,
            "name case, decimal precision and different addresses retain both exact source identities");
        var change = result.Rows.Single(row => row.Name == "FLOW");
        Check(change.State == TagMatchState.Different && change.Changed.SequenceEqual(new[] { "EngineeringUnit", "RangeHigh" }) &&
            change.Missing.SequenceEqual(new[] { "RangeLow" }), "case-sensitive units, changed bounds and missing fields are all reported");
        Check(result.Rows.Single(row => row.Name == "INCOMPLETE").Missing.SequenceEqual(new[] { "DataType" }) &&
            result.Rows.Single(row => row.Name == "LIMIT").Missing.SequenceEqual(new[] { "EngineeringUnit", "RangeHigh" }) &&
            result.Rows.Count(row => row.State == TagMatchState.Incomplete) == 2, "missing type or incomplete range cannot prove agreement");
        Check(result.Rows.Single(row => row.Name == "P-1").State == TagMatchState.LeftOnly &&
            result.Rows.Single(row => row.Name == "P1").State == TagMatchState.RightOnly &&
            result.Rows.Single(row => row.Name == "OFF_509").Changed.Single() == "DataType",
            "punctuation remains significant and counterparts beyond a 500-item query page are compared");
        var reverse = service.CompareSystems(a, "BETA", "ALPHA", None);
        Check(reverse.LedgerStamp == result.LedgerStamp && reverse.Rows.Single(row => row.Name == "P1").State == TagMatchState.LeftOnly &&
            reverse.Rows.Single(row => row.Name == "FLOW").Right.TagId == change.Left.TagId, "reversing the selection exchanges sides without changing IDs");
        Throws<ArgumentException>(() => service.CompareSystems(a, "ALPHA", "alpha", None), "same systems cannot be compared");
        Throws<ArgumentException>(() => service.CompareSystems(b, "ALPHA", "BETA", None), "missing systems never become invented one-sided results");
        Throws<UnauthorizedAccessException>(() => service.CompareSystems(null, "ALPHA", "BETA", None), "comparison requires project scope");
        Throws<OperationCanceledException>(() => service.CompareSystems(a, "ALPHA", "BETA", new CancellationToken(true)), "cancel comparison before ledger access");
        var exact = service.SearchNames(a, " off_509 ", 2, None);
        Check(exact.Total == 2 && exact.Items[0].SystemId == "ALPHA" && exact.Items[1].SystemId == "BETA" &&
            exact.Items[1].TagId == result.Rows.Single(row => row.Name == "OFF_509").Right.TagId,
            "command lookup reaches the two exact system IDs beyond the first 500 rows");
        var bounded = service.SearchNames(a, "OFF_5", 1, None);
        Check(bounded.Items.Count == 1 && bounded.Total == 22 && bounded.Items[0].TagName == "OFF_5",
            "quick search ranks exact names before prefixes and keeps the full result count");
        Check(service.SearchNames(a, "01", 20, None).Items.Any(tag => tag.TagName == "TEMP-01") &&
            service.SearchNames(a, "%ID10", 20, None).Total == 0 && service.SearchNames(b, "OFF_509", 20, None).Total == 0,
            "command lookup matches name substrings without returning addresses or other projects");
        var hit = exact.Items[1];
        var selected = service.Locate(a, hit, None).Items.Single();
        Check(selected.TagId == hit.TagId && selected.SystemId == "BETA" && selected.SourceSha256 == hit.SourceSha256 &&
            !ReferenceEquals(selected, hit), "deep link reloads the selected system version and source");
        Throws<ArgumentException>(() => service.Locate(b, hit, None), "command lookup cannot cross project IDs");
        Throws<UnauthorizedAccessException>(() => service.SearchNames(null, "OFF", 20, None), "command lookup requires a project");
        Throws<ArgumentException>(() => service.SearchNames(a, "  ", 20, None), "blank input does not enumerate the ledger");
        Throws<OperationCanceledException>(() => service.SearchNames(a, "OFF", 20, new CancellationToken(true)), "command lookup can be cancelled");
        var stale = service.SearchNames(b, "P-1", 1, None).Items.Single();
        var edit = service.Locate(b, stale, None).Items.Single();
        edit.Description = "changed after lookup";
        service.Save(b, edit, edit.Revision, None);
        Throws<InvalidOperationException>(() => service.Locate(b, stale, None), "a revised record invalidates the earlier command result");
        Check(File.ReadAllBytes(file).SequenceEqual(bytes), "comparison and cancellation leave exact ledger bytes untouched");
        service.Save(a, new EngineeringTag { SystemId = "ALPHA", TagName = "LATER", DataType = "BOOL" }, 0, None);
        File.WriteAllText(file, "{corrupt");
        var recovered = service.CompareSystems(a, "ALPHA", "BETA", None);
        Check(service.SearchNames(a, "OFF_509", 2, None).Recovered && service.Locate(a, hit, None).Recovered,
            "search and direct navigation both identify a backup without restoring it");
        Check(recovered.Recovered && recovered.LedgerStamp == result.LedgerStamp &&
            recovered.Rows.All(row => row.Name != "LATER") && File.ReadAllText(file) == "{corrupt",
            "backup comparison clearly identifies its snapshot and never restores automatically");
    }

    private static void TestComparisonSources()
    {
        var service = new TagCenter(Path.Combine(root, "comparison-formats"));
        string xml = Path.Combine(a.Root, "tags.xml");
        string fhx = Write(a, "pair-review.fhx",
            "MODULE_INSTANCE NAME=\"Sensing\" {\r\n  TAG NAME=\"P101\" SYSTEM_ID=DeltaV DATA_TYPE=DINT ENG_UNITS=kPa {}\r\n}", Encoding.Unicode);
        var edited = service.Preview(a, xml, "XML R1", "PLC", None);
        var item = edited.Rows.Single().Value;
        string original = item.TagName;
        item.TagName = "OTHER";
        Throws<InvalidOperationException>(() => service.Commit(a, edited, false, None), "edited Tag field cannot be committed");
        item.TagName = original;
        item.Relations.Add(new TagRelation { Kind = "test", EntityId = "unreviewed" });
        Throws<InvalidOperationException>(() => service.Commit(a, edited, false, None), "unreviewed Tag relation cannot be imported");
        item.Relations.Clear();
        edited.Source.Version = "changed";
        Throws<InvalidOperationException>(() => service.Commit(a, edited, false, None), "changed source version invalidates the seal");
        Check(service.SystemIds(a, None).Length == 0, "rejected imports leave the project ledger empty");
        var left = CommitSourceFixture(service, xml, "XML R1", "PLC", "PLC");
        var right = CommitSourceFixture(service, fhx, "FHX R2", "DCS fallback", "DeltaV");
        var result = service.CompareSystems(a, "PLC", "DeltaV", None);
        var row = result.Rows.Single();
        Check(row.Name == "P101" && row.State == TagMatchState.Different &&
            row.Changed.Contains("DataType") && row.Missing.Contains("EngineeringUnit") &&
            row.Left.TagId == left.TagIds.Single() && row.Right.TagId == right.TagIds.Single() &&
            row.Left.TagId != row.Right.TagId, "PLC XML and DeltaV FHX use separate system IDs, report changed and missing fields together");
        var xmlLink = row.Left.Sources.Single();
        var fhxLink = row.Right.Sources.Single();
        string plcText = EngineeringDocuments.SourceLocation(a, xmlLink, None);
        string dcsText = EngineeringDocuments.SourceLocation(a, fhxLink, None);
        Check(plcText.Contains(left.Source.Sha256) && plcText.Contains("<Name>P101</Name>") &&
            dcsText.Contains(right.Source.Sha256) && dcsText.Contains("TAG NAME=\"P101\"") &&
            xmlLink.SourceVersion == "XML R1" && fhxLink.SourceVersion == "FHX R2",
            "each side reopens its authorized original with the correct encoding, source hash and line");
        File.AppendAllText(fhx, "\r\n", Encoding.Unicode);
        Throws<IOException>(() => EngineeringDocuments.SourceLocation(a, fhxLink, None),
            "changed DeltaV source cannot supply evidence for an earlier Tag comparison");
        Check(service.CompareSystems(a, "PLC", "DeltaV", None).LedgerStamp == result.LedgerStamp &&
            EngineeringDocuments.SourceLocation(a, xmlLink, None) == plcText,
            "failed recheck of one source leaves the other source and ledger intact");
    }

    private static TagImportResult CommitSourceFixture(TagCenter service, string file, string version, string fallback, string system)
    {
        var plan = service.Preview(a, file, version, fallback, None);
        var issues = plan.Issues.Where(issue => issue.Blocking).Select(issue => issue.Location + " " + issue.Message).ToArray();
        Check(issues.Length == 0 && plan.Rows.Count == 1 && plan.Rows[0].Value.TagName == "P101" &&
            plan.Rows[0].Value.SystemId == system, version + " preview resolves the expected system and one Tag " +
            string.Join(", ", plan.Rows.Select(item => item.Value.SystemId + "/" + item.Value.TagName)) +
            " " + string.Join(", ", issues));
        GC.Collect();
        var result = service.Commit(a, plan, false, None);
        Check(plan.Rows[0].Value.TagId == "" && plan.Rows[0].Value.Sources.Count == 0 &&
            result.TagIds.Single().Length > 0, version + " commit does not mutate the reviewed plan");
        return result;
    }

    private static void TestCommunications()
    {
        string previousData = AppPaths.DataDir;
        AppPaths.DataDir = DeskBox.Store.DataDir = Directory.CreateDirectory(Path.Combine(root, "isolated-communication")).FullName;
        try
        {
            var app = new Store();
            app.Init();
            app.Save();
            var service = new CommunicationService();
            var tags = new TagCenter();
            var tag = tags.Save(a, new EngineeringTag { SystemId = "Fixture", TagName = "P-101" }, 0, None);
            var otherTag = tags.Save(b, new EngineeringTag { SystemId = "Fixture", TagName = "P-101" }, 0, None);
            string header = "PointId,Protocol,Device,UnitId,Table,Offset,Width,NodeId,DataType,ByteOrder,TagId,Description\r\n";
            string beforeText = header + "P-101,Modbus RTU,fixture-A,01,holding,0000,2,,FLOAT32,CDAB," + tag.TagId + ",Synthetic pressure point\r\n"
                + "Alias,Modbus RTU,fixture-A,1,holding,1,1,,,,,Synthetic overlapping register\r\n"
                + "Flow,OPC UA,fixture-B,,,,,ns=002;s=Flow,Double,,,\r\n"
                + "FLOW-UPPER,OPC UA,fixture-B,,,,,ns=2;s=FLOW,Double,,,\r\n";
            var firstFile = Write(a, "communication.csv", beforeText);
            var otherFile = Write(b, "communication.csv", beforeText.Replace(tag.TagId, otherTag.TagId));
            Check(service.Read(a, None).Revisions.Count == 0, "communication register opens empty");
            Throws<UnauthorizedAccessException>(() => service.Preview(a, otherFile, "R1", None), "foreign source with same filename rejected");
            var first = service.Preview(a, firstFile, "R1", None);
            Check(first.Document.Records.Count == 4 && first.Document.Issues.Single().Location == "L3" && !first.Document.Issues.Single().Blocking &&
                first.Document.Source.Sha256.Length == 64, "modbus interval overlap warns with source row and source hash");
            var pressure = first.Document.Records.First();
            Check(pressure.Fields["Offset"] == "0" && pressure.Fields["UnitId"] == "1" && pressure.Fields["TagId"] == tag.TagId &&
                CommunicationService.DecodeFloat(pressure, "0x0000", "0x3f80") == 1, "zero-base offset, stable Tag ID and CDAB sample decode");
            Check(first.Document.Records.Single(row => row.Key == "Flow").Fields["NodeId"] == "ns=2;s=Flow" &&
                first.Document.Records.Any(row => row.Fields["NodeId"] == "ns=2;s=FLOW"), "NodeId normalization preserves case-sensitive string identifiers");
            Throws<UnauthorizedAccessException>(() => service.Commit(b, first, None), "foreign sealed preview rejected");
            var saved = service.Commit(a, first, None);
            var foreign = service.Commit(b, service.Preview(b, otherFile, "R1", None), None);
            Check(foreign.Id != saved.Id && new CommunicationService().Read(a, None).Revisions.Single().Document.Source.Document == "communication.csv" &&
                File.ReadAllText(firstFile) == beforeText, "same version and filename isolated and original bytes untouched");
            Check(service.Locate(a, saved.Id, "P-101", None).Contains("L2") && service.Locate(a, saved.Id, "P-101", None).Contains("Synthetic pressure point"),
                "location reopens the exact hashed CSV source");
            Throws<ArgumentException>(() => service.Compare(a, saved.Id, foreign.Id, None), "diff cannot use a foreign revision ID");
            var bad = Write(a, "bad-communication.csv", header + "Bad,Modbus RTU,fixture,0,holding,65535,2,,FLOAT32,ABCD,,\n"
                + "WrongTag,OPC UA,fixture,,,,,i=1,,," + otherTag.TagId + ",\n"
                + "O1,OPC UA,fixture,,,,,i=002,,,,\nO2,OPC UA,fixture,,,,,ns=0;i=2,,,,\n"
                + "BadGuid,OPC UA,fixture,,,,,g=broken,,,,\n");
            var blocked = service.Preview(a, bad, "R2", None);
            Check(blocked.Document.Issues.Count(issue => issue.Blocking) == 4 && blocked.Document.Issues.Any(issue => issue.Location == "L5"),
                "invalid RTU ID, foreign Tag, duplicate normalized NodeId and malformed GUID diagnosed");
            Throws<InvalidOperationException>(() => service.Commit(a, blocked, None), "bad preview leaves no revision");
            var changed = Write(a, "communication-v2.csv", header + "P-101,Modbus RTU,fixture-A,1,holding,14,2,,FLOAT32,CDAB," + tag.TagId + ",Synthetic pressure point\r\n"
                + "Flow,OPC UA,fixture-B,,,,,ns=2;s=Flow,Double,,,\r\n"
                + "FLOW-UPPER,OPC UA,fixture-B,,,,,ns=2;s=FLOW,Double,,,\r\n"
                + "Recipe,OPC UA,fixture-B,,,,,nsu=urn:deskbox:fixture;b=AQID,ByteString,,,\r\n");
            var tampered = service.Preview(a, changed, "R2", None);
            tampered.Document.Records[0].Fields["Offset"] = "17";
            Throws<InvalidOperationException>(() => service.Commit(a, tampered, None), "post-preview edit detected");
            var outdated = service.Preview(a, changed, "R2", None);
            File.AppendAllText(changed, "\r\n");
            Throws<IOException>(() => service.Commit(a, outdated, None), "changed source cannot be silently committed");
            var secondDraft = service.Preview(a, changed, "R2", None);
            var concurrent = service.Preview(a, changed, "R3", None);
            var next = service.Commit(a, secondDraft, None);
            Throws<InvalidOperationException>(() => service.Commit(a, concurrent, None), "competing imports detect stale revision stamp");
            Throws<InvalidOperationException>(() => service.Commit(a, service.Preview(a, changed, "r2", None), None), "version number cannot be overwritten");
            var comparison = service.Compare(a, saved.Id, next.Id, None);
            Check(comparison.Added == 1 && comparison.Removed == 1 && comparison.Modified == 1 &&
                comparison.Changes.Single(row => row.Field == "Offset").AfterLocation == "L2" &&
                comparison.Before.Sha256 == saved.Document.Source.Sha256, "diff compares stable point IDs and retains both file locations and hashes");
            var xlsx = Path.Combine(a.Root, "communication-copy.xlsx");
            var csv = Path.Combine(a.Root, "exported-communication.csv");
            service.Export(a, next.Id, xlsx, None);
            service.Export(a, next.Id, csv, None);
            Check(service.Preview(a, xlsx, "copy", None, "Communication").Document.Records.Count == 4 &&
                File.ReadAllText(csv).Contains(saved.Document.Records[0].Fields["TagId"]) &&
                File.ReadAllText(csv).Contains(next.Document.Source.Sha256), "XLSX and CSV preserve rows and source identity");
            Throws<IOException>(() => service.Export(a, next.Id, csv, None), "export protects existing files");
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                Throws<OperationCanceledException>(() => service.Commit(a, concurrent, cancellation.Token), "cancelled import does not create a revision");
            }
            File.AppendAllText(firstFile, "\r\n");
            Throws<IOException>(() => service.Locate(a, saved.Id, "P-101", None), "changed original is detected during location");
            string path = Directory.GetFiles(Path.Combine(AppPaths.DataDir, "communication-catalog"), "*.json")
                .Single(file => File.ReadAllText(file).Contains(saved.Id));
            var backup = DataBackupService.CreateBackup("communication-fixture");
            Check(backup.Ok && File.Exists(Path.Combine(backup.Directory, "communication-catalog", Path.GetFileName(path))),
                "application backup includes communication metadata");
            File.WriteAllText(path, "{corrupt communication ledger");
            Check(service.Read(a, None).Recovered && service.Read(a, None).Revisions.Single().Id == saved.Id &&
                service.Read(b, None).Revisions.Single().Id == foreign.Id, "damaged catalog falls back inside the same project");
            Throws<InvalidOperationException>(() => service.Commit(a, service.Preview(a, changed, "R3", None), None), "backup catalog is read-only");
            service.Restore(a, None);
            Check(!service.Read(a, None).Recovered && Directory.GetFiles(Path.GetDirectoryName(path), "*.damaged-*").Length == 1,
                "recovery keeps damaged input and reopens verified snapshot");
            var scheduled = DataBackupService.ScheduleRestore(backup.Directory);
            if (!scheduled.Ok) throw new IOException(scheduled.Message);
            string status;
            if (!DataBackupService.ApplyPendingRestore(out status)) throw new IOException(status);
            Check(service.Read(a, None).Revisions.Last().Id == next.Id, "application restore reopens both communication revisions");
            var repeat = new StringBuilder(header);
            for (int i = 0; i < 4000; i++) repeat.AppendLine("Bulk" + i + ",Modbus TCP,bulk,255,input," + i + ",1,,UINT16,,,fixture");
            var large = service.Preview(a, Write(a, "bulk-communication.csv", repeat.ToString()), "bulk", None);
            Check(large.Document.Records.Count == 4000 && large.Document.Issues.Count == 0, "large imported register list retains all rows");
        }
        finally { AppPaths.DataDir = DeskBox.Store.DataDir = previousData; }
    }

    private static string Write(ProjectContext project, string name, string body, Encoding encoding = null)
    {
        string file = Path.Combine(project.Root, name);
        File.WriteAllText(file, body, encoding ?? new UTF8Encoding(false));
        return file;
    }

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
        Console.WriteLine("PASS " + name);
        checks++;
    }

    private static void Throws<T>(Action action, string name) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true, name); return; }
        throw new InvalidOperationException(name);
    }
}
