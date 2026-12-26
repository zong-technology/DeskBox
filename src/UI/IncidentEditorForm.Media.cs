using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.UI.Views;

namespace DeskBox.UI
{
    internal sealed partial class IncidentEditorForm
    {
        private readonly ValidationService service = new ValidationService();
        private readonly List<IncidentMediaFile> pending = new List<IncidentMediaFile>();
        private readonly List<Evidence> archived = new List<Evidence>();
        private DarkButton addFiles, removeFile, inspect, export;
        private DataGridView files;
        private Label fileCount, previewHint;
        private PictureBox picture;
        private TextBox information;
        private CancellationTokenSource previewWork;
        private object CurrentFile { get { return files.CurrentRow == null ? null : files.CurrentRow.Tag; } }

        private Panel BuildMedia()
        {
            var area = new Panel { Name = "incident-media", Padding = new Padding(Px(10)), BackColor = colors.CardBg };
            fileCount = new Label { Name = "incident-media-count", Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft,
                Height = Px(34), Font = UiKit.CachedFont("Microsoft YaHei UI", 11, FontStyle.Bold), ForeColor = colors.Text };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, 0, 0, Px(6)) };
            addFiles = Command("添加照片或视频", "incident-media-add", true);
            removeFile = Command("移除待存", "incident-media-remove");
            inspect = Command("查看", "incident-media-open");
            export = Command("导出原件", "incident-media-export");
            addFiles.Click += async delegate { await ChooseFilesAsync(); };
            removeFile.Click += delegate
            {
                var chosen = CurrentFile as IncidentMediaFile;
                if (chosen == null || work != null || !pending.Remove(chosen)) return;
                FillMedia();
                Report("已移出待存列表，原文件未改动。");
            };
            inspect.Click += async delegate { await InspectAsync(); };
            export.Click += async delegate { await ExportAsync(); };
            bar.Controls.AddRange(new Control[] { addFiles, removeFile, inspect, export });

            files = new DataGridView { Name = "incident-media-list", AccessibleName = "现场照片与视频", Dock = DockStyle.Fill,
                EditMode = DataGridViewEditMode.EditProgrammatically, MultiSelect = false, ReadOnly = true, RowHeadersVisible = false,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, BorderStyle = BorderStyle.None, BackgroundColor = colors.Panel,
                GridColor = colors.Line, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, EnableHeadersVisualStyles = false,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None, ColumnHeadersHeight = Px(32),
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing, Font = Font };
            files.ColumnHeadersDefaultCellStyle.BackColor = colors.HeaderBg;
            files.ColumnHeadersDefaultCellStyle.ForeColor = colors.TextDim;
            files.DefaultCellStyle = new DataGridViewCellStyle { Font = Font, BackColor = colors.Panel, ForeColor = colors.Text,
                SelectionBackColor = colors.Hover, SelectionForeColor = colors.Text, WrapMode = DataGridViewTriState.True,
                Padding = new Padding(Px(4), Px(6), Px(4), Px(6)) };
            files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "类型", Width = ButtonWidth("照片"),
                SortMode = DataGridViewColumnSortMode.NotSortable });
            files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "文件名", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                CellTemplate = new EvidenceTextCell(), SortMode = DataGridViewColumnSortMode.NotSortable });
            files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "状态", Width = ButtonWidth("已归档"),
                SortMode = DataGridViewColumnSortMode.NotSortable });
            files.CurrentCellChanged += delegate { SelectFile(); };
            files.CellDoubleClick += async (sender, args) => { if (args.RowIndex >= 0) await InspectAsync(); };
            files.KeyDown += async (sender, args) =>
            {
                if (args.KeyCode != Keys.Enter) return;
                args.SuppressKeyPress = true;
                await InspectAsync();
            };
            picture = new PictureBox { Name = "incident-media-preview", AccessibleName = "现场影像预览",
                Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = colors.HeaderBg };
            previewHint = new Label { Name = "incident-preview-hint", Dock = DockStyle.Fill, ForeColor = colors.TextDim,
                TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false, Padding = new Padding(Px(8)) };
            picture.Controls.Add(previewHint);
            information = new TextBox { Name = "incident-media-information", AccessibleName = "附件详情", ForeColor = colors.TextDim,
                BackColor = colors.CardBg, BorderStyle = BorderStyle.None, Dock = DockStyle.Bottom, Multiline = true,
                ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical, Font = Font, Height = lineHeight * 4 };
            var preview = new Panel { Dock = DockStyle.Bottom, Padding = new Padding(0, Px(7), 0, Px(7)) };
            preview.Controls.Add(picture);
            files.Paint += delegate(object sender, PaintEventArgs args)
            {
                if (files.Rows.Count != 0 || preview.Visible) return;
                var bounds = files.ClientRectangle;
                bounds.Y = files.ColumnHeadersHeight;
                bounds.Height -= bounds.Y;
                if (bounds.Height < Font.Height) return;
                var hint = project == null ? "请先打开所属工程" : "从当前项目添加照片或视频";
                if (project != null && bounds.Height >= Font.Height * 3)
                    hint += "\r\n支持多选或拖入，每个文件最多 512 MiB";
                TextRenderer.DrawText(args.Graphics, hint, Font, bounds, colors.TextDim,
                    TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            };
            var center = new Panel { Dock = DockStyle.Fill };
            center.Controls.Add(files);
            center.Controls.Add(preview);
            center.SizeChanged += delegate
            {
                int rows = files.ColumnHeadersHeight + 2 * (Font.Height + Px(16));
                preview.Height = Math.Max(0, Math.Min(center.Height - rows, center.Height / 2));
                preview.Visible = preview.Height >= Px(88);
            };
            area.Controls.AddRange(new Control[] { center, information, bar, fileCount });
            area.SizeChanged += delegate
            {
                // On a short display, preserve the grid first. The tab already gives the attachment count.
                int reserve = files.ColumnHeadersHeight + Font.Height * 5 + Px(36);
                int room = area.ClientSize.Height - area.Padding.Vertical - bar.Height;
                fileCount.Visible = room >= reserve + information.Height + fileCount.Height;
                information.Visible = room >= reserve + information.Height;
            };
            foreach (var surface in new Control[] { area, files, picture, previewHint })
            {
                surface.AllowDrop = true;
                surface.DragEnter += delegate(object sender, DragEventArgs args)
                {
                    args.Effect = addFiles.Enabled && args.Data.GetDataPresent(DataFormats.FileDrop)
                        ? DragDropEffects.Copy & args.AllowedEffect : DragDropEffects.None;
                };
                surface.DragDrop += async (sender, args) =>
                {
                    var paths = args.Data.GetData(DataFormats.FileDrop) as string[];
                    if (paths != null) await AddFilesAsync(paths);
                };
            }
            FillMedia();
            return area;
        }

        private async Task LoadArchivedAsync()
        {
            await RunAsync("正在读取本机附件…", async (token, progress) =>
            {
                var evidence = await Task.Run(() => new ScreenEvidenceService().ReadIncidentEvidence(project, item.Id, token), token);
                if (IsDisposed || !SameScope()) return;
                archived.Clear();
                archived.AddRange(evidence.All<Evidence>().Where(IncidentMediaFile.IsMedia).OrderByDescending(file => file.ArchivedAt));
                FillMedia();
                Report(evidence.Recovered ? "当前只读备份，归档前请先恢复验证台账。" : "附件归档到当前项目的本机证据库。事件文字按原设置同步。", evidence.Recovered);
            });
        }

        private async Task ChooseFilesAsync()
        {
            if (project == null || work != null || !SameScope()) return;
            const string photo = IncidentMediaFile.PhotoPattern;
            const string video = IncidentMediaFile.VideoPattern;
            using (var picker = new OpenFileDialog { Multiselect = true, RestoreDirectory = true, CheckFileExists = true,
                InitialDirectory = project.Root, Title = "从当前项目选择照片或视频（每个文件最多 512 MiB）",
                Filter = "照片和视频|" + photo + ";" + video + "|照片|" + photo + "|视频|" + video })
                if (picker.ShowDialog(this) == DialogResult.OK) await AddFilesAsync(picker.FileNames);
        }

        private async Task AddFilesAsync(string[] paths)
        {
            if (paths == null || paths.Length == 0 || project == null || work != null || !SameScope()) return;
            await RunAsync("正在核对附件…", async (token, progress) =>
            {
                var picked = await Task.Run(() =>
                {
                    var result = new List<IncidentMediaFile>();
                    for (int i = 0; i < paths.Length; i++)
                    {
                        string name = Path.GetFileName(paths[i]);
                        progress.Report("正在核对 " + (i + 1) + " / " + paths.Length + " · " + name);
                        try { result.Add(service.PrepareIncidentMedia(project, paths[i], token)); }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception error) { throw new InvalidDataException("本次选择未添加。" + error.Message + Environment.NewLine + name, error); }
                    }
                    return result;
                }, token);
                token.ThrowIfCancellationRequested();
                if (IsDisposed || !SameScope()) return;
                var hashes = new HashSet<string>(pending.Select(p => p.Sha256).Concat(archived.Select(p => p.Sha256)));
                var fresh = picked.Where(file => hashes.Add(file.Sha256)).ToArray();
                if (fresh.Length > 0)
                {
                    pending.AddRange(fresh);
                    FillMedia(fresh.Last());
                }
                int duplicates = paths.Length - fresh.Length;
                Report("待存 " + pending.Count + " 个附件，保存事件后归档。" + (duplicates > 0 ? "已跳过 " + duplicates + " 个重复文件。" : ""));
            });
        }

        private void FillMedia(IncidentMediaFile focus = null)
        {
            files.SuspendLayout();
            try
            {
                files.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
                files.Rows.Clear();
                foreach (var row in pending)
                    files.Rows[files.Rows.Add(row.Kind == IncidentMediaFile.Video ? "视频" : "照片", row.FileName, "待保存")].Tag = row;
                foreach (var row in archived)
                    files.Rows[files.Rows.Add(row.Source.Type == IncidentMediaFile.Video ? "视频" : "照片", row.FileName, "已归档")].Tag = row;
                files.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
                if (files.RowCount > 0) files.CurrentCell = files.Rows[focus == null ? 0 : pending.IndexOf(focus)].Cells[1];
            }
            finally { files.ResumeLayout(); }
            SelectFile();
        }

        private void RefreshActions()
        {
            bool ready = work == null && project != null;
            save.Enabled = work == null;
            back.Text = back.AccessibleName = work == null ? "返回" : "取消操作";
            addFiles.Enabled = ready;
            removeFile.Enabled = ready && CurrentFile is IncidentMediaFile;
            export.Enabled = ready && CurrentFile is Evidence;
            inspect.Enabled = ready && CurrentFile != null;
            fileCount.Text = "照片与视频    " + archived.Count + " 已归档   /   " + pending.Count + " 待保存";
            string label = "照片与视频  " + (archived.Count + pending.Count);
            mediaTab.Text = mediaTab.AccessibleName = label;
            mediaTab.Width = ButtonWidth(label);
            switches.Width = mediaTab.Width + editTab.Width + mediaTab.Margin.Horizontal + editTab.Margin.Horizontal + Px(6);
        }

        private void ReleasePreview()
        {
            if (previewWork != null) { previewWork.Cancel(); previewWork = null; }
            if (picture != null)
            {
                var prior = picture.Image;
                picture.Image = null;
                if (prior != null) prior.Dispose();
            }
        }

        private async void SelectFile()
        {
            ReleasePreview();
            RefreshActions();
            var active = CurrentFile;
            previewHint.Visible = true;
            if (active == null)
            {
                information.Text = "可多选或拖入项目内文件，每个文件最多 512 MiB。\r\nJPG、PNG、HEIC、HEIF、MP4、M4V、MOV";
                previewHint.Text = project == null ? "请先打开所属项目" : "暂无附件\r\n可将现场照片或视频拖到这里";
                return;
            }
            var draft = active as IncidentMediaFile;
            var record = active as Evidence;
            string name = draft == null ? record.FileName : draft.FileName;
            string kind = draft == null ? record.Source.Type : draft.Kind;
            long bytes = draft == null ? record.Size : draft.Size;
            // The grid already displays the full, wrapped file name. Reserve this
            // pane for the source path or the complete, copyable archive digest.
            string size = (bytes / 1048576.0).ToString("0.##") + " MiB  ·  " + bytes.ToString("N0") + " 字节";
            information.Text = draft != null ? "项目文件  ·  " + size + "\r\n" + draft.Document
                : "归档原件  ·  " + size + "\r\nSHA-256\r\n" + record.Sha256;
            if (kind == IncidentMediaFile.Video || IncidentMediaPreview.NeedsCodec(name))
            {
                previewHint.Text = kind == IncidentMediaFile.Video ? "视频  ·  选择“查看”播放" :
                    (draft == null ? "HEIF 照片  ·  可导出原件查看" : "HEIF 照片  ·  可保存原件");
                return;
            }
            previewHint.Text = "正在读取照片…";
            using (var request = new CancellationTokenSource())
            {
                previewWork = request;
                try
                {
                    var image = await Task.Run(() => IncidentMediaPreview.Photo(service, project, draft, record, request.Token, 960), request.Token);
                    if (request != previewWork || IsDisposed || !SameScope()) { image.Dispose(); return; }
                    picture.Image = image;
                    previewHint.Visible = false;
                }
                catch (OperationCanceledException ex) { AppLog.Write("warn", "silent", "IncidentEditorForm.Media.cs " + ex.Message); }
                catch (Exception error) { if (request == previewWork && !IsDisposed) previewHint.Text = error.Message; }
                finally { if (request == previewWork) previewWork = null; }
            }
        }

        private async Task InspectAsync()
        {
            var selected = CurrentFile;
            if (selected == null || project == null || work != null || !SameScope()) return;
            var draft = selected as IncidentMediaFile;
            var record = selected as Evidence;
            string name = draft == null ? record.FileName : draft.FileName;
            bool exportRequested = false;
            bool checkedFile = await RunAsync("正在核对原件…", async (token, progress) =>
            {
                bool decodePhoto = (draft == null ? record.Source.Type : draft.Kind) == IncidentMediaFile.Photo && !IncidentMediaPreview.NeedsCodec(name);
                using (var photo = !decodePhoto ? null : await Task.Run(() => IncidentMediaPreview.Photo(service, project, draft, record, token), token))
                using (var input = decodePhoto ? null : await Task.Run(() => service.OpenIncidentMedia(project, draft, record, token), token))
                {
                    token.ThrowIfCancellationRequested();
                    if (IsDisposed || !SameScope()) return;
                    using (var viewer = new IncidentMediaPreview(name, photo, input, colors, record != null))
                    using (token.Register(() => { if (viewer.IsHandleCreated) viewer.BeginInvoke(new Action(viewer.Close)); }))
                        exportRequested = viewer.ShowDialog(this) == DialogResult.Retry;
                    Report("已核对原件 · " + name);
                }
            });
            if (checkedFile && exportRequested && !IsDisposed && CurrentFile == record) await ExportAsync();
        }

        private async Task ExportAsync()
        {
            var row = CurrentFile as Evidence;
            if (row == null || work != null || project == null || !SameScope()) return;
            using (var picker = new SaveFileDialog { Title = "导出已校验的原件到当前项目（不覆盖同名文件）", InitialDirectory = project.Root,
                FileName = row.FileName, AddExtension = true, DefaultExt = row.FileType, RestoreDirectory = true, OverwritePrompt = false })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                var destination = picker.FileName;
                if (!string.Equals(Path.GetExtension(destination), "." + row.FileType, StringComparison.OrdinalIgnoreCase))
                {
                    Report("请保留原始扩展名 ." + row.FileType + "。", true);
                    return;
                }
                await RunAsync("正在校验并导出…", async (token, progress) =>
                {
                    await Task.Run(() => service.ExportEvidence(project, row, destination, token), token);
                    Report("已导出原件 · " + Path.GetFileName(destination));
                });
            }
        }
    }
}
