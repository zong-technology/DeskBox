using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using DeskBox.Domain;

namespace DeskBox.UI
{
    internal sealed class HistorianPlot : Control
    {
        private readonly string[] markers = { "●", "■", "▲" };
        private HistorianSeries[] series = new HistorianSeries[0];
        private HistorianPoint[] points = new HistorianPoint[0];
        private readonly Dictionary<HistorianPoint, long> time = new Dictionary<HistorianPoint, long>();
        private long from, to;

        internal HistorianPlot()
        {
            Name = "historian-plot";
            AccessibleName = "选定变量的历史趋势样本，表格中可查原始数据";
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
            BackColor = SystemColors.Window;
            ForeColor = SystemColors.WindowText;
        }

        internal void Display(HistorianReport report, IEnumerable<HistorianSeries> selected)
        {
            series = selected.ToArray();
            points = series.SelectMany(item => item.Trend).ToArray();
            time.Clear();
            foreach (var point in points) time.Add(point, UtcTicks(point.Utc));
            from = report == null || report.FirstUtc.Length == 0 ? 0 : UtcTicks(report.FirstUtc);
            to = report == null || report.LastUtc.Length == 0 ? from : UtcTicks(report.LastUtc);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var graphics = e.Graphics;
            if (points.Length == 0)
            {
                DrawText(graphics, "选择带有可绘制数值的变量。", new Rectangle(8, 8, Width - 16, Height - 16), TextFormatFlags.WordBreak);
                return;
            }
            int line = Font.Height + 4;
            int left = Math.Min(120, Math.Max(64, TextRenderer.MeasureText("-1.23E+999", Font).Width));
            int top = 8 + line * series.Length;
            var area = new Rectangle(left, top, Width - left - 16, Height - top - 2 * line - 10);
            if (area.Width <= 20 || area.Height <= 20) return;
            for (int index = 0; index < series.Length; index++)
                DrawText(graphics, markers[index] + " " + series[index].Name,
                    new Rectangle(8, 6 + index * line, Width - 16, line), TextFormatFlags.EndEllipsis);

            double low = points.Min(point => point.Value), high = points.Max(point => point.Value);
            double scale = Math.Max(Math.Abs(low), Math.Abs(high));
            if (scale == 0) scale = 1;
            double normalizedLow = low / scale, span = high / scale - normalizedLow;
            using (var axis = new Pen(SystemColors.ControlDarkDark))
            using (var ink = new SolidBrush(SystemColors.Highlight))
            {
                graphics.DrawRectangle(axis, area);
                for (int index = 0; index < series.Length; index++)
                {
                    foreach (var point in series[index].Trend)
                    {
                        float x = area.Left + area.Width * (from == to ? 0.5f : (float)((double)(time[point] - from) / (to - from)));
                        float y = area.Bottom - area.Height * (span == 0 ? 0.5f : (float)((point.Value / scale - normalizedLow) / span));
                        if (index == 0) graphics.FillEllipse(ink, x - 3, y - 3, 6, 6);
                        else if (index == 1) graphics.FillRectangle(ink, x - 3, y - 3, 6, 6);
                        else graphics.FillPolygon(ink, new[] { new PointF(x, y - 4), new PointF(x - 4, y + 3), new PointF(x + 4, y + 3) });
                    }
                }
            }
            DrawText(graphics, high.ToString("G5", CultureInfo.InvariantCulture), new Rectangle(1, area.Top, left - 2, line), TextFormatFlags.Right);
            if (high != low)
                DrawText(graphics, low.ToString("G5", CultureInfo.InvariantCulture), new Rectangle(1, area.Bottom - line, left - 2, line), TextFormatFlags.Right);
            var lhs = new DateTime(from, DateTimeKind.Utc);
            var rhs = new DateTime(to, DateTimeKind.Utc);
            DrawText(graphics, lhs.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                new Rectangle(area.Left, area.Bottom + 3, area.Width, line), TextFormatFlags.EndEllipsis);
            if (rhs != lhs)
                DrawText(graphics, rhs.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    new Rectangle(area.Left, area.Bottom + line + 3, area.Width, line), TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
            DrawText(graphics, "UTC", new Rectangle(2, area.Bottom + 3, left - 4, line), TextFormatFlags.Right);
        }

        private void DrawText(Graphics graphics, string text, Rectangle bounds, TextFormatFlags flags)
        {
            TextRenderer.DrawText(graphics, text, Font, bounds, ForeColor, flags | TextFormatFlags.NoPrefix);
        }

        private static long UtcTicks(string text)
        {
            return DateTime.ParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).Ticks;
        }
    }
}
