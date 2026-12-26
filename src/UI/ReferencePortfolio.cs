using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using DeskBox.Engineering;

namespace DeskBox.UI
{
    public partial class ReferenceWorkspace
    {
        private static readonly string[] PortfolioStages = { "Design", "DCS", "PLC", "HMI", "FAT", "SAT", "Validation", "Delivery" };

        private Control BuildPortfolio()
        {
            var page = Page("项目中心", "项目目录、里程碑与交付风险");
            var toolbar = Toolbar();
            toolbar.WrapContents = toolbar.AutoSize = true;
            toolbar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            toolbar.AutoScroll = false;
            var query = Input("名称、编号、客户、设备", WorkbenchPixels(210));
            query.Name = "portfolio-search";
            query.Height = WorkbenchPixels(34);
            query.Inner.AccessibleName = "按名称、编号、客户、设备或负责人搜索项目";
            query.TabStop = false;
            _railTips.SetToolTip(query, query.Inner.AccessibleName);
            query.UseDrawnPlaceholder = true;
            var kindFilter = new DarkSelect(new[] { "全部类型", "PLC", "DCS", "SCADA", "CSV", "仪表", "其他" })
                { Name = "portfolio-kind", AccessibleName = "项目类型", Palette = _p, Height = query.Height,
                    Margin = new Padding(0, 0, WorkbenchPixels(6), 0) };
            kindFilter.Width = kindFilter.MeasureItemsWidth() + WorkbenchPixels(4);
            var state = new DarkSelect(new[] { "未归档", "已置顶", "已归档", "全部状态" })
                { Name = "portfolio-state", AccessibleName = "项目状态", Palette = _p, Height = query.Height,
                    Margin = kindFilter.Margin };
            state.Width = state.MeasureItemsWidth() + WorkbenchPixels(4);
            var reset = Button("重置", () => { }, false, WorkbenchPixels(62));
            reset.Name = "portfolio-reset";
            var view = Button("详细表格", () => { }, false, WorkbenchPixels(92));
            view.Name = "portfolio-view";
            toolbar.Controls.AddRange(new Control[] { query, kindFilter, state, reset, view });
            var report = Button("当前项目工作报告…", () => ProjectWorkReportForm.Open(FindForm(), () => _projects.Context), false, 154);
            report.Name = "project-work-report-open";
            toolbar.Controls.Add(report);

            var metrics = new TableLayoutPanel { Dock = DockStyle.Top, Height = WorkbenchPixels(68), ColumnCount = 3, RowCount = 1 };
            metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var counts = new Label[3];
            var metricDetails = new Label[3];
            var titles = new[] { "进行中", "临近里程碑", "高风险项目" };
            for (int i = 0; i < titles.Length; i++)
            {
                metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
                var card = new ReferenceCard(_p) { Dock = DockStyle.Fill, Padding = new Padding(WorkbenchPixels(10), WorkbenchPixels(5), WorkbenchPixels(8), WorkbenchPixels(5)),
                    Margin = new Padding(0, 0, WorkbenchPixels(7), WorkbenchPixels(8)) };
                var value = TextLabel("", 17, true);
                value.AccessibleName = titles[i];
                value.Dock = DockStyle.Left;
                value.Width = WorkbenchPixels(40);
                value.TextChanged += delegate { value.Width = TextRenderer.MeasureText(value.Text, value.Font).Width + WorkbenchPixels(4); };
                value.TextAlign = ContentAlignment.MiddleLeft;
                var words = new Panel { Dock = DockStyle.Fill, Padding = new Padding(WorkbenchPixels(8), 0, 0, 0) };
                var heading = PortfolioLabel(titles[i], 10, true, WorkbenchPixels(25));
                var description = PortfolioLabel("", 9, false, WorkbenchPixels(22));
                words.Controls.Add(description);
                words.Controls.Add(heading);
                card.Controls.Add(words);
                card.Controls.Add(value);
                metrics.Controls.Add(card, i, 0);
                counts[i] = value;
                metricDetails[i] = description;
            }

            var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 69));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 31));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            EngineerWorkspace selected = CurrentProject();
            string currentId = null;
            bool detailed = false, loading = false;

            var table = new DarkList { Name = "portfolio-list", AccessibleName = "项目列表", Dock = DockStyle.Top,
                Palette = _p, CardSurface = true, InsetRows = true, AutoFitColumns = true, Font = FontOf(10),
                ShowKeyboardFocus = true, ScaleHeaderWithFont = true, MarkSelection = true, StackWithStatus = true };
            var pin = Button("置顶", () => {
                if (selected != null && !selected.Archived) _projects.TogglePin(selected.Id);
            }, false, WorkbenchPixels(90));
            pin.Name = "portfolio-pin";
            var archive = Button("归档", () => {
                if (selected == null) return;
                var target = selected;
                bool restore = target.Archived;
                _projects.SetArchived(target.Id, !restore);
                ShowActionStatus((restore ? "已恢复 · " : "已归档 · ") + target.Name);
            }, false, WorkbenchPixels(72));
            archive.Name = "portfolio-archive";
            var results = PortfolioLabel("", 11, true, 32);
            results.Name = "portfolio-results";
            results.TextAlign = ContentAlignment.MiddleLeft;
            results.Dock = DockStyle.Fill;
            var commands = new Panel { Dock = DockStyle.Top, Height = query.Height + WorkbenchPixels(6),
                Padding = new Padding(0, 0, 0, WorkbenchPixels(6)) };
            pin.Dock = archive.Dock = DockStyle.Right;
            pin.BackColor = archive.BackColor = Color.Transparent;
            var gap = new Panel { Dock = DockStyle.Right, Width = WorkbenchPixels(6) };
            commands.Controls.AddRange(new Control[] { results, pin, gap, archive });
            var chart = new Panel { Dock = DockStyle.Top, Height = 225, Name = "portfolio-stages", AccessibleName = "八阶段进度" };
            chart.Paint += delegate(object sender, PaintEventArgs args) { PaintPortfolioStages(args.Graphics, chart.ClientRectangle, selected); };
            var catalog = PortfolioPanel("项目组合与工程阶段");
            catalog.AutoScroll = true;
            catalog.Controls.Add(chart);
            var phaseTitle = PortfolioLabel("", 9, true, WorkbenchPixels(28));
            phaseTitle.TextAlign = ContentAlignment.MiddleLeft;
            catalog.Controls.Add(phaseTitle);
            catalog.Controls.Add(table);
            catalog.Controls.Add(commands);
            Action sizeCatalog = delegate
            {
                table.RowHeight = detailed ? Math.Max(WorkbenchPixels(33), table.Font.Height + WorkbenchPixels(8))
                    : table.Font.Height + FontOf(DesignTokens.Caption).Height + WorkbenchPixels(18);
                table.Height = Math.Max(1, Math.Min(detailed ? 4 : 3, table.RowCount)) * table.RowHeight + table.HeaderHeight;
                chart.Height = Math.Max(WorkbenchPixels(21), FontOf(9).Height + WorkbenchPixels(4)) * PortfolioStages.Length;
                catalog.AutoScrollMinSize = new Size(0, catalog.Padding.Vertical + commands.Height + table.Height +
                    (selected == null ? 0 : phaseTitle.Height + chart.Height));
                chart.Invalidate();
            };
            catalog.Resize += delegate { sizeCatalog(); };

            var details = PortfolioPanel("项目详情与风险");
            details.Name = "portfolio-details";
            bool? showDetails = null;
            bool detailsOpen = false;
            Action arrange = null;
            var inspector = Button("风险与交付", () => { showDetails = !detailsOpen; arrange(); });
            inspector.Name = "portfolio-details-toggle";
            SetPageActions(page, Button("新建项目", AddProject, true), inspector);
            arrange = delegate
            {
                detailsOpen = showDetails ?? columns.ClientSize.Width >= WorkbenchPixels(1010);
                columns.ColumnStyles[0].Width = detailsOpen ? 64 : 100;
                columns.ColumnStyles[1].Width = detailsOpen ? 36 : 0;
                details.Visible = detailsOpen;
                inspector.Text = detailsOpen ? "收起摘要" : "风险与交付";
            };
            columns.SizeChanged += delegate { arrange(); };
            // Keep a positive scroll viewport while the details column expands from zero.
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true,
                MinimumSize = new Size(SystemInformation.VerticalScrollBarWidth + 1, SystemInformation.HorizontalScrollBarHeight + 1) };
            var name = PortfolioLabel("", 12, true, WorkbenchPixels(36));
            var risk = PortfolioLabel("", 11, true, WorkbenchPixels(32));
            details.BackColorChanged += delegate { risk.ForeColor = IsHighRisk(selected) ? Views.TiaWorkbenchStyle.Error(_p) : _p.Text; };
            var milestone = PortfolioLabel("", 10, false, WorkbenchPixels(58));
            var delivery = PortfolioLabel("", 9, false, WorkbenchPixels(44));
            var notes = new RichTextBox { Dock = DockStyle.Top, Height = 72, ReadOnly = true,
                ScrollBars = RichTextBoxScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = _p.CardBg,
                ForeColor = _p.TextDim, Font = FontOf(9) };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
            var open = Button("查看项目详情", () => { if (selected != null) ShowProject(selected); }, false, WorkbenchPixels(120));
            var folder = Button("打开项目目录", () => { if (selected != null) OpenPath(selected.Root); }, false, WorkbenchPixels(120));
            open.BackColor = folder.BackColor = Color.Transparent;
            open.Height = folder.Height = query.Height;
            open.Margin = folder.Margin = new Padding(0, WorkbenchPixels(6), WorkbenchPixels(6), 0);
            actions.Controls.AddRange(new Control[] { open, folder });
            scroll.Controls.Add(notes);
            scroll.Controls.Add(delivery);
            scroll.Controls.Add(milestone);
            scroll.Controls.Add(risk);
            scroll.Controls.Add(name);
            details.Controls.Add(scroll);
            details.Controls.Add(actions);
            details.Controls.Add(PortfolioLabel("项目详情与风险", 12, true, WorkbenchPixels(31)));

            Action inspect = () =>
            {
                report.Enabled = _projects.Context != null;
                pin.Enabled = selected != null && !selected.Archived;
                pin.Text = pin.Enabled && selected.Pinned ? "取消置顶" : "置顶";
                archive.Enabled = selected != null;
                archive.Text = selected != null && selected.Archived ? "恢复" : "归档";
                _railTips.SetToolTip(archive, selected != null && selected.Archived ? "恢复到未归档列表" :
                    "取消置顶并移到已归档，保留工程文件和当前项目");
                phaseTitle.Visible = chart.Visible = selected != null;
                phaseTitle.Text = selected == null ? "" : "阶段进度 · " + selected.Name;
                name.Text = selected == null ? "请选择项目" : selected.Name;
                open.Enabled = folder.Enabled = selected != null;
                risk.Text = selected == null ? "" : PortfolioStatus(selected, currentId) + " · 风险 " + PortfolioRisk(selected.Risk);
                risk.ForeColor = IsHighRisk(selected) ? Views.TiaWorkbenchStyle.Error(_p) : _p.Text;
                var next = PortfolioMilestones(selected).OrderBy(item => item.Value).FirstOrDefault();
                milestone.Text = selected == null ? "" : next.Key == null ? "下一里程碑\r\n暂无未完成的有日期节点" :
                    "下一里程碑\r\n" + next.Key + " · " + next.Value.ToString("yyyy-MM-dd") +
                    (next.Value < DateTime.Today ? "（已逾期）" : "");
                delivery.Text = selected == null ? "" : "交付日期 " + (string.IsNullOrWhiteSpace(selected.Deadline) ? "未设置" : selected.Deadline) +
                    "\r\n负责人 " + (string.IsNullOrWhiteSpace(selected.Owner) ? "未设置" : selected.Owner);
                notes.Text = selected == null ? "" : "工程备注\r\n" +
                    (string.IsNullOrWhiteSpace(selected.Notes) ? "暂无备注" : selected.Notes);
                chart.AccessibleDescription = selected == null ? "" : string.Join("，", PortfolioStages.Select(stage =>
                {
                    var value = PortfolioStageValue(selected, stage);
                    return stage + " " + (value.HasValue ? value.Value.ToString("0.#") + "%" : "未记录");
                }));
                chart.Invalidate();
            };

            Action<int> resetFilters = index =>
            {
                loading = true;
                try { query.Text = ""; kindFilter.SelectedIndex = 0; state.SelectedIndex = index; }
                finally { loading = false; }
            };
            Action reload = () =>
            {
                if (loading) return;
                var projects = _projects.Items;
                var active = projects.Where(project => !project.Archived).ToList();
                DateTime today = DateTime.Today;
                counts[0].Text = active.Count(project =>
                {
                    var progress = ValidationProgress.Overall(project);
                    return progress.HasValue && progress.Value > 0 && progress.Value < 100;
                }).ToString("00");
                counts[1].Text = active.SelectMany(PortfolioMilestones)
                    .Count(item => item.Value >= today && item.Value <= today.AddDays(7)).ToString("00");
                counts[2].Text = active.Count(IsHighRisk).ToString("00");
                metricDetails[0].Text = "未归档 " + active.Count + " · 已归档 " + (projects.Count - active.Count);
                metricDetails[1].Text = "未来 7 天的未完成节点";
                metricDetails[2].Text = "高或严重风险";

                string term = query.Text.Trim();
                IEnumerable<EngineerWorkspace> scope = active;
                switch (state.SelectedIndex)
                {
                    case 1: scope = active.Where(project => project.Pinned); break;
                    case 2: scope = projects.Where(project => project.Archived); break;
                    case 3: scope = projects; break;
                }
                string kind = kindFilter.SelectedIndex <= 0 ? "" : kindFilter.SelectedText;
                var visible = scope.Where(project =>
                    (project.Kind ?? "").StartsWith(kind, StringComparison.OrdinalIgnoreCase) &&
                    (term.Length == 0 || (project.Name + " " + project.Number + " " + project.Customer + " " + project.Equipment + " " + project.Owner)
                        .IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                var current = CurrentProject();
                var nextId = current == null ? null : current.Id;
                if (currentId != nextId)
                {
                    currentId = nextId;
                    selected = current;
                    if (current != null && !visible.Any(project => project.Id == nextId))
                    {
                        resetFilters(current.Archived ? 2 : 0);
                        visible = projects.Where(project => project.Archived == current.Archived).ToList();
                    }
                }
                selected = visible.FirstOrDefault(project => selected != null && project.Id == selected.Id)
                    ?? visible.FirstOrDefault(project => project.Id == currentId) ?? visible.FirstOrDefault();
                table.ShowHeader = detailed;
                table.StackFirstTwoCells = !detailed;
                table.SetColumns(new[] { "项目", "状态", "类型", "负责人", "进度", "交付" }, new[] { 270, 150, 70, 105, 75, 115 });
                results.Text = "项目 " + visible.Count + " / " + projects.Count + " · " + state.SelectedText;
                table.EmptyText = projects.Count == 0 ? "暂无项目，请先新建项目" :
                    term.Length > 0 || kindFilter.SelectedIndex > 0 ? "没有匹配项目，请重置筛选" :
                    state.SelectedIndex == 2 ? "暂无已归档项目" : state.SelectedIndex == 1 ? "暂无置顶项目" : "请切换至已归档查看项目";
                reset.Enabled = query.Text.Length > 0 || kindFilter.SelectedIndex > 0 || state.SelectedIndex != 0;
                loading = true;
                try
                {
                    table.SetRows(visible.Select(project => PortfolioRow(project, currentId, detailed)).ToList());
                    sizeCatalog();
                    table.SelectIndex(visible.IndexOf(selected));
                    if (selected == null) table.AccessibleDescription = table.EmptyText;
                }
                finally { loading = false; }
                inspect();
            };
            table.SelectionChanged += delegate
            {
                if (loading) return;
                selected = table.SelectedRow == null ? null : table.SelectedRow.Tag as EngineerWorkspace;
                inspect();
            };
            table.RowActivated += delegate { if (selected != null) ShowProject(selected); };
            // DarkList changes the highlighted row on right-click without raising SelectionChanged.
            table.RowContextMenu += delegate { table.SelectIndex(table.SelectedIndex); };
            query.Inner.TextChanged += delegate { reload(); };
            query.KeyPressed += (sender, e) =>
            {
                if (e.KeyCode == Keys.Escape) query.Text = "";
                else if (e.KeyCode == Keys.Down && selected != null) table.Focus();
                else return;
                e.SuppressKeyPress = true;
            };
            kindFilter.SelectedIndexChanged += delegate { reload(); };
            state.SelectedIndexChanged += delegate { reload(); };
            reset.Click += delegate { resetFilters(0); reload(); query.Inner.Focus(); };
            view.Click += delegate { detailed = !detailed; view.Text = detailed ? "项目卡片" : "详细表格"; reload(); };

            columns.Controls.Add(catalog, 0, 0);
            columns.Controls.Add(details, 1, 0);
            arrange();
            var body = new Panel { Dock = DockStyle.Fill };
            body.Controls.Add(columns);
            body.Controls.Add(metrics);
            _reload["projects"] = reload;
            AddMain(page, body, toolbar);
            return page;
        }

        private static string PortfolioStatus(EngineerWorkspace project, string currentId)
        {
            return (project.Id == currentId ? "当前 · " : "") + (project.Archived ? "已归档" : project.Pinned ? "已置顶" : "未置顶");
        }

        private static ListRow PortfolioRow(EngineerWorkspace project, string currentId, bool detailed)
        {
            string status = PortfolioStatus(project, currentId);
            string progress = ValidationProgress.RecordedDisplay(project);
            string summary = string.Join("  ·  ", new[] { "进度 " + progress, "风险 " + PortfolioRisk(project.Risk),
                project.Kind, project.Number, project.Stage, project.Owner }.Where(value => !string.IsNullOrWhiteSpace(value)));
            return new ListRow {
                Cells = detailed ? new[] { project.Name, status, project.Kind, project.Owner, progress, project.Deadline }
                    : new[] { project.Name, summary, status },
                Tag = project, Tip = string.Join("\r\n", new[] { project.Name + " · " + status, summary,
                    project.Customer, project.Equipment, project.Root }.Where(value => !string.IsNullOrWhiteSpace(value)))
            };
        }

        private ReferenceCard PortfolioPanel(string name)
        {
            return new ReferenceCard(_p) { Name = name, Dock = DockStyle.Fill, Padding = new Padding(13),
                Margin = new Padding(0, 0, 10, 0) };
        }

        private Label PortfolioLabel(string text, float size, bool bold, int height)
        {
            var label = TextLabel(text, size, bold, bold ? _p.Text : _p.TextDim);
            label.Dock = DockStyle.Top;
            label.Height = height;
            return label;
        }

        private static bool IsHighRisk(EngineerWorkspace project)
        {
            return project != null && (string.Equals(project.Risk, "high", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(project.Risk, "critical", StringComparison.OrdinalIgnoreCase));
        }

        private static string PortfolioRisk(string risk)
        {
            switch ((risk ?? "").ToLowerInvariant())
            {
                case "low": return "低";
                case "medium": return "中";
                case "high": return "高";
                case "critical": return "严重";
                default: return "未设置";
            }
        }

        private static IEnumerable<KeyValuePair<string, DateTime>> PortfolioMilestones(EngineerWorkspace project)
        {
            if (project == null) yield break;
            DateTime date;
            if (project.ValidationSteps != null)
                foreach (var step in project.ValidationSteps)
                    if (step.Percent.HasValue && step.Percent.Value < 100 &&
                        DateTime.TryParseExact(step.End, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                        yield return new KeyValuePair<string, DateTime>(step.Name, date);
            if (ValidationProgress.Overall(project) != 100 &&
                DateTime.TryParseExact(project.Deadline, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                yield return new KeyValuePair<string, DateTime>("项目交付", date);
        }

        private static double? PortfolioStageValue(EngineerWorkspace project, string stage)
        {
            double value;
            return project != null && project.StageProgress != null && project.StageProgress.Any(pair => pair.Value > 0) &&
                project.StageProgress.TryGetValue(stage, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value) ? (double?)Math.Max(0, Math.Min(100, value)) : null;
        }

        private void PaintPortfolioStages(Graphics graphics, Rectangle area, EngineerWorkspace project)
        {
            int row = Math.Max(1, area.Height / PortfolioStages.Length);
            int start = Math.Min(96, area.Width / 4), width = Math.Max(0, area.Width - start - 68);
            var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            using (var track = new SolidBrush(_p.Line))
            using (var fill = new SolidBrush(_p.Accent))
                for (int i = 0; i < PortfolioStages.Length; i++)
                {
                    string stage = PortfolioStages[i];
                    var value = PortfolioStageValue(project, stage);
                    int y = i * row;
                    TextRenderer.DrawText(graphics, stage, FontOf(9), new Rectangle(4, y, Math.Max(1, start - 6), row), _p.TextDim, flags);
                    graphics.FillRectangle(track, start, y + row / 2, width, 5);
                    if (value.HasValue) graphics.FillRectangle(fill, start, y + row / 2, (int)(width * value.Value / 100), 5);
                    TextRenderer.DrawText(graphics, value.HasValue ? value.Value.ToString("0.#") + "%" : "—", FontOf(9),
                        new Rectangle(start + width + 6, y, 60, row), _p.TextDim, flags);
                }
        }
    }
}
