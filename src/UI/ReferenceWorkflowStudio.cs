using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.Automation;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.UI.Views;

namespace DeskBox.UI
{
    public partial class ReferenceWorkspace
    {
        private Control BuildWorkflowStudio()
        {
            var page = Page("自动化工作流", "选择流程 → 检查节点与参数 → 预演验证 → 执行并查看结果");
            var toolbar = Toolbar();
            var query = Input("搜索工作流", 180);
            var reports = Button("项目报告计划…", () => ProjectReportScheduleForm.Open(FindForm(), () => _projects.Context,
                _workflows == null ? null : _workflows.ReportSchedules), false, 133);
            reports.Name = "project-report-plan-open";
            var legacy = Button("全局流程…", () => { ShowLegacy("automation"); _reload["automation"](); }, false, 105);
            var create = Button("项目工作流…", () =>
            {
                var scope = _projects.Context;
                if (scope != null && ProjectWorkflowForm.Create(FindForm(), _workflows, scope, () => _projects.Context))
                    _reload["automation"]();
            }, false, 130);
            create.Name = "project-workflow-create";
            var dry = Button("预演流程", () => { }, false, 103);
            dry.Name = "workflow-preview";
            var execute = Button("运行流程", () => { }, true, 103);
            execute.Name = "workflow-run";
            var cancel = Button("取消运行", () => { }, false, 103);
            cancel.Name = "workflow-cancel";
            toolbar.Controls.AddRange(new Control[] { reports, create, legacy, dry, execute, cancel, query });

            var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            var catalog = Card("流程目录");
            catalog.Dock = DockStyle.Fill;
            var list = List(new[] { "工作流", "状态" }, new[] { 220, 90 });
            list.Name = "workflow-list";
            list.AccessibleName = "当前范围的工作流";
            catalog.Controls.Add(list);
            list.BringToFront();

            var canvas = Card("节点与执行结果");
            canvas.Dock = DockStyle.Fill;
            var graph = new WorkflowGraphControl(_p) { Dock = DockStyle.Top, Height = 185 };
            graph.UseCardSurface();
            var records = List(new[] { "节点", "结果", "耗时 ms" }, new[] { 225, 85, 90 });
            var history = new ComboBox
            {
                Name = "workflow-receipts",
                AccessibleName = "执行回执",
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Bottom
            };
            var runStatus = TextLabel("", 9, false, _p.TextDim);
            runStatus.Name = "workflow-status";
            runStatus.AccessibleRole = AccessibleRole.StatusBar;
            runStatus.Dock = DockStyle.Bottom;
            runStatus.Height = Math.Max(70, runStatus.Font.Height * 4);
            canvas.Controls.Add(records);
            canvas.Controls.Add(graph);
            canvas.Controls.Add(history);
            canvas.Controls.Add(runStatus);
            records.BringToFront();
            canvas.Controls.SetChildIndex(graph, 1);

            var inspector = Card("节点参数");
            inspector.Dock = DockStyle.Fill;
            var inspectorHeader = inspector.Controls[0];
            var selected = TextLabel("选择执行链路中的节点", 11, true, _p.Accent);
            selected.Dock = DockStyle.Top;
            selected.Height = 64;
            var parameters = new DataGridView
            {
                Name = "workflow-node-parameters",
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = _p.CardBg, BorderStyle = BorderStyle.None, EnableHeadersVisualStyles = false,
                GridColor = _p.Line, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                Font = FontOf(9.5f), RowTemplate = { Height = 38 }
            };
            parameters.ColumnHeadersHeight = TextRenderer.MeasureText("参数", parameters.Font).Height + 12;
            parameters.ColumnHeadersDefaultCellStyle.BackColor = _p.HeaderBg;
            parameters.ColumnHeadersDefaultCellStyle.ForeColor = _p.TextDim;
            parameters.DefaultCellStyle.BackColor = _p.CardBg;
            parameters.DefaultCellStyle.ForeColor = _p.Text;
            parameters.DefaultCellStyle.SelectionBackColor = _p.Hover;
            parameters.DefaultCellStyle.SelectionForeColor = _p.Text;
            parameters.Columns.Add("Key", "参数");
            parameters.Columns.Add("Value", "值");
            parameters.Columns[0].ReadOnly = true;
            parameters.Columns[0].FillWeight = 42;
            parameters.Columns[1].FillWeight = 58;
            var inspection = TextLabel("变更参数后重新预演。", 9, false, _p.TextDim);
            inspection.Dock = DockStyle.Bottom;
            inspection.Height = 103;
            var save = Button("保存节点参数", () => { }, false, 180);
            save.Dock = DockStyle.Bottom;
            save.Height = 38;
            var fileTrigger = Button("启用文件触发", () => { }, false, 180);
            fileTrigger.Name = "workflow-file-trigger";
            fileTrigger.Dock = DockStyle.Bottom;
            fileTrigger.Height = Math.Max(38, fileTrigger.Font.Height + 12);
            var triggerStatus = TextLabel("", 9, false, _p.TextDim);
            triggerStatus.Name = "workflow-file-trigger-status";
            triggerStatus.AccessibleRole = AccessibleRole.StatusBar;
            triggerStatus.Dock = DockStyle.Bottom;
            triggerStatus.Margin = new Padding(0);
            triggerStatus.Height = triggerStatus.Font.Height * 2 + 6;
            inspector.Controls.Add(parameters);
            inspector.Controls.Add(selected);
            inspector.Controls.Add(save);
            inspector.Controls.Add(inspection);
            inspector.Controls.Add(fileTrigger);
            inspector.Controls.Add(triggerStatus);
            parameters.BringToFront();
            inspector.Controls.SetChildIndex(inspectorHeader, inspector.Controls.Count - 1);

            ProjectContext displayedScope = null;
            Workflow current = null;
            WorkflowNode node = null;
            string baseline = "";
            bool busy = false, reloading = false, polling = false;
            int monitorRevision = 0;
            var triggerTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            CancellationTokenSource running = null;
            Action<NodeRecord> showNodeResult = record => inspection.Text = record == null ? "变更参数后重新预演。" :
                record.Describe() + Environment.NewLine + "输入 " + record.InputSummary + Environment.NewLine + "输出 " + record.OutputSummary;
            Action refreshButtons = () =>
            {
                legacy.Enabled = !busy;
                reports.Enabled = displayedScope != null && !busy;
                create.Visible = displayedScope != null;
                create.Enabled = displayedScope != null && !busy;
                cancel.Visible = displayedScope != null;
                cancel.Enabled = running != null && !running.IsCancellationRequested;
                save.Enabled = !busy && current != null && node != null && parameters.Rows.Count > 0;
                fileTrigger.Visible = triggerStatus.Visible = displayedScope != null && current != null;
                if (current != null) fileTrigger.Text = current.FileTriggerEnabled ? "停用文件触发" : "启用文件触发";
                fileTrigger.Enabled = displayedScope != null && current != null && !busy;
                list.Enabled = query.Enabled = history.Enabled = !busy;
                dry.Enabled = execute.Enabled = current != null && !busy;
            };
            Action<bool> showReceipt = keepEditor =>
            {
                if (reloading) return;
                var option = history.SelectedItem as WorkflowReceiptOption;
                var run = option == null ? null : option.Run;
                graph.SetWorkflow(current, run);
                records.SetRows(run == null ? new List<ListRow>() : run.NodeRecords.Select(r => new ListRow
                {
                    Cells = new[] { r.Name, r.Skipped ? "跳过" : r.Ok ? "成功" : "失败", r.ElapsedMs.ToString() }, Tag = r
                }).ToList());
                if (run != null && run.NodeRecords.Count == 0)
                    records.SetRows(run.Steps.Select(step => new ListRow { Cells = new[] { step, "记录", "—" } }).ToList());
                if (!keepEditor) graph.SelectFirstNode();
                else if (node != null) showNodeResult(run == null ? null : run.NodeRecords.LastOrDefault(record => record.NodeId == node.Id));
                runStatus.Text = run == null
                    ? current == null
                        ? displayedScope == null ? "暂无全局工作流。可新建或编排流程。" : "当前项目暂无工作流。可用「项目工作流…」创建。"
                        : "尚无执行记录。先预演检查节点。"
                    : WorkflowReceiptOption.Summary(run, displayedScope != null) +
                        (run.Trigger == "file-change" ? Environment.NewLine + "变更文件 · " + run.ChangedFile : "") +
                        Environment.NewLine + run.Message;
            };
            Action<List<WorkflowRun>, bool> refreshReceipts = (receipts, keepEditor) =>
            {
                var known = history.Items.Cast<WorkflowReceiptOption>().Select(option => option.Run).ToList();
                if (keepEditor && known.Select(run => run.Id + run.ReceiptState)
                    .SequenceEqual(receipts.Select(run => run.Id + run.ReceiptState))) return;
                var previous = history.SelectedItem as WorkflowReceiptOption;
                int index = keepEditor && history.SelectedIndex > 0 && previous != null
                    ? receipts.FindIndex(run => run.Id == previous.Run.Id) : 0;
                reloading = true;
                try
                {
                    history.BeginUpdate();
                    history.Items.Clear();
                    foreach (var run in receipts)
                        history.Items.Add(new WorkflowReceiptOption(run, displayedScope != null));
                    if (history.Items.Count > 0) history.SelectedIndex = Math.Max(0, index);
                }
                finally { history.EndUpdate(); reloading = false; }
                showReceipt(keepEditor);
            };
            Action showWorkflow = () =>
            {
                if (reloading) return;
                current = list.SelectedRow == null ? null : list.SelectedRow.Tag as Workflow;
                node = null;
                parameters.Rows.Clear();
                inspection.Text = "";
                selected.Text = current == null ? "请选择工作流" : "点击节点查看参数";
                triggerStatus.Text = displayedScope != null && current != null
                    ? current.FileTriggerEnabled ? "正在读取监听状态…" : "文件触发 · 未启用" : "";
                string historyError = null;
                try
                {
                    refreshReceipts(current == null ? new List<WorkflowRun>() : _workflows.HistoryFor(current, displayedScope), false);
                }
                catch (Exception error)
                {
                    historyError = error.Message;
                    refreshReceipts(new List<WorkflowRun>(), false);
                }
                if (historyError != null) runStatus.Text = "读取工作流回执失败 · " + historyError;
                refreshButtons();
            };
            history.SelectedIndexChanged += (sender, args) => showReceipt(false);
            list.SelectionChanged += (sender, args) => showWorkflow();

            graph.InspectRequested += (selectedNode, record) =>
            {
                node = selectedNode;
                parameters.Rows.Clear();
                foreach (var entry in node.Params ?? new Dictionary<string, string>())
                    parameters.Rows.Add(entry.Key, entry.Value);
                baseline = current == null ? "" : Json.ToJson(current);
                selected.Text = node.Label + Environment.NewLine + node.Type + " · " + (node.Enabled ? "启用" : "停用");
                showNodeResult(record);
                refreshButtons();
            };
            save.Click += (sender, args) =>
            {
                try
                {
                    if (node == null || current == null || !IsSameWorkflowScope(displayedScope, _projects.Context)) return;
                    if (busy || (_workflows.Runner != null && _workflows.Runner.ActiveCount > 0)) throw new InvalidOperationException("请等待当前运行完成。");
                    if (Json.ToJson(current) != baseline) throw new InvalidOperationException("流程已更新，请重新选择节点。");
                    parameters.EndEdit();
                    var updated = parameters.Rows.Cast<DataGridViewRow>().ToDictionary(
                        row => Convert.ToString(row.Cells[0].Value), row => Convert.ToString(row.Cells[1].Value));
                    if (displayedScope == null)
                    {
                        node.Params = updated;
                        _workflows.Save();
                    }
                    else
                    {
                        _workflows.UpdateProjectNodeParams(current.Id, displayedScope, node.Id, updated);
                        _reload["automation"]();
                    }
                    baseline = Json.ToJson(current);
                    inspection.Text = "参数已保存，请先预演验证。";
                }
                catch (Exception error) { inspection.Text = error.Message; }
            };

            Action<bool> runWorkflow = async preview =>
            {
                if (current == null || busy) return;
                var scope = displayedScope;
                var workflow = current;
                if (!IsSameWorkflowScope(scope, _projects.Context)) return;
                if (!preview && scope == null && !Prompt.Confirm(this, "运行工作流",
                    "将执行「" + workflow.Name + "」。请先检查预演结果。", _p)) return;
                if (!IsSameWorkflowScope(scope, _projects.Context)) return;
                busy = true;
                var cancellation = scope == null ? null : new CancellationTokenSource();
                running = cancellation;
                refreshButtons();
                runStatus.Text = preview ? "正在预演…" : "正在执行…";
                try
                {
                    var result = await Task.Run(() => scope == null ? _workflows.RunV2(workflow.Id, preview)
                        : _workflows.RunProject(workflow.Id, scope, preview, cancellation.Token));
                    if (!page.IsDisposed && IsSameWorkflowScope(scope, _projects.Context))
                    {
                        showWorkflow();
                        if (history.Items.Count == 0)
                            runStatus.Text = WorkflowReceiptOption.Summary(result, scope != null) + Environment.NewLine + result.Message;
                    }
                }
                catch (OperationCanceledException)
                {
                    if (!page.IsDisposed && IsSameWorkflowScope(scope, _projects.Context))
                    {
                        showWorkflow();
                        if (history.Items.Count == 0) runStatus.Text = "运行已取消。";
                    }
                }
                catch (Exception error)
                {
                    if (!page.IsDisposed && IsSameWorkflowScope(scope, _projects.Context))
                        runStatus.Text = "运行失败 · " + error.Message;
                }
                finally
                {
                    if (cancellation != null) cancellation.Dispose();
                    running = null;
                    busy = false;
                    if (!page.IsDisposed) refreshButtons();
                }
            };
            dry.Click += (sender, args) => runWorkflow(true);
            execute.Click += (sender, args) => runWorkflow(false);
            cancel.Click += (sender, args) =>
            {
                if (running == null) return;
                running.Cancel();
                refreshButtons();
                runStatus.Text = "正在取消…";
            };
            fileTrigger.Click += async (sender, args) =>
            {
                var scope = displayedScope;
                var workflow = current;
                if (scope == null || workflow == null || busy || !IsSameWorkflowScope(scope, _projects.Context)) return;
                bool enable = !workflow.FileTriggerEnabled;
                if (!ConfirmWorkflowFileTrigger(FindForm(), workflow.Name, enable) ||
                    !IsSameWorkflowScope(scope, _projects.Context) || current != workflow) return;
                monitorRevision++;
                busy = true;
                refreshButtons();
                triggerStatus.Text = enable ? "正在启用文件触发…" : "正在停用文件触发…";
                try
                {
                    await Task.Run(() => _workflows.ConfigureProjectFileTrigger(scope, workflow.Id, enable));
                    if (!page.IsDisposed && IsSameWorkflowScope(scope, _projects.Context) && current == workflow)
                    {
                        workflow.FileTriggerEnabled = enable;
                        baseline = Json.ToJson(workflow);
                        triggerStatus.Text = enable ? "文件触发 · 正在建立监听" : "文件触发 · 未启用";
                    }
                }
                catch (Exception error)
                {
                    if (!page.IsDisposed && IsSameWorkflowScope(scope, _projects.Context) && current == workflow)
                        triggerStatus.Text = "配置文件触发失败 · " + error.Message;
                }
                finally
                {
                    busy = false;
                    if (!page.IsDisposed) refreshButtons();
                }
            };
            triggerTimer.Tick += async (sender, args) =>
            {
                var scope = displayedScope;
                var workflow = current;
                int revision = monitorRevision;
                if (!page.Visible || busy || polling || scope == null || workflow == null || !workflow.FileTriggerEnabled ||
                    history.DroppedDown || !IsSameWorkflowScope(scope, _projects.Context)) return;
                polling = true;
                try
                {
                    var result = await Task.Run(() => new
                    {
                        Status = _workflows.FileTriggerStatus(scope, workflow.Id),
                        Runs = _workflows.HistoryFor(workflow, scope)
                    });
                    if (!page.IsDisposed && !busy && revision == monitorRevision && workflow.FileTriggerEnabled && !history.DroppedDown &&
                        IsSameWorkflowScope(scope, _projects.Context) && current == workflow)
                    {
                        triggerStatus.Text = "文件触发 · " + result.Status;
                        refreshReceipts(result.Runs, true);
                    }
                }
                catch (Exception error)
                {
                    if (!page.IsDisposed && !busy && revision == monitorRevision && workflow.FileTriggerEnabled &&
                        IsSameWorkflowScope(scope, _projects.Context) && current == workflow)
                        triggerStatus.Text = "读取文件触发状态失败 · " + error.Message;
                }
                finally { polling = false; }
            };
            page.VisibleChanged += (sender, args) => triggerTimer.Enabled = page.Visible;
            triggerTimer.Start();

            _reload["automation"] = () =>
            {
                var scope = _projects.Context;
                bool same = IsSameWorkflowScope(displayedScope, scope);
                if (same && busy) return;
                if (!same && running != null) running.Cancel();
                string selectedId = same && current != null ? current.Id : "";
                displayedScope = scope;
                reloading = true;
                string loadError = null;
                try
                {
                    var rows = _workflows.ListFor(scope).Where(w => (w.Name ?? "").IndexOf(query.Text, StringComparison.OrdinalIgnoreCase) >= 0)
                        .Select(w => new ListRow { Cells = new[] { w.Name, w.Enabled ? "启用" : "停用" }, Tag = w }).ToList();
                    list.SetRows(rows);
                    if (rows.Count > 0) list.SelectIndex(Math.Max(0, rows.FindIndex(row => ((Workflow)row.Tag).Id == selectedId)));
                }
                catch (Exception error) { list.SetRows(null); loadError = error.Message; }
                finally { reloading = false; }
                showWorkflow();
                if (loadError != null) runStatus.Text = "读取工作流失败 · " + loadError;
            };
            query.Inner.TextChanged += (sender, args) => _reload["automation"]();
            Action onProjectChanged = () =>
            {
                if (page.IsDisposed || !page.IsHandleCreated) return;
                if (page.InvokeRequired) page.BeginInvoke(new Action(() => _reload["automation"]()));
                else _reload["automation"]();
            };
            _projects.Changed += onProjectChanged;
            page.Disposed += (sender, args) =>
            {
                _projects.Changed -= onProjectChanged;
                triggerTimer.Dispose();
                if (running != null) running.Cancel();
            };
            columns.Controls.Add(catalog, 0, 0);
            columns.Controls.Add(canvas, 1, 0);
            columns.Controls.Add(inspector, 2, 0);
            AddMain(page, columns, toolbar);
            return page;
        }

        private static bool IsSameWorkflowScope(ProjectContext previous, ProjectContext current)
        {
            return previous == null ? current == null : previous.SameScope(current);
        }

        private static bool ConfirmWorkflowFileTrigger(IWin32Window owner, string workflow, bool enable)
        {
            using (var dialog = new Form { Name = "workflow-file-trigger-confirm",
                Text = enable ? "确认启用文件触发" : "确认停用文件触发",
                AutoScaleMode = AutoScaleMode.Font, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false })
            {
                var layout = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown,
                    WrapContents = false, Padding = new Padding(12) };
                layout.Controls.Add(new Label { Text = "工作流 · " + workflow, AutoSize = true,
                    MaximumSize = new Size(430, 0), UseMnemonic = false });
                layout.Controls.Add(new Label { Text = enable ? "监听当前检索目录内匹配的文件。文件变化时自动保存只读预演回执。" :
                    "停止监听。已有预演回执仍可查看。", AutoSize = true, MaximumSize = new Size(430, 0) });
                var approve = new Button { Name = "workflow-file-trigger-confirm-save", Text = enable ? "启用" : "停用",
                    DialogResult = DialogResult.OK, AutoSize = true };
                var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, AutoSize = true };
                var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
                actions.Controls.AddRange(new Control[] { approve, cancel });
                layout.Controls.Add(actions);
                dialog.Controls.Add(layout);
                dialog.AcceptButton = cancel;
                dialog.CancelButton = cancel;
                dialog.ActiveControl = cancel;
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }

        private sealed class WorkflowReceiptOption
        {
            internal readonly WorkflowRun Run;
            private readonly bool isScoped;
            internal WorkflowReceiptOption(WorkflowRun run, bool scoped) { Run = run; isScoped = scoped; }
            public override string ToString() { return Summary(Run, isScoped); }

            internal static string Summary(WorkflowRun run, bool scoped)
            {
                string state;
                switch (run.ReceiptState)
                {
                    case "running": state = "运行中"; break;
                    case "succeeded": state = "已完成"; break;
                    case "failed": state = "失败"; break;
                    case "cancelled": state = "已取消"; break;
                    case "interrupted": state = "已中断"; break;
                    default: state = run.Cancelled ? "已取消" : run.Ok ? "已完成" : "未完成"; break;
                }
                string time = run.Ts > 0 ? " · " + DateTimeOffset.FromUnixTimeMilliseconds(run.Ts).LocalDateTime.ToString("yyyy-MM-dd HH:mm") : "";
                return (run.Trigger == "file-change" ? "文件触发预演" : run.DryRun ? "预演" : "执行") +
                    " · " + state + time + (scoped ? " · 回执 " + run.Id : "");
            }
        }
    }
}
