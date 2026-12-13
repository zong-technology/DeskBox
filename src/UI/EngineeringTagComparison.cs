using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;

namespace DeskBox.UI
{
    internal sealed partial class EngineeringDataForm
    {
        private readonly ComboBox leftSystem = SystemPicker("tag-left-system", "系统 A");
        private readonly ComboBox rightSystem = SystemPicker("tag-right-system", "系统 B");
        private readonly ComboBox matchFilter = SystemPicker("tag-match-filter", "筛选核对结果");
        private readonly ComboBox matchSource = SystemPicker("tag-match-source", "所选位号的字段或来源");
        private readonly TextBox nameFilter = Input("筛选位号", 96), pairDetails = Detail("位号、双方字段与来源");
        private readonly ListView matches = Grid("跨系统 Tag 核对结果", "判定", "位号", "差异及待补字段");
        private Button compareSystems, previousMatches, nextMatches;
        private Button prepareTagDraft, verifyMatchSource;
        private TagSystemComparison comparison;
        private int matchOffset;
        private string matchSummary;

        private sealed class SourceChoice
        {
            internal string Label;
            internal TagSourceLink Link;
            public override string ToString() { return Label; }
        }

        private static ComboBox SystemPicker(string name, string caption)
        {
            return new ComboBox { Name = name, AccessibleName = caption, DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill };
        }

        private TabPage CreateTagComparisonTab(FlowLayoutPanel global)
        {
            var page = new TabPage("跨系统核对") { Name = "tag-comparison-page" };
            matchSource.Dock = DockStyle.None;
            matchSource.Visible = false;
            matchSource.Width = TextRenderer.MeasureText("B 来源 9999", matchSource.Font).Width +
                SystemInformation.VerticalScrollBarWidth + 18;
            matchSource.SelectedIndexChanged += delegate { ShowSourceSelection(); };
            global.Controls.Add(matchSource);
            verifyMatchSource = ActionButton(global, "核验来源", VerifyMatchSource);
            verifyMatchSource.Name = "tag-verify-source";
            verifyMatchSource.Visible = verifyMatchSource.Enabled = false;
            tabs.SelectedIndexChanged += delegate
            {
                matchSource.Visible = verifyMatchSource.Visible = tabs.SelectedTab == page;
            };
            // Keep the active page and selected row bound to this operation until it ends or is cancelled.
            tabs.Selecting += (sender, args) => { if (work != null && args.TabPage == page) args.Cancel = true; };
            tabs.Deselecting += (sender, args) => { if (work != null && args.TabPage == page) args.Cancel = true; };
            var selectors = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 6,
                Name = "tag-comparison-systems", RowCount = 1 };
            for (int i = 0; i < 6; i++)
                selectors.ColumnStyles.Add(i == 1 || i == 3 ? new ColumnStyle(SizeType.Percent, 50) : new ColumnStyle(SizeType.AutoSize));
            selectors.Controls.Add(Caption("系统 A"));
            selectors.Controls.Add(leftSystem);
            selectors.Controls.Add(Caption("系统 B"));
            selectors.Controls.Add(rightSystem);
            ActionButton(selectors, "刷新系统", LoadComparisonSystems).Name = "tag-reload-systems";
            compareSystems = ActionButton(selectors, "开始核对", CompareSelectedSystems);
            compareSystems.Name = "tag-compare";
            compareSystems.Enabled = false;
            leftSystem.SelectedIndexChanged += delegate { ClearComparison(); };
            rightSystem.SelectedIndexChanged += delegate { ClearComparison(); };

            var filters = Bar();
            filters.Name = "tag-comparison-filters";
            nameFilter.Name = "tag-match-name";
            matchFilter.Dock = DockStyle.None;
            matchFilter.Items.Add("全部结果");
            foreach (TagMatchState state in Enum.GetValues(typeof(TagMatchState)))
                matchFilter.Items.Add(TagComparisonText.State(state));
            matchFilter.SelectedIndex = 0;
            matchFilter.Width = matchFilter.Items.Cast<string>().Max(value => TextRenderer.MeasureText(value, matchFilter.Font).Width)
                + SystemInformation.VerticalScrollBarWidth + 16;
            filters.Controls.AddRange(new Control[] { Caption("位号"), nameFilter, matchFilter });
            previousMatches = ActionButton(filters, "上一页", () => ShowMatches(matchOffset - PageSize));
            nextMatches = ActionButton(filters, "下一页", () => ShowMatches(matchOffset + PageSize));
            previousMatches.AutoSizeMode = nextMatches.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            previousMatches.Name = "tag-match-previous";
            nextMatches.Name = "tag-match-next";
            prepareTagDraft = new Button { Name = "tag-match-draft", Text = "转到 AI 核对", AutoSize = true,
                AccessibleDescription = "在本地会话准备所选位号的只读命令，等待手动发送", Visible = false, Enabled = false };
            filters.Controls.Add(prepareTagDraft);
            stop.EnabledChanged += delegate
            {
                if (tabs.SelectedTab != page) return;
                selectors.Enabled = filters.Enabled = matches.Enabled = work == null;
                matchSource.Enabled = work == null && matchSource.Items.Count > 1;
                verifyMatchSource.Enabled = work == null && matchSource.SelectedItem is SourceChoice;
            };
            nextMatches.Enabled = previousMatches.Enabled = false;
            nameFilter.TextChanged += delegate { ShowMatches(0); };
            matchFilter.SelectedIndexChanged += delegate { ShowMatches(0); };
            pairDetails.Name = "tag-match-details";
            matches.Name = "tag-matches";
            matches.SelectedIndexChanged += delegate
            {
                // The toolbar is still disabled while the initial result selection is populated.
                var row = comparison != null && matches.SelectedItems.Count == 1
                    ? (TagMatch)matches.SelectedItems[0].Tag : null;
                prepareTagDraft.Enabled = row != null;
                LoadMatchSources(row);
            };
            matches.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != Keys.Enter || matches.SelectedItems.Count == 0) return;
                args.SuppressKeyPress = true;
                pairDetails.Focus();
            };
            Fill(page, matches, pairDetails, filters, selectors);
            return page;
        }

        private void LoadMatchSources(TagMatch row)
        {
            matchSource.BeginUpdate();
            try
            {
                matchSource.Items.Clear();
                matchSource.Items.Add("字段与版本");
                if (row != null)
                {
                    AddSources("A", row.Left);
                    AddSources("B", row.Right);
                }
                matchSource.SelectedIndex = 0;
                matchSource.Enabled = matchSource.Items.Count > 1 && work == null;
            }
            finally { matchSource.EndUpdate(); }
        }

        private void AddSources(string side, EngineeringTag tag)
        {
            if (tag == null) return;
            for (int i = 0; i < tag.Sources.Count; i++)
                matchSource.Items.Add(new SourceChoice { Label = side + " 来源 " + (i + 1), Link = tag.Sources[i] });
        }

        private void ShowSourceSelection()
        {
            var choice = matchSource.SelectedItem as SourceChoice;
            verifyMatchSource.Enabled = choice != null && work == null;
            if (comparison == null || matches.SelectedItems.Count != 1) { pairDetails.Clear(); return; }
            var row = (TagMatch)matches.SelectedItems[0].Tag;
            if (!string.IsNullOrEmpty(matchSummary)) status.Text = matchSummary;
            if (choice == null) pairDetails.Text = TagComparisonText.Details(comparison, row);
            else
            {
                var link = choice.Link;
                pairDetails.Text = choice.Label + " · " + row.Name + "\r\n" + link.SourceDocument + " · " +
                    link.SourceLocation + " · " + link.SourceVersion + "\r\n台账 SHA-256 " + link.Sha256 +
                    "\r\n按“核验来源”重新读取并核对当前文件。";
            }
        }

        private void VerifyMatchSource()
        {
            var choice = matchSource.SelectedItem as SourceChoice;
            if (work != null || choice == null || comparison == null || matches.SelectedItems.Count != 1) return;
            // Clear the previous excerpt before rechecking. A changed or missing file must never look verified.
            ShowSourceSelection();
            Run("核验位号来源", token => EngineeringDocuments.SourceLocation(project, choice.Link, token), value =>
            {
                if (matchSource.SelectedItem != choice) return;
                pairDetails.Text = choice.Label + " · 文件摘要与台账一致 · " + choice.Link.SourceVersion + "\r\n" + value;
                pairDetails.Focus();
                status.Text = matchSummary;
            });
        }

        private void EnableTagDraft(Action<string> openDraft)
        {
            prepareTagDraft.Visible = true;
            prepareTagDraft.Click += delegate
            {
                if (work != null || comparison == null || matches.SelectedItems.Count != 1 || !project.SameScope(active())) return;
                var row = (TagMatch)matches.SelectedItems[0].Tag;
                try
                {
                    openDraft(AgentEngineeringTools.TagComparisonCommand(comparison, row));
                    DialogResult = DialogResult.OK;
                }
                catch (InvalidOperationException error) { status.Text = error.Message; }
            };
        }

        private void LoadComparisonSystems()
        {
            if (work != null) return;
            string first = leftSystem.Text, second = rightSystem.Text;
            leftSystem.Items.Clear();
            rightSystem.Items.Clear();
            ClearComparison();
            Run("读取项目系统", token => tags.SystemIds(project, token), systems =>
            {
                foreach (var picker in new[] { leftSystem, rightSystem })
                {
                    picker.Items.AddRange(systems);
                    int widest = systems.Select(id => TextRenderer.MeasureText(id, picker.Font).Width).DefaultIfEmpty(0).Max();
                    picker.DropDownWidth = Math.Min(Screen.FromControl(picker).WorkingArea.Width, Math.Max(picker.Width,
                        widest + SystemInformation.VerticalScrollBarWidth + 16));
                }
                if (systems.Length > 0) leftSystem.SelectedItem = systems.Contains(first) ? first : systems[0];
                if (systems.Length > 1) rightSystem.SelectedItem = systems.Contains(second) && second != leftSystem.Text
                    ? second : systems.First(id => id != leftSystem.Text);
                ClearComparison();
            });
        }

        private void ClearComparison()
        {
            comparison = null;
            matchSummary = null;
            matches.Items.Clear();
            LoadMatchSources(null);
            prepareTagDraft.Enabled = false;
            nextMatches.Enabled = previousMatches.Enabled = false;
            bool ready = leftSystem.SelectedIndex >= 0 && rightSystem.SelectedIndex >= 0 &&
                leftSystem.SelectedIndex != rightSystem.SelectedIndex;
            compareSystems.Enabled = ready;
            pairDetails.Text = "系统 A  " + leftSystem.Text + "\r\n系统 B  " + rightSystem.Text +
                "\r\n按台账中的完整位号配对。不会合并记录或连接设备。";
            status.Text = leftSystem.Items.Count < 2 ? "当前项目需要至少两个系统。请先核对 Tag 台账中的系统 ID。" :
                ready ? "选择系统后按“开始核对”。" : "请选择两个不同的系统。";
        }

        private void CompareSelectedSystems()
        {
            if (work != null || !compareSystems.Enabled) return;
            string first = leftSystem.Text, second = rightSystem.Text;
            ClearComparison();
            Run("核对跨系统位号", token => tags.CompareSystems(project, first, second, token), result =>
            {
                if (leftSystem.Text != first || rightSystem.Text != second) { ClearComparison(); return; }
                comparison = result;
                ShowMatches(0);
            });
        }

        private void ShowMatches(int start)
        {
            if (comparison == null) return;
            string keyword = nameFilter.Text.Trim();
            int selection = matchFilter.SelectedIndex;
            var filtered = comparison.Rows.Where(row => (selection <= 0 || (int)row.State == selection - 1) &&
                row.Name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            matchOffset = Math.Max(0, Math.Min(start, Math.Max(0, filtered.Count - 1)));
            previousMatches.Enabled = matchOffset > 0;
            nextMatches.Enabled = matchOffset + PageSize < filtered.Count;
            prepareTagDraft.Enabled = false;
            matchSummary = TagComparisonText.Summary(comparison) + "\r\n筛选结果 " + filtered.Count +
                (filtered.Count > 0 ? " · 当前 " + (matchOffset + 1) + "–" + Math.Min(matchOffset + PageSize, filtered.Count) : "");
            Rows(matches, filtered.Skip(matchOffset).Take(PageSize).Select(row => Entry(row,
                TagComparisonText.State(row.State), row.Name, TagComparisonText.Findings(row))));
            foreach (ColumnHeader column in matches.Columns)
            {
                int width = TextRenderer.MeasureText(column.Text, matches.Font).Width;
                foreach (ListViewItem item in matches.Items)
                    width = Math.Max(width, TextRenderer.MeasureText(item.SubItems[column.Index].Text, matches.Font,
                        Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width);
                column.Width = width + Dpi.D(matches, 22);
            }
            if (matches.Items.Count > 0)
            {
                matches.Items[0].Selected = matches.Items[0].Focused = true;
                matches.Items[0].EnsureVisible();
            }
            else
            {
                LoadMatchSources(null);
                pairDetails.Text = "没有符合当前筛选条件的位号。清空关键词或切换结果类型后再查看。";
            }
            status.Text = matchSummary;
        }
    }
}
