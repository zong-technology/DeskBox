using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using DeskBox.Engineering;

namespace DeskBox.UI
{
    internal sealed class ProjectPicker : DarkSelect
    {
        private const string Global = "未绑定工程 · 全局工具";
        private EngineerWorkspace[] _entries = new EngineerWorkspace[0];
        private EngineerWorkspace Selected { get { return SelectedIndex <= 0 ? null : _entries[SelectedIndex]; } }
        internal string ProjectId { get { return Selected == null ? "" : Selected.Id; } }

        internal ProjectPicker() : base(null) { }

        private static string Title(EngineerWorkspace project)
        {
            return project == null ? Global : (project.Archived ? "已归档 · " : "") + project.Name;
        }

        private static string LabelFor(EngineerWorkspace project)
        {
            return Title(project) + (project == null || string.IsNullOrWhiteSpace(project.Number) ? "" : " · " + project.Number);
        }

        internal void RefreshProjects(List<EngineerWorkspace> projects, EngineerWorkspace current)
        {
            var entries = new EngineerWorkspace[] { null }.Concat(projects).ToArray();
            var names = entries.Select(LabelFor).ToArray();
            if (!Inner.Items.Cast<string>().SequenceEqual(names))
            {
                Inner.Items.Clear();
                Inner.Items.AddRange(names);
            }
            _entries = entries;
            SelectedIndex = current == null ? 0 : Array.FindIndex(entries, p => p != null && p.Id == current.Id);
            AccessibleDescription = current == null ? Global + "，可在项目中心新增项目。" : LabelFor(current) + " · " + current.Root;
        }

        protected override ContextMenuStrip CreateMenu()
        {
            var menu = new ContextMenuStrip
            {
                Renderer = new ProjectMenuRenderer(Palette), ShowImageMargin = false,
                BackColor = Palette.Panel, ForeColor = Palette.Text, Padding = new Padding(Dpi.D(this, 4))
            };
            menu.Name = "active-project-menu";
            menu.MinimumSize = new Size(Width, 0);
            menu.ShowItemToolTips = true;
            menu.Font = UiKit.CachedFont("Microsoft YaHei UI", 10, FontStyle.Regular);
            var duplicates = new HashSet<string>(_entries.GroupBy(LabelFor).Where(group => group.Count() > 1).Select(group => group.Key));
            foreach (var entry in _entries)
            {
                string id = entry == null ? "" : entry.Id;
                string label = LabelFor(entry);
                if (entry != null && duplicates.Contains(label)) label += " · " + entry.Root;
                var item = MenuBuilder.Item((id == ProjectId ? "✓   " : "     ") + label.Replace("&", "&&"), delegate
                {
                    // Pinning or archiving while the menu is open can change every row index.
                    int index = Array.FindIndex(_entries, p => (p == null ? "" : p.Id) == id);
                    if (index >= 0) SelectedIndex = index;
                });
                item.Tag = id;
                item.AccessibleName = label;
                item.ToolTipText = entry == null ? Global : LabelFor(entry) + "\n" + entry.Root;
                item.Padding = new Padding(Dpi.D(this, DesignTokens.Space4));
                menu.Items.Add(item);
            }
            menu.Opened += delegate { if (SelectedIndex >= 0) menu.Items[SelectedIndex].Select(); };
            return menu;
        }

        private sealed class ProjectMenuRenderer : DarkMenuRenderer
        {
            private readonly Palette _palette;
            internal ProjectMenuRenderer(Palette palette) : base(palette) { _palette = palette; }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (e.Item.Selected)
                    Palette.FillRounded(e.Graphics, _palette.Hover, new Rectangle(Point.Empty, e.Item.Size), DesignTokens.RadiusSmall);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = Palette;
            bool active = MenuOpen || Focused;
            var accent = p.IsLight ? UiKit.Mix(p.Accent, p.Text, .72) : p.Accent;
            var bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            Palette.FillRounded(g, Hovered || MenuOpen ? p.Hover : p.CardBg, bounds, p.ControlRadius);
            Palette.DrawRounded(g, active || Hovered ? accent : UiKit.Mix(p.Line, accent, .48),
                bounds, p.ControlRadius, active ? 2 : 1);
            int gap = Dpi.D(this, DesignTokens.Space8);
            int side = Dpi.D(this, 18);
            int left = gap + gap / 2;
            if (Width >= Dpi.D(this, 190))
            {
                WorkspaceIcon.Draw(g, "projects", accent, left, (Height - side) / 2, side);
                left += side + gap;
            }
            int cx = Width - gap * 2, cy = Height / 2, dy = MenuOpen ? -gap / 4 : gap / 4;
            using (var pen = new Pen(active ? accent : p.TextDim, Math.Max(1.5f, gap / 5f)))
                g.DrawLines(pen, new[] { new Point(cx - gap / 2, cy - dy), new Point(cx, cy + dy), new Point(cx + gap / 2, cy - dy) });

            var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            int right = cx - gap * 2;
            var project = Selected;
            if (project != null && !string.IsNullOrWhiteSpace(project.Number) && right - left >= Dpi.D(this, 120))
            {
                var font = UiKit.CachedFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
                int width = Math.Min((right - left) / 2, TextRenderer.MeasureText(project.Number, font).Width);
                TextRenderer.DrawText(g, project.Number, font, new Rectangle(right - width, 0, width, Height),
                    p.TextDim, flags | TextFormatFlags.Right);
                right -= width + gap;
            }
            if (right <= left) return;
            var titleFont = UiKit.CachedFont("Microsoft YaHei UI", 10, FontStyle.Bold);
            string title = UiKit.Ellipsis(g, Title(project), titleFont, right - left);
            TextRenderer.DrawText(g, title, titleFont, new Rectangle(left, 0, right - left, Height), p.Text, flags);
        }
    }
}
