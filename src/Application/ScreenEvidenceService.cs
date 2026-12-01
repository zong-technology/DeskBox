using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Integration;
using DeskBox.Native;

namespace DeskBox.AppServices
{
    public enum ScreenEvidenceMode { Window, Display, Desktop, Region }
    public enum ScreenEvidenceMarkKind { Rectangle, Arrow, Number, Text, Redact }

    public sealed class ScreenEvidenceMark
    {
        public ScreenEvidenceMark(ScreenEvidenceMarkKind kind, Point start, Point end, string label = "")
        {
            Kind = kind;
            Start = start;
            End = end;
            Label = (label ?? "").Trim();
        }

        public ScreenEvidenceMarkKind Kind { get; private set; }
        public Point Start { get; private set; }
        public Point End { get; private set; }
        public string Label { get; private set; }
        internal Rectangle Bounds { get { return ScreenEvidenceService.Selection(Start, End); } }
    }

    public sealed class ScreenEvidenceFrame : IDisposable
    {
        internal readonly ProjectContext Project;
        internal readonly Bitmap Pixels;

        internal ScreenEvidenceFrame(ProjectContext project, Bitmap pixels, Rectangle bounds, ScreenEvidenceMode mode, DateTimeOffset capturedAt)
        {
            Project = project;
            Pixels = pixels;
            Bounds = bounds;
            Mode = mode;
            CapturedAt = capturedAt;
        }

        public string ProjectId { get { return Project.Id; } }
        public Rectangle Bounds { get; private set; }
        public ScreenEvidenceMode Mode { get; private set; }
        public DateTimeOffset CapturedAt { get; private set; }
        public void Dispose() { Pixels.Dispose(); }
    }

    public sealed class ScreenEvidenceTarget
    {
        public string Id = "", Label = "";
        public override string ToString() { return Label; }
    }

    public sealed class ScreenEvidenceTargets
    {
        public bool Recovered;
        public string IncidentError = "";
        public List<ScreenEvidenceTarget> Executions = new List<ScreenEvidenceTarget>();
        public List<ScreenEvidenceTarget> Incidents = new List<ScreenEvidenceTarget>();
    }

    public sealed class ScreenEvidenceReceipt
    {
        public Evidence Original { get; internal set; }
        public Evidence Derivative { get; internal set; }
    }

    /// <summary>Captures a user-selected Windows surface and works on independent copies for every edit and export.</summary>
    public sealed class ScreenEvidenceService
    {
        public const int MaxMarks = 100;
        private readonly string dataDirectory;
        private readonly ValidationService validation;

        public ScreenEvidenceService() : this(AppPaths.DataDir) { }

        public ScreenEvidenceService(string dataDirectory)
        {
            this.dataDirectory = Path.GetFullPath(dataDirectory);
            validation = new ValidationService(this.dataDirectory);
        }

        public ScreenEvidenceFrame Capture(ProjectContext project, ScreenEvidenceMode mode, IntPtr window, Point screenPoint, CancellationToken token)
        {
            if (project == null) throw new UnauthorizedAccessException("请先选择截图所属的工程项目。");
            Rectangle bounds;
            var pixels = EngineeringScreenCapture.Read(mode, window, screenPoint, token, out bounds);
            return new ScreenEvidenceFrame(project, pixels, bounds, mode, DateTimeOffset.UtcNow);
        }

        public static ScreenEvidenceFrame Crop(ScreenEvidenceFrame source, Rectangle region, CancellationToken token)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (region.Width < 2 || region.Height < 2 || region.X < 0 || region.Y < 0 ||
                region.X > source.Bounds.Width - region.Width || region.Y > source.Bounds.Height - region.Height)
                throw new ArgumentException("所选区域应完全位于截图内，且宽高至少为 2 个像素。");
            token.ThrowIfCancellationRequested();
            var bounds = region;
            bounds.Offset(source.Bounds.Location);
            return new ScreenEvidenceFrame(source.Project, source.Pixels.Clone(region, PixelFormat.Format24bppRgb),
                bounds, ScreenEvidenceMode.Region, source.CapturedAt);
        }

        internal static Rectangle Selection(Point a, Point b)
        {
            return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);
        }

        public static Bitmap Preview(ScreenEvidenceFrame source)
        {
            if (source == null) throw new ArgumentNullException("source");
            var size = source.Bounds.Size;
            double scale = Math.Min(1, Math.Min(1600.0 / size.Width, 1200.0 / size.Height));
            return new Bitmap(source.Pixels, Math.Max(1, (int)(size.Width * scale)), Math.Max(1, (int)(size.Height * scale)));
        }

        public static Bitmap Render(ScreenEvidenceFrame source, IEnumerable<ScreenEvidenceMark> marks, CancellationToken token)
        {
            if (source == null) throw new ArgumentNullException("source");
            var extent = new Rectangle(Point.Empty, source.Bounds.Size);
            var edits = (marks ?? Enumerable.Empty<ScreenEvidenceMark>()).Take(MaxMarks + 1).ToArray();
            if (edits.Length > MaxMarks) throw new ArgumentException("单张截图最多可添加 100 项标注。");
            foreach (var mark in edits)
                if (mark == null || !extent.Contains(mark.Start) || !extent.Contains(mark.End) ||
                    !Enum.IsDefined(typeof(ScreenEvidenceMarkKind), mark.Kind) || mark.Label.Length > 120 ||
                    mark.Label.Any(char.IsControl) ||
                    ((mark.Kind == ScreenEvidenceMarkKind.Text || mark.Kind == ScreenEvidenceMarkKind.Number) && mark.Label.Length == 0))
                    throw new ArgumentException("标注坐标、类型或文字无效。");

            token.ThrowIfCancellationRequested();
            var copy = source.Pixels.Clone(extent, PixelFormat.Format24bppRgb);
            try
            {
                if (edits.Length > 0)
                    using (var graphics = Graphics.FromImage(copy)) DrawMarks(graphics, extent.Size, edits);
                token.ThrowIfCancellationRequested();
                return copy;
            }
            catch { copy.Dispose(); throw; }
        }

        internal static void DrawMarks(Graphics graphics, Size imageSize, IEnumerable<ScreenEvidenceMark> marks)
        {
            float width = Math.Max(2, Math.Min(12, imageSize.Width / 400F));
            var state = graphics.Save();
            try
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Color.OrangeRed, width))
                using (var arrow = new AdjustableArrowCap(4, 5))
                using (var font = new Font(SystemFonts.MessageBoxFont.FontFamily, width * 6, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    foreach (var mark in marks.Where(mark => mark.Kind != ScreenEvidenceMarkKind.Redact))
                    {
                        switch (mark.Kind)
                        {
                            case ScreenEvidenceMarkKind.Rectangle:
                                var box = mark.Bounds;
                                graphics.DrawRectangle(pen, box.X, box.Y, box.Width - 1, box.Height - 1);
                                break;
                            case ScreenEvidenceMarkKind.Arrow:
                                pen.CustomEndCap = arrow;
                                graphics.DrawLine(pen, mark.Start, mark.End);
                                pen.EndCap = LineCap.Flat;
                                break;
                            case ScreenEvidenceMarkKind.Number:
                            case ScreenEvidenceMarkKind.Text:
                                SizeF text = graphics.MeasureString(mark.Label, font);
                                graphics.FillRectangle(Brushes.Black, mark.Start.X, mark.Start.Y, text.Width, text.Height);
                                graphics.DrawString(mark.Label, font, Brushes.White, mark.Start);
                                break;
                        }
                    }
                }
                // Apply opaque redactions last so other marks and source pixels cannot show through.
                graphics.SmoothingMode = SmoothingMode.None;
                foreach (var mark in marks.Where(mark => mark.Kind == ScreenEvidenceMarkKind.Redact))
                    graphics.FillRectangle(Brushes.Black, mark.Bounds);
            }
            finally { graphics.Restore(state); }
        }

        public ScreenEvidenceTargets Targets(ProjectContext project, CancellationToken token)
        {
            var snapshot = validation.Read(project, token);
            var cases = snapshot.All<TestCase>().ToDictionary(record => record.Id);
            var result = new ScreenEvidenceTargets { Recovered = snapshot.Recovered };
            foreach (var execution in snapshot.All<TestExecution>().OrderByDescending(record => record.PerformedAt))
            {
                token.ThrowIfCancellationRequested();
                TestCase test;
                if (execution.Status == "withdrawn" || !cases.TryGetValue(execution.TestCaseId, out test)) continue;
                result.Executions.Add(new ScreenEvidenceTarget { Id = execution.Id,
                    Label = ((test.Number + " " + test.Title).Trim()) + " · " +
                        DateTimeOffset.FromUnixTimeMilliseconds(execution.PerformedAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                        + " · " + execution.Id.Substring(0, 8) });
            }
            try
            {
                foreach (var row in LocalIncidentRecords.Read(dataDirectory, project.Id, token).OrderByDescending(item => item.Key.UpdatedAt))
                {
                    var label = (row.Key.Description ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
                    if (label.Length > 86) label = label.Substring(0, 86) + "…";
                    result.Incidents.Add(new ScreenEvidenceTarget { Id = row.Key.Id, Label = label + " · " + row.Key.Id });
                }
            }
            catch (IOException error) { result.IncidentError = error.Message; }
            catch (UnauthorizedAccessException error) { result.IncidentError = error.Message; }
            catch (InvalidDataException error) { result.IncidentError = error.Message; }
            return result;
        }

        public ScreenEvidenceReceipt Archive(ProjectContext project, ScreenEvidenceFrame source, IEnumerable<ScreenEvidenceMark> marks,
            string executionId, string incidentId, string description, CancellationToken token)
        {
            if (source == null || project == null || !source.Project.SameScope(project))
                throw new UnauthorizedAccessException("截图所属工程已变化，请重新截图。");
            var edits = (marks ?? Enumerable.Empty<ScreenEvidenceMark>()).Take(MaxMarks + 1).ToArray();
            token.ThrowIfCancellationRequested();
            using (var original = Encode(source.Pixels))
            using (var edited = edits.Length == 0 ? null : EncodeEdited(source, edits, token))
            {
                return validation.SaveScreenshot(project, source, original, edited, executionId, incidentId, description,
                    () => RequireIncident(project, incidentId, token), token);
            }
        }

        private static MemoryStream EncodeEdited(ScreenEvidenceFrame source, ScreenEvidenceMark[] marks, CancellationToken token)
        {
            using (var image = Render(source, marks, token)) return Encode(image);
        }

        public ValidationSnapshot ReadIncidentEvidence(ProjectContext project, string incidentId, CancellationToken token)
        {
            if (project == null || string.IsNullOrWhiteSpace(incidentId))
                throw new UnauthorizedAccessException("请选择当前项目的现场事件。");
            var snapshot = validation.Read(project, token);
            RequireIncident(project, incidentId, token);
            var ids = new HashSet<string>(snapshot.All<TraceLink>().Where(link =>
                link.Kind == "incident" && link.TargetProjectId == project.Id && link.ToId == incidentId && link.Status == "active")
                .Select(link => link.FromId));
            snapshot.Records = snapshot.All<Evidence>().Where(item => ids.Contains(item.Id)).Cast<ValidationRecord>().ToList();
            snapshot.History.Clear();
            return snapshot;
        }

        private long RequireIncident(ProjectContext project, string incidentId, CancellationToken token)
        {
            if (string.IsNullOrEmpty(incidentId)) return 0;
            var version = LocalIncidentRecords.Read(dataDirectory, project.Id, token)
                .Where(row => row.Key.Id == incidentId).Select(row => row.Value).SingleOrDefault();
            if (version == 0) throw new UnauthorizedAccessException("现场事件已撤回、移出当前工程或不存在，请重新选择。");
            return version;
        }

        private static MemoryStream Encode(Bitmap image)
        {
            var stream = new MemoryStream();
            try
            {
                image.Save(stream, ImageFormat.Png);
                stream.Position = 0;
                return stream;
            }
            catch { stream.Dispose(); throw; }
        }
    }
}
