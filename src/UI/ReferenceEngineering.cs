using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.Fs;
using DeskBox.UI.Views;

namespace DeskBox.UI
{
    public partial class ReferenceWorkspace
    {
        private Control BuildEngineeringDashboard()
        {
            var page = Page("工程驾驶舱", "当前项目的待办、现场问题与交付进度");
            var toolbar = Toolbar();
            _dashboardNotifications = Button("通知", () => ShowLegacy("notifications"), false, 90);
            _dashboardNotifications.Name = "dashboard-notifications-open";
            SetPageActions(page, Button("项目中心", () => Navigate("projects")),
                Button("AI 工程助手", () => Navigate("ai")), _dashboardNotifications);
            toolbar.AutoScroll = false;
            toolbar.WrapContents = true;
            toolbar.AutoSize = true;
            toolbar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            AddEngineeringLaunchers(toolbar);
            toolbar.Controls.Add(Button("工程启动台", () => Navigate("operations"), false, 110));

            var scroll = new Panel { Name = "dashboard-content", AutoScroll = true };
            var grid = new Panel { Dock = DockStyle.Top };
            scroll.Controls.Add(grid);
            var totalValues = new Label[3];
            var totals = new TableLayoutPanel { Name = "dashboard-totals", ColumnCount = 3, RowCount = 1,
                BackColor = _p.PanelAlt, Margin = Padding.Empty };
            totals.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            string[] totalNames = { "到期及近七日待办", "未关闭现场问题", "阶段加权进度" };
            for (int i = 0; i < totalNames.Length; i++)
            {
                totals.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
                var cell = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty,
                    Padding = new Padding(WorkbenchPixels(12), 0, 0, 0) };
                var value = TextLabel("—", 17, true);
                value.Dock = DockStyle.Left;
                value.Width = TextRenderer.MeasureText(value.Text, value.Font).Width + WorkbenchPixels(4);
                value.TextChanged += delegate { value.Width = TextRenderer.MeasureText(value.Text, value.Font).Width + WorkbenchPixels(4); };
                value.AccessibleName = totalNames[i];
                value.TextAlign = ContentAlignment.MiddleLeft;
                var caption = TextLabel(totalNames[i], 9.5f, false, _p.TextDim);
                caption.Dock = DockStyle.Fill;
                caption.TextAlign = ContentAlignment.MiddleLeft;
                caption.Padding = new Padding(WorkbenchPixels(6), 0, 0, 0);
                cell.Controls.Add(caption);
                cell.Controls.Add(value);
                totals.Controls.Add(cell, i, 0);
                totalValues[i] = value;
            }

            var tasks = BuildDashboardSection("task", "tasks", "今日与近期待办", "查看任务", "tasks",
                new[] { "任务", "截止", "优先级" }, new[] { 350, 180, 50 });
            var issues = BuildDashboardSection("issue", "issues", "未关闭问题", "查看现场事件", "incidents",
                new[] { "事件", "设备", "状态" }, new[] { 415, 125, 60 });
            var files = BuildDashboardSection("files", "files", "最近变更文件", "查看工程资料", "search",
                new[] { "工程文件", "修改时间" }, new[] { 350, 225 });
            var recent = BuildDashboardSection("activity", "activity", "最近工作", null, null,
                new[] { "最近工作", "时间" }, new[] { 350, 225 });
            string displayedProject = null;
            tasks.List.RowActivated += delegate
            {
                if (tasks.List.SelectedRow != null)
                    OpenDashboardRecord(displayedProject, "tasks", (string)tasks.List.SelectedRow.Tag);
            };
            issues.List.RowActivated += delegate
            {
                if (issues.List.SelectedRow != null)
                    OpenDashboardRecord(displayedProject, "incidents", (string)issues.List.SelectedRow.Tag);
            };
            files.List.RowActivated += delegate
            {
                if (files.List.SelectedRow != null)
                    OpenDashboardRecord(displayedProject, "file", (string)files.List.SelectedRow.Tag);
            };
            recent.List.RowActivated += delegate
            {
                var target = recent.List.SelectedRow == null ? null : recent.List.SelectedRow.Tag as Tuple<string, string>;
                if (target != null) OpenDashboardRecord(displayedProject, target.Item1, target.Item2);
            };

            var progress = BuildDashboardSummary("工程进度");
            var environment = BuildDashboardSummary("工作建议与服务状态");
            var cards = new[] { tasks.Panel, issues.Panel, files.Panel, progress.Item1, recent.Panel, environment.Item1 };
            grid.Controls.Add(totals);
            grid.Controls.AddRange(cards);
            bool layingOut = false;
            int lastWidth = 0;
            Action layoutCards = () =>
            {
                if (layingOut || grid.ClientSize.Width == 0) return;
                layingOut = true;
                grid.SuspendLayout();
                try
                {
                    lastWidth = grid.ClientSize.Width;
                    int gap = WorkbenchPixels(DesignTokens.Space12);
                    bool twoColumns = lastWidth >= WorkbenchPixels(690);
                    int leftWidth = twoColumns ? (lastWidth - gap) * 58 / 100 : lastWidth;
                    int rightWidth = lastWidth - gap - leftWidth;
                    totals.SetBounds(0, 0, lastWidth, Math.Max(WorkbenchPixels(46), totalValues[0].Font.Height + gap));
                    int left = totals.Bottom + gap, right = left;
                    for (int i = 0; i < cards.Length; i++)
                    {
                        var card = cards[i];
                        if (twoColumns && i % 2 == 1)
                        {
                            card.SetBounds(leftWidth + gap, right, rightWidth, card.Height);
                            right += card.Height + gap;
                        }
                        else
                        {
                            card.SetBounds(0, left, leftWidth, card.Height);
                            left += card.Height + gap;
                        }
                    }
                    grid.Height = Math.Max(left, right);
                }
                finally { grid.ResumeLayout(); layingOut = false; }
            };
            grid.SizeChanged += delegate { if (grid.ClientSize.Width != lastWidth) layoutCards(); };
            foreach (var section in new[] { tasks, issues, files, recent })
                section.DetailChanged += layoutCards;

            _reload["home"] = delegate
            {
                var scope = _projects.Context;
                displayedProject = scope == null ? null : scope.Id;
                var project = CurrentProject();
                var scopedTasks = _store.Tasks.Where(task => scope != null && scope.IncludesTask(task)).ToArray();
                var events = _sync.Incidents.Where(item => scope != null && item.ProjectId == scope.Id).ToArray();
                var open = scopedTasks.Where(task => !task.Done).ToArray();
                var pending = open.Where(task => TaskDate(task) <= DateTime.Today.AddDays(7))
                    .OrderBy(TaskDate).ThenByDescending(task => task.Priority == "high").ToArray();
                var openIssues = events.Where(item => item.Status != "closed").OrderByDescending(item => item.UpdatedAt).ToArray();
                var stepData = project == null ? null : project.ValidationSteps;
                bool hasProgress = project != null && ((stepData != null && stepData.Count > 0)
                    || (project.StageProgress != null && project.StageProgress.Any(stage => stage.Value > 0)));
                totalValues[0].Text = scope == null ? "—" : pending.Length.ToString();
                totalValues[1].Text = scope == null ? "—" : openIssues.Length.ToString();
                totalValues[2].Text = hasProgress ? ValidationProgress.Display(project) : "—";
                progress.Item2.Text = scope == null ? "请在项目中心选择项目或绑定工程目录。"
                    : "阶段 " + ValueOr(scope.Stage) + "   ·   版本 " + ValueOr(scope.Version)
                       + "\r\n加权进度 " + (hasProgress ? ValidationProgress.Display(project) : "待录入")
                       + "\r\n当前任务 " + ValueOr(DashboardSingleLine(scopedTasks.Where(task => task.Id == scope.CurrentTaskId)
                           .Select(task => task.Title).FirstOrDefault()));

                var index = FileIndex.Instance;
                var paths = ScopedFiles(scope, scope == null ? null : scope.Root, null, 8);
                var local = _providers == null ? null : _providers.DefaultProvider;
                var ai = local == null ? "本地检索" : scope != null && !scope.PermitsModel(local) ? "本地检索" : "模型已配置";
                string next = scope == null ? "选择工程项目" : !Directory.Exists(scope.Root) ? "检查工程目录"
                    : pending.Length > 0 ? "优先处理 " + pending[0].Title
                    : openIssues.Length > 0 ? "复核未关闭现场事件" : !hasProgress ? "录入验证进度" : "检查项目资料与交付项";
                environment.Item2.Text = DashboardSingleLine(next) + "\r\nAI " + ai + "   ·   文件索引 " + index.State + "\r\n"
                    + (_sync.Running ? "局域网同步运行中" : "局域网同步未启动") + "   ·   "
                    + (_cloud.Connected ? "云同步在线" : "云同步未连接");
                var overdue = pending.Count(task => TaskDate(task) < DateTime.Today);
                var today = pending.Count(task => TaskDate(task) == DateTime.Today);
                string taskState = scope == null ? "选择项目后查看任务"
                    : pending.Length == 0 ? open.Length == 0 ? "当前项目没有待办" : "近 7 日无到期任务 · 仍有 " + open.Length + " 项待办"
                    : overdue + " 项逾期 · " + today + " 项今日到期 · " + (pending.Length - overdue - today) + " 项即将到期";
                string issueState = scope == null ? "选择项目后查看现场事件"
                    : openIssues.Length == 0 ? "当前项目无未关闭问题" : openIssues.Length + " 项待跟进";
                string filesState = scope == null ? "选择项目后查看文件"
                    : !Directory.Exists(scope.Root) ? "项目目录不可访问"
                    : index.IsIndexing ? "索引更新中" : paths.Length == 0 ? "索引暂无工程文件" : "双击或按 Enter 打开源文件";
                tasks.Show(taskState, scope != null, pending.Take(10).Select(task => new ListRow
                {
                    Cells = new[] { DashboardSingleLine(task.Title), task.Due, task.Priority == "high" ? "高" : task.Priority == "low" ? "低" : "普通" },
                    Tip = task.Title, Tag = task.Id
                }).ToList());
                issues.Show(issueState, scope != null, openIssues.Take(10).Select(item => new ListRow
                {
                    Cells = new[] { DashboardSingleLine(item.Description), DashboardSingleLine(item.Equipment), IncidentsView.StateText(item.Status) },
                    Tip = item.Description, Tag = item.Id
                }).ToList());
                files.Show(filesState, scope != null, paths.Select(path => new ListRow
                    { Cells = new[] { path.Name, TimeText(path.Mtime) }, Tag = path.Path, Tip = path.Path }).ToList());
                var activity = scopedTasks.Where(task => task.Done && task.DoneAt > 0).Select(task => Tuple.Create(task.DoneAt, "完成任务 · " + task.Title, "tasks", task.Id))
                    .Concat(events.Where(item => item.UpdatedAt > 0).Select(item => Tuple.Create(item.UpdatedAt, "更新事件 · " + item.Description, "incidents", item.Id)))
                    .Concat((stepData ?? new List<ValidationStep>()).Where(step => step.UpdatedAt > 0).Select(step => Tuple.Create(step.UpdatedAt, "更新验证 · " + step.Name, "validation", "")))
                    .Concat(_library.Recent.Where(item => scope != null && scope.IncludesPath(item.Path)).Take(8)
                        .Select(item => Tuple.Create(item.LastOpenAt, "打开文件 · " + Path.GetFileName(item.Path), "file", item.Path)))
                    .OrderByDescending(item => item.Item1).Take(8).ToArray();
                string recentState = scope == null ? "选择项目后查看历史"
                    : activity.Length == 0 ? "记录任务、事件或验证后会在这里显示" : "来自任务、事件、验证和文件操作";
                recent.Show(recentState, scope != null, activity.Select(item => new ListRow
                    { Cells = new[] { DashboardSingleLine(item.Item2), TimeText(item.Item1) }, Tag = Tuple.Create(item.Item3, item.Item4), Tip = item.Item2 }).ToList());
                layoutCards();
            };
            AddMain(page, scroll, toolbar);
            return page;
        }

        private void OpenDashboardRecord(string projectId, string route, string recordId)
        {
            var scope = _projects.Context;
            if (scope == null || scope.Id != projectId)
            {
                _status.Text = "项目已切换。请在当前项目重新选择记录。";
                return;
            }
            if (route == "file")
            {
                if (scope.CanAccessPath(recordId)) OpenPath(recordId);
                else _status.Text = "当前项目无法访问该文件。";
                return;
            }
            Navigate(route);
            ViewBase view;
            if (!_serviceViews.TryGetValue(route, out view)) return;
            var tasks = view as TasksView;
            if (tasks != null) tasks.RevealRecord(recordId);
            var incidents = view as IncidentsView;
            if (incidents != null) incidents.RevealRecord(recordId);
        }

        private Tuple<Panel, Label> BuildDashboardSummary(string title)
        {
            var body = TextLabel("", DesignTokens.Caption, false, _p.Text);
            body.Dock = DockStyle.Fill;
            Label unused;
            var card = OperationsPanel(title, "", body, out unused);
            unused.Visible = false;
            card.Dock = DockStyle.None;
            card.Padding = new Padding(WorkbenchPixels(DesignTokens.Space12));
            var heading = card.Controls.OfType<Label>().Single(label => label != body && label != unused);
            card.Height = heading.Height + body.Font.Height * 4 + card.Padding.Vertical;
            return Tuple.Create(card, body);
        }

        private DashboardSection BuildDashboardSection(string panelName, string listName, string title, string action,
            string route, string[] columns, int[] widths)
        {
            int padding = WorkbenchPixels(DesignTokens.Space12);
            var panel = new ReferenceCard(_p) { Name = "dashboard-" + panelName + "-card", Padding = new Padding(padding) };
            var heading = TextLabel(title, DesignTokens.BodySm, true);
            heading.TextAlign = ContentAlignment.MiddleLeft;
            heading.Dock = DockStyle.Fill;
            var header = new Panel { Dock = DockStyle.Top, TabIndex = 0, Height = Math.Max(WorkbenchPixels(34), heading.Font.Height + 6) };
            header.Controls.Add(heading);
            DarkButton open = null;
            if (!string.IsNullOrEmpty(action))
            {
                open = Button(action, () => Navigate(_projects.Context == null ? "projects" : route));
                open.Name = "dashboard-" + panelName + "-open";
                open.Font = FontOf(DesignTokens.Caption);
                open.Dock = DockStyle.Right;
                header.Controls.Add(open);
                heading.BringToFront();
            }
            var hint = TextLabel("", DesignTokens.Caption, false, _p.TextDim);
            hint.Dock = DockStyle.Top;
            hint.TextAlign = ContentAlignment.MiddleLeft;
            hint.Height = Math.Max(WorkbenchPixels(26), hint.Font.Height + 6);
            var list = List(columns, widths);
            list.Name = "dashboard-" + listName;
            list.AccessibleName = title;
            list.ShowRowToolTips = false;
            list.ScaleHeaderWithFont = true;
            list.ShowKeyboardFocus = true;
            list.Dock = DockStyle.Top;
            list.TabIndex = 1;
            list.Font = FontOf(DesignTokens.Caption);
            list.RowHeight = Math.Max(WorkbenchPixels(31), list.Font.Height + 10);
            var detail = new TextBox { Name = list.Name + "-detail", AccessibleName = title + "详情", Dock = DockStyle.Fill,
                ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Font = list.Font,
                BackColor = _p.PanelAlt, ForeColor = _p.Text, BorderStyle = BorderStyle.None };
            list.SelectionChanged += delegate
            {
                detail.Text = list.SelectedRow == null ? "使用方向键选择记录，查看完整内容。"
                    : (list.SelectedRow.Tip ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine);
            };
            Panel detailShell = new Panel { Dock = DockStyle.Fill, TabIndex = 2, Padding = new Padding(0, WorkbenchPixels(DesignTokens.Space8), 0, 0) };
            detailShell.Controls.Add(detail);
            panel.Controls.AddRange(new Control[] { detailShell, list, hint, header });
            return new DashboardSection(panel, list, detailShell, hint, header, open, action, detail.Font.Height * 3);
        }

        private static string DashboardSingleLine(string value)
        {
            return (value ?? "").Replace("\r\n", " · ").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }

        private sealed class DashboardSection
        {
            internal readonly Panel Panel;
            internal readonly DarkList List;
            private readonly Panel _detail, _header;
            private readonly Label _hint;
            private readonly DarkButton _open;
            private readonly string _action;
            private readonly int _detailHeight;
            internal event Action DetailChanged;
            private bool _loading;

            internal DashboardSection(Panel panel, DarkList list, Panel detail, Label hint, Panel header, DarkButton open,
                string action, int detailHeight)
            {
                Panel = panel;
                List = list;
                _detail = detail;
                _hint = hint;
                _header = header;
                _open = open;
                _action = action;
                _detailHeight = detailHeight;
                List.SelectionChanged += delegate { if (!_loading) FitDetail(); };
                List.GotFocus += delegate { if (List.SelectedIndex < 0 && List.RowCount > 0) List.SelectIndex(0); };
            }

            private void FitDetail()
            {
                bool showDetail = List.SelectedRow != null;
                _detail.Visible = showDetail;
                int height = Panel.Padding.Vertical + _header.Height + _hint.Height + List.Height
                    + (showDetail ? _detailHeight + _detail.Padding.Vertical : 0);
                if (Panel.Height == height) return;
                Panel.Height = height;
                if (DetailChanged != null) DetailChanged();
            }

            internal void Show(string hint, bool hasProject, List<ListRow> rows)
            {
                bool showList = rows.Count > 0;
                Panel.SuspendLayout();
                _loading = true;
                try
                {
                    _hint.Text = hint;
                    if (_open != null)
                    {
                        _open.Text = hasProject ? _action : "选择项目";
                        _open.Width = TextRenderer.MeasureText(_open.Text, _open.Font).Width + Panel.Padding.Horizontal;
                    }
                    var selected = List.SelectedRow;
                    int selectedIndex = selected == null ? -1 : rows.FindIndex(row => Equals(row.Tag, selected.Tag) && row.Tip == selected.Tip);
                    List.Height = showList ? List.HeaderHeight + List.RowHeight * Math.Min(6, rows.Count) : 0;
                    List.SetRows(rows);
                    List.Visible = showList;
                    if (selectedIndex >= 0) List.SelectIndex(selectedIndex);
                    FitDetail();
                }
                finally { _loading = false; Panel.ResumeLayout(); }
            }
        }

        private static DateTime TaskDate(TaskItem task)
        {
            DateTime value;
            return DateTime.TryParseExact(task.Due, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out value) ? value : DateTime.MaxValue;
        }

        private static string ValueOr(string value) { return string.IsNullOrWhiteSpace(value) ? "未设置" : value; }

        private static FileEntry[] ScopedFiles(ProjectContext scope, string path, string[] extensions, int limit)
        {
            if (scope == null || !scope.CanAccessPath(path)) return new FileEntry[0];
            if (File.Exists(path))
            {
                var info = new FileInfo(path);
                if (extensions != null && !extensions.Contains(info.Extension, StringComparer.OrdinalIgnoreCase)) return new FileEntry[0];
                return new[] { new FileEntry { Path = info.FullName, Name = info.Name, Ext = info.Extension,
                    Size = info.Length, Mtime = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds() } };
            }
            if (!Directory.Exists(path)) return new FileEntry[0];
            var query = new SearchQuery { Kind = "file", Limit = limit, SortBy = "mtime", SortDesc = true, PathFilter = scope.IncludesPath };
            query.Roots.Add(path);
            if (extensions != null) query.Exts.AddRange(extensions);
            return FileIndex.Instance.Search(query).Hits.Select(hit => hit.Entry)
                .Where(file => scope.CanAccessPath(file.Path) && File.Exists(file.Path)).ToArray();
        }

        private Control BuildProjectContext()
        {
            var page = Page("工程上下文", "为当前项目绑定资料目录、版本与工程权限");
            var toolbar = Toolbar();
            var edit = Button("编辑项目上下文", EditProjectContext, true, 170);
            toolbar.Controls.Add(edit);
            var tags = Button("统一工程 Tag…", () => EngineeringDataForm.Open(FindForm(), () => _projects.Context), false, 160);
            tags.Name = "project-tag-center";
            toolbar.Controls.Add(tags);
            toolbar.Controls.Add(Button("仪表资产…", () => InstrumentRegisterForm.Open(FindForm(), () => _projects.Context), false, 112));
            var data = List(new[] { "项目属性", "当前值" }, new[] { 190, 710 });
            data.Name = "project-context-properties";
            _reload["project-context"] = delegate
            {
                var scope = _projects.Context;
                edit.Enabled = tags.Enabled = scope != null;
                if (scope == null)
                {
                    data.SetRows(new List<ListRow> { new ListRow { Cells = new[] { "项目", "请在项目中心创建或选择工程" } } });
                    return;
                }
                var task = _store.Tasks.FirstOrDefault(item => item.Id == scope.CurrentTaskId && scope.IncludesTask(item));
                var rows = new[]
                {
                    new[] { "项目 ID", scope.Id }, new[] { "项目名称", scope.Name },
                    new[] { "客户", scope.Customer }, new[] { "设备", scope.Equipment },
                    new[] { "系统", string.IsNullOrWhiteSpace(scope.System) ? scope.Kind : scope.System },
                    new[] { "阶段", scope.Stage }, new[] { "工程版本", scope.Version },
                    new[] { "当前任务", task == null ? "" : task.Title }, new[] { "工程根目录", scope.Root },
                    new[] { "PLC 工程与导出资料", scope.PlcPath }, new[] { "DCS 导出资料", scope.DcsPath },
                    new[] { "验证资料", scope.ValidationPath },
                    new[] { "外部 AI", scope.AllowExternalAi ? "允许按设置使用外部模型" : "仅允许本机模型" }
                };
                data.SetRows(rows.Select(row => new ListRow { Cells = new[] { row[0], ValueOr(row[1]) }, Tip = row[1] }).ToList());
            };
            AddMain(page, data, toolbar);
            return page;
        }

        private void EditProjectContext()
        {
            var scope = _projects.Context;
            if (scope == null) return;
            using (var dialog = new Form { Text = "工程上下文 · " + scope.Name, StartPosition = FormStartPosition.CenterParent,
                BackColor = _p.Bg, ForeColor = _p.Text, Size = new Size(745, 465), MinimumSize = new Size(545, 390), AutoScaleMode = AutoScaleMode.Dpi })
            {
                var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(14) };
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                string[] labels = { "工程阶段", "工程版本", "PLC 资料路径", "DCS 资料路径", "验证资料目录" };
                string[] values = { scope.Stage, scope.Version, scope.PlcPath, scope.DcsPath, scope.ValidationPath };
                var inputs = new TextBox[labels.Length];
                for (int i = 0; i < labels.Length; i++)
                {
                    table.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
                    var label = TextLabel(labels[i]);
                    label.Dock = DockStyle.Fill;
                    table.Controls.Add(label, 0, i);
                    inputs[i] = new TextBox { Text = values[i], AccessibleName = labels[i], Dock = DockStyle.Fill,
                        ForeColor = _p.Text, BackColor = _p.PanelAlt, Font = FontOf(10) };
                    table.Controls.Add(inputs[i], 1, i);
                }
                var tasks = _store.Tasks.Where(scope.IncludesTask).ToArray();
                var task = new DarkSelect(new[] { "未设置" }.Concat(tasks.Select(item => item.Title)).ToArray())
                    { Dock = DockStyle.Fill, Palette = _p, AccessibleName = "当前任务" };
                task.SelectedIndex = Array.FindIndex(tasks, item => item.Id == scope.CurrentTaskId) + 1;
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
                table.Controls.Add(TextLabel("当前任务"), 0, labels.Length);
                table.Controls.Add(task, 1, labels.Length);
                var external = new CheckBox { Text = "允许向已配置的外部 AI 发送本项目对话和获授权资料",
                    Checked = scope.AllowExternalAi, AutoSize = true };
                table.Controls.Add(external, 1, labels.Length + 1);
                var status = TextLabel("资料路径需在项目根目录内。文件读取仍受 AI 文件权限控制。", 9, false, _p.TextDim);
                status.Dock = DockStyle.Bottom;
                status.Height = 38;
                var footer = Toolbar();
                footer.Dock = DockStyle.Bottom;
                var save = Button("保存", delegate
                {
                    try
                    {
                        _projects.SaveContext(scope.Id, inputs[0].Text, inputs[2].Text, inputs[3].Text, inputs[4].Text,
                            inputs[1].Text, task.SelectedIndex <= 0 ? "" : tasks[task.SelectedIndex - 1].Id, external.Checked);
                        dialog.DialogResult = DialogResult.OK;
                    }
                    catch (Exception error) { status.Text = error.Message; }
                }, true, 95);
                footer.Controls.Add(save);
                footer.Controls.Add(new Button { Text = "取消", Width = 95, Height = 34, DialogResult = DialogResult.Cancel });
                dialog.Controls.Add(table);
                dialog.Controls.Add(footer);
                dialog.Controls.Add(status);
                dialog.ShowDialog(this);
            }
        }

        private Control BuildDcsStudio()
        {
            var page = Page("DCS Studio", "DeltaV 项目导出资料 · 本地只读预览");
            var toolbar = Toolbar();
            toolbar.Controls.Add(Button("设置资料目录", () => Navigate("project-context"), true, 142));
            toolbar.Controls.Add(Button("启动 DeltaV", () => LaunchEngineeringTool("DeltaV"), false, 130));
            toolbar.Controls.Add(Button("刷新索引", () => FileIndex.Instance.Rebuild(), false, 114));
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 39));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 61));
            var documentList = List(new[] { "导出资料", "修改时间" }, new[] { 240, 160 });
            documentList.Name = "dcs-project-files";
            var analyze = Button("解析与比较…", () =>
            {
                var selectedRow = documentList.SelectedRow;
                var chosen = selectedRow == null ? null : selectedRow.Tag as string;
                if (chosen != null && !string.Equals(Path.GetExtension(chosen), ".fhx", StringComparison.OrdinalIgnoreCase)) chosen = null;
                EngineeringDataForm.Open(FindForm(), () => _projects.Context, chosen, "DCS Studio");
            }, true, 139);
            analyze.Name = "dcs-structured-analysis";
            toolbar.Controls.Add(analyze);
            var historian = Button("PI/UFL 分析…", () =>
            {
                var selected = documentList.SelectedRow;
                var file = selected == null ? null : selected.Tag as string;
                if (file != null && !new[] { ".csv", ".tsv", ".dat", ".ufl", ".ini" }.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                    file = null;
                EngineeringDataForm.Open(FindForm(), () => _projects.Context, file, "PI/UFL");
            }, false, 135);
            historian.Name = "dcs-historian-open";
            toolbar.Controls.Add(historian);
            var preview = new RichTextBox { Dock = DockStyle.Fill, BackColor = _p.CardBg, ForeColor = _p.Text,
                ReadOnly = true, DetectUrls = false, WordWrap = false, BorderStyle = BorderStyle.None, Font = FontOf(10), Name = "dcs-export-preview" };
            Label listHint, previewHint;
            grid.Controls.Add(OperationsPanel("项目导出文件", "", documentList, out listHint), 0, 0);
            grid.Controls.Add(OperationsPanel("原文预览", "", preview, out previewHint), 1, 0);
            int revision = 0;
            string displayedPath = null;
            string previousProject = null;
            FileEntry[] displayedFiles = new FileEntry[0];
            documentList.RowActivated += async delegate
            {
                var row = documentList.SelectedRow;
                var scope = _projects.Context;
                var path = row == null ? null : row.Tag as string;
                if (scope == null || !scope.CanAccessPath(path)) return;
                int current = ++revision;
                displayedPath = path;
                previewHint.Text = Path.GetFileName(path);
                preview.Clear();
                try
                {
                    string text = await Task.Run(() => ReadDcsText(path));
                    if (current == revision && !preview.IsDisposed && scope.SameScope(_projects.Context)) preview.Text = text;
                }
                catch (Exception error)
                {
                    if (current == revision && !preview.IsDisposed) preview.Text = "读取失败：" + error.Message;
                }
            };
            _reload["dcs"] = delegate
            {
                var scope = _projects.Context;
                var root = scope == null ? null : string.IsNullOrEmpty(scope.DcsPath) ? scope.Root : scope.DcsPath;
                var entries = ScopedFiles(scope, root, new[] { ".fhx", ".csv", ".tsv", ".txt", ".log", ".xml", ".dat", ".ufl", ".ini" }, 250);
                string projectId = scope == null ? "" : scope.Id;
                var fileBefore = displayedFiles.FirstOrDefault(file => file.Path == displayedPath);
                var fileNow = entries.FirstOrDefault(file => file.Path == displayedPath);
                if (previousProject != projectId || displayedPath == null || fileNow == null || fileBefore == null || fileNow.Mtime != fileBefore.Mtime)
                {
                    revision++;
                    preview.Clear();
                    displayedPath = null;
                    previewHint.Text = "选择导出文件并按 Enter 查看前 64 Ki 字符";
                }
                bool needsRows = previousProject != projectId ||
                    !entries.Select(file => Tuple.Create(file.Path, file.Mtime)).SequenceEqual(
                        displayedFiles.Select(file => Tuple.Create(file.Path, file.Mtime)));
                previousProject = projectId;
                displayedFiles = entries;
                listHint.Text = scope == null ? "请选择工程项目" : entries.Length == 0
                    ? "没有可读取的导出文件 · 核对资料目录与索引" : entries.Length + " 个文件 · 双击或按 Enter 预览";
                if (needsRows)
                {
                    documentList.SetRows(entries.Select(file => new ListRow
                        { Cells = new[] { file.Name, TimeText(file.Mtime) }, Tag = file.Path, Tip = file.Path }).ToList());
                    if (displayedPath != null) documentList.SelectIndex(Array.FindIndex(entries, file => file.Path == displayedPath));
                }
            };
            AddMain(page, grid, toolbar);
            return page;
        }

        private static string ReadDcsText(string path)
        {
            const int limit = 64 * 1024;
            using (var reader = new StreamReader(path, new UTF8Encoding(false, true), true))
            {
                var buffer = new char[limit];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                if (Array.IndexOf(buffer, '\0', 0, count) >= 0) throw new InvalidDataException("文件包含二进制数据，请导出为带 BOM 的 Unicode 文本或 UTF-8。");
                return new string(buffer, 0, count) + (reader.Peek() < 0 ? "" : "\r\n\r\n仅显示文件开头 64 Ki 字符。");
            }
        }
    }
}
