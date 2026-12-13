using System;
using System.Drawing;
using System.Windows.Forms;
using DeskBox.UI.Views;

namespace DeskBox.UI
{
    // Keep the native evidence and case windows on the caller's palette, including nested dialogs.
    internal static class FieldWindowStyle
    {
        internal static Palette Colors(IWin32Window owner)
        {
            var control = owner as Control;
            for (var form = control == null ? null : control.FindForm(); form != null; form = form.Owner)
            {
                var main = form as MainForm;
                if (main != null) return main.Palette;
            }
            return Palette.For("cyber", "#41D9FF");
        }

        internal static void Apply(Form form, IWin32Window owner, string title)
        {
            if (SystemInformation.HighContrast) return;
            var palette = Colors(owner);
            form.BackColor = palette.Bg;
            form.ForeColor = palette.Text;
            Style(form, palette);
            var banner = new AlpineBand { Dock = DockStyle.Top, Name = "field-window-heading",
                Height = TiaWorkbenchStyle.Pixels(form, 52) };
            banner.Controls.Add(new Label { Text = title, Dock = DockStyle.Fill, ForeColor = AlpineBand.TitleInk,
                BackColor = Color.Transparent, Font = UiKit.CachedFont("Microsoft YaHei UI", 13, FontStyle.Bold),
                Padding = new Padding(TiaWorkbenchStyle.Pixels(form, 14), 0, 0, 0), TextAlign = ContentAlignment.MiddleLeft });
            form.Controls.Add(banner);
            Action fit = delegate { banner.Visible = form.ClientSize.Height >= TiaWorkbenchStyle.Pixels(form, 524); };
            form.Resize += delegate { fit(); };
            fit();
        }

        private static void Style(Control host, Palette palette)
        {
            foreach (Control child in host.Controls)
            {
                var grid = child as DataGridView;
                if (grid != null)
                {
                    grid.EnableHeadersVisualStyles = false;
                    grid.BorderStyle = BorderStyle.None;
                    grid.GridColor = palette.Line;
                    grid.BackgroundColor = palette.Panel;
                    grid.ColumnHeadersDefaultCellStyle.BackColor = palette.HeaderBg;
                    grid.ColumnHeadersDefaultCellStyle.ForeColor = palette.TextDim;
                    grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = palette.PanelAlt;
                    grid.DefaultCellStyle.BackColor = palette.CardBg;
                    grid.DefaultCellStyle.ForeColor = palette.Text;
                    grid.DefaultCellStyle.SelectionForeColor = palette.Text;
                    grid.DefaultCellStyle.SelectionBackColor = palette.Hover;
                    continue;
                }
                var input = child as TextBox;
                if (input != null)
                {
                    input.BackColor = palette.PanelAlt;
                    input.ForeColor = palette.Text;
                    input.BorderStyle = BorderStyle.FixedSingle;
                    continue;
                }
                var button = child as Button;
                if (button != null) StyleButton(button, palette);
                else Style(child, palette);
            }
            if (host is FlowLayoutPanel)
                host.ControlAdded += delegate(object sender, ControlEventArgs args)
                {
                    var button = args.Control as Button;
                    if (button != null) StyleButton(button, palette);
                };
        }

        private static void StyleButton(Button button, Palette palette)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.BackColor = palette.PanelAlt;
            button.ForeColor = palette.Text;
            button.FlatAppearance.BorderColor = palette.Line;
            button.FlatAppearance.MouseOverBackColor = palette.Hover;
        }
    }
}
