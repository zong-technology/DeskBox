using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.Engineering;

namespace DeskBox.UI
{
    internal sealed class ProjectWorkReportForm : Form
    {
        private readonly ProjectContext project;
        private readonly Func<ProjectContext> active;
        private readonly ProjectWorkReportService service = new ProjectWorkReportService();
        private readonly ComboBox period = new ComboBox { Name = "work-report-period", AccessibleName = "报告周期",
            DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
        private readonly DateTimePicker date = new DateTimePicker { Name = "work-report-date", AccessibleName = "报告锚定日期",
            Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", Width = 140 };
        private readonly TextBox preview = new TextBox { Name = "work-report-preview", AccessibleName = "报告草稿预览",
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
        private readonly Label status = new Label { Name = "work-report-status", AutoSize = true, UseMnemonic = false,
            AccessibleRole = AccessibleRole.StatusBar, Padding = new Padding(3, 3, 3, 5) };
        private readonly Button generate = ActionButton("生成草稿", "work-report-generate");
        private readonly Button save = ActionButton("保存 Word 草稿…", "work-report-export");
        private readonly Button cancel = ActionButton("取消任务", "work-report-cancel");
        private readonly System.Windows.Forms.Timer scopeWatch = new System.Windows.Forms.Timer { Interval = 250 };
        private ProjectWorkReportDraft draft;
        private CancellationTokenSource running;

        internal static void Open(IWin32Window owner, Func<ProjectContext> active)
        {
            var scope = active();
            if (scope == null) return;
            using (var dialog = new ProjectWorkReportForm(scope, active)) dialog.ShowDialog(owner);
        }

        private ProjectWorkReportForm(ProjectContext project, Func<ProjectContext> active)
        {
            this.project = project;
            this.active = active;
            Name = "project-work-report";
            Text = "工作报告 · " + project.Name;
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterParent;
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(500, 340);
            ClientSize = new Size(Math.Min(850, screen.Width - 50), Math.Min(685, screen.Height - 90));

            period.Items.AddRange(new object[] { "日报", "周报" });
            period.SelectedIndex = 0;
            date.Value = date.MaxDate = DateTime.Today;
            preview.BackColor = SystemColors.Window;
            var close = ActionButton("关闭", "work-report-close");
            close.Click += (sender, args) => Close();
            AcceptButton = generate;
            CancelButton = close;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(Bar(new Label { Text = "周期", AutoSize = true, Margin = new Padding(3, 8, 3, 0) }, period,
                new Label { Text = "日期", AutoSize = true, Margin = new Padding(8, 8, 3, 0) }, date, generate), 0, 0);
            layout.Controls.Add(preview, 0, 1);
            layout.Controls.Add(Bar(save, cancel, close), 0, 2);
            layout.Controls.Add(status, 0, 3);
            Controls.Add(layout);
            layout.Resize += (sender, args) => status.MaximumSize = new Size(Math.Max(240, layout.Width - 24), 0);

            period.SelectedIndexChanged += (sender, args) => InvalidatePreview();
            date.ValueChanged += (sender, args) => InvalidatePreview();
            generate.Click += (sender, args) => Generate();
            save.Click += (sender, args) => SaveDraft();
            cancel.Click += (sender, args) =>
            {
                if (running == null) return;
                running.Cancel();
                cancel.Enabled = false;
                status.Text = "正在取消…";
            };
            Shown += (sender, args) => { scopeWatch.Start(); Generate(); };
            scopeWatch.Tick += (sender, args) =>
            {
                if (project.SameScope(active())) return;
                scopeWatch.Stop();
                if (running != null) running.Cancel();
                draft = null;
                preview.Clear();
                save.Enabled = false;
                DialogResult = DialogResult.Cancel;
                Close();
            };
            FormClosed += (sender, args) => { scopeWatch.Dispose(); if (running != null) running.Cancel(); };
            UpdateActions();
        }

        private void InvalidatePreview()
        {
            draft = null;
            preview.Clear();
            status.Text = "日期或周期已变更。请重新生成草稿。";
            UpdateActions();
        }

        private void Generate()
        {
            bool weekly = period.SelectedIndex == 1;
            DateTime selected = date.Value.Date;
            draft = null;
            preview.Clear();
            Run("正在读取任务、事件和验证台账…", token => service.Build(project, weekly, selected,
                TimeZoneInfo.Local, DateTimeOffset.UtcNow, token), report =>
            {
                draft = report;
                preview.Text = report.Preview;
                preview.SelectionStart = 0;
                DateTime from = report.FromDate;
                DateTime through = report.ThroughDate;
                status.Text = "待审核草稿已生成 · " + from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) +
                    (from == through ? "" : " 至 " + through.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                if (report.ValidationRecovered) status.Text += " · 验证来源为上一版";
            });
        }

        private void SaveDraft()
        {
            var selected = draft;
            if (selected == null) return;
            using (var picker = new SaveFileDialog { Title = "将工作报告保存到当前项目", Filter = "Word 文档 (*.docx)|*.docx",
                DefaultExt = "docx", AddExtension = true, OverwritePrompt = false, InitialDirectory = project.Root,
                FileName = (selected.Weekly ? "工程周报-" : "工程日报-") + selected.FromDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".docx" })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                string path = picker.FileName;
                Run("正在保存草稿…", token => { service.Export(project, selected, path, token); return Path.GetFileName(path); },
                    name => status.Text = "草稿已保存 · " + name);
            }
        }

        private async void Run<T>(string message, Func<CancellationToken, T> work, Action<T> display)
        {
            if (running != null || !project.SameScope(active())) return;
            var cancellation = new CancellationTokenSource();
            running = cancellation;
            status.Text = message;
            UpdateActions();
            try
            {
                var result = await Task.Run(() => work(cancellation.Token), cancellation.Token);
                if (!IsDisposed && project.SameScope(active())) display(result);
            }
            catch (OperationCanceledException) { if (!IsDisposed) status.Text = "任务已取消。"; }
            catch (Exception error) { if (!IsDisposed) status.Text = "操作失败 · " + error.Message; }
            finally
            {
                running = null;
                cancellation.Dispose();
                if (!IsDisposed) UpdateActions();
            }
        }

        private void UpdateActions()
        {
            bool idle = running == null;
            generate.Enabled = period.Enabled = date.Enabled = idle;
            save.Enabled = idle && draft != null;
            cancel.Enabled = !idle;
        }

        private static Button ActionButton(string title, string name)
        { return new Button { Text = title, Name = name, AutoSize = true, MinimumSize = new Size(75, 28) }; }

        private static FlowLayoutPanel Bar(params Control[] items)
        {
            var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
            panel.Controls.AddRange(items);
            return panel;
        }
    }
}
