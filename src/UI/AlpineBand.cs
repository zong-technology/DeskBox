using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeskBox.UI
{
    // One static scene shared across windows. Data and editing controls keep an opaque reading surface.
    internal sealed class AlpineBand : Panel
    {
        private static readonly Lazy<Bitmap> Scene = new Lazy<Bitmap>(LoadScene);
        internal static readonly Color TitleInk = Color.FromArgb(249, 251, 255);
        internal static readonly Color HintInk = Color.FromArgb(226, 233, 255);
        private static readonly Color Slate = Color.FromArgb(22, 31, 55);

        private int horizon;
        internal int Horizon
        {
            get { return horizon; }
            set { if (value != horizon) { horizon = value; Invalidate(true); } }
        }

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
            float focus = (horizon == 0 ? area.Height : Math.Min(horizon, area.Height)) * .55f;
            float ratio = Math.Max((float)area.Width / image.Width, (area.Height - focus) / (image.Height * .60f));
            ratio = Math.Max(ratio, focus / (image.Height * .40f));
            float w = area.Width / ratio;
            float x = (image.Width - w) * .62f, y = image.Height * .40f - focus / ratio;
            // Transparent children also ask the parent to paint. Sample just their visible region.
            var clip = Rectangle.Intersect(area, e.ClipRectangle);
            if (clip.Width < 1 || clip.Height < 1) return;
            e.Graphics.DrawImage(image, clip, x + clip.X / ratio, y + clip.Y / ratio, clip.Width / ratio, clip.Height / ratio, GraphicsUnit.Pixel);
            using (var shade = new LinearGradientBrush(area, Color.FromArgb(221, Slate), Color.FromArgb(42, Slate), 0f))
            {
                shade.Blend = new Blend { Positions = new[] { 0f, .36f, .68f, 1f }, Factors = new[] { 0f, .19f, 1f, .32f } };
                e.Graphics.FillRectangle(shade, area);
            }
            if (horizon > 0 && area.Height > horizon)
            {
                var body = Rectangle.FromLTRB(0, horizon, area.Right, area.Bottom);
                using (var tint = new LinearGradientBrush(body, Color.FromArgb(125, BackColor), Color.FromArgb(200, BackColor), 90f))
                    e.Graphics.FillRectangle(tint, body);
            }
            using (var edge = new Pen(Color.FromArgb(155, 183, 206, 255)))
                e.Graphics.DrawLine(edge, 0, area.Bottom - 1, area.Right, area.Bottom - 1);
        }
    }
}
