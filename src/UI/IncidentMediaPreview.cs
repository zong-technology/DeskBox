using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Integration;
using DeskBox.UI.Views;

namespace DeskBox.UI
{
    // Playback stays in a child window. Never shell-execute an attachment or leave a temporary video copy.
    internal sealed class IncidentMediaPreview : Form
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int mciSendString(string command, StringBuilder output, int length, IntPtr callback);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern bool mciGetErrorString(int code, StringBuilder buffer, int length);
        private readonly string alias = "dbx" + Guid.NewGuid().ToString("N");
        private readonly Panel surface;
        private readonly Label message;
        private bool opened;

        internal static bool NeedsCodec(string name)
        {
            var extension = Path.GetExtension(name).ToLowerInvariant();
            return extension == ".heic" || extension == ".heif";
        }

        internal static string PathFor(ValidationService service, ProjectContext project, IncidentMediaFile draft, Evidence record, CancellationToken token)
        {
            if (draft == null) return service.EvidencePath(project, record, token);
            var path = EngineeringFiles.Require(project, Path.Combine(project.Root, draft.Document));
            if (!project.SameScope(draft.Project) || service.PrepareIncidentMedia(project, path, token).Sha256 != draft.Sha256)
                throw new IOException("附件已变化，请重新选择。");
            return path;
        }

        internal static Bitmap Photo(ValidationService service, ProjectContext project, IncidentMediaFile draft, Evidence record,
            CancellationToken token, int maxEdge = 1920)
        {
            var path = PathFor(service, project, draft, record, token);
            using (var input = File.OpenRead(path))
            using (var original = Image.FromStream(input, false, false))
            {
                token.ThrowIfCancellationRequested();
                if ((long)original.Width * original.Height > 64000000)
                    throw new InvalidDataException("原图尺寸较大，请导出原件查看。");
                var max = Math.Max(original.Width, original.Height);
                double ratio = Math.Min(1d, (double)maxEdge / max);
                var output = new Bitmap(Math.Max(1, (int)(original.Width * ratio)), Math.Max(1, (int)(original.Height * ratio)));
                try
                {
                    using (var graphics = Graphics.FromImage(output))
                    {
                        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        graphics.DrawImage(original, new Rectangle(Point.Empty, output.Size));
                    }
                    // EXIF rotation applies only to the displayed bitmap. Stored bytes are immutable.
                    if (Array.IndexOf(original.PropertyIdList, 0x112) >= 0)
                    {
                        var orientation = original.GetPropertyItem(0x112).Value;
                        var rotations = new[] { 0, 0, 4, 2, 6, 5, 1, 7, 3 };
                        if (orientation.Length > 0 && orientation[0] < rotations.Length)
                            output.RotateFlip((RotateFlipType)rotations[orientation[0]]);
                    }
                    token.ThrowIfCancellationRequested();
                    return output;
                }
                catch { output.Dispose(); throw; }
            }
        }

        internal IncidentMediaPreview(string name, Image image, string videoPath, Palette colors)
        {
            Name = "incident-media-viewer";
            Text = name;
            Font = UiKit.CachedFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = colors.HeaderBg;
            ForeColor = colors.Text;
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(1060, area.Width - 64), Math.Min(720, area.Height - 100));
            MinimumSize = new Size(420, 315);
            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs args) { if (args.KeyCode == Keys.Escape) Close(); };
            if (image != null)
            {
                Controls.Add(new PictureBox { Image = image, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = name });
                return;
            }
            surface = new Panel { Dock = DockStyle.Fill };
            message = new Label { Name = "incident-playback-status", AutoSize = true, Padding = new Padding(8), Dock = DockStyle.Bottom,
                Text = "正在打开本机视频…" };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
            foreach (var action in new[] { new[] { "重播", "play", " from 0" }, new[] { "暂停", "pause", "" }, new[] { "继续", "resume", "" } })
            {
                var button = new DarkButton(action[0]) { Palette = colors, Font = Font, Width = TiaWorkbenchStyle.Pixels(this, 78),
                    Height = TiaWorkbenchStyle.Pixels(this, 34), AccessibleName = action[0] };
                button.Click += delegate { if (Send(action[1] + " " + alias + action[2])) message.Text = "已请求" + action[0]; };
                bar.Controls.Add(button);
            }
            Controls.Add(surface);
            Controls.Add(bar);
            Controls.Add(message);
            surface.Resize += delegate { if (opened && surface.Width > 0 && surface.Height > 0) FitVideo(); };
            Shown += delegate
            {
                if (videoPath.IndexOf('"') >= 0) throw new InvalidDataException("视频路径无效。");
                opened = Send("open \"" + videoPath + "\" type MPEGVideo alias " + alias + " parent " + surface.Handle + " style child");
                bar.Enabled = opened;
                if (opened && FitVideo() && Send("play " + alias)) message.Text = "本机播放 · Esc 返回";
            };
        }

        private bool FitVideo()
        {
            return Send("put " + alias + " window at 0 0 " + surface.Width + " " + surface.Height);
        }

        private bool Send(string command)
        {
            int code = mciSendString(command, null, 0, IntPtr.Zero);
            if (code == 0) return true;
            var reason = new StringBuilder(240);
            mciGetErrorString(code, reason, reason.Capacity);
            message.Text = "系统播放器无法完成操作，可导出原件后使用兼容播放器。" + Environment.NewLine + reason;
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && opened) { opened = false; mciSendString("close " + alias, null, 0, IntPtr.Zero); }
            base.Dispose(disposing);
        }
    }
}
