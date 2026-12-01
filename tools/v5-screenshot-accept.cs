using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using DeskBox;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Engineering.Tia;
using DeskBox.Native;
using DeskBox.Sync;

public static class V5ScreenshotAcceptance
{
    private static readonly CancellationToken Token = CancellationToken.None;
    private static readonly Color FixtureColor = Color.FromArgb(17, 89, 139);
    private static int passed;

    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

    [STAThread]
    public static int Main()
    {
        var root = Path.Combine(Path.GetTempPath(), "deskbox-screenshot-" + Guid.NewGuid().ToString("N"));
        Store.DataDir = AppPaths.DataDir = Path.Combine(root, "data");
        Directory.CreateDirectory(AppPaths.DataDir);
        try
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            var workspace = new WorkspaceStore();
            string projectPath = Path.Combine(root, "engineering");
            Directory.CreateDirectory(projectPath);
            Directory.CreateDirectory(Path.Combine(projectPath, "subproject"));
            var recordA = workspace.Add("Screenshot acceptance project", projectPath, "PLC");
            var recordB = workspace.Add("Screenshot acceptance project", Path.Combine(projectPath, "subproject"), "DCS");
            workspace.SetCurrent(recordA.Id);
            var a = workspace.Context;
            workspace.SetCurrent(recordB.Id);
            var b = workspace.Context;
            var service = new ScreenEvidenceService();

            var screen = Screen.PrimaryScreen.Bounds;
            using (var fixture = new Form { Text = "DeskBox screenshot fixture", FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(screen.Left + 50, screen.Top + 70, 340, 220),
                BackColor = FixtureColor, ShowInTaskbar = false, TopMost = true })
            {
                fixture.Show();
                fixture.Activate();
                Win32.SetForegroundWindow(fixture.Handle);
                fixture.Refresh();
                Application.DoEvents();
                Check(Win32.GetForegroundWindow() == fixture.Handle, "interactive test window is in the foreground");
                var point = fixture.PointToScreen(new Point(20, 20));
                using (var display = service.Capture(a, ScreenEvidenceMode.Display, IntPtr.Zero, point, Token))
                using (var desktop = service.Capture(a, ScreenEvidenceMode.Desktop, IntPtr.Zero, Point.Empty, Token))
                {
                    Check(display.Bounds == screen && Sample(display, point).ToArgb() == FixtureColor.ToArgb(),
                        "display mode captures real pixels from the selected screen");
                    var allScreens = Screen.AllScreens.Select(item => item.Bounds).Aggregate(Rectangle.Union);
                    Check(desktop.Bounds == allScreens && Sample(desktop, point).ToArgb() == FixtureColor.ToArgb(),
                        "desktop mode captures the enumerated display bounds and fixture pixels");
                    Console.WriteLine("OBSERVED interactive displays: " + Screen.AllScreens.Length);
                }

                Expect<UnauthorizedAccessException>(() => service.Capture(null, ScreenEvidenceMode.Window, fixture.Handle, point, Token),
                    "unbound window capture rejected");
                Expect<InvalidOperationException>(() => service.Capture(a, ScreenEvidenceMode.Window, IntPtr.Zero, point, Token),
                    "window capture requires the foreground window");
                using (var cancelled = new CancellationTokenSource())
                {
                    cancelled.Cancel();
                    Expect<OperationCanceledException>(() => service.Capture(a, ScreenEvidenceMode.Window, fixture.Handle, point, cancelled.Token),
                        "pre-cancelled capture performs no work");
                }
                using (var window = service.Capture(a, ScreenEvidenceMode.Window, fixture.Handle, point, Token))
                using (var region = ScreenEvidenceService.Crop(window, new Rectangle(17, 19, 278, 165), Token))
                {
                    Check(window.Bounds == fixture.Bounds && Sample(window, point).ToArgb() == FixtureColor.ToArgb(),
                        "foreground mode captures the visible window bounds and its actual pixels");
                    Check(region.Bounds.Location == new Point(window.Bounds.X + 17, window.Bounds.Y + 19)
                        && region.Bounds.Size == new Size(278, 165) && region.CapturedAt == window.CapturedAt && region.Mode == ScreenEvidenceMode.Region,
                        "region preserves original coordinates and timestamp");
                    Expect<ArgumentException>(() => ScreenEvidenceService.Crop(window, new Rectangle(-1, 0, 30, 30), Token), "region cannot leave captured pixels");
                    CheckArchive(root, service, a, b, region);
                }
            }
            Console.WriteLine("V5 screenshot evidence: PASS " + passed + " / FAIL 0");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Console.WriteLine("V5 screenshot evidence: PASS " + passed + " / FAIL 1");
            return 1;
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }

    private static void CheckArchive(string root, ScreenEvidenceService service, ProjectContext a, ProjectContext b, ScreenEvidenceFrame region)
    {
        var validation = new ValidationService();
        var runA = MakeExecution(validation, a);
        var runB = MakeExecution(validation, b);
        using (var local = new LocalSyncCoordinator(new Store()))
        {
            var incidentA = new IncidentDto { Id = "case-A", ProjectId = a.Id, Description = "Synthetic field finding", Severity = "S2", Status = "open" };
            local.SaveIncident(incidentA, 0);
            local.SaveIncident(new IncidentDto { Id = "case-B", ProjectId = b.Id,
                Description = "Synthetic field finding", Severity = "S2", Status = "open" }, 0);
            var targets = service.Targets(a, Token);
            Check(targets.Executions.Select(item => item.Id).SequenceEqual(new[] { runA.Id }) &&
                targets.Incidents.Select(item => item.Id).SequenceEqual(new[] { incidentA.Id }), "only current project associations are offered");

            var edits = new[] {
                Mark(ScreenEvidenceMarkKind.Redact, 10, 10, 42, 42),
                Mark(ScreenEvidenceMarkKind.Arrow, 66, 20, 137, 20),
                Mark(ScreenEvidenceMarkKind.Rectangle, 66, 60, 136, 114),
                Mark(ScreenEvidenceMarkKind.Number, 159, 14, 159, 14, "1"),
                Mark(ScreenEvidenceMarkKind.Text, 159, 56, 159, 56, "CHECK"),
                Mark(ScreenEvidenceMarkKind.Text, 12, 14, 12, 14, "X")
            };
            var blank = new Rectangle(0, 0, region.Bounds.Width, region.Bounds.Height);
            using (var modified = ScreenEvidenceService.Render(region, edits, Token))
            using (var original = ScreenEvidenceService.Render(region, null, Token))
            {
                Check(original.GetPixel(16, 16).ToArgb() == FixtureColor.ToArgb() &&
                    modified.GetPixel(16, 16).ToArgb() == Color.Black.ToArgb() &&
                    modified.GetPixel(0, 0).ToArgb() == original.GetPixel(0, 0).ToArgb(),
                    "opaque redaction changes the copy only and covers later marks");
                Check(Changed(modified, new Rectangle(66, 17, 72, 8)) &&
                    Changed(modified, new Rectangle(65, 60, 72, 2)) &&
                    Changed(modified, new Rectangle(159, 14, 20, 18)) &&
                    Changed(modified, new Rectangle(159, 56, 75, 18)), "arrow, rectangle, step number and text render into the copy");
                Check(original.Size == blank.Size, "rendering preserves region pixels and dimensions");
            }
            Expect<ArgumentException>(() => ScreenEvidenceService.Render(region,
                new[] { Mark(ScreenEvidenceMarkKind.Redact, -1, 15, 30, 30) }, Token), "invalid annotation coordinates rejected");

            string before = validation.Read(a, Token).Stamp;
            Expect<UnauthorizedAccessException>(() => service.Archive(b, region, edits, "", "", "", Token), "capture cannot be archived in a foreign project");
            Expect<InvalidOperationException>(() => service.Archive(a, region, edits, runB.Id, "", "", Token), "foreign test execution rejected");
            Expect<UnauthorizedAccessException>(() => service.Archive(a, region, edits, runA.Id, "case-B", "", Token), "foreign incident rejected");
            Check(validation.Read(a, Token).Stamp == before && !Directory.GetFiles(ProjectDirectory(AppPaths.DataDir, a.Id), "*.bin", SearchOption.AllDirectories).Any(),
                "rejected associations leave no records or orphan image bytes");

            var receipt = service.Archive(a, region, edits, runA.Id, incidentA.Id, "Synthetic screenshot", Token);
            var evidence = validation.Read(a, Token);
            Check(receipt.Derivative.ParentEvidenceId == receipt.Original.Id && receipt.Original.Sha256 != receipt.Derivative.Sha256 &&
                evidence.All<Evidence>().Count() == 2 && evidence.All<Evidence>().All(item => item.ProjectId == a.Id && item.ExecutionId == runA.Id &&
                    item.TestCaseId == runA.TestCaseId && item.Source.Type == "screenshot" && item.Source.Location.StartsWith("Region")),
                "distinct records retain parentage, test IDs and source metadata after reload");
            Check(evidence.All<TraceLink>().Count(link => link.Kind == "incident" && link.Source.Version == "1" && link.TargetProjectId == a.Id) == 2 &&
                service.ReadIncidentEvidence(a, incidentA.Id, Token).All<Evidence>().Count() == 2,
                "both records link to the real incident revision in one transaction");
            Check(!validation.Read(b, Token).All<Evidence>().Any() && !service.ReadIncidentEvidence(b, "case-B", Token).All<Evidence>().Any(),
                "same project names and incident descriptions do not cross project boundaries");
            Expect<UnauthorizedAccessException>(() => service.ReadIncidentEvidence(b, incidentA.Id, Token), "foreign event evidence listing rejected");

            string originalPath = validation.EvidencePath(a, receipt.Original, Token);
            using (var first = new Bitmap(originalPath))
            using (var second = new Bitmap(validation.EvidencePath(a, receipt.Derivative, Token)))
                Check(first.GetPixel(16, 16).ToArgb() == FixtureColor.ToArgb() && second.GetPixel(16, 16).ToArgb() == Color.Black.ToArgb(),
                    "persisted PNGs match the verified original and redacted pixels");
            var backup = DataBackupService.CreateBackup("screenshot-accept");
            Check(backup.Ok && Directory.GetFiles(backup.Directory, "*.bin", SearchOption.AllDirectories).Length >= 2,
                "normal application backup includes both referenced PNG blobs");

            string exported = Path.Combine(a.Root, "evidence-original.png");
            validation.ExportEvidence(a, receipt.Original, exported, Token);
            Check(File.ReadAllBytes(exported).SequenceEqual(File.ReadAllBytes(originalPath)), "project export retains original PNG bytes");
            Expect<IOException>(() => validation.ExportEvidence(a, receipt.Original, exported, Token), "export refuses to overwrite");
            File.WriteAllBytes(originalPath, new byte[] { 17, 1, 41 });
            Check(validation.VerifyEvidence(a, receipt.Original, Token) == "corrupt", "changed archive bytes are detected");
            validation.RestoreEvidence(a, receipt.Original.Id, exported, Token);
            Check(validation.VerifyEvidence(a, receipt.Original, Token) == "verified", "matching project export restores original bytes");
            File.Delete(originalPath);
            Check(validation.VerifyEvidence(a, receipt.Original, Token) == "missing", "missing screenshot bytes are reported explicitly");
            validation.RestoreEvidence(a, receipt.Original.Id, exported, Token);
            Check(validation.VerifyEvidence(a, receipt.Original, Token) == "verified", "matching export restores a missing screenshot");

            var fixtureData = Path.Combine(root, "blocked-write");
            var blocked = ProjectDirectory(fixtureData, a.Id);
            Directory.CreateDirectory(Path.Combine(blocked, "records.json"));
            var blockedService = new ScreenEvidenceService(fixtureData);
            bool writeFailed = false;
            try { blockedService.Archive(a, region, edits, "", "", "", Token); }
            catch (IOException) { writeFailed = true; }
            catch (UnauthorizedAccessException) { writeFailed = true; }
            Check(writeFailed, "ledger write failure is surfaced");
            Check(!Directory.GetFiles(blocked, "*.bin", SearchOption.AllDirectories).Any(), "failed save removes both newly staged blobs");

            incidentA.ProjectId = b.Id;
            local.SaveIncident(incidentA, 1);
            Expect<UnauthorizedAccessException>(() => service.ReadIncidentEvidence(a, incidentA.Id, Token),
                "moved incident is excluded from the original project's incident projection");
            Check(!service.ReadIncidentEvidence(b, incidentA.Id, Token).All<Evidence>().Any() &&
                validation.VerifyEvidence(a, receipt.Original, Token) == "verified", "moving an event leaves evidence intact in the owning project");
        }
    }

    private static TestExecution MakeExecution(ValidationService validation, ProjectContext project)
    {
        var test = (TestCase)validation.Save(project, new TestCase { Number = "FAT-CAPTURE", Stage = "FAT", Title = "Synthetic screenshot check" }, 0, Token);
        return validation.RecordExecution(project, new TestExecution { TestCaseId = test.Id, Status = "running" }, 0, Token);
    }

    private static string ProjectDirectory(string data, string projectId)
    { return Path.Combine(data, "validation", PlcEngineering.Hash(projectId).Substring(0, 32)); }

    private static ScreenEvidenceMark Mark(ScreenEvidenceMarkKind kind, int x1, int y1, int x2, int y2, string text = "")
    { return new ScreenEvidenceMark(kind, new Point(x1, y1), new Point(x2, y2), text); }

    private static Color Sample(ScreenEvidenceFrame frame, Point location)
    {
        using (var value = ScreenEvidenceService.Render(frame, null, Token))
            return value.GetPixel(location.X - frame.Bounds.X, location.Y - frame.Bounds.Y);
    }

    private static bool Changed(Bitmap image, Rectangle area)
    {
        for (int y = area.Top; y < area.Bottom; y++)
            for (int x = area.Left; x < area.Right; x++)
                if (image.GetPixel(x, y).ToArgb() != FixtureColor.ToArgb()) return true;
        return false;
    }

    private static void Expect<T>(Action step, string label) where T : Exception
    {
        try { step(); }
        catch (T) { Check(true, label); return; }
        Check(false, label);
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
        passed++;
        Console.WriteLine("PASS " + label);
    }
}
