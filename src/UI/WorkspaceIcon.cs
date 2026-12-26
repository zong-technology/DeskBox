using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskBox.UI
{
    // A shared 24-unit grid keeps the rail readable without a private-use symbol font.
    internal static class WorkspaceIcon
    {
        internal static void Draw(Graphics g, string route, Color ink, int x, int y, int size)
        {
            var state = g.Save();
            try
            {
                g.TranslateTransform(x, y);
                g.ScaleTransform(size / 24f, size / 24f);
                using (var pen = new Pen(ink, 1.8f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    switch (route)
                    {
                        case "menu":
                            for (int row = 5; row <= 19; row += 7) g.DrawLine(pen, 3, row, 21, row);
                            break;
                        case "home":
                            g.DrawLines(pen, new[] { new Point(2, 11), new Point(12, 3), new Point(22, 11) });
                            g.DrawLines(pen, new[] { new Point(5, 10), new Point(5, 21), new Point(19, 21), new Point(19, 10) });
                            g.DrawLine(pen, 12, 16, 12, 21);
                            break;
                        case "desktop":
                            g.DrawRectangle(pen, 2, 4, 20, 13);
                            g.DrawLine(pen, 12, 17, 12, 21);
                            g.DrawLine(pen, 7, 21, 17, 21);
                            break;
                        case "projects":
                            g.DrawPolygon(pen, new[] { new Point(2, 5), new Point(9, 5), new Point(12, 8),
                                new Point(22, 8), new Point(22, 20), new Point(2, 20) });
                            g.DrawLine(pen, 2, 11, 22, 11);
                            break;
                        case "tia":
                            g.DrawRectangle(pen, 5, 5, 14, 14);
                            g.DrawRectangle(pen, 10, 10, 4, 4);
                            for (int i = 8; i <= 16; i += 4)
                            {
                                g.DrawLine(pen, i, 2, i, 5);
                                g.DrawLine(pen, i, 19, i, 22);
                                g.DrawLine(pen, 2, i, 5, i);
                                g.DrawLine(pen, 19, i, 22, i);
                            }
                            break;
                        case "dcs":
                            g.DrawRectangle(pen, 9, 3, 6, 6);
                            g.DrawLine(pen, 12, 9, 12, 13);
                            g.DrawLines(pen, new[] { new Point(5, 16), new Point(5, 13), new Point(19, 13), new Point(19, 16) });
                            g.DrawRectangle(pen, 2, 16, 6, 5);
                            g.DrawRectangle(pen, 16, 16, 6, 5);
                            break;
                        case "validation":
                            g.DrawPolygon(pen, new[] { new Point(4, 6), new Point(12, 3), new Point(20, 6),
                                new Point(19, 16), new Point(12, 22), new Point(5, 16) });
                            g.DrawLines(pen, new[] { new Point(8, 12), new Point(11, 15), new Point(16, 10) });
                            break;
                        case "incidents":
                            g.DrawPolygon(pen, new[] { new Point(12, 3), new Point(22, 20), new Point(2, 20) });
                            g.DrawLine(pen, 12, 10, 12, 14);
                            g.DrawLine(pen, 12, 17, 12, 17.2f);
                            break;
                        case "ai":
                            g.DrawPolygon(pen, new[] { new Point(10, 3), new Point(13, 10), new Point(20, 13),
                                new Point(13, 16), new Point(10, 22), new Point(7, 16), new Point(1, 13), new Point(7, 10) });
                            g.DrawLine(pen, 19, 2, 19, 8);
                            g.DrawLine(pen, 16, 5, 22, 5);
                            break;
                        case "search":
                            g.DrawEllipse(pen, 3, 3, 14, 14);
                            g.DrawLine(pen, 15, 15, 21, 21);
                            break;
                        case "automation":
                            g.DrawPolygon(pen, new[] { new Point(14, 2), new Point(4, 14), new Point(11, 14),
                                new Point(10, 22), new Point(20, 10), new Point(13, 10) });
                            break;
                        case "mobile":
                            g.DrawRectangle(pen, 6, 2, 12, 20);
                            g.DrawLine(pen, 11, 18, 13, 18);
                            break;
                        case "settings":
                            g.DrawEllipse(pen, 5, 5, 14, 14);
                            g.DrawEllipse(pen, 10, 10, 4, 4);
                            g.TranslateTransform(12, 12);
                            for (int i = 0; i < 8; i++) { g.DrawLine(pen, 0, 7, 0, 10); g.RotateTransform(45); }
                            break;
                    }
                }
            }
            finally { g.Restore(state); }
        }
    }
}
