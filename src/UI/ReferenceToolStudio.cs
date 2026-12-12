using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using DeskBox.Engineering;
using DeskBox.UI.Views;

namespace DeskBox.UI
{
    public partial class ReferenceWorkspace
    {
        private enum ToolSection { Range, Instruments, Plc, Diagnostics, Validation }
        private Action<ToolSection> _selectEngineeringTool;
        private Action _syncToolProject;

        private void OpenEngineeringTool(ToolSection section)
        {
            Navigate("engineering");
            _selectEngineeringTool(section);
        }

        private Control BuildToolStudio()
        {
            var page = Page("工程工具", "信号换算、PLC / Modbus、通信诊断与验证记录");
            var names = new[] { "4–20 mA 量程", "Pt100 / 单位换算", "PLC / Modbus", "通信诊断", "验证与记录" };
            var menu = new DarkList { Name = "engineering-tool-list", AccessibleName = "工程工具分类", Dock = DockStyle.Fill,
                Palette = _p, InsetRows = true, CardSurface = true, ShowHeader = false, ShowKeyboardFocus = true,
                AutoFitColumns = true, RowHeight = WorkbenchPixels(46), Font = FontOf(10), TabStop = true };
            menu.SetColumns(new[] { "工具" }, new[] { 200 });
            menu.SetRows(names.Select(label => new ListRow { Cells = new[] { label } }).ToList());
            var side = InstrumentPanel("工具分类", "选择工具查看详情", menu);
            side.Dock = DockStyle.Left;
            side.Width = Math.Max(WorkbenchPixels(188), names.Max(label => TextRenderer.MeasureText(label, menu.Font).Width) + WorkbenchPixels(66));
            var picker = new DarkSelect(names) { Name = "engineering-tool-mode", AccessibleName = "工程工具分类",
                Palette = _p, Height = WorkbenchPixels(34), Margin = Padding.Empty };
            picker.Width = picker.MeasureItemsWidth();
            var caption = TextLabel("工具分类");
            caption.Size = new Size(TextRenderer.MeasureText(caption.Text, caption.Font).Width + WorkbenchPixels(8), picker.Height);
            caption.TextAlign = ContentAlignment.MiddleLeft;
            caption.Margin = Padding.Empty;
            var strip = Toolbar();
            strip.Controls.AddRange(new Control[] { caption, picker });
            var body = new Panel { Dock = DockStyle.Fill };
            var host = new Panel { Dock = DockStyle.Fill, Name = "engineering-tool-body" };
            body.Controls.AddRange(new Control[] { host, side, strip });
            Action fit = delegate
            {
                bool narrow = body.ClientSize.Width < side.Width + WorkbenchPixels(810);
                side.Visible = !narrow;
                strip.Visible = narrow;
            };
            body.SizeChanged += delegate { fit(); };

            Action run, syncRange;
            var range = BuildRangeWorkspace(out run, out syncRange);
            var tools = new EngineeringToolkitView(_store) { Dock = DockStyle.Fill, Visible = false, CurrentProject = () => _projects.Context };
            tools.ApplyPalette(_p);
            tools.UseReferenceLayout();
            host.Controls.AddRange(new[] { range, tools });
            var calculate = Button("运行计算", () =>
            {
                if (picker.SelectedIndex == (int)ToolSection.Range) run();
                else _selectEngineeringTool(ToolSection.Range);
            }, true);
            var launcher = Button("软件启动台", () => Navigate("operations"));
            launcher.Name = "engineering-open-launcher";
            SetPageActions(page, calculate, launcher, Button("工程工作区", () => Navigate("home")));
            bool selecting = false;
            _selectEngineeringTool = section =>
            {
                if (selecting) return;
                selecting = true;
                try
                {
                    int index = (int)section;
                    if (picker.SelectedIndex != index) picker.SelectedIndex = index;
                    if (menu.SelectedIndex != index) menu.SelectIndex(index);
                    bool showRange = section == ToolSection.Range;
                    if (!showRange) tools.SelectMode(index - 1);
                    range.Visible = showRange;
                    tools.Visible = !showRange;
                    calculate.Text = showRange ? "运行计算" : "量程换算";
                }
                finally { selecting = false; }
            };
            menu.SelectionChanged += delegate { if (menu.SelectedIndex >= 0) _selectEngineeringTool((ToolSection)menu.SelectedIndex); };
            picker.SelectedIndexChanged += delegate { if (picker.SelectedIndex >= 0) _selectEngineeringTool((ToolSection)picker.SelectedIndex); };
            _selectEngineeringTool(ToolSection.Range);
            _syncToolProject = delegate { syncRange(); tools.Activate(); };
            _reload["engineering"] = _syncToolProject;
            AddMain(page, body);
            fit();
            return page;
        }

        private sealed class RangeInputs
        {
            internal string Current = "12", Low = "0", High = "100", Value = "50";
            internal bool Reverse;
            internal readonly List<ListRow> History = new List<ListRow>();
        }

        private Control BuildRangeWorkspace(out Action run, out Action syncProject)
        {
            var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Name = "engineering-range-viewport" };
            var columns = new Panel { Dock = DockStyle.Top, Name = "engineering-range" };
            viewport.Controls.Add(columns);
            var input = new Panel { Dock = DockStyle.Fill };
            var ma = InstrumentField("输入电流 / mA", "12");
            var low = InstrumentField("工程量下限", "0");
            var high = InstrumentField("工程量上限", "100");
            var reverse = InstrumentField("工程量（反算电流时使用）", "50");
            var submit = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
            var forwardButton = Button("计算工程量", () => { }, true);
            var reverseButton = Button("反算电流", () => { });
            foreach (var button in new[] { forwardButton, reverseButton })
            {
                button.Width = TextRenderer.MeasureText(button.Text, button.Font).Width + WorkbenchPixels(26);
                button.Height = WorkbenchPixels(34);
                button.Margin = new Padding(0, 0, WorkbenchPixels(6), WorkbenchPixels(4));
                submit.Controls.Add(button);
            }
            input.Controls.Add(submit);
            foreach (var field in new[] { reverse, high, low, ma }) input.Controls.Add(field.Parent);

            var result = TextLabel("—", 26, true, _p.Accent);
            result.Name = "instrument-result";
            result.Dock = DockStyle.Top;
            UiKit.FitWrappedLabel(result);
            var summary = TextLabel("", 10, false, _p.TextDim);
            summary.Name = "instrument-summary";
            summary.Dock = DockStyle.Top;
            UiKit.FitWrappedLabel(summary);
            var slider = new ReferenceSlider(_p) { Dock = DockStyle.Top, Name = "instrument-slider",
                AccessibleName = "调整量程百分比", Minimum = 0, Maximum = 1000, Height = WorkbenchPixels(36) };
            var history = new DarkList { Dock = DockStyle.Fill, Palette = _p, CardSurface = true, InsetRows = true,
                ShowHeader = false, AutoFitColumns = true, RowHeight = WorkbenchPixels(38), Font = FontOf(9.5f) };
            history.SetColumns(new[] { "本次计算记录", "结果" }, new[] { 115, 145 });
            var drafts = new Dictionary<string, RangeInputs>();
            RangeInputs state = null;
            string scope = null;
            var resultBody = new Panel { Dock = DockStyle.Fill };
            resultBody.Controls.Add(history);
            resultBody.Controls.Add(slider);
            resultBody.Controls.Add(summary);
            resultBody.Controls.Add(result);
            Action<bool, bool> calculate = (back, record) =>
            {
                try
                {
                    double a = Finite(low.Text), b = Finite(high.Text);
                    double number = Finite(back ? reverse.Text : ma.Text);
                    var answer = back ? EngineeringTools.ToCurrent(number, a, b) : EngineeringTools.FromCurrent(number, a, b);
                    if (!answer.Ok) throw new ArgumentException(answer.Error);
                    if (double.IsInfinity(answer.Value) || double.IsNaN(answer.Value) ||
                        double.IsInfinity(answer.Percent) || double.IsNaN(answer.Percent))
                        throw new ArgumentException("计算超出有效数值范围。");
                    string display = answer.Value.ToString("0.###", CultureInfo.InvariantCulture);
                    result.Text = display + (back ? " mA" : "");
                    state.Reverse = back;
                    slider.Enabled = true;
                    slider.Value = (int)Math.Round(Math.Max(0, Math.Min(100, answer.Percent)) * 10);
                    summary.Text = (back ? "输出电流" : "计算工程量") + "  ·  量程 " +
                        Math.Round(answer.Percent, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture) + "%" +
                        (answer.Percent < 0 || answer.Percent > 100 ? "\r\n超出量程，请核对输入" :
                            back ? "\r\n4 + 16 × (工程量 − 下限) ÷ (上限 − 下限)" :
                            "\r\n下限 + (mA − 4) ÷ 16 × (上限 − 下限)");
                    summary.ForeColor = _p.TextDim;
                    if (record)
                    {
                        var rows = state.History;
                        rows.Insert(0, new ListRow { Cells = new[] { number.ToString("0.###", CultureInfo.InvariantCulture) +
                            (back ? " 工程量" : " mA"), result.Text } });
                        if (rows.Count > 20) rows.RemoveAt(rows.Count - 1);
                        history.SetRows(rows);
                    }
                }
                catch (ArgumentException error)
                {
                    result.Text = "—";
                    slider.Enabled = false;
                    summary.Text = error.Message;
                    summary.ForeColor = Color.Salmon;
                }

            };
            slider.Scroll += delegate
            {
                ma.Text = (4 + 16 * slider.Value / 1000d).ToString("0.###", CultureInfo.InvariantCulture);
                calculate(false, false);
            };
            syncProject = delegate
            {
                var project = _projects.Context;
                string id = project == null ? "" : project.Id;
                if (id == scope) return;
                if (state != null)
                {
                    state.Current = ma.Text;
                    state.Low = low.Text;
                    state.High = high.Text;
                    state.Value = reverse.Text;
                }
                scope = id;
                if (!drafts.TryGetValue(scope, out state)) drafts[scope] = state = new RangeInputs();
                ma.Text = state.Current;
                low.Text = state.Low;
                high.Text = state.High;
                reverse.Text = state.Value;
                history.SetRows(state.History);
                calculate(state.Reverse, false);
            };
            run = () => calculate(false, true);
            forwardButton.Click += delegate { calculate(false, true); };
            reverseButton.Click += delegate { calculate(true, true); };
            foreach (var field in new[] { ma, low, high, reverse })
            {
                bool back = field == reverse;
                field.KeyPressed += delegate(object sender, KeyEventArgs args)
                {
                    if (args.KeyCode != Keys.Enter) return;
                    args.SuppressKeyPress = true;
                    calculate(back, true);
                };
            }
            var left = InstrumentPanel("线性量程转换", "mA → 工程量 / 工程量 → mA", input);
            var right = InstrumentPanel("计算结果与历史", "本项目本次使用的计算记录", resultBody);
            left.Dock = right.Dock = DockStyle.None;
            columns.Controls.AddRange(new Control[] { left, right });
            bool arranging = false;
            Action fit = delegate
            {
                if (arranging || columns.Width < 2) return;
                arranging = true;
                try
                {
                    int gap = WorkbenchPixels(10);
                    int width = Math.Max(1, viewport.Width - SystemInformation.VerticalScrollBarWidth);
                    bool stack = width < WorkbenchPixels(730);
                    int first = stack ? width : (width - gap) / 2;
                    left.Width = first;
                    right.Width = stack ? width : width - gap - first;
                    int a = input.Top + submit.Bottom + left.Padding.Bottom;
                    int b = resultBody.Top + slider.Bottom + right.Padding.Bottom + 3 * history.RowHeight;
                    int height = Math.Max(Math.Max(a, b), viewport.ClientSize.Height);
                    left.SetBounds(0, 0, first, stack ? a : height);
                    right.SetBounds(stack ? 0 : left.Right + gap, stack ? left.Bottom + gap : 0,
                        right.Width, stack ? b : height);
                    columns.Height = right.Bottom;
                }
                finally { arranging = false; }
            };
            viewport.SizeChanged += delegate { fit(); };
            submit.SizeChanged += delegate { fit(); };
            summary.SizeChanged += delegate { fit(); };
            result.SizeChanged += delegate { fit(); };
            syncProject();
            fit();
            return viewport;
        }

        private DarkInput InstrumentField(string label, string value)
        {
            var row = new Panel { Dock = DockStyle.Top, Height = WorkbenchPixels(68), Padding = new Padding(0, 0, 0, WorkbenchPixels(6)) };
            var caption = TextLabel(label, 9, false, _p.TextDim);
            caption.Dock = DockStyle.Top;
            caption.Height = Math.Max(WorkbenchPixels(22), caption.Font.Height + 2);
            var field = Input(label);
            field.Text = value;
            field.AccessibleName = label;
            field.Dock = DockStyle.Top;
            field.Height = WorkbenchPixels(35);
            row.Controls.Add(field);
            row.Controls.Add(caption);
            return field;
        }

        private ReferenceCard InstrumentPanel(string title, string subtitle, Control content)
        {
            var card = new ReferenceCard(_p) { Dock = DockStyle.Fill, Padding = new Padding(WorkbenchPixels(12)), Margin = new Padding(5, 0, 5, 0) };
            var heading = TextLabel(title, 12, true);
            heading.Dock = DockStyle.Top;
            UiKit.FitWrappedLabel(heading);
            var hint = TextLabel(subtitle, 9, false, _p.TextDim);
            hint.Dock = DockStyle.Top;
            UiKit.FitWrappedLabel(hint);
            card.Controls.Add(content);
            card.Controls.Add(hint);
            card.Controls.Add(heading);
            return card;
        }
    }
}
