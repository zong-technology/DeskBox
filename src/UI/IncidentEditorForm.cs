using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Sync;
using DeskBox.UI.Views;

namespace DeskBox.UI
{
    internal sealed partial class IncidentEditorForm : Form
    {
        private readonly LocalSyncCoordinator sync;
        private readonly WorkspaceStore workspaces;
        private readonly ProjectContext project;
        private readonly Palette colors;
        private readonly IncidentDto item;
        private long version;
        private string savedText;
        private readonly string[] projectIds;
        private static readonly string[] Severity = { "S1", "S2", "S3", "S4" };
        private readonly ComboBox projectList, severity, state;
        private readonly TextBox equipment, owner, description, cause, solution;
        private readonly Panel content, fields, media, switches;
        private readonly DarkButton editTab, mediaTab, save, back;
        private readonly TextBox status;
        private readonly int lineHeight;
        private readonly System.Windows.Forms.Timer scopeTimer = new System.Windows.Forms.Timer { Interval = 300 };
        private CancellationTokenSource work;
        private bool showMedia, saved, closingForScope, arranging;
        private int Px(int value) { return TiaWorkbenchStyle.Pixels(this, value); }
        internal string SavedId { get { return saved ? item.Id : ""; } }
        internal string Receipt { get; private set; }

        internal IncidentEditorForm(LocalSyncCoordinator coordinator, WorkspaceStore projects, ProjectContext scope,
            IncidentDto incident, long expectedVersion, Palette palette, bool focusAttachments)
        {
            sync = coordinator;
            workspaces = projects;
            project = scope;
            colors = palette;
            item = incident;
            version = expectedVersion;
            showMedia = focusAttachments;
            Name = "incident-editor";
            Text = version == 0 ? "新建现场事件" : "现场事件 · 调查与处理";
            StartPosition = FormStartPosition.CenterParent;
            Font = UiKit.CachedFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.None;
            BackColor = colors.Bg;
            ForeColor = colors.Text;
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(Px(480), screen.Width - 12), Math.Min(Px(415), screen.Height - 16));
            ClientSize = new Size(Math.Min(Px(1070), screen.Width - Px(44)), Math.Min(Px(695), screen.Height - Px(88)));

            var heading = new AlpineBand { Name = "incident-editor-banner", Dock = DockStyle.Top, Height = Px(68),
                Padding = new Padding(Px(18), 0, Px(8), 0) };
            var title = new Label { Text = version == 0 ? Text : "调查与处理", ForeColor = AlpineBand.TitleInk, BackColor = Color.Transparent,
                Font = UiKit.CachedFont("Microsoft YaHei UI", 15, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill };
            heading.Controls.Add(title);
            var footer = new TableLayoutPanel { Name = "incident-editor-footer", Dock = DockStyle.Bottom, ColumnCount = 3,
                Padding = new Padding(Px(12), Px(8), Px(12), Px(8)), BackColor = colors.HeaderBg };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            // Keep the native scroll style stable. Changing ScrollBars inside a resize recreates
            // the edit handle during layout and can prevent the modal form from opening.
            status = new TextBox { Name = "incident-editor-status", AccessibleName = "保存与附件状态", ReadOnly = true,
                BorderStyle = BorderStyle.None, Multiline = true, ScrollBars = ScrollBars.Vertical, ForeColor = colors.TextDim,
                Font = Font, Margin = Padding.Empty, Anchor = AnchorStyles.Left | AnchorStyles.Right,
                BackColor = footer.BackColor, WordWrap = true };
            // Measure the actual edit font before parenting. The default control font and
            // the table's margins can otherwise leave part of the last line visible at high DPI.
            lineHeight = TextRenderer.MeasureText("国", status.Font, Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height;
            status.Height = lineHeight * 3;
            save = Command("保存事件", "incident-save", true);
            save.Click += async delegate { await SaveAsync(); };
            back = Command("返回", "incident-back");
            back.Width = Math.Max(back.Width, ButtonWidth("取消操作"));
            back.Click += delegate { if (work != null) CancelWork(); else Close(); };
            footer.Height = Math.Max(Px(64), status.Height + footer.Padding.Vertical);
            footer.Controls.Add(status, 0, 0);
            footer.Controls.Add(back, 1, 0);
            footer.Controls.Add(save, 2, 0);

            switches = new FlowLayoutPanel { Dock = DockStyle.Right, Name = "incident-tabs", WrapContents = false,
                Width = Px(242), BackColor = Color.Transparent };
            editTab = Command("事件信息", "incident-edit-tab");
            mediaTab = Command("照片与视频", "incident-media-tab");
            editTab.Click += delegate { Switch(false); };
            mediaTab.Click += delegate { Switch(true); };
            switches.Controls.AddRange(new Control[] { editTab, mediaTab });
            heading.Controls.Add(switches);
            switches.SizeChanged += delegate
            {
                int top = Math.Max(0, (switches.Height - editTab.Height - editTab.Margin.Vertical) / 2);
                switches.Padding = new Padding(0, top, 0, 0);
            };

            content = new Panel { Dock = DockStyle.Fill, BackColor = colors.Bg };
            fields = new Panel { Name = "incident-fields", AutoScroll = true, BackColor = colors.CardBg };
            var editor = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(Px(13)),
                BackColor = colors.CardBg, GrowStyle = TableLayoutPanelGrowStyle.AddRows };
            editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            var choices = projects.Items.ToList();
            projectIds = new[] { "" }.Concat(choices.Select(p => p.Id)).ToArray();
            var names = new[] { "未关联项目" }.Concat(choices.Select(p => p.Name)).ToArray();
            if (!projectIds.Contains(item.ProjectId))
            {
                projectIds = projectIds.Concat(new[] { item.ProjectId }).ToArray();
                names = names.Concat(new[] { "原项目 · " + item.ProjectId }).ToArray();
            }
            if (project != null) { projectIds = new[] { project.Id }; names = new[] { project.Name }; }
            if (project == null) projectList = Choice("project", names, Array.IndexOf(projectIds, item.ProjectId));
            equipment = Entry("equipment", item.Equipment);
            owner = Entry("owner", item.Owner);
            severity = Choice("severity", Severity, Array.IndexOf(Severity, item.Severity));
            state = Choice("state", IncidentsView.States.Select(IncidentsView.StateText).ToArray(), Array.IndexOf(IncidentsView.States, item.Status));
            description = Entry("description", item.Description, true);
            cause = Entry("cause", item.Cause, true);
            solution = Entry("solution", item.Solution, true);
            if (projectList != null) AddField(editor, 0, 0, 2, "关联项目", projectList);
            else
            {
                var fixedProject = Entry("project", project.Name, true);
                fixedProject.ReadOnly = true;
                fixedProject.Height = InputHeight(2);
                AddField(editor, 0, 0, 2, "关联项目", fixedProject);
            }
            AddField(editor, 1, 0, 1, "设备 / 位号", equipment);
            AddField(editor, 1, 1, 1, "负责人", owner);
            AddField(editor, 2, 0, 1, "严重程度", severity);
            AddField(editor, 2, 1, 1, "处理状态", state);
            AddField(editor, 3, 0, 2, "现象描述（必填）", description);
            AddField(editor, 4, 0, 2, "调查 / 根因", cause);
            AddField(editor, 5, 0, 2, "处理措施（解决或关闭时必填）", solution);
            fields.Controls.Add(editor);
            // Compare controls against the values actually rendered. Opening an older event to
            // attach a file must not normalize whitespace or change a synchronized text revision.
            savedText = Json.ToJson(Draft());
            media = BuildMedia();
            content.Controls.AddRange(new Control[] { fields, media });
            Controls.AddRange(new Control[] { content, heading, footer });
            content.SizeChanged += delegate { ArrangePanels(); };
            SizeChanged += delegate { heading.Height = Px(ClientSize.Height < Px(528) ? 46 : 68); };
            scopeTimer.Tick += delegate
            {
                if (SameScope()) return;
                closingForScope = true;
                if (work != null) CancelWork(); else Close();
            };
            Shown += async delegate
            {
                ArrangePanels();
                scopeTimer.Start();
                if (project == null)
                    Report("文字可单独保存。添加照片或视频前，请先切换到所属工程。");
                else if (version > 0) await LoadArchivedAsync();
                else Report("填写现象并选择项目内的照片或视频，保存后原件留在本机。");
                if (!IsDisposed && work == null) { if (focusAttachments) addFiles.Focus(); else description.Focus(); }
            };
            FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (work != null) { args.Cancel = true; CancelWork(); return; }
                if (closingForScope || DialogResult == DialogResult.OK) return;
                bool changed = Json.ToJson(Draft()) != savedText;
                if (!changed && pending.Count == 0) return;
                var edits = changed ? (pending.Count == 0 ? "文字修改" : "文字修改和附件选择") : "附件选择";
                if (MessageBox.Show(this, "离开将放弃尚未保存的" + edits + "。已经保存的事件与归档不受影响。", "放弃未保存的内容？",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    args.Cancel = true;
            };
            RefreshActions();
        }

        private int ButtonWidth(string text) { return TextRenderer.MeasureText(text, Font).Width + Px(24); }

        private DarkButton Command(string text, string id, bool primary = false)
        {
            return new DarkButton(text) { Name = id, AccessibleName = text, Palette = colors, Primary = primary, Font = Font,
                BackColor = Color.Transparent,
                Width = ButtonWidth(text), Height = Math.Max(Px(34), Font.Height + Px(12)),
                Margin = new Padding(Px(4), Px(3), Px(4), Px(3)), Anchor = AnchorStyles.Left };
        }

        private ComboBox Choice(string key, string[] options, int index)
        {
            var control = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Name = "incident-" + key,
                FlatStyle = FlatStyle.Flat, BackColor = colors.PanelAlt, ForeColor = colors.Text };
            control.Items.AddRange(options);
            control.SelectedIndex = Math.Max(0, index);
            control.DropDownWidth = Math.Min(Screen.FromPoint(Cursor.Position).WorkingArea.Width - Px(40), options.Max(option => ButtonWidth(option)) + Px(24));
            return control;
        }

        private TextBox Entry(string key, string text, bool multi = false)
        {
            return new TextBox { Name = "incident-" + key, Text = text ?? "", Multiline = multi, WordWrap = multi,
                ScrollBars = multi ? ScrollBars.Vertical : ScrollBars.None, BorderStyle = BorderStyle.FixedSingle,
                ForeColor = colors.Text, BackColor = colors.PanelAlt, AcceptsReturn = multi, MaxLength = 0 };
        }

        private int InputHeight(int lines)
        {
            // The bordered edit also has a pixel of inset above and below its text.
            return lines * lineHeight + 2 * (SystemInformation.BorderSize.Height + 1);
        }

        private void AddField(TableLayoutPanel form, int row, int column, int span, string label, Control input)
        {
            var title = new Label { Text = label, ForeColor = colors.TextDim, AutoSize = true, UseMnemonic = false,
                Margin = new Padding(Px(5), Px(4), Px(4), Px(3)) };
            input.AccessibleName = label;
            input.Margin = new Padding(Px(5), 0, Px(5), Px(6));
            input.Dock = DockStyle.Top;
            form.Controls.Add(title, column, row * 2);
            form.Controls.Add(input, column, row * 2 + 1);
            form.SetColumnSpan(title, span);
            form.SetColumnSpan(input, span);
        }

        private void Switch(bool attachments)
        {
            showMedia = attachments;
            ArrangePanels();
            if (!attachments) editTab.Focus();
            else if (addFiles.Enabled) addFiles.Focus();
        }

        private void ArrangePanels()
        {
            if (arranging || content.Width < 2 || content.Height < 2) return;
            arranging = true;
            try
            {
                int gap = Px(10);
                bool compact = content.Width < Px(904);
                if (compact && !switches.Visible)
                {
                    if (media.ContainsFocus) showMedia = true;
                    if (fields.ContainsFocus) showMedia = false;
                }
                switches.Visible = compact;
                editTab.Primary = !showMedia;
                mediaTab.Primary = showMedia;
                editTab.Invalidate();
                mediaTab.Invalidate();
                fields.Visible = !compact || !showMedia;
                media.Visible = !compact || showMedia;
                var area = Rectangle.Inflate(content.ClientRectangle, -gap, -gap);
                int left = compact ? area.Width : (area.Width - gap) / 2;
                // Keep all three narrative fields in view on shorter desktops. The
                // controls keep their values, selection and independent scrolling.
                bool shortWindow = area.Height < Px(488);
                description.Height = InputHeight(shortWindow ? 3 : 5);
                cause.Height = solution.Height = InputHeight(shortWindow ? 2 : 3);
                fields.SetBounds(gap, gap, left, area.Height);
                media.SetBounds(compact ? gap : left + gap * 2, gap, compact ? area.Width : area.Width - gap - left, area.Height);
            }
            finally { arranging = false; }
        }

        private bool SameScope()
        {
            var active = workspaces.Context;
            return project == null ? active == null : project.SameScope(active);
        }

        private void Report(string message, bool error = false)
        {
            status.Text = message;
            status.ForeColor = error ? TiaWorkbenchStyle.Error(colors) : colors.TextDim;
            status.SelectionStart = 0;
            status.ScrollToCaret();
        }

        private void CancelWork()
        {
            if (work == null || work.IsCancellationRequested) return;
            work.Cancel();
            Report("正在请求取消，请等待操作结果。");
        }

        private async Task<bool> RunAsync(string label, Func<CancellationToken, IProgress<string>, Task> run)
        {
            if (work != null || !SameScope()) return false;
            using (var source = new CancellationTokenSource())
            {
                work = source;
                fields.Enabled = false;
                Report(label);
                RefreshActions();
                try
                {
                    var progress = new Progress<string>(message =>
                    {
                        if (!IsDisposed && source == work && !source.IsCancellationRequested) Report(message);
                    });
                    await run(source.Token, progress);
                    return true;
                }
                catch (OperationCanceledException) { Report((saved ? "事件已保存。" : "") + "操作已取消，保留未归档的选择。"); }
                catch (Exception error) { Report((saved ? "事件已保存。附件未完成。" : "") + error.Message, true); }
                finally
                {
                    work = null;
                    if (!IsDisposed)
                    {
                        fields.Enabled = true;
                        RefreshActions();
                        if (closingForScope) BeginInvoke(new Action(Close));
                    }
                }
                return false;
            }
        }

        private IncidentDto Draft()
        {
            var draft = Json.FromJson<IncidentDto>(Json.ToJson(item));
            draft.ProjectId = project == null ? projectIds[Math.Max(0, projectList.SelectedIndex)] : project.Id;
            draft.Equipment = equipment.Text.Trim();
            draft.Owner = owner.Text.Trim();
            draft.Severity = Severity[severity.SelectedIndex];
            draft.Status = IncidentsView.States[state.SelectedIndex];
            draft.Description = description.Text.Trim();
            draft.Cause = cause.Text.Trim();
            draft.Solution = solution.Text.Trim();
            return draft;
        }

        private async Task SaveAsync()
        {
            if (work != null || !SameScope()) return;
            var draft = Draft();
            if (draft.Description.Length == 0 || ((draft.Status == "closed" || draft.Status == "resolved") && draft.Solution.Length == 0))
            {
                Switch(false);
                var missing = draft.Description.Length == 0 ? description : solution;
                missing.Focus();
                Report(missing == description ? "请填写现场现象。" : "解决或关闭前请填写处理措施。", true);
                return;
            }

            var picks = pending.ToArray();
            bool completed = await RunAsync("正在保存事件…", async (token, progress) =>
            {
                var text = Json.ToJson(draft);
                if (version == 0 || text != savedText)
                {
                    var committed = sync.SaveIncidentRevision(draft, version);
                    version = committed.Version;
                    var persisted = Json.FromJson<IncidentDto>(committed.Json);
                    item.OccurredAt = draft.OccurredAt = persisted.OccurredAt;
                    item.UpdatedAt = draft.UpdatedAt = persisted.UpdatedAt;
                    savedText = Json.ToJson(draft);
                    saved = true;
                    Receipt = "现场事件已保存。";
                }
                if (picks.Length > 0)
                {
                    var result = await Task.Run(() => service.AttachIncidentMedia(project, item.Id, version, picks, token, progress), token);
                    saved = true;
                    Receipt = "现场事件已保存，新增 " + result.Count + " 个本机附件。";
                    pending.Clear();
                }
            });
            if (!completed || IsDisposed) return;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                scopeTimer.Dispose();
                if (work != null) work.Cancel();
                ReleasePreview();
            }
            base.Dispose(disposing);
        }
    }
}
