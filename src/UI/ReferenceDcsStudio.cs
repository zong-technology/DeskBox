using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.Fs;

namespace DeskBox.UI
{
    public partial class ReferenceWorkspace
    {
        private Control BuildDcsStudio()
        {
            var page = Page("DCS Studio", "DeltaV 项目导出资料 · 本地只读预览");
            var files = DcsFileList();
            var preview = new RichTextBox { Name = "dcs-export-preview", Dock = DockStyle.Fill, ReadOnly = true,
                AccessibleName = "导出文件原文", DetectUrls = false, WordWrap = true, ScrollBars = RichTextBoxScrollBars.Vertical,
                BorderStyle = BorderStyle.None, BackColor = _p.CardBg, ForeColor = _p.Text, Font = FontOf(10) };
            Label listHint, previewHint;
            var sources = OperationsPanel("项目导出文件", "", files, out listHint);
            var sourceText = OperationsPanel("原文预览", "", preview, out previewHint);
            previewHint.Name = "dcs-preview-source";
            UiKit.FitWrappedLabel(listHint);
            UiKit.FitWrappedLabel(previewHint);
            var columns = new TableLayoutPanel { Name = "dcs-panes", Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            columns.Controls.Add(sources, 0, 0);
            columns.Controls.Add(sourceText, 1, 0);

            var encodings = EngineeringDocuments.TextEncodings.ToArray();
            var encoding = new DarkSelect(encodings) { Name = "dcs-text-encoding", AccessibleName = "原文编码",
                Palette = _p, Font = UiKit.CachedFont("Microsoft YaHei UI", DesignTokens.Caption, FontStyle.Regular),
                Height = WorkbenchPixels(34), Margin = Padding.Empty };
            encoding.Width = encodings.Max(value => TextRenderer.MeasureText(value, encoding.Font).Width) + WorkbenchPixels(38);
            var encodingLabel = TextLabel("编码");
            encodingLabel.TextAlign = ContentAlignment.MiddleLeft;
            encodingLabel.Size = new Size(TextRenderer.MeasureText(encodingLabel.Text, encodingLabel.Font).Width + WorkbenchPixels(4), encoding.Height);
            encodingLabel.Margin = Padding.Empty;
            var encodingGroup = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
            encodingGroup.Controls.AddRange(new Control[] { encodingLabel, encoding });

            var toolbar = Toolbar();
            toolbar.Name = "dcs-actions";
            toolbar.AutoScroll = false;
            toolbar.WrapContents = true;
            toolbar.AutoSize = true;
            toolbar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Func<string> selectedFile = () => files.CurrentRow == null ? null : files.CurrentRow.Tag as string;
            string displayedPath = null;
            bool readingPane = false;
            Action arrange = null;
            var back = Button("返回文件列表", delegate { readingPane = false; arrange(); files.Focus(); });
            back.Name = "dcs-return-files";
            var analyze = Button("解析与比较…", delegate
            {
                string chosen = selectedFile();
                if (!string.Equals(Path.GetExtension(chosen), ".fhx", StringComparison.OrdinalIgnoreCase)) chosen = null;
                string applied = EngineeringDataForm.Open(FindForm(), () => _projects.Context, chosen, "DCS Studio", encoding.SelectedText);
                if (chosen != null && chosen == selectedFile() && (displayedPath == null || chosen == displayedPath))
                    encoding.SelectedIndex = Array.IndexOf(encodings, applied);
            }, true, 139);
            analyze.Name = "dcs-structured-analysis";
            var historian = Button("PI/UFL 分析…", delegate
            {
                var file = selectedFile();
                if (file != null && !new[] { ".csv", ".tsv", ".dat", ".ufl", ".ini" }.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                    file = null;
                EngineeringDataForm.Open(FindForm(), () => _projects.Context, file, "PI/UFL");
            }, false, 135);
            historian.Name = "dcs-historian-open";
            toolbar.Controls.AddRange(new Control[] { Button("设置资料目录", () => Navigate("project-context"), true),
                Button("启动 DeltaV", () => LaunchEngineeringTool("DeltaV")), Button("刷新索引", () => FileIndex.Instance.Rebuild()),
                analyze, historian, encodingGroup, back });
            foreach (Control action in toolbar.Controls) action.Margin = new Padding(0, 0, WorkbenchPixels(6), WorkbenchPixels(4));
            arrange = delegate
            {
                bool compact = columns.ClientSize.Width < WorkbenchPixels(840);
                int left = compact ? (readingPane ? 0 : 100) : 40;
                back.Visible = compact && readingPane;
                sources.Visible = left > 0;
                sourceText.Visible = left < 100;
                if ((int)columns.ColumnStyles[0].Width == left) return;
                columns.SuspendLayout();
                columns.ColumnStyles[0].Width = left;
                columns.ColumnStyles[1].Width = 100 - left;
                columns.ResumeLayout(true);
            };
            columns.SizeChanged += delegate { arrange(); };
            AddMain(page, columns, toolbar);
            arrange();

            CancellationTokenSource reading = null;
            page.Disposed += delegate { if (reading != null) reading.Cancel(); };
            Action<string> open = async path =>
            {
                var scope = _projects.Context;
                if (scope == null || !scope.CanAccessPath(path)) return;
                if (reading != null) reading.Cancel();
                var operation = new CancellationTokenSource();
                reading = operation;
                var token = operation.Token;
                string charset = encoding.SelectedText;
                displayedPath = path;
                readingPane = true;
                arrange();
                if (!sources.Visible && !encoding.Focused) preview.Focus();
                string name = Path.GetFileName(path);
                previewHint.Text = name;
                preview.Text = "正在读取原文…";
                string caption, body;
                try
                {
                    var result = await Task.Run(() => EngineeringDocuments.PreviewText(scope, path, charset, token), token);
                    caption = name + "\n" + result.Encoding + " · " + (result.LastLine == 0 ? "空文件" :
                        "原文第 1–" + result.LastLine + " 行") + (result.Truncated ? " · 仅预览开头 64 Ki 字符" : "");
                    body = result.Text;
                }
                catch (OperationCanceledException) { return; }
                catch (Exception error) { caption = name; body = "读取失败 · " + error.Message; }
                finally
                {
                    if (reading == operation) reading = null;
                    operation.Dispose();
                }
                if (token.IsCancellationRequested || page.IsDisposed || !scope.SameScope(_projects.Context)) return;
                previewHint.Text = caption;
                preview.Text = body;
            };
            files.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) open(selectedFile()); };
            files.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                open(selectedFile());
            };
            encoding.SelectedIndexChanged += delegate { if (displayedPath != null) open(displayedPath); };

            ProjectContext previousScope = null;
            FileEntry[] previousFiles = new FileEntry[0];
            _reload["dcs"] = delegate
            {
                var scope = _projects.Context;
                var root = scope == null ? null : string.IsNullOrEmpty(scope.DcsPath) ? scope.Root : scope.DcsPath;
                var entries = ScopedFiles(scope, root, new[] { ".fhx", ".csv", ".tsv", ".txt", ".log", ".xml", ".dat", ".ufl", ".ini" }, 250);
                bool sameScope = scope == null ? previousScope == null : scope.SameScope(previousScope);
                var before = previousFiles.FirstOrDefault(file => file.Path == displayedPath);
                var now = entries.FirstOrDefault(file => file.Path == displayedPath);
                if (!sameScope || now == null || before == null || now.Mtime != before.Mtime || now.Size != before.Size)
                {
                    if (reading != null) reading.Cancel();
                    displayedPath = null;
                    if (!sameScope) encoding.SelectedIndex = 0;
                    readingPane = false;
                    preview.Clear();
                    previewHint.Text = "选择文件后，双击或按 Enter 读取原文。";
                    arrange();
                }
                listHint.Text = scope == null ? "请选择工程项目" : entries.Length == 0
                    ? "没有可读取的导出文件，请核对资料目录与索引。" : entries.Length + " 个文件 · 双击或按 Enter 预览";
                if (!sameScope || !entries.Select(f => Tuple.Create(f.Path, f.Mtime, f.Size)).SequenceEqual(
                    previousFiles.Select(f => Tuple.Create(f.Path, f.Mtime, f.Size))))
                {
                    string selected = sameScope ? selectedFile() : null;
                    files.Rows.Clear();
                    foreach (var entry in entries)
                    {
                        var row = files.Rows[files.Rows.Add(entry.Name, TimeText(entry.Mtime))];
                        row.Tag = entry.Path;
                        row.Cells[0].ToolTipText = entry.Path;
                    }
                    int index = Array.FindIndex(entries, f => f.Path == selected);
                    files.CurrentCell = index < 0 ? null : files.Rows[index].Cells[0];
                }
                previousScope = scope;
                previousFiles = entries;
            };
            return page;
        }

        private DataGridView DcsFileList()
        {
            var grid = new DataGridView { Name = "dcs-project-files", AccessibleName = "项目导出文件", Dock = DockStyle.Fill,
                ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, MultiSelect = false,
                AllowUserToResizeRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                EnableHeadersVisualStyles = false, BorderStyle = BorderStyle.None, Font = FontOf(9.5f),
                BackgroundColor = _p.CardBg, GridColor = _p.Line, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal };
            grid.DefaultCellStyle.BackColor = _p.CardBg;
            grid.DefaultCellStyle.ForeColor = _p.Text;
            grid.DefaultCellStyle.SelectionBackColor = _p.Hover;
            grid.DefaultCellStyle.SelectionForeColor = _p.Text;
            grid.DefaultCellStyle.Padding = new Padding(WorkbenchPixels(4));
            grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.ColumnHeadersDefaultCellStyle.BackColor = _p.HeaderBg;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = _p.TextDim;
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "导出资料", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "修改时间", AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells,
                SortMode = DataGridViewColumnSortMode.NotSortable, DefaultCellStyle = { WrapMode = DataGridViewTriState.False } });
            return grid;
        }
    }
}
