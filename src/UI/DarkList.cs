using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace DeskBox.UI
{
    public class ListRow
    {
        public string[] Cells = new string[0];
        public string Icon = "";
        public object Tag;
        public string Tip = "";
        public Color? Accent;
    }

    /// <summary>自绘通用列表：多列、行内图标、选中、悬停、滚轮、双击、右键。</summary>
    public class DarkList : Control
    {
        private readonly List<ListRow> _rows = new List<ListRow>();
        private int[] _colWidths = new int[] { 300 };
        private int[] _baseWidths = new int[] { 300 };
        private bool _autoFitColumns;
        public bool AutoFitColumns { get{return _autoFitColumns;} set{_autoFitColumns=value;FitColumns();} }
        private string[] _headers = new string[] { "名称" };
        private int _rowH = 26;
        private int _selected = -1;
        private int _hover = -1;
        private int _scroll;
        private readonly ToolTip _tip = new ToolTip {InitialDelay=500,ReshowDelay=100,AutoPopDelay=15000,ShowAlways=true};

        public Palette Palette { get; set; }
        public int RowHeight { get { return _rowH; } set { _rowH = Math.Max(18, value); Invalidate(); } }
        public bool ShowHeader = true;
        public bool CardSurface;
        internal bool InsetRows, StackFirstTwoCells;
        internal bool WrapCells;
        internal bool ShowRowToolTips = true;
        internal bool ScaleHeaderWithFont;
        internal bool ShowKeyboardFocus;
        internal string EmptyText = "暂无数据";
        internal bool MarkSelection;
        internal bool StackWithStatus;
        public event EventHandler SelectionChanged;
        public event EventHandler RowActivated;
        public event MouseEventHandler RowContextMenu;

        public DarkList()
        {
            Palette = Palette.For("midnight", "#6EE7FF");
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(9, 13, 22);
            Font = new Font("Microsoft YaHei UI", 8.8F);
        }

        public void ApplyPalette(Palette p) { Palette = p; BackColor = p.Bg; Invalidate(); }

        public void SetColumns(string[] headers, int[] widths)
        {
            _headers = headers ?? new string[0];
            _baseWidths = widths ?? new int[] { 300 };FitColumns();
            Invalidate();
        }
        protected override void OnResize(EventArgs e){base.OnResize(e);FitColumns();}
        private void FitColumns()
        {
            if(_baseWidths==null)return;_colWidths=(int[])_baseWidths.Clone();
            if(_autoFitColumns&&Width>40&&_colWidths.Length>0){
                double total=_baseWidths.Sum();int count=_baseWidths.Count(w=>w>0),available=Width-24;
                int minimum=count==0?0:Math.Min(72,available/count),remaining=available-minimum*count;
                if(total>0)for(int i=0;i<_colWidths.Length;i++)_colWidths[i]=_baseWidths[i]<=0?0:minimum+(int)(remaining*_baseWidths[i]/total);
            }Invalidate();
        }

        public void SetRows(List<ListRow> rows)
        {
            _tip.SetToolTip(this, ""); _hover=-1;
            _rows.Clear();
            if (rows != null) _rows.AddRange(rows);
            _selected = -1;
            _scroll = 0;
            Invalidate();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        public ListRow SelectedRow { get { return _selected >= 0 && _selected < _rows.Count ? _rows[_selected] : null; } }
        public int SelectedIndex { get { return _selected; } }
        public int RowCount { get { return _rows.Count; } }
        public List<ListRow> Rows { get { return _rows; } }

        public void SelectIndex(int i)
        {
            if (i < -1 || i >= _rows.Count) return;
            _selected = i;
            AccessibleDescription = i < 0 ? "" : RowText(_rows[i]);
            EnsureVisible();
            Invalidate();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        internal int HeaderHeight
        {
            get { return ShowHeader ? ScaleHeaderWithFont ? Math.Max(26, Font.Height + 10) : 26 : 0; }
        }

        private void EnsureVisible()
        {
            if (_selected < 0 || Height - HeaderHeight < _rowH) return;
            int top = _selected * _rowH - _scroll;
            if (top < 0) _scroll = _selected * _rowH;
            else if (top + _rowH > Height - HeaderHeight) _scroll = _selected * _rowH - (Height - HeaderHeight) + _rowH;
            _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll));
        }

        private int MaxScroll
        {
            get { return Math.Max(0, _rows.Count * _rowH - (Height - HeaderHeight)); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(CardSurface?Palette.CardBg:Palette.Bg);

            int x0 = 8;
            if (ShowHeader)
            {
                using (var b = new SolidBrush(Palette.HeaderBg))
                    g.FillRectangle(b, 0, 0, Width, HeaderHeight);
                using (var f = new Font(Font.FontFamily, Font.Size - 0.5f, FontStyle.Bold))
                {
                    int x = x0;
                    for (int c = 0; c < _headers.Length && c < _colWidths.Length; c++)
                    {
                        if (_colWidths[c] <= 0) continue;
                        using (var brush = new SolidBrush(Palette.TextDim)) g.DrawString(_headers[c], f, brush, x, 5);
                        x += _colWidths[c];
                    }
                }
                using (var p = new Pen(Palette.Line))
                    g.DrawLine(p, 0, HeaderHeight - 1, Width, HeaderHeight - 1);
            }

            if (_rows.Count == 0)
            {
                using (var f = new Font("Microsoft YaHei UI", 9.5F))
                {
                    TextRenderer.DrawText(g, EmptyText, f, new Rectangle(0, HeaderHeight, Width, Math.Max(1, Height - HeaderHeight)),
                        Palette.TextDim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
                return;
            }

            // A partially scrolled row must never paint over the column headings.
            var body = g.Save();
            if (ShowHeader)
                g.SetClip(new Rectangle(0, HeaderHeight, Width, Math.Max(0, Height - HeaderHeight)), CombineMode.Intersect);
            int first = Math.Max(0, _scroll / _rowH);
            int last = Math.Min(_rows.Count - 1, ( _scroll + Height - HeaderHeight) / _rowH + 1);
            for (int i = first; i <= last; i++)
            {
                var row = _rows[i];
                int y = HeaderHeight + i * _rowH - _scroll;
                if (y > Height) break;
                var rect = new Rectangle(4, y, Width - 8, _rowH - 1);
                if (InsetRows)
                {
                    var card = new Rectangle(rect.X, rect.Y + 2, rect.Width, Math.Max(1, rect.Height - 4));
                    Palette.FillRounded(g, i == _selected || i == _hover ? Palette.Hover : Palette.PanelAlt, card, 7);
                    if (MarkSelection && i == _selected)
                        Palette.FillRounded(g, Palette.Accent, new Rectangle(4, y + 6, 4, _rowH - 12), 2);
                }
                else if (i == _selected) Palette.FillRounded(g, Color.FromArgb(52, Palette.Accent), rect, 6);
                else if (i == _hover) Palette.FillRounded(g, Palette.Hover, rect, 6);
                if(CardSurface&&!InsetRows)using(var divider=new Pen(Color.FromArgb(65,Palette.Line)))g.DrawLine(divider,8,y+_rowH-1,Width-14,y+_rowH-1);

                if (StackFirstTwoCells && row.Cells.Length >= 2)
                {
                    var flags = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                        TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
                    int width = Math.Max(1, Width - 26);
                    var detailFont = UiKit.CachedFont("Microsoft YaHei UI", DesignTokens.Caption, FontStyle.Regular);
                    int titleHeight = (int)Math.Ceiling(Font.GetHeight(g)) + 3;
                    int detailHeight = (int)Math.Ceiling(detailFont.GetHeight(g)) + 3;
                    int labelTop = y + Math.Max(2, (_rowH - titleHeight - detailHeight) / 2);
                    int titleWidth = width;
                    if (StackWithStatus && row.Cells.Length > 2)
                    {
                        int statusWidth = Math.Min(width / 2, TextRenderer.MeasureText(g, row.Cells[2], detailFont).Width);
                        titleWidth = Math.Max(1, width - statusWidth - 6);
                        TextRenderer.DrawText(g, row.Cells[2], detailFont,
                            new Rectangle(12 + width - statusWidth, labelTop, statusWidth, titleHeight),
                            Palette.Text, flags | TextFormatFlags.Right);
                    }
                    TextRenderer.DrawText(g, row.Cells[0], Font, new Rectangle(12, labelTop, titleWidth, titleHeight),
                        row.Accent ?? Palette.Text, flags);
                    TextRenderer.DrawText(g, row.Cells[1], detailFont,
                        new Rectangle(12, labelTop + titleHeight, width, detailHeight), Palette.TextDim, flags);
                    continue;
                }

                int x = x0;
                if (!string.IsNullOrEmpty(row.Icon))
                {
                    using (var fi = new Font("Segoe UI Emoji", 9F))
                        using(var iconBrush=new SolidBrush(Palette.TextDim))g.DrawString(row.Icon, fi, iconBrush, x, y + (_rowH-fi.Height)/2f);
                    x += 20;
                }
                Color fg = Palette.Text;
                if (row.Accent.HasValue) fg = row.Accent.Value;
                {
                    for (int c = 0; c < row.Cells.Length && c < _colWidths.Length; c++)
                    {
                        int w = _colWidths[c] - (c == 0 && !string.IsNullOrEmpty(row.Icon) ? 20 : 0);
                        if (w <= 4) { x += _colWidths[c]; continue; }
                        using (var brush = new SolidBrush(c == 0 || i == _selected ? fg : Palette.TextDim))
                        {
                            var text = row.Cells[c] ?? "";
                            if (WrapCells)
                            {
                                // Bound both explicit newlines and wrapped words to this one row.
                                var area = new RectangleF(x, y + 1, Math.Max(1, w - 8), _rowH - 3);
                                using (var format = new StringFormat(StringFormatFlags.LineLimit)
                                    { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                                    g.DrawString(text, Font, brush, area, format);
                            }
                            else
                                g.DrawString(Palette.Ellipsis(g, text, Font, w - 8), Font, brush, x, y + (_rowH-Font.Height)/2f);
                        }
                        x += _colWidths[c];
                        if (x > Width) break;
                    }
                }
            }

            g.Restore(body);
            // 滚动条
            if (MaxScroll > 0)
            {
                int trackH = Height - HeaderHeight - 8;
                int barH = Math.Max(30, (int)(trackH * (double)(Height - HeaderHeight) / (_rows.Count * _rowH)));
                int barY = HeaderHeight + 4 + (int)((trackH - barH) * (double)_scroll / Math.Max(1, MaxScroll));
                Palette.FillRounded(g, Color.FromArgb(90, Palette.TextFaint), new Rectangle(Width - 7, barY, 4, barH), 2);
            }

            if (ShowKeyboardFocus && Focused && ClientSize.Width > 4 && ClientSize.Height > 4)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -2, -2), Palette.Text, Palette.CardBg);
        }

        private int RowIndexAt(Point p)
        {
            if (p.Y < HeaderHeight) return -1;
            int idx = (p.Y - HeaderHeight + _scroll) / _rowH;
            return idx >= 0 && idx < _rows.Count ? idx : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = RowIndexAt(e.Location);
            if (idx != _hover) { _hover = idx; _tip.SetToolTip(this,ShowRowToolTips && idx>=0 ? RowText(_rows[idx]) : ""); Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; _tip.SetToolTip(this, ""); Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int idx = RowIndexAt(e.Location);
            if (e.Button == MouseButtons.Left)
            {
                _selected = idx;
                AccessibleDescription = idx < 0 ? "" : RowText(_rows[idx]);
                Invalidate();
                if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            }
            else if (e.Button == MouseButtons.Right && idx >= 0)
            {
                _selected = idx;
                Invalidate();
                if (RowContextMenu != null) RowContextMenu(this, e);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int idx = RowIndexAt(e.Location);
            if (idx >= 0)
            {
                _selected = idx;
                if (RowActivated != null) RowActivated(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll - e.Delta));
            Invalidate();
        }

        private static string RowText(ListRow row) { return string.IsNullOrEmpty(row.Tip) ? string.Join(" · ",row.Cells.Where(c=>!string.IsNullOrEmpty(c)).ToArray()) : row.Tip; }
        protected override void Dispose(bool disposing) { if(disposing)_tip.Dispose();base.Dispose(disposing); }

        protected override bool IsInputKey(Keys keyData)
        {
            return (ShowKeyboardFocus && (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Enter)) || base.IsInputKey(keyData);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if (ShowKeyboardFocus) Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); if (ShowKeyboardFocus) Invalidate(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Down && _selected < _rows.Count - 1) { SelectIndex(_selected + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Up && _selected > 0) { SelectIndex(_selected - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter && SelectedRow != null) { if (RowActivated != null) RowActivated(this, EventArgs.Empty); e.Handled = true; }
        }
    }
}
