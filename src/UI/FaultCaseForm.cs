using System;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.Engineering;

namespace DeskBox.UI
{
    internal sealed class FaultCaseForm : Form
    {
        private const int PageSize = 50;
        private readonly ProjectContext project;
        private readonly Func<ProjectContext> active;
        private readonly FaultCaseService service = new FaultCaseService();
        private readonly TextBox query = new TextBox { Name = "incident-case-search", Width = 230, MaxLength = 256, AccessibleName = "案例检索关键词" };
        private readonly CheckBox closed = new CheckBox { Name = "incident-case-closed", Text = "仅已关闭", AutoSize = true };
        private readonly CheckBox reviewed = new CheckBox { Name = "incident-case-reviewed", Text = "仅当前版本已复核", AutoSize = true };
        private readonly DataGridView results = new DataGridView {
            Name = "incident-case-rows", AccessibleName = "项目故障案例", Dock = DockStyle.Fill, ReadOnly = true,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false,
            BackgroundColor = SystemColors.Window, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        private readonly TextBox details = new TextBox { Name = "incident-case-details", AccessibleName = "故障案例详情", Dock = DockStyle.Fill,
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
        private readonly Label status = new Label { Name = "incident-case-status", AutoSize = true, AccessibleRole = AccessibleRole.StatusBar,
            UseMnemonic = false, Padding = new Padding(4, 4, 4, 6) };
        private readonly Button search = ButtonFor("查找", "incident-case-search-run");
        private readonly Button previous = ButtonFor("上一页", "incident-case-previous");
        private readonly Button next = ButtonFor("下一页", "incident-case-next");
        private readonly Button review = ButtonFor("复核当前版本…", "incident-case-review");
        private readonly Button export = ButtonFor("导出 Word 草稿…", "incident-case-export");
        private readonly Button assets = ButtonFor("关联仪表…", "incident-case-instruments");
        private readonly Button proofs = ButtonFor("关联证据…", "incident-case-evidence");
        private readonly Button restore = ButtonFor("恢复复核台账…", "incident-case-restore");
        private readonly Button cancel = ButtonFor("取消任务", "incident-case-cancel");
        private readonly SplitContainer split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal,
            Panel1MinSize = 85, Panel2MinSize = 95 };
        private readonly System.Windows.Forms.Timer scopeWatch = new System.Windows.Forms.Timer { Interval = 250 };
        private CancellationTokenSource work;
        private FaultCasePage page;
        private FaultCaseDetails current;
        private bool updatingRows;
        private string activeQuery = "";
        private bool activeClosed, activeReviewed;

        internal static void Open(IWin32Window owner, Func<ProjectContext> active, string initialId)
        {
            var project = active();
            if (project == null) return;
            using (var form = new FaultCaseForm(project, active, initialId))
            {
                FieldWindowStyle.Apply(form, owner, "现场事件  /  故障案例");
                form.ShowDialog(owner);
            }
        }

        private FaultCaseForm(ProjectContext project, Func<ProjectContext> active, string initialId)
        {
            this.project = project;
            this.active = active;
            Name = "incident-case-library";
            Text = "故障案例 · " + project.Name;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            MinimumSize = new Size(610, 430);
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(990, screen.Width - 45), Math.Min(655, screen.Height - 85));

            var header = new Label { Text = "搜索现象、位号、根因或处理措施。多个词用空格分隔。", AutoSize = true, Padding = new Padding(4) };
            var close = ButtonFor("关闭", "incident-case-close");
            close.Click += (sender, args) => Close();
            CancelButton = close;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(8) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            split.Panel1.Controls.Add(results);
            split.Panel2.Controls.Add(details);
            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(Bar(query, search, closed, reviewed), 0, 1);
            layout.Controls.Add(split, 0, 2);
            layout.Controls.Add(Bar(previous, next, review, export, assets, proofs, restore, cancel, close), 0, 3);
            layout.Controls.Add(status, 0, 4);
            Controls.Add(layout);
            layout.Resize += (sender, args) =>
            {
                header.MaximumSize = status.MaximumSize = new Size(Math.Max(260, layout.Width - 35), 0);
            };
            foreach (var column in new[] { "设备 / 位号", "现象", "事件状态", "复核状态", "事件版本" })
                results.Columns.Add(column, column);
            results.Columns[1].FillWeight = 210F;
            results.Columns[4].FillWeight = 58F;
            results.SelectionChanged += (sender, args) => { if (!updatingRows && work == null) ShowSelected(); };
            Shown += (sender, args) =>
            {
                var headerFont = results.ColumnHeadersDefaultCellStyle.Font ?? results.Font;
                results.ColumnHeadersHeight = TextRenderer.MeasureText("事件版本", headerFont).Height + 8;
                scopeWatch.Start();
                query.Focus();
                Search(0, initialId);
            };
            FormClosed += (sender, args) => { scopeWatch.Dispose(); if (work != null) work.Cancel(); };
            scopeWatch.Tick += (sender, args) => { if (!project.SameScope(active())) Close(); };
            query.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != Keys.Enter || !search.Enabled) return;
                args.SuppressKeyPress = true;
                Search(0, "");
            };
            search.Click += (sender, args) => Search(0, "");
            previous.Click += (sender, args) => Search(Math.Max(0, page.Offset - PageSize), "", false);
            next.Click += (sender, args) => Search(page.Offset + PageSize, "", false);
            review.Click += (sender, args) => Review();
            export.Click += (sender, args) => Export();
            assets.Click += (sender, args) => InstrumentRegisterForm.Open(this, active,
                targetKind: InstrumentService.IncidentTarget, targetId: current.Case.Id);
            proofs.Click += (sender, args) => ValidationCenterForm.Open(this, active, incidentId: current.Case.Id);
            restore.Click += (sender, args) =>
            {
                if (MessageBox.Show(this, "恢复上一份可读取的复核台账？损坏文件会保留。", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                Run("正在恢复复核台账…", token => { service.Restore(project, token); return true; }, value => Search(0, SelectedId));
            };
            cancel.Click += (sender, args) =>
            {
                if (work == null) return;
                work.Cancel();
                cancel.Enabled = false;
                status.Text = "正在取消…";
            };
            UpdateActions();
        }

        private string SelectedId
        {
            get
            {
                var item = results.CurrentRow == null ? null : results.CurrentRow.Tag as FaultCase;
                return item == null ? "" : item.Id;
            }
        }

        private void Search(int offset, string preferredId, bool useInputs = true)
        {
            if (work != null) return;
            var term = useInputs ? query.Text : activeQuery;
            bool onlyClosed = useInputs ? closed.Checked : activeClosed;
            bool onlyReviewed = useInputs ? reviewed.Checked : activeReviewed;
            current = null;
            details.Clear();
            Run("正在读取当前项目的案例…", token => service.Search(project, term, onlyClosed, onlyReviewed, offset, PageSize, token), data =>
            {
                activeQuery = term;
                activeClosed = onlyClosed;
                activeReviewed = onlyReviewed;
                if (data.Offset > 0 && data.Items.Count == 0) { Search(Math.Max(0, data.Offset - PageSize), preferredId, false); return; }
                page = data;
                updatingRows = true;
                try
                {
                    results.Rows.Clear();
                    foreach (var item in data.Items)
                    {
                        int row = results.Rows.Add(item.Equipment, item.Description, FaultCaseService.StatusLabel(item.Status),
                            FaultCaseService.ReviewLabel(item.ReviewStatus), item.Version);
                        results.Rows[row].Tag = item;
                    }
                    int preferred = data.Items.FindIndex(item => item.Id == preferredId);
                    if (results.RowCount > 0) results.CurrentCell = results.Rows[Math.Max(0, preferred)].Cells[0];
                    FitResultPane();
                }
                finally { updatingRows = false; }
                if (results.RowCount == 0)
                {
                    details.Text = "没有匹配案例。可以清除筛选，或先在现场事件中记录故障。";
                    status.Text = PageStatus();
                }
                else ShowSelected();
            });
        }

        private void FitResultPane()
        {
            int maximum = Math.Min((int)(split.Height * .41), split.Height - split.Panel2MinSize - split.SplitterWidth);
            if (maximum < split.Panel1MinSize) return;
            int rowHeight = results.RowCount == 0 ? results.RowTemplate.Height : results.Rows[0].Height;
            int preferred = results.ColumnHeadersHeight + Math.Min(10, Math.Max(2, results.RowCount)) * rowHeight + 6;
            split.SplitterDistance = Math.Min(maximum, Math.Max(split.Panel1MinSize, preferred));
        }

        private void ShowSelected()
        {
            current = null;
            details.Clear();
            string id = SelectedId;
            if (id.Length == 0) { UpdateActions(); return; }
            Run("正在查阅案例和来源…", token => service.Read(project, id, token), value =>
            {
                current = value;
                var item = value.Case;
                var row = results.CurrentRow;
                if (row != null)
                {
                    row.Tag = item;
                    row.Cells[0].Value = item.Equipment;
                    row.Cells[1].Value = item.Description;
                    row.Cells[2].Value = FaultCaseService.StatusLabel(item.Status);
                    row.Cells[3].Value = FaultCaseService.ReviewLabel(item.ReviewStatus);
                    row.Cells[4].Value = item.Version;
                }
                details.Text = Describe(value);
                details.SelectionStart = 0;
                status.Text = PageStatus();
            });
        }

        private string PageStatus()
        {
            string count = page.Total == 0 ? "0 条案例" : (page.Offset + 1) + "–" + (page.Offset + page.Items.Count) + " / " + page.Total + " 条案例";
            return page.Recovered || (current != null && current.Recovered) ? count + " · 复核台账正在使用只读备份" : count;
        }

        private static string Describe(FaultCaseDetails value)
        {
            var item = value.Case;
            var text = new StringBuilder();
            text.AppendLine("现场事件 " + item.Id + " · 版本 " + item.Version);
            text.AppendLine("设备 / 位号 " + Value(item.Equipment) + " · " + item.Severity + " · " + FaultCaseService.StatusLabel(item.Status));
            text.AppendLine("发生时间 " + LocalTime(item.OccurredAt) + " · 负责人 " + Value(item.Owner));
            text.AppendLine("现象与原事件描述").AppendLine(Value(item.Description)).AppendLine();
            text.AppendLine(item.ReviewStatus == "reviewed" ? "人工已复核的记录根因" : "记录根因（当前版本待人工复核）")
                .AppendLine(Value(item.Cause)).AppendLine();
            text.AppendLine("记录的处理措施").AppendLine(Value(item.Solution)).AppendLine();
            text.AppendLine(FaultCaseService.ReviewLabel(item.ReviewStatus));
            if (item.ReviewId.Length > 0)
                text.AppendLine(item.ReviewedBy + " · " + LocalTime(item.ReviewedAt) + " · 事件版本 " + item.ReviewedVersion + " · 复核 ID " + item.ReviewId);
            text.AppendLine().AppendLine("关联仪表");
            if (value.Instruments.Count == 0) text.AppendLine("未获取到活动仪表引用。");
            foreach (var asset in value.Instruments) text.AppendLine(asset.Title + " · " + asset.Id + " · " + Value(asset.Source));
            text.AppendLine().AppendLine("归档证据引用（摘要来自归档记录）");
            if (value.Evidence.Count == 0) text.AppendLine("未获取到活动证据引用。");
            foreach (var proof in value.Evidence) text.AppendLine(proof.Title + " · " + proof.Id + " · SHA-256 " + proof.Sha256);
            foreach (var issue in value.Issues) text.AppendLine(issue);
            return text.ToString();
        }

        private void Review()
        {
            var item = current.Case;
            using (var confirm = new Form { Name = "incident-case-review-confirm", Text = "人工复核故障案例",
                StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.Font, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false })
            {
                var content = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12) };
                content.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(480, 0), UseMnemonic = false,
                    Text = "确认你已核对所选事件版本中记录的根因和处理措施。" + Environment.NewLine
                        + "现场事件 " + item.Id + " · 版本 " + item.Version });
                var approve = ButtonFor("保存复核", "incident-case-review-confirm-save");
                approve.DialogResult = DialogResult.OK;
                var back = ButtonFor("返回", "incident-case-review-confirm-back");
                back.DialogResult = DialogResult.Cancel;
                content.Controls.Add(Bar(approve, back));
                confirm.Controls.Add(content);
                confirm.CancelButton = back;
                confirm.ActiveControl = back;
                if (confirm.ShowDialog(this) != DialogResult.OK) return;
            }
            Run("正在保存人工复核…", token => service.Review(project, item.Id, item.Version, item.Fingerprint, token),
                value => Search(page.Offset, item.Id, false));
        }

        private void Export()
        {
            var item = current.Case;
            using (var picker = new SaveFileDialog { Title = "导出当前项目的故障报告草稿", Filter = "Word 文档 (*.docx)|*.docx",
                InitialDirectory = project.Root, FileName = "故障案例-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".docx",
                AddExtension = true, OverwritePrompt = false, DefaultExt = "docx" })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                string path = picker.FileName;
                Run("正在生成 Word 草稿…", token => { service.Export(project, item.Id, item.Version, item.Fingerprint, path, token); return true; },
                    saved => status.Text = "草稿已保存 · " + System.IO.Path.GetFileName(path));
            }
        }

        private async void Run<T>(string activity, Func<CancellationToken, T> action, Action<T> display)
        {
            if (work != null || !project.SameScope(active())) return;
            var cancellation = new CancellationTokenSource();
            work = cancellation;
            status.Text = activity;
            UpdateActions();
            try
            {
                T value = await Task.Run(() => action(cancellation.Token), cancellation.Token);
                work = null;
                if (!IsDisposed && project.SameScope(active())) display(value);
            }
            catch (OperationCanceledException) { if (!IsDisposed) status.Text = "任务已取消，可重新查找。"; }
            catch (Exception error) { if (!IsDisposed) status.Text = "操作失败 · " + error.Message; }
            finally
            {
                if (ReferenceEquals(work, cancellation)) work = null;
                cancellation.Dispose();
                if (!IsDisposed) UpdateActions();
            }
        }

        private void UpdateActions()
        {
            bool idle = work == null;
            search.Enabled = query.Enabled = closed.Enabled = reviewed.Enabled = results.Enabled = idle;
            previous.Enabled = idle && page != null && page.Offset > 0;
            next.Enabled = idle && page != null && (long)page.Offset + PageSize < page.Total;
            restore.Enabled = idle && ((page != null && page.Recovered) || (current != null && current.Recovered));
            review.Enabled = idle && current != null && !current.Recovered && current.Case.CanReview;
            export.Enabled = idle && current != null;
            assets.Enabled = idle && current != null && current.Instruments.Count > 0;
            proofs.Enabled = idle && current != null && current.Evidence.Count > 0;
            cancel.Enabled = !idle;
        }

        private static string Value(string value) { return string.IsNullOrWhiteSpace(value) ? "未记录" : value; }

        private static string LocalTime(long value)
        {
            if (value <= 0) return "未记录";
            try { return DateTimeOffset.FromUnixTimeMilliseconds(value).LocalDateTime.ToString("yyyy-MM-dd HH:mm"); }
            catch (ArgumentOutOfRangeException) { return "时间记录无效"; }
        }

        private static Button ButtonFor(string label, string name)
        { return new Button { Text = label, Name = name, AutoSize = true, MinimumSize = new Size(70, 28) }; }

        private static FlowLayoutPanel Bar(params Control[] controls)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
            bar.Controls.AddRange(controls);
            return bar;
        }
    }
}
