using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DeskBox.UI.Views
{
    public partial class EngineeringToolkitView
    {
        private sealed class ToolCell
        {
            public Control Control;
            public int DesignWidth;
            public Label Caption;
        }

        private readonly Dictionary<Panel, ToolCell[][]> _toolRows = new Dictionary<Panel, ToolCell[][]>();
        private bool _arrangingTools;

        private static Control[] Line(params Control[] controls) { return controls; }
        private int Px(int value) { return TiaWorkbenchStyle.Pixels(this, value); }

        // Rows describe related controls. Keep the same instances, selection and edits when the available width changes.
        private void ToolRows(Panel card, params Control[][] lines)
        {
            if (!_referenceLayout) return;
            var all = new[] { Line(card.Controls[0]), Line(card.Controls[1]) }.Concat(lines);
            int order = 0;
            _toolRows.Add(card, all.Select(line => line.Select(control =>
            {
                control.Anchor = AnchorStyles.Left | AnchorStyles.Top;
                control.TabIndex = order++;
                var cell = new ToolCell { Control = control, DesignWidth = control.Width };
                var label = control as Label;
                var editor = control as TextBox;
                var input = control as DarkInput;
                var button = control as DarkButton;
                if (label != null)
                {
                    label.AutoSize = false;
                    label.AutoEllipsis = false;
                    label.UseMnemonic = false;
                    label.TextChanged += delegate { LayoutReferenceCards(); };
                }
                if (editor != null) { editor.WordWrap = true; editor.ScrollBars = ScrollBars.Vertical; }
                if (button != null) { button.ApplyPalette(Palette); button.AccessibleName = button.Text; }
                if (input != null) input.AccessibleName = input.Inner.AccessibleName = input.Placeholder;
                if (input != null || control is DarkSelect)
                {
                    if (control is DarkSelect) ((DarkSelect)control).Palette = Palette;
                    cell.Caption = new Label { Text = control.AccessibleName, ForeColor = Palette.TextDim, UseMnemonic = false,
                        BackColor = Palette.CardBg, Font = UiKit.CachedFont("Microsoft YaHei UI", 9, FontStyle.Regular) };
                    card.Controls.Add(cell.Caption);
                }
                return cell;
            }).ToArray()).ToArray());
        }

        private int FitToolCard(Panel card, int left, int top, int width)
        {
            int inset = Px(14), gap = Px(8), y = inset;
            int space = Math.Max(1, width - inset * 2);
            card.SuspendLayout();
            try
            {
                foreach (var line in _toolRows[card])
                {
                    int x = inset, bottom = y;
                    foreach (var cell in line)
                    {
                        var control = cell.Control;
                        var label = control as Label;
                        var select = control as DarkSelect;
                        int desired = Px(cell.DesignWidth);
                        if (label != null || control is TextBox) desired = space;
                        if (select != null) desired = Math.Max(desired, select.MeasureItemsWidth());
                        if (control is DarkButton) desired = Math.Max(desired, TextRenderer.MeasureText(control.Text, control.Font).Width + Px(22));
                        if (cell.Caption != null)
                            desired = Math.Max(desired, TextRenderer.MeasureText(cell.Caption.Text, cell.Caption.Font).Width + Px(4));
                        int itemWidth = Math.Min(space, desired);
                        if (x > inset && x + itemWidth > inset + space) { x = inset; y = bottom + gap; }
                        int itemTop = y;
                        if (cell.Caption != null)
                        {
                            int captionHeight = cell.Caption.GetPreferredSize(new Size(itemWidth, 0)).Height + 2;
                            cell.Caption.SetBounds(x, y, itemWidth, captionHeight);
                            itemTop += captionHeight + Px(3);
                        }
                        else if (control is DarkButton && x > inset)
                            itemTop = Math.Max(y, bottom - Px(34));
                        int height = label != null ? Math.Max(label.Font.Height, label.GetPreferredSize(new Size(itemWidth, 0)).Height) + 2 :
                            control is TextBox ? Px(365) : Px(34);
                        control.SetBounds(x, itemTop, itemWidth, height);
                        x += itemWidth + gap;
                        bottom = Math.Max(bottom, control.Bottom);
                    }
                    y = bottom + gap;
                }
                card.SetBounds(left, top, width, y + inset - gap);
                return card.Bottom;
            }
            finally { card.ResumeLayout(); }
        }

        private void LayoutReferenceCards()
        {
            if (!_referenceLayout || _building || _arrangingTools || _toolRows.Count == 0 || _page.ClientSize.Width == 0) return;
            _arrangingTools = true;
            _page.SuspendLayout();
            try
            {
                int gap = Px(10);
                int width = Math.Max(1, _toolViewport.Width - SystemInformation.VerticalScrollBarWidth);
                var cards = _page.Controls.OfType<Panel>().Where(_toolRows.ContainsKey).ToArray();
                bool pair = cards.Length > 1 && width >= Px(900);
                int first = pair ? (width - gap) / 2 : width;
                int y = 0;
                for (int i = 0; i < cards.Length; i++)
                {
                    bool beside = pair && i == 1;
                    int x = beside ? first + gap : 0;
                    int cardWidth = beside ? width - first - gap : i == 0 ? first : width;
                    y = Math.Max(y, FitToolCard(cards[i], x, beside ? 0 : y, cardWidth) + gap);
                }
                _page.Height = y;
            }
            finally { _page.ResumeLayout(true); _arrangingTools = false; }
        }

        // In-memory only. A project can revisit an unfinished calculation or edited template without inheriting another project's input.
        private readonly Dictionary<string, string[]> _inputs = new Dictionary<string, string[]>();
        private string _inputKey;

        private string ToolInputKey()
        {
            var project = CurrentProject == null ? null : CurrentProject();
            return (project == null ? "" : project.Id) + "/" + _mode.SelectedIndex + "/" + _referenceLayout;
        }

        private IEnumerable<Control> EditableFields()
        {
            return _page.Controls.OfType<Panel>().SelectMany(card => card.Controls.Cast<Control>())
                .Where(item => item is TextBox || item is DarkInput || item is DarkSelect);
        }

        private void KeepInputs()
        {
            if (_inputKey != null)
                _inputs[_inputKey] = EditableFields().Select(item => item is DarkSelect ? ((DarkSelect)item).SelectedText : item.Text).ToArray();
        }

        private void RestoreInputs()
        {
            _inputKey = ToolInputKey();
            string[] values;
            if (!_inputs.TryGetValue(_inputKey, out values)) return;
            var fields = EditableFields().ToArray();
            if (fields.Length != values.Length) return;
            // A preset change can fill an adjacent field. Restore the user's own text last.
            for (int i = 0; i < fields.Length; i++)
            {
                var select = fields[i] as DarkSelect;
                if (select != null) select.SelectedIndex = select.Inner.FindStringExact(values[i]);
            }
            for (int i = 0; i < fields.Length; i++)
                if (!(fields[i] is DarkSelect)) fields[i].Text = values[i];
        }
    }
}
