using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.Engineering;

namespace DeskBox.UI
{
    internal sealed class ProjectReportScheduleForm : Form
    {
        private readonly ProjectContext project;
        private readonly Func<ProjectContext> active;
        private readonly ProjectReportScheduleService service;
        private readonly System.Windows.Forms.Timer scopeWatch = new System.Windows.Forms.Timer { Interval = 250 };
        private readonly ComboBox period = new ComboBox { Name = "report-plan-period", AccessibleName = "计划周期",
            DropDownStyle = ComboBoxStyle.DropDownList, Width = 105 };
        private readonly DateTimePicker time = new DateTimePicker { Name = "report-plan-time", AccessibleName = "本机执行时间",
            ShowUpDown = true, Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", Width = 100 };
        private readonly CheckBox enabled = new CheckBox { Name = "report-plan-enabled", Text = "启用定时保存", AutoSize = true };
        private readonly TextBox history = new TextBox { Name = "report-plan-history", AccessibleName = "报告计划历史",
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window };
        private readonly Label status = new Label { Name = "report-plan-status", AutoSize = true, UseMnemonic = false,
            AccessibleRole = AccessibleRole.StatusBar, Padding = new Padding(4) };
        private readonly Button save = ActionButton("保存计划", "report-plan-save");
        private readonly Button reload = ActionButton("刷新记录", "report-plan-refresh");
        private readonly Button recover = ActionButton("恢复为停用…", "report-plan-recover");
        private ProjectReportPlan plan;
        private CancellationTokenSource running;

        internal static void Open(IWin32Window owner, Func<ProjectContext> active, ProjectReportScheduleService service)
        {
            var project = active();
            if (project == null) throw new InvalidOperationException("请先选择报告所属的工程项目。");
            if (service == null) throw new InvalidOperationException("报告计划服务不可用。");
            using (var dialog = new ProjectReportScheduleForm(project, active, service)) dialog.ShowDialog(owner);
        }

        private ProjectReportScheduleForm(ProjectContext project, Func<ProjectContext> active, ProjectReportScheduleService service)
        {
            this.project = project;
            this.active = active;
            this.service = service;
            Name = "project-report-plan-dialog";
            Text = "项目报告计划 · " + project.Name;
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(540, 325);
            ClientSize = new Size(720, 470);
            period.Items.AddRange(new object[] { "每日", "每周一" });
            period.SelectedIndex = 0;
            var close = ActionButton("关闭", "report-plan-close");
            close.Click += (sender, args) => Close();
            CancelButton = close;
            var hint = new Label { AutoSize = true, Padding = new Padding(4), Text =
                "运行时按本机时间生成上一周期的 Word 草稿，保存到本项目的 DeskBox-Reports 目录。"
                + Environment.NewLine + "应用重新打开后只补最近到期的一次。" };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(8) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(hint, 0, 0);
            layout.Controls.Add(Bar(new Label { Text = "周期", AutoSize = true, Margin = new Padding(3, 7, 3, 0) }, period,
                new Label { Text = "本机时间", AutoSize = true, Margin = new Padding(7, 7, 3, 0) }, time, enabled), 0, 1);
            layout.Controls.Add(history, 0, 2);
            layout.Controls.Add(Bar(save, reload, recover, close), 0, 3);
            layout.Controls.Add(status, 0, 4);
            Controls.Add(layout);
            layout.SizeChanged += (sender, args) => status.MaximumSize = hint.MaximumSize = new Size(Math.Max(260, layout.Width - 25), 0);
            Shown += (sender, args) => { scopeWatch.Start(); LoadPlan(); };
            period.SelectedIndexChanged += (sender, args) => LoadPlan();
            reload.Click += (sender, args) => LoadPlan();
            save.Click += (sender, args) => SavePlan();
            recover.Click += (sender, args) => Recover();
            scopeWatch.Tick += (sender, args) =>
            {
                if (project.SameScope(active())) return;
                scopeWatch.Stop();
                if (running != null) running.Cancel();
                history.Clear();
                DialogResult = DialogResult.Cancel;
                Close();
            };
            FormClosed += (sender, args) =>
            { scopeWatch.Dispose(); if (running != null) running.Cancel(); };
            UpdateButtons();
        }

        private void LoadPlan()
        {
            var weekly = period.SelectedIndex == 1;
            plan = null;
            history.Clear();
            Run("正在读取计划…", token => service.Read(project, weekly, token));
        }

        private void SavePlan()
        {
            var selected = plan;
            if (selected == null) return;
            int minute = time.Value.Hour * 60 + time.Value.Minute;
            bool on = enabled.Checked;
            Run("正在保存计划…", token => service.Configure(project, selected.Weekly, selected.Revision, on, minute,
                DateTimeOffset.UtcNow, token), "已保存 · ");
        }

        private void Recover()
        {
            var selected = plan;
            if (selected == null || !selected.Recovered) return;
            if (MessageBox.Show(this, "从可读取的上一版恢复，并保持报告计划停用？", Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Run("正在恢复计划…", token => service.RecoverDisabled(project, selected.Weekly, token), "已恢复 · ");
        }

        private async void Run(string activity, Func<CancellationToken, ProjectReportPlan> work, string transition = "")
        {
            if (running != null || !project.SameScope(active())) return;
            var cancellation = new CancellationTokenSource();
            running = cancellation;
            status.Text = activity;
            UpdateButtons();
            try
            {
                var value = await Task.Run(() => work(cancellation.Token), cancellation.Token);
                if (!IsDisposed && project.SameScope(active())) Display(value, transition);
            }
            catch (OperationCanceledException) { if (!IsDisposed) status.Text = "操作已取消。"; }
            catch (Exception error) { if (!IsDisposed) status.Text = "操作失败 · " + error.Message; }
            finally
            {
                running = null;
                cancellation.Dispose();
                if (!IsDisposed) UpdateButtons();
            }
        }

        private void Display(ProjectReportPlan value, string transition)
        {
            plan = value;
            time.Value = DateTime.Today.AddMinutes(value.MinuteOfDay);
            enabled.Checked = value.Enabled && !value.Recovered;
            status.Text = transition + (value.Recovered ? "正在使用只读备份，自动生成已暂停。" :
                !value.Enabled ? "计划停用。" : value.CanRunIn(project) ? "计划已启用。时间以本机时区为准。"
                : "项目目录已变更，重新保存计划后才可执行。");
            history.Text = value.History.Count == 0 ? "暂无运行回执。计划到期后可刷新查看。" :
                string.Join(Environment.NewLine + Environment.NewLine, value.History.Select(run =>
                    run.SlotDate + " · " + State(run.State) + " · 报告日期 " + run.ReportDate
                    + Environment.NewLine + run.Detail
                    + Environment.NewLine + "回执 " + run.Id + " · " + ProjectReportScheduleService.OutputDirectory + "/" + run.FileName));
            history.SelectionStart = 0;
        }

        private void UpdateButtons()
        {
            bool idle = running == null;
            period.Enabled = reload.Enabled = idle;
            save.Enabled = time.Enabled = enabled.Enabled = idle && plan != null && !plan.Recovered;
            recover.Enabled = idle && plan != null && plan.Recovered;
        }

        private static string State(string value)
        {
            switch (value)
            {
                case "succeeded": return "已保存";
                case "failed": return "失败";
                case "cancelled": return "已取消";
                case "interrupted": return "已中断";
                default: return value;
            }
        }

        private static Button ActionButton(string title, string name)
        { return new Button { Text = title, Name = name, AutoSize = true, MinimumSize = new Size(78, 28) }; }

        private static FlowLayoutPanel Bar(params Control[] items)
        {
            var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
            panel.Controls.AddRange(items);
            return panel;
        }
    }
}
