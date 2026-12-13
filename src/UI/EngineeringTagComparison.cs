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
        private readonly TextBox nameFilter = Input("筛选位号", 96), pairDetails = Detail("位号、双方字段与来源");
        private readonly ListView matches = Grid("跨系统 Tag 核对结果", "判定", "位号", "差异及待补字段");
        private Button compareSystems, previousMatches, nextMatches;
        private Button prepareTagDraft;
        private TagSystemComparison comparison;
        private int matchOffset;

        private static ComboBox SystemPicker(string name, string caption)
        {
            return new ComboBox { Name = name, AccessibleName = caption, DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill };
        }

        private TabPage CreateTagComparisonTab()
        {
            var page = new TabPage("跨系统核对") { Name = "tag-comparison-page" };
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
            nextMatches.Enabled = previousMatches.Enabled = false;
            nameFilter.TextChanged += delegate { ShowMatches(0); };
            matchFilter.SelectedIndexChanged += delegate { ShowMatches(0); };
            pairDetails.Name = "tag-match-details";
            matches.Name = "tag-matches";
            matches.SelectedIndexChanged += delegate
            {
                prepareTagDraft.Enabled = comparison != null && matches.SelectedItems.Count == 1;
                if (prepareTagDraft.Enabled)
                    pairDetails.Text = TagComparisonText.Details(comparison, (TagMatch)matches.SelectedItems[0].Tag);
                else pairDetails.Clear();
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
            matches.Items.Clear();
            prepareTagDraft.Enabled = false;
            nextMatches.Enabled = previousMatches.Enabled = false;
            compareSystems.Enabled = leftSystem.SelectedIndex >= 0 && rightSystem.SelectedIndex >= 0 &&
                leftSystem.SelectedIndex != rightSystem.SelectedIndex;
            pairDetails.Text = "系统 A  " + leftSystem.Text + "\r\n系统 B  " + rightSystem.Text +
                "\r\n按台账中的完整位号配对。不会合并记录或连接设备。";
            status.Text = leftSystem.Items.Count < 2 ? "当前项目需要至少两个系统。请先核对 Tag 台账中的系统 ID。" :
                compareSystems.Enabled ? "选择系统后按“开始核对”。" : "请选择两个不同的系统。";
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
            else pairDetails.Text = "没有符合当前筛选条件的位号。清空关键词或切换结果类型后再查看。";
            status.Text = TagComparisonText.Summary(comparison) + "\r\n筛选结果 " + filtered.Count +
                (matches.Items.Count > 0 ? " · 当前 " + (matchOffset + 1) + "–" + (matchOffset + matches.Items.Count) : "");
        }
    }
}
