using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Engineering;
using DeskBox.Native;

namespace DeskBox.UI
{
    internal sealed class ScreenEvidenceForm : Form
    {
        private static int open;
        private readonly ProjectContext project;
        private readonly Func<ProjectContext> activeProject;
        private readonly ScreenEvidenceService service;
        private readonly string initialExecution, initialIncident;
        private ScreenEvidenceFrame frame;
        private Bitmap preview;
        private readonly List<ScreenEvidenceMark> marks = new List<ScreenEvidenceMark>();
        private readonly System.Windows.Forms.Timer contextWatch = new System.Windows.Forms.Timer { Interval = 300 };
        private CancellationTokenSource work;
        private bool closeRequested, targetsReady, archived, selecting, selected;

        private readonly Label scope = new Label { AutoSize = true };
        private readonly Label status = new Label { Name = "screen-evidence-status", AutoSize = true, MinimumSize = new Size(0, 26) };
        private readonly PictureBox canvas = new PictureBox { Dock = DockStyle.Fill, BackColor = SystemColors.ControlDarkDark,
            Name = "screen-evidence-preview", AccessibleName = "截图预览，可拖选区域，也可用坐标栏选择" };
        private readonly ComboBox kind = Picker("screen-mark-kind", "标注类型", 108);
        private readonly ComboBox execution = Picker("screen-evidence-execution", "关联测试执行", 250);
        private readonly ComboBox incident = Picker("screen-evidence-incident", "关联现场事件", 250);
        private readonly NumericUpDown x1 = Coordinate("screen-x1", "起点 X");
        private readonly NumericUpDown y1 = Coordinate("screen-y1", "起点 Y");
        private readonly NumericUpDown x2 = Coordinate("screen-x2", "终点 X");
        private readonly NumericUpDown y2 = Coordinate("screen-y2", "终点 Y");
        private readonly TextBox markText = new TextBox { Name = "screen-mark-text", Width = 150, MaxLength = 120, AccessibleName = "标注文字" };
        private readonly TextBox description = new TextBox { Width = 250, MaxLength = 1500, AccessibleName = "证据归档说明" };
        private readonly Button crop = Button("取所选区域", "screen-evidence-crop");
        private readonly Button add = Button("添加标注", "screen-evidence-add");
        private readonly Button undo = Button("撤销标注", "screen-evidence-undo");
        private readonly Button copy = Button("复制预览", "screen-evidence-copy");
        private readonly Button reload = Button("刷新关联", "screen-evidence-reload");
        private readonly Button save = Button("归档证据", "screen-evidence-save");
        private readonly Button stop = Button("取消当前操作", "screen-evidence-stop");

        internal static async Task<bool> Open(IWin32Window owner, Func<ProjectContext> currentProject, ScreenEvidenceMode mode,
            string executionId = "", string incidentId = "")
        {
            var project = currentProject();
            if (Interlocked.CompareExchange(ref open, 1, 0) != 0) return false;
            try
            {
                if (project == null) throw new UnauthorizedAccessException("请先在 DeskBox 选择截图所属的工程项目。");
                var window = mode == ScreenEvidenceMode.Window ? Win32.GetForegroundWindow() : IntPtr.Zero;
                var point = mode == ScreenEvidenceMode.Display ? EngineeringScreenCapture.CursorPixel() : Point.Empty;
                var service = new ScreenEvidenceService();
                ScreenEvidenceFrame captured = null;
                Bitmap thumbnail = null;
                try
                {
                    await Task.Run(() =>
                    {
                        captured = service.Capture(project, mode, window, point, CancellationToken.None);
                        thumbnail = ScreenEvidenceService.Preview(captured);
                    });
                    if (!project.SameScope(currentProject())) return false;
                    var control = owner as Control;
                    if (control != null && control.IsDisposed) return false;
                    using (var form = new ScreenEvidenceForm(project, currentProject, service, captured, thumbnail, executionId, incidentId))
                    {
                        captured = null;
                        thumbnail = null;
                        form.ShowDialog(owner);
                        return form.archived;
                    }
                }
                finally
                {
                    if (thumbnail != null) thumbnail.Dispose();
                    if (captured != null) captured.Dispose();
                }
            }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, "工程截图", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            finally { Interlocked.Exchange(ref open, 0); }
        }

        private ScreenEvidenceForm(ProjectContext project, Func<ProjectContext> activeProject, ScreenEvidenceService service,
            ScreenEvidenceFrame frame, Bitmap preview, string executionId, string incidentId)
        {
            this.project = project;
            this.activeProject = activeProject;
            this.service = service;
            this.frame = frame;
            this.preview = preview;
            initialExecution = executionId;
            initialIncident = incidentId;
            Name = "screen-evidence";
            Text = "工程截图 · " + project.Name;
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(620, 445);
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(940, screen.Width - 36), Math.Min(635, screen.Height - 95));
            CancelButton = Button("关闭", "screen-evidence-close");
            var close = (Button)CancelButton;
            close.Click += delegate { Close(); };

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(10) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(scope, 0, 0);
            layout.Controls.Add(Bar(LabelFor("起点 X / Y"), x1, y1, LabelFor("终点 X / Y"), x2, y2, crop,
                LabelFor("标注类型"), kind, markText, add, undo), 0, 1);
            layout.Controls.Add(canvas, 0, 2);
            layout.Controls.Add(Bar(Group(LabelFor("测试执行"), execution), Group(LabelFor("现场事件"), incident), reload,
                Group(LabelFor("归档说明"), description)), 0, 3);
            layout.Controls.Add(Bar(copy, save, stop, close), 0, 4);
            status.AccessibleRole = AccessibleRole.StatusBar;
            layout.Controls.Add(status, 0, 5);
            Controls.Add(layout);
            layout.SizeChanged += delegate { status.MaximumSize = scope.MaximumSize = new Size(Math.Max(260, layout.ClientSize.Width - 28), 0); };

            kind.Items.AddRange(new object[] { "矩形", "箭头", "步骤编号", "文字", "遮挡" });
            kind.SelectedIndex = 0;
            kind.SelectedIndexChanged += delegate { UpdateButtons(); };
            execution.SelectedIndexChanged += delegate { UpdateButtons(); };
            incident.SelectedIndexChanged += delegate { UpdateButtons(); };
            foreach (var point in new[] { x1, y1, x2, y2 }) point.ValueChanged += delegate { selected = true; canvas.Invalidate(); };
            ResetCoordinates();

            canvas.Paint += PaintPreview;
            canvas.Resize += delegate { canvas.Invalidate(); };
            canvas.MouseDown += delegate(object sender, MouseEventArgs args)
            {
                if (args.Button != MouseButtons.Left || !ImageArea().Contains(args.Location)) return;
                selecting = canvas.Capture = true;
                SetCoordinates(args.Location, x1, y1);
                SetCoordinates(args.Location, x2, y2);
            };
            canvas.MouseMove += delegate(object sender, MouseEventArgs args)
            {
                if (selecting) SetCoordinates(args.Location, x2, y2);
            };
            canvas.MouseUp += delegate(object sender, MouseEventArgs args)
            {
                if (!selecting) return;
                SetCoordinates(args.Location, x2, y2);
                selecting = canvas.Capture = false;
            };
            canvas.MouseCaptureChanged += delegate { if (!canvas.Capture) selecting = false; };
            crop.Click += delegate { CropSelection(); };
            add.Click += delegate { AddMark(); };
            undo.Click += delegate { if (marks.Count != 0) marks.RemoveAt(marks.Count - 1); canvas.Invalidate(); UpdateButtons(); };
            reload.Click += delegate { LoadTargets(); };
            copy.Click += delegate { CopyPreview(); };
            save.Click += delegate { Archive(); };
            stop.Click += delegate { RequestCancellation(); };
            contextWatch.Tick += delegate { if (!project.SameScope(activeProject())) Close(); };
            Shown += delegate { contextWatch.Start(); LoadTargets(); };
            FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (work == null) return;
                args.Cancel = true;
                closeRequested = true;
                RequestCancellation();
            };
            UpdateButtons();
        }

        private void LoadTargets()
        {
            string testId = Chosen(execution, initialExecution);
            string eventId = Chosen(incident, initialIncident);
            targetsReady = false;
            Run("读取当前项目的关联记录…", token => service.Targets(project, token), data =>
            {
                bool available = Fill(execution, data.Executions, testId) & Fill(incident, data.Incidents, eventId);
                targetsReady = !data.Recovered;
                status.Text = data.Recovered ? "验证台账处于备份只读状态。请在验证工作台恢复后刷新。" :
                    !available ? "所选关联已不可用。请检查提示并明确选择关联项。" :
                    data.IncidentError.Length > 0 ? "现场事件读取失败 · " + data.IncidentError :
                    "可拖选区域或输入像素坐标。添加标注后，归档会保留原图和独立副本。";
            });
        }

        private static bool Fill(ComboBox box, IEnumerable<ScreenEvidenceTarget> records, string initial)
        {
            box.Items.Clear();
            box.Items.Add(new ScreenEvidenceTarget { Label = "不关联" });
            box.Items.AddRange(records.Cast<object>().ToArray());
            int index = box.Items.Cast<ScreenEvidenceTarget>().ToList().FindIndex(item => item.Id == initial);
            box.SelectedIndex = index;
            return index >= 0;
        }

        private static string Chosen(ComboBox box, string fallback = "")
        {
            var target = box.SelectedItem as ScreenEvidenceTarget;
            return target == null ? fallback : target.Id;
        }

        private void AddMark()
        {
            var start = PointAt(x1, y1);
            var end = PointAt(x2, y2);
            var mode = (ScreenEvidenceMarkKind)kind.SelectedIndex;
            string label = mode == ScreenEvidenceMarkKind.Text ? markText.Text.Trim() :
                mode == ScreenEvidenceMarkKind.Number ? (marks.Count(item => item.Kind == mode) + 1).ToString() : "";
            if (mode == ScreenEvidenceMarkKind.Text && (label.Length == 0 || label.Any(char.IsControl)))
            {
                status.Text = "请输入一行标注文字。";
                markText.Focus();
                return;
            }
            if (mode == ScreenEvidenceMarkKind.Arrow && start == end)
            {
                status.Text = "箭头需要两个不同的像素坐标。";
                return;
            }
            marks.Add(new ScreenEvidenceMark(mode, start, end, label));
            selected = false;
            canvas.Invalidate();
            status.Text = "已添加标注 · " + marks.Count + " 项";
            UpdateButtons();
        }

        private void CropSelection()
        {
            var region = ScreenEvidenceService.Selection(PointAt(x1, y1), PointAt(x2, y2));
            Run("读取所选截图区域…", token =>
            {
                var clipped = ScreenEvidenceService.Crop(frame, region, token);
                try { return Tuple.Create(clipped, ScreenEvidenceService.Preview(clipped)); }
                catch { clipped.Dispose(); throw; }
            }, value =>
            {
                frame.Dispose();
                preview.Dispose();
                frame = value.Item1;
                preview = value.Item2;
                ResetCoordinates();
                status.Text = "所选区域已成为本次截图原图。";
            }, value => { value.Item1.Dispose(); value.Item2.Dispose(); });
        }

        private void CopyPreview()
        {
            var edits = marks.ToArray();
            Run("准备剪贴板图像…", token => ScreenEvidenceService.Render(frame, edits, token), value =>
            {
                using (value)
                {
                    work.Token.ThrowIfCancellationRequested();
                    Clipboard.SetImage(value);
                }
                status.Text = edits.Length == 0 ? "截图原图已复制。" : "标注副本已复制。";
            }, value => value.Dispose());
        }

        private void Archive()
        {
            if (!targetsReady || execution.SelectedIndex < 0 || incident.SelectedIndex < 0)
            {
                status.Text = "请选择关联项或明确选择“不关联”，再归档。";
                return;
            }
            var edits = marks.ToArray();
            var executionId = Chosen(execution);
            var incidentId = Chosen(incident);
            var note = description.Text;
            Run("正在归档并校验 PNG…", token => service.Archive(project, frame, edits, executionId, incidentId, note, token), receipt =>
            {
                archived = true;
                status.Text = "归档完成 · 原图 " + receipt.Original.Id +
                    (receipt.Derivative == null ? "" : " · 标注副本 " + receipt.Derivative.Id);
            });
        }

        private async void Run<T>(string activity, Func<CancellationToken, T> action, Action<T> display, Action<T> discard = null)
        {
            if (work != null || !project.SameScope(activeProject())) return;
            var cancellation = new CancellationTokenSource();
            work = cancellation;
            status.Text = activity;
            UpdateButtons();
            try
            {
                var result = await Task.Run(() => action(cancellation.Token), cancellation.Token);
                if (project.SameScope(activeProject())) display(result);
                else if (discard != null) discard(result);
            }
            catch (OperationCanceledException) { status.Text = "操作已取消。"; }
            catch (Exception error) { status.Text = "操作失败 · " + error.Message; }
            finally
            {
                work = null;
                cancellation.Dispose();
                UpdateButtons();
                if (closeRequested) Close();
            }
        }

        private void RequestCancellation()
        {
            if (work == null) return;
            work.Cancel();
            stop.Enabled = false;
            status.Text = "正在取消当前操作…";
        }

        private void UpdateButtons()
        {
            bool idle = work == null;
            bool editing = idle && !archived;
            canvas.Enabled = editing;
            crop.Enabled = editing && marks.Count == 0;
            kind.Enabled = x1.Enabled = y1.Enabled = x2.Enabled = y2.Enabled = editing;
            markText.Enabled = editing && kind.SelectedIndex == (int)ScreenEvidenceMarkKind.Text;
            add.Enabled = editing && marks.Count < ScreenEvidenceService.MaxMarks;
            undo.Enabled = editing && marks.Count > 0;
            save.Text = marks.Count == 0 ? "归档原图" : "归档原图与副本";
            save.Enabled = editing && targetsReady && execution.SelectedIndex >= 0 && incident.SelectedIndex >= 0;
            reload.Enabled = execution.Enabled = incident.Enabled = description.Enabled = editing;
            copy.Enabled = idle;
            stop.Enabled = !idle;
        }

        private void ResetCoordinates()
        {
            x1.Maximum = x2.Maximum = frame.Bounds.Width - 1;
            y1.Maximum = y2.Maximum = frame.Bounds.Height - 1;
            x1.Value = y1.Value = 0;
            x2.Value = x2.Maximum;
            y2.Value = y2.Maximum;
            selected = false;
            var mode = frame.Mode == ScreenEvidenceMode.Window ? "前台窗口可见范围" :
                frame.Mode == ScreenEvidenceMode.Region ? "选定区域" : frame.Mode == ScreenEvidenceMode.Display ? "当前屏幕" : "所有屏幕";
            scope.Text = project.Name + " · " + mode + " · " + frame.Bounds.Width + " × " + frame.Bounds.Height + " px";
            canvas.Invalidate();
        }

        private Rectangle ImageArea()
        {
            var size = canvas.ClientSize;
            double scale = Math.Min(size.Width / (double)frame.Bounds.Width, size.Height / (double)frame.Bounds.Height);
            var width = (int)(frame.Bounds.Width * scale);
            var height = (int)(frame.Bounds.Height * scale);
            return new Rectangle((size.Width - width) / 2, (size.Height - height) / 2, width, height);
        }

        private void SetCoordinates(Point point, NumericUpDown x, NumericUpDown y)
        {
            var area = ImageArea();
            if (area.Width <= 0 || area.Height <= 0) return;
            x.Value = Math.Max(0, Math.Min(x.Maximum, (int)((point.X - area.X) * frame.Bounds.Width / (double)area.Width)));
            y.Value = Math.Max(0, Math.Min(y.Maximum, (int)((point.Y - area.Y) * frame.Bounds.Height / (double)area.Height)));
        }

        private static Point PointAt(NumericUpDown x, NumericUpDown y) { return new Point((int)x.Value, (int)y.Value); }

        private void PaintPreview(object sender, PaintEventArgs args)
        {
            var graphics = args.Graphics;
            var area = ImageArea();
            if (area.Width <= 0 || area.Height <= 0) return;
            graphics.DrawImage(preview, area);
            var state = graphics.Save();
            try
            {
                graphics.SetClip(area);
                graphics.TranslateTransform(area.X, area.Y);
                graphics.ScaleTransform(area.Width / (float)frame.Bounds.Width, area.Height / (float)frame.Bounds.Height);
                if (marks.Count > 0) ScreenEvidenceService.DrawMarks(graphics, frame.Bounds.Size, marks);
                if (selected)
                {
                    var rect = ScreenEvidenceService.Selection(PointAt(x1, y1), PointAt(x2, y2));
                    using (var pen = new Pen(Color.DeepSkyBlue, Math.Max(2, frame.Bounds.Width / 600F)) { DashStyle = DashStyle.Dash })
                        graphics.DrawRectangle(pen, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
                }
            }
            finally { graphics.Restore(state); }
        }

        private static FlowLayoutPanel Bar(params Control[] controls)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
            bar.Controls.AddRange(controls);
            return bar;
        }

        private static Label LabelFor(string label)
        { return new Label { Text = label, AutoSize = true, Margin = new Padding(4, 8, 1, 0) }; }

        private static FlowLayoutPanel Group(params Control[] controls)
        {
            var group = Bar(controls);
            group.Dock = DockStyle.None;
            group.WrapContents = false;
            group.Margin = Padding.Empty;
            return group;
        }

        private static Button Button(string text, string name)
        { return new Button { Text = text, Name = name, AutoSize = true, MinimumSize = new Size(82, 29) }; }

        private static ComboBox Picker(string name, string label, int width)
        { return new ComboBox { Name = name, AccessibleName = label, DropDownStyle = ComboBoxStyle.DropDownList, Width = width,
            DropDownWidth = width >= 250 ? 435 : width }; }

        private static NumericUpDown Coordinate(string name, string label)
        { return new NumericUpDown { Name = name, AccessibleName = label, Width = 58 }; }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                contextWatch.Dispose();
                if (preview != null) preview.Dispose();
                if (frame != null) frame.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
