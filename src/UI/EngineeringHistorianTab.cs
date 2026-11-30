using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;

namespace DeskBox.UI
{
    internal sealed partial class EngineeringDataForm
    {
        private enum HistorianView { Raw, Summary, Diagnostics, Trend, TrendSamples, Configuration }

        private readonly TextBox historianPath = Input("工程内历史资料文件", 210);
        private readonly CheckBox historianHeader = new CheckBox { Text = "有表头", Checked = true, AutoSize = true };
        private readonly ComboBox historianSeparator = new ComboBox { Width = 77, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "字段分隔符" };
        private readonly ComboBox historianEncoding = new ComboBox { Width = 107, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "历史资料编码" };
        private readonly ComboBox historianView = new ComboBox { Width = 112, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "历史资料结果视图" };
        private readonly ListView historianRows = Grid("历史资料记录", "定位", "数据");
        private readonly TextBox historianDetails = Detail("历史数据分析详情");
        private readonly CheckedListBox historianSeries = new CheckedListBox { Dock = DockStyle.Left, Width = 166, CheckOnClick = true,
            AccessibleName = "趋势变量，可选最多三个" };
        private readonly HistorianPlot historianPlot = new HistorianPlot();
        private readonly Panel historianTrend = new Panel { Dock = DockStyle.Fill, Visible = false };
        private HistorianPreview historianPreview;
        private HistorianMapping historianMapping;
        private HistorianReport historianReport;
        private UflInspection uflInspection;
        private Button historianAnalyze, historianExport;
        private bool populatingHistorianSeries;

        private const string HistorianInstructions = "选择当前工程内的 CSV、TSV 或文本 DAT。设置分隔符和表头，预览后映射列并分析。"
            + "\r\n选择 .ini 或 .ufl 可检查字段和消息定义。";

        private TabPage CreateHistorianTab(string initial)
        {
            var tab = new TabPage("PI/UFL") { Name = "engineering-historian-tab" };
            historianRows.Name = "historian-records";
            historianDetails.Name = "historian-details";
            historianDetails.WordWrap = true;
            historianPath.Name = "historian-path";
            historianView.Name = "historian-view";
            historianSeries.Name = "historian-series";
            historianPath.Text = initial ?? "";
            historianSeparator.Items.AddRange(new object[] { "逗号", "制表符", "分号", "竖线" });
            historianSeparator.SelectedIndex = ".tsv".Equals(Path.GetExtension(initial ?? ""), StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            historianEncoding.Items.AddRange(new object[] { "auto", "utf-8", "utf-16", "utf-16BE", "gb18030", "windows-1252" });
            historianEncoding.SelectedIndex = 0;
            historianView.Items.AddRange(new object[] { "原始行", "质量统计", "诊断", "趋势", "趋势样本", "UFL 定义" });
            historianView.SelectedIndex = 0;

            var format = Bar();
            format.Controls.AddRange(new Control[] { Caption("工程文件"), historianPath });
            ActionButton(format, "选择…", ChooseHistorianFile);
            format.Controls.AddRange(new Control[] { Caption("分隔符"), historianSeparator, historianHeader, Caption("编码"), historianEncoding });
            var actions = Bar();
            ActionButton(actions, "预览文件", PreviewHistorian).Name = "historian-preview";
            historianAnalyze = ActionButton(actions, "映射并分析…", AnalyzeHistorian);
            historianAnalyze.Name = "historian-analyze";
            actions.Controls.AddRange(new Control[] { Caption("结果视图"), historianView });
            ActionButton(actions, "定位原文", LocateHistorian).Name = "historian-locate";
            historianExport = ActionButton(actions, "导出报告…", ExportHistorian);
            historianExport.Name = "historian-export";

            historianTrend.Controls.Add(historianPlot);
            historianTrend.Controls.Add(historianSeries);
            var result = new Panel { Dock = DockStyle.Fill };
            result.Controls.Add(historianRows);
            result.Controls.Add(historianTrend);
            Fill(tab, result, historianDetails, actions, format);

            historianPath.TextChanged += delegate { ResetHistorian(); };
            historianSeparator.SelectedIndexChanged += delegate { ResetHistorian(); };
            historianHeader.CheckedChanged += delegate { ResetHistorian(); };
            historianEncoding.SelectedIndexChanged += delegate { ResetHistorian(); };
            historianView.SelectedIndexChanged += delegate { RenderHistorian(); };
            historianRows.SelectedIndexChanged += delegate { ShowHistorianRow(); };
            historianRows.DoubleClick += delegate { LocateHistorian(); };
            historianSeries.ItemCheck += delegate(object sender, ItemCheckEventArgs change)
            {
                if (populatingHistorianSeries || historianReport == null) return;
                if (change.NewValue == CheckState.Checked && !historianSeries.GetItemChecked(change.Index) && historianSeries.CheckedItems.Count >= 3)
                {
                    change.NewValue = CheckState.Unchecked;
                    status.Text = "最多同时比较三个变量。";
                    return;
                }
                historianPlot.Display(historianReport, historianReport.Series.Where((item, i) => i == change.Index ?
                    change.NewValue == CheckState.Checked : historianSeries.GetItemChecked(i)));
            };
            ResetHistorian();
            return tab;
        }

        private void ResetHistorian()
        {
            historianPreview = null;
            historianMapping = null;
            historianReport = null;
            uflInspection = null;
            historianAnalyze.Enabled = historianExport.Enabled = false;
            historianSeries.Items.Clear();
            historianPlot.Display(null, new HistorianSeries[0]);
            historianView.SelectedIndex = 0;
            RenderHistorian();
        }

        private void ChooseHistorianFile()
        {
            if (work != null) return;
            using (var dialog = new OpenFileDialog { InitialDirectory = project.Root, CheckFileExists = true,
                Filter = "历史资料或配置|*.csv;*.tsv;*.dat;*.ini;*.ufl" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                historianPath.Text = dialog.FileName;
                if (".tsv".Equals(Path.GetExtension(dialog.FileName), StringComparison.OrdinalIgnoreCase)) historianSeparator.SelectedIndex = 1;
            }
        }

        private void PreviewHistorian()
        {
            if (work != null) return;
            string input = historianPath.Text.Trim();
            if (input.Length == 0) { status.Text = "请选择工程目录内的历史资料文件。"; return; }
            string charset = historianEncoding.Text;
            Func<string> sourcePath = () => Path.IsPathRooted(input) ? input : Path.Combine(project.Root, input);
            var format = new HistorianFileFormat { Separator = ",\t;|"[historianSeparator.SelectedIndex],
                HasHeader = historianHeader.Checked, Encoding = charset };
            ResetHistorian();
            if (input.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || input.EndsWith(".ufl", StringComparison.OrdinalIgnoreCase))
            {
                Run("静态检查 UFL", token => HistorianService.InspectConfiguration(project, sourcePath(), charset, token), value =>
                {
                    if (input != historianPath.Text.Trim() || charset != historianEncoding.Text)
                    { status.Text = "来源设置已修改，请重新预览。"; return; }
                    uflInspection = value;
                    historianExport.Enabled = true;
                    SelectHistorianView(HistorianView.Configuration);
                    status.Text = "UFL 声明 " + value.Document.Records.Count + " 项 · 诊断 " + value.Document.Issues.Count + " 项";
                });
                return;
            }
            Run("预览并校验历史资料来源", token => HistorianService.Preview(project, sourcePath(), format, token), value =>
            {
                if (input != historianPath.Text.Trim() || charset != historianEncoding.Text ||
                    format.Separator != ",\t;|"[historianSeparator.SelectedIndex] || format.HasHeader != historianHeader.Checked)
                { status.Text = "来源设置已修改，请重新预览。"; return; }
                historianPreview = value;
                historianAnalyze.Enabled = value.Columns.Length > 1;
                SelectHistorianView(HistorianView.Raw);
                status.Text = value.Columns.Length < 2 ? "未读到足够的列。核对分隔符、表头或文件内容。" :
                    "已读到 " + value.Columns.Length + " 列 · 请映射字段";
            });
        }

        private void AnalyzeHistorian()
        {
            if (work != null || historianPreview == null || !historianAnalyze.Enabled) return;
            var preview = historianPreview;
            var chosen = ChooseHistorianMapping(preview);
            if (chosen == null || !ReferenceEquals(preview, historianPreview)) return;
            historianMapping = chosen;
            historianReport = null;
            historianExport.Enabled = false;
            SelectHistorianView(HistorianView.Raw);
            Run("流式分析历史数据", token => HistorianService.Analyze(project, preview, chosen, token), value =>
            {
                if (!ReferenceEquals(preview, historianPreview)) { status.Text = "来源设置已修改，请重新预览。"; return; }
                historianReport = value;
                historianExport.Enabled = true;
                populatingHistorianSeries = true;
                try
                {
                    historianSeries.Items.Clear();
                    foreach (var row in value.Series) historianSeries.Items.Add(row.Name, false);
                    foreach (int i in Enumerable.Range(0, value.Series.Count).Where(i => value.Series[i].Trend.Count > 0).Take(2))
                        historianSeries.SetItemChecked(i, true);
                }
                finally { populatingHistorianSeries = false; }
                historianPlot.Display(value, historianSeries.CheckedIndices.Cast<int>().Select(i => value.Series[i]));
                SelectHistorianView(HistorianView.Summary);
                status.Text = "分析 " + value.Rows + " 行 · " + value.Series.Count + " 个变量 · " + value.ProblemCounts.Values.Sum() + " 项诊断";
            });
        }

        private HistorianMapping ChooseHistorianMapping(HistorianPreview preview)
        {
            var columns = preview.Columns;
            var numbered = new[] { "请选择／未映射" }.Concat(columns.Select((name, id) => (id + 1) + " · " + HistorianService.Short(name, 100))).ToArray();
            var zones = new[] { "仅带显式偏移" }.Concat(TimeZoneInfo.GetSystemTimeZones().Select(zone => zone.Id)
                .Concat(new[] { "UTC" }).Distinct().OrderBy(id => id, StringComparer.OrdinalIgnoreCase)).ToArray();
            var previous = historianMapping ?? new HistorianMapping
            {
                TimeColumn = FindColumn(columns, "Timestamp", "Time", "DateTime", "时间戳", "时间"),
                SeriesColumn = FindColumn(columns, "Tag", "TagName", "Point", "位号"),
                QualityColumn = FindColumn(columns, "Quality", "质量"),
                ValueColumns = Enumerable.Range(0, columns.Length).Where(i => new[] { "Value", "数值", "值" }
                    .Contains(columns[i], StringComparer.OrdinalIgnoreCase)).Take(1).ToArray()
            };
            string[] labels = { "时间戳列", "位号列（可选）", "质量列（可选）", "值列号（逗号分隔）", "源时区", "日期格式（空白为 ISO）",
                "开始时间（ISO）", "结束时间（ISO）", "间隔阈值（秒）", "位号包含（可选）" };
            string[] values = { numbered[previous.TimeColumn + 1], numbered[previous.SeriesColumn + 1], numbered[previous.QualityColumn + 1],
                string.Join(",", previous.ValueColumns.Select(i => i + 1)), previous.SourceTimeZoneId.Length == 0 ? zones[0] : previous.SourceTimeZoneId,
                previous.TimestampFormat, previous.From, previous.To, previous.ExpectedIntervalSeconds.ToString(CultureInfo.InvariantCulture), previous.SeriesContains };
            var choices = new string[labels.Length][];
            choices[0] = choices[1] = choices[2] = numbered;
            choices[4] = zones;
            using (var dialog = new EngineeringFieldsForm("历史数据列与时间范围", labels, values, choices))
            {
                dialog.Name = "historian-mapping-dialog";
                if (dialog.ShowDialog(this) != DialogResult.OK) return null;
                string[] entered = dialog.Values;
                int interval;
                if (!int.TryParse(entered[8], NumberStyles.None, CultureInfo.InvariantCulture, out interval))
                { status.Text = "间隔阈值须为非负整数秒，0 表示不检查。"; return null; }
                var rawColumns = entered[3].Split(new[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries);
                var selected = new int[rawColumns.Length];
                for (int i = 0; i < selected.Length; i++)
                {
                    int number;
                    if (!int.TryParse(rawColumns[i].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1 || number > columns.Length)
                    { status.Text = "请输入实际值列号，例如 3 或 3,4。"; return null; }
                    selected[i] = number - 1;
                }
                return new HistorianMapping { TimeColumn = Array.IndexOf(numbered, entered[0]) - 1, SeriesColumn = Array.IndexOf(numbered, entered[1]) - 1,
                    QualityColumn = Array.IndexOf(numbered, entered[2]) - 1, ValueColumns = selected, SourceTimeZoneId = entered[4] == zones[0] ? "" : entered[4],
                    TimestampFormat = entered[5], From = entered[6], To = entered[7], ExpectedIntervalSeconds = interval, SeriesContains = entered[9] };
            }
        }

        private static int FindColumn(string[] columns, params string[] names)
        {
            return Array.FindIndex(columns, value => names.Contains(value, StringComparer.OrdinalIgnoreCase));
        }

        private void SelectHistorianView(HistorianView view)
        {
            if (historianView.SelectedIndex == (int)view) RenderHistorian();
            else historianView.SelectedIndex = (int)view;
        }

        private void RenderHistorian()
        {
            var view = (HistorianView)historianView.SelectedIndex;
            bool plot = view == HistorianView.Trend;
            historianTrend.Visible = plot;
            historianRows.Visible = !plot;
            switch (view)
            {
                case HistorianView.Raw:
                    SetHistorianColumns("原文行", "原始字段");
                    if (historianPreview != null)
                        Rows(historianRows, historianPreview.Rows.Select(row => Entry(row, "L" + row.Line,
                            string.Join("  |  ", row.Cells.Take(12).Select(cell => HistorianService.Short(cell, 80))))));
                    historianDetails.Text = historianPreview == null ? HistorianInstructions : HistorianSource(historianPreview.Source) +
                        "\r\n预览前 " + historianPreview.Rows.Count + " 个数据记录。\r\n" +
                        string.Join("\r\n", historianPreview.Columns.Select((name, index) => (index + 1) + " · " + name));
                    break;
                case HistorianView.Summary:
                    SetHistorianColumns("变量", "记录", "缺值", "非数值", "重复", "间隔");
                    if (historianReport != null)
                        Rows(historianRows, historianReport.Series.Select(row => Entry(row, row.Name, row.Samples.ToString(), row.MissingValues.ToString(),
                            row.TextValues.ToString(), row.SuspectedDuplicates.ToString(), historianReport.GapScanComplete ? row.GapCount.ToString() : "—")));
                    historianDetails.Text = HistorianSummary();
                    break;
                case HistorianView.Diagnostics:
                    SetHistorianColumns("问题", "原文行", "变量", "说明");
                    if (uflInspection != null)
                        Rows(historianRows, uflInspection.Document.Issues.Take(600).Select(item => Entry(item, item.Blocking ? "问题" : "提示",
                            item.Location, "", item.Message)));
                    else if (historianReport != null)
                        Rows(historianRows, historianReport.Problems.Select(item => Entry(item, ProblemName(item.Code), "L" + item.Line, item.Series, item.Detail)));
                    historianDetails.Text = uflInspection == null ? HistorianSummary() : ConfigurationSummary();
                    break;
                case HistorianView.Trend:
                    historianDetails.Text = historianReport == null ? "完成历史数据分析后选择趋势变量。" : HistorianSummary() +
                        "\r\n图中最多比较 3 个变量，时间轴为 UTC。仅绘制实际采样点。每 " +
                        historianReport.TrendBucketSeconds.ToString(CultureInfo.InvariantCulture) + " 秒区间保留首、末、最小及最大值。";
                    break;
                case HistorianView.TrendSamples:
                    SetHistorianColumns("变量", "采样时间（UTC）", "样本值", "原文行");
                    if (historianReport != null)
                        Rows(historianRows, historianSeries.CheckedIndices.Cast<int>().Select(index => historianReport.Series[index])
                            .SelectMany(series => series.Trend.Select(point => Entry(point, series.Name, point.Utc,
                                point.Value.ToString("G17", CultureInfo.InvariantCulture), "L" + point.Line))));
                    historianDetails.Text = "显示趋势中所选变量的实际采样点。选择记录可定位原文。";
                    break;
                case HistorianView.Configuration:
                    SetHistorianColumns("定义", "变量或消息", "原文行", "类型／过滤器");
                    if (uflInspection != null)
                        Rows(historianRows, uflInspection.Document.Records.Take(600).Select(row => Entry(row, row.Key, row.Name, row.Location,
                            (row.Fields.ContainsKey("TYPE") ? row.Fields["TYPE"] : row.Fields.ContainsKey("FILTER_LOCATION") ? row.Fields["FILTER_LOCATION"] : ""))));
                    historianDetails.Text = ConfigurationSummary();
                    break;
            }
        }

        private void SetHistorianColumns(params string[] names)
        {
            historianRows.Items.Clear();
            historianRows.Columns.Clear();
            foreach (var name in names)
                historianRows.Columns.Add(name, name == "原始字段" ? 660 : name == "说明" ? 365 :
                    name == "采样时间（UTC）" ? 229 : name == "变量" ? 174 : 118);
        }

        private void ShowHistorianRow()
        {
            if (historianRows.SelectedItems.Count == 0) return;
            object item = historianRows.SelectedItems[0].Tag;
            var raw = item as HistorianRawRow;
            if (raw != null && historianPreview != null)
            {
                historianDetails.Text = HistorianSource(historianPreview.Source) + "\r\nL" + raw.Line + "\r\n" +
                    string.Join("\r\n", raw.Cells.Select((value, i) => (i + 1) + " · " + HistorianService.Short(value, 240)));
            }
            var series = item as HistorianSeries;
            if (series != null && historianReport != null)
            {
                historianDetails.Text = series.Name + "\r\n数值 " + series.NumericValues + " · 缺值 " + series.MissingValues + " · 非数值 " + series.TextValues +
                    "\r\n" + (historianReport.Mapping.QualityColumn < 0 ? "未映射质量列" : "质量良好 " + series.Good + " · 不良 " + series.Bad +
                    " · 不确定 " + series.Uncertain + " · 未识别 " + series.UnknownQuality) + "\r\n进入趋势 " + series.TrendEligible
                    + " · 最小值 " + series.TrendMin + " · 最大值 " + series.TrendMax + "\r\n\r\n" + HistorianSummary();
            }
            var issue = item as HistorianProblem;
            if (issue != null && historianReport != null)
                historianDetails.Text = HistorianSource(historianReport.Source) + "\r\nL" + issue.Line + " · " + ProblemName(issue.Code) + " · " + issue.Series +
                    "\r\n" + issue.Detail + "\r\n\r\n" + HistorianSummary();
            var definition = item as EngineeringRecord;
            if (definition != null && uflInspection != null)
                historianDetails.Text = HistorianSource(uflInspection.Document.Source) + "\r\n" + definition.Location + "\r\n" +
                    string.Join("\r\n", definition.Fields.Select(field => field.Key + " = " + HistorianService.Short(field.Value, 240)));
            var uflIssue = item as EngineeringIssue;
            if (uflIssue != null)
                historianDetails.Text = uflIssue.Location + " · " + uflIssue.Message + "\r\n\r\n" + ConfigurationSummary();
        }

        private string HistorianSummary()
        {
            var report = historianReport;
            if (report == null) return "预览并映射字段后可查看质量统计。";
            long issues = report.ProblemCounts.Values.Sum();
            return HistorianSource(report.Source) + "\r\n记录 " + report.Rows + " · 空行 " + report.BlankRows + " · 列数异常 " + report.MalformedRows +
                " · 无有效时间 " + report.UnusableTimeRows + " · 范围外 " + report.OutsideTimeRange + " · 范围内 " + report.MatchedRows +
                "\r\n" + (report.FirstUtc.Length == 0 ? "所选时间范围无记录" : report.FirstUtc + " → " + report.LastUtc) +
                "\r\n诊断 " + issues + (issues > report.Problems.Count ? " 项，显示前 " + report.Problems.Count + " 项" : " 项") +
                " · 排除位号样本 " + report.ExcludedSeriesSamples +
                "\r\n" + (report.DuplicateScanComplete ? "" : "重复检测达到容量，结果仅含前 " + report.DuplicateCheckedSamples + " 个已检查样本。\r\n") +
                (report.Mapping.ExpectedIntervalSeconds == 0 ? "未设置间隔阈值。" :
                    report.GapScanComplete ? "间隔阈值 " + report.Mapping.ExpectedIntervalSeconds + " 秒。" : "时标索引不完整，未计算间隔。") +
                "\r\n" + string.Join(" · ", report.ProblemCounts.Select(pair => ProblemName(pair.Key) + " " + pair.Value));
        }

        private string ConfigurationSummary()
        {
            if (uflInspection == null) return "请选择 .ini 或 .ufl 并预览定义。";
            return HistorianSource(uflInspection.Document.Source) + "\r\n已识别 " + uflInspection.Document.Records.Count +
                " 项定义 · " + uflInspection.Document.Issues.Count + " 项诊断 · " + uflInspection.OtherSourceLines +
                " 行其他配置或处理语句可核对原文。";
        }

        private void LocateHistorian()
        {
            if (historianRows.SelectedItems.Count == 0 || !historianRows.Visible) { status.Text = "请在原始行、诊断或 UFL 定义中选择一条记录。"; return; }
            var selected = historianRows.SelectedItems[0];
            int line = SelectedHistorianLine(selected.Tag);
            if (line < 1)
            { status.Text = "请选中具有原文行号的记录。"; return; }
            var source = uflInspection != null ? uflInspection.Document.Source :
                historianReport != null ? historianReport.Source : historianPreview == null ? null : historianPreview.Source;
            if (source == null) return;
            Run("核对历史资料原文", token => HistorianService.Locate(project, project.Id, source, line, token), text =>
            {
                if (historianRows.SelectedItems.Count > 0 && ReferenceEquals(historianRows.SelectedItems[0], selected))
                    historianDetails.Text = text;
            });
        }

        private static int SelectedHistorianLine(object selected)
        {
            var raw = selected as HistorianRawRow;
            if (raw != null) return raw.Line;
            var problem = selected as HistorianProblem;
            if (problem != null) return problem.Line;
            var record = selected as EngineeringRecord;
            if (record != null) return record.StartLine;
            var point = selected as HistorianPoint;
            if (point != null) return point.Line;
            var issue = selected as EngineeringIssue;
            int line;
            return issue != null && issue.Location.Length > 1 && int.TryParse(issue.Location.Substring(1), out line) ? line : 0;
        }

        private void ExportHistorian()
        {
            var ufl = uflInspection;
            var report = historianReport;
            if (ufl == null && report == null) return;
            string path = SavePath("JSON 报告|*.json", ufl != null ? "UFL检查.json" : "历史数据质量.json");
            if (path == null) return;
            Run("导出历史资料报告", token =>
            {
                if (ufl != null) HistorianService.Export(project, ufl, path, token);
                else HistorianService.Export(project, report, path, token);
                return Path.GetFileName(path);
            }, saved => status.Text = "已导出 · " + saved, publishCommitted: true);
        }

        private static string HistorianSource(EngineeringSource source)
        {
            return source.Document + " · " + source.Encoding + "\r\nSHA-256 " + source.Sha256;
        }

        private static string ProblemName(string code)
        {
            switch (code)
            {
                case "column-count": return "列数异常";
                case "missing-time": return "缺时间";
                case "invalid-time": return "时间格式";
                case "timezone-required": return "需要时区";
                case "invalid-local-time": return "当地时间不存在";
                case "ambiguous-local-time": return "当地时间重复";
                case "invalid-series": return "位号异常";
                case "bad-quality": return "坏质量";
                case "uncertain-quality": return "质量不确定";
                case "unknown-quality": return "质量未识别";
                case "missing-value": return "缺值";
                case "non-numeric": return "非数值";
                case "duplicate-time": return "重复时间戳";
                case "gap": return "超过间隔";
                default: return code;
            }
        }
    }
}
