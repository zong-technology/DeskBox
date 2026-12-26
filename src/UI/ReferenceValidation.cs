using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.UI.Views;

namespace DeskBox.UI
{
    public partial class ReferenceWorkspace
    {
        private Control BuildValidationCenter()
        {
            var page = Page("验证中心", "项目台账与阶段进度");
            var ledger = List(new[] { "台账", "记录数", "最近更新" }, new[] { 160, 80, 220 });
            ledger.Name = "validation-ledger";
            ledger.AccessibleName = "验证台账，按回车打开选中分区";
            ledger.ShowKeyboardFocus = ledger.ScaleHeaderWithFont = true;
            ledger.RowHeight = WorkbenchPixels(36);
            var types = new[] { typeof(ValidationRequirement), typeof(TestCase), typeof(TestExecution), typeof(Evidence), typeof(Deviation) };
            string[] labels = { "需求管理", "测试用例", "测试执行记录", "证据库", "偏差管理" };
            ProjectContext displayedScope = null;
            Action<Type> openLedger = type =>
            {
                if (_projects.Context == null) { Navigate("projects"); return; }
                if (type != null && (displayedScope == null || !displayedScope.SameScope(_projects.Context))) return;
                ValidationCenterForm.Open(this, () => _projects.Context, () => _store.Tasks, () => _sync.Incidents, "", type);
                RefreshCurrentPage();
            };
            var records = Button("打开验证工作台", () => openLedger(null), true);
            records.Name = "validation-workbench-open";
            var configure = Button("配置资料", () => Navigate("project-context"));
            SetPageActions(page, records, configure);

            var toolbar = Toolbar();
            toolbar.Controls.Add(Button("打开验证资料", delegate
            {
                var scope = _projects.Context;
                if (scope == null || !scope.CanAccessPath(scope.ValidationPath))
                    throw new InvalidOperationException("请先在工程上下文绑定验证目录。");
                OpenPath(scope.ValidationPath);
            }, false, 142));
            toolbar.Controls.Add(Button("验证模板", () => ShowLegacy("engineering", control =>
            {
                var toolkit = control as EngineeringToolkitView;
                if (toolkit != null) toolkit.SelectMode(3);
            })));
            var jump = Button("打开所选台账", delegate
            {
                if (ledger.SelectedRow != null) openLedger(ledger.SelectedRow.Tag as Type);
            });
            jump.Name = "validation-ledger-open";
            jump.Dock = DockStyle.Bottom;
            jump.Height = WorkbenchPixels(32);
            ledger.RowActivated += delegate { if (ledger.SelectedRow != null) openLedger(ledger.SelectedRow.Tag as Type); };
            ledger.SelectionChanged += delegate { jump.Enabled = ledger.SelectedRow != null; };
            var left = new Panel { Dock = DockStyle.Fill };
            left.Controls.Add(ledger);
            left.Controls.Add(jump);
            Label ledgerHint;
            var ledgerCard = OperationsPanel("验证台账", "", left, out ledgerHint);

            var stages = List(new[] { "阶段", "进度", "计划结束" }, new[] { 190, 72, 115 });
            stages.Name = "validation-stages";
            stages.AccessibleName = "已录入的验证阶段";
            stages.RowHeight = WorkbenchPixels(36);
            stages.ScaleHeaderWithFont = stages.ShowKeyboardFocus = true;
            var flow = new ValidationFlowControl(_p) { Dock = DockStyle.Fill, Name = "validation-flow", Visible = false };
            var empty = TextLabel("", 10, false, _p.TextDim);
            empty.Name = "validation-stage-empty";
            empty.Dock = DockStyle.Fill;
            empty.TextAlign = ContentAlignment.MiddleCenter;
            var stageBody = new Panel { Dock = DockStyle.Fill };
            var stageActions = Toolbar();
            stageActions.BackColor = _p.CardBg;
            bool showFlow = false;
            var edit = Button("录入验证进度", delegate
            {
                var project = CurrentProject();
                if (project == null) { Navigate("projects"); return; }
                using (var dialog = new ProjectProgressForm(_projects, project, _p)) dialog.ShowDialog(this);
                RefreshCurrentPage();
            }, false, 136);
            edit.Name = "validation-progress-edit";
            DarkButton toggle = null;
            toggle = Button("流程图", delegate
            {
                showFlow = !showFlow;
                stages.Visible = !showFlow;
                flow.Visible = showFlow;
                toggle.Text = showFlow ? "阶段列表" : "流程图";
            }, false, 94);
            toggle.Name = "validation-flow-toggle";
            stageActions.Controls.AddRange(new Control[] { edit, toggle });
            stageBody.Controls.AddRange(new Control[] { stages, flow, empty, stageActions });
            Label stageHint;
            var stageCard = OperationsPanel("阶段进度", "", stageBody, out stageHint);

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 0));
            grid.Controls.Add(ledgerCard, 0, 0);
            grid.Controls.Add(stageCard, 1, 0);
            Action arrange = delegate
            {
                bool stacked = grid.ClientSize.Width < WorkbenchPixels(690);
                grid.SuspendLayout();
                try
                {
                    grid.SetCellPosition(stageCard, new TableLayoutPanelCellPosition(stacked ? 0 : 1, stacked ? 1 : 0));
                    grid.ColumnStyles[0].Width = stacked ? 100 : 57;
                    grid.ColumnStyles[1].Width = stacked ? 0 : 43;
                    grid.RowStyles[0].Height = stacked ? 55 : 100;
                    grid.RowStyles[1].Height = stacked ? 45 : 0;
                    ledgerCard.Margin = stacked ? new Padding(0, 0, 0, WorkbenchPixels(8)) : new Padding(0, 0, WorkbenchPixels(10), 0);
                    stageCard.Margin = Padding.Empty;
                }
                finally { grid.ResumeLayout(); }
            };
            grid.SizeChanged += delegate { arrange(); };
            var service = new ValidationService();
            CancellationTokenSource reading = null;
            page.Disposed += delegate { if (reading != null) reading.Cancel(); };
            _reload["validation"] = async delegate
            {
                if (reading != null) reading.Cancel();
                var scope = _projects.Context;
                var project = CurrentProject();
                bool same = displayedScope != null && displayedScope.SameScope(scope);
                if (!same) showFlow = false;
                Type selected = same && ledger.SelectedRow != null ? ledger.SelectedRow.Tag as Type : null;
                displayedScope = scope;
                ledger.SetRows(new List<ListRow>());
                records.Text = project == null ? "选择工程项目" : "打开验证工作台";
                var steps = project == null ? null : project.ValidationSteps;
                bool hasSteps = steps != null && steps.Count > 0;
                if (!hasSteps) showFlow = false;
                stages.SetRows(hasSteps ? steps.Select(step => new ListRow { Cells = new[] { step.Name,
                    step.Percent.HasValue ? step.Percent.Value.ToString("0.#") + "%" : "不适用",
                    string.IsNullOrWhiteSpace(step.End) ? "—" : step.End } }).ToList() : new List<ListRow>());
                toggle.Enabled = hasSteps;
                toggle.Text = showFlow ? "阶段列表" : "流程图";
                edit.Text = project == null ? "选择项目" : "录入验证进度";
                flow.SetProject(project);
                flow.Visible = hasSteps && showFlow;
                stages.Visible = hasSteps && !showFlow;
                empty.Visible = !hasSteps;
                empty.Text = project == null ? "选择项目后可查看验证进度。" : "尚未录入阶段进度\r\n可从“录入验证进度”填写节点和日期。";
                stageHint.Text = hasSteps ? steps.Count + " 个阶段 · 加权进度 " + ValidationProgress.Display(project) : "阶段节点与计划日期";
                ledgerHint.Text = scope == null ? "选择项目后查看台账。" : "正在读取项目台账…";
                ledger.Visible = scope != null;
                jump.Visible = scope != null;
                if (scope == null) return;
                var request = new CancellationTokenSource();
                reading = request;
                try
                {
                    var snapshot = await Task.Run(() => service.Read(scope, request.Token), request.Token);
                    if (request.IsCancellationRequested || page.IsDisposed || !scope.SameScope(_projects.Context)) return;
                    ledger.SetRows(types.Select((type, index) =>
                    {
                        var entries = snapshot.Records.Where(record => record != null && record.GetType() == type).ToArray();
                        long last = entries.Select(record => record.UpdatedAt).DefaultIfEmpty(0).Max();
                        return new ListRow { Cells = new[] { labels[index], entries.Length.ToString(), TimeText(last) }, Tag = type };
                    }).ToList());
                    ledger.SelectIndex(Math.Max(0, Array.IndexOf(types, selected)));
                    ledgerHint.Text = snapshot.Recovered ? "正显示上一份可读取备份，可到验证工作台检查。" : scope.Name + " · 双击或按回车打开台账";
                }
                catch (OperationCanceledException ex) { AppLog.Write("warn", "silent", "ReferenceValidation.cs " + ex.Message); }
                catch (Exception error) { if (!request.IsCancellationRequested && !page.IsDisposed) ledgerHint.Text = "台账读取失败 · " + error.Message; }
                finally
                {
                    if (reading == request) reading = null;
                    request.Dispose();
                }
            };
            AddMain(page, grid, toolbar);
            return page;
        }
    }
}
