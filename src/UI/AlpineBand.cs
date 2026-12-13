using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeskBox.UI
{
    // One static scene for both palettes. Only the heading contains scenery, never the editing surface.
    internal sealed class AlpineBand : Panel
    {
        private static readonly Lazy<Bitmap> Scene = new Lazy<Bitmap>(LoadScene);
        internal static readonly Color TitleInk = Color.FromArgb(249, 251, 255);
        internal static readonly Color HintInk = Color.FromArgb(226, 233, 255);
        private static readonly Color Slate = Color.FromArgb(22, 31, 55);

        internal AlpineBand()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Slate;
        }

        private static Bitmap LoadScene()
        {
            using (var stream = typeof(AlpineBand).Assembly.GetManifestResourceStream("DeskBox.Alpine"))
            {
                if (stream == null) return null;
                using (var original = Image.FromStream(stream)) return new Bitmap(original);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var area = ClientRectangle;
            if (area.Width < 1 || area.Height < 1) return;
            if (SystemInformation.HighContrast || Scene.Value == null)
            {
                e.Graphics.Clear(Slate);
                return;
            }
            var image = Scene.Value;
            var ratio = Math.Max((float)area.Width / image.Width, (float)area.Height / image.Height);
            float w = area.Width / ratio, h = area.Height / ratio;
            float top = Math.Max(0, Math.Min(image.Height - h, image.Height * .411f - h * .59f));
            e.Graphics.DrawImage(image, area, (image.Width - w) / 2, top, w, h, GraphicsUnit.Pixel);
            using (var shade = new LinearGradientBrush(area, Color.FromArgb(221, Slate), Color.FromArgb(42, Slate), 0f))
            {
                shade.Blend = new Blend { Positions = new[] { 0f, .36f, .68f, 1f }, Factors = new[] { 0f, .19f, 1f, .32f } };
                e.Graphics.FillRectangle(shade, area);
            }
            using (var edge = new Pen(Color.FromArgb(155, 183, 206, 255)))
                e.Graphics.DrawLine(edge, 0, area.Bottom - 1, area.Right, area.Bottom - 1);
        }
    }
}
