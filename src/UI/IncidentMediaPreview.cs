using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Native;
using DeskBox.UI.Views;

namespace DeskBox.UI
{
    // Playback stays in a child window. Never shell-execute an attachment or leave a temporary video copy.
    internal sealed class IncidentMediaPreview : Form
    {
        private readonly Panel surface;
        private readonly Label message, guidance;
        private readonly FlowLayoutPanel transport;
        private readonly TrackBar seek;
        private readonly DarkButton pause, resume;
        private readonly string path;
        private readonly bool archived;
        private readonly System.Windows.Forms.Timer check = new System.Windows.Forms.Timer { Interval = 100 };
        private readonly Stopwatch opening = new Stopwatch();
        private LocalVideoPlayer player;
        private bool started, seekRejected;
        private int Px(int size) { return TiaWorkbenchStyle.Pixels(this, size); }

        internal static bool NeedsCodec(string name)
        {
            var extension = Path.GetExtension(name).ToLowerInvariant();
            return extension == ".heic" || extension == ".heif";
        }

        internal static Bitmap Photo(ValidationService service, ProjectContext project, IncidentMediaFile draft, Evidence record,
            CancellationToken token, int maxEdge = 1920)
        {
            using (var input = service.OpenIncidentMedia(project, draft, record, token))
            using (var original = Image.FromStream(input, false, false))
            {
                token.ThrowIfCancellationRequested();
                if ((long)original.Width * original.Height > 64000000)
                    throw new InvalidDataException(draft == null ? "原图尺寸较大，请导出原件查看。" :
                        "原图尺寸较大，可继续保存。请在项目目录查看原件。");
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

        internal IncidentMediaPreview(string name, Image image, FileStream original, Palette colors, bool canExport = true)
        {
            Name = "incident-media-viewer";
            Text = name;
            Font = UiKit.CachedFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = colors.HeaderBg;
            ForeColor = colors.Text;
            archived = canExport;
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(Px(940), area.Width - Px(76)), Math.Min(Px(640), area.Height - Px(108)));
            MinimumSize = new Size(Math.Min(Px(490), area.Width - 16), Math.Min(Px(345), area.Height - 16));
            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs args) { if (args.KeyCode == Keys.Escape) Close(); };

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(Px(7)),
                BackColor = colors.CardBg, WrapContents = true };
            transport = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty,
                Visible = false, WrapContents = false };
            bar.Controls.Add(transport);
            if (archived)
                bar.Controls.Add(Command("导出原件", "export", colors, delegate { DialogResult = DialogResult.Retry; Close(); }, true));
            bar.Controls.Add(Command("返回", "back", colors, Close));
            if (image != null)
            {
                Controls.Add(new PictureBox { Image = image, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = name });
                Controls.Add(bar);
                return;
            }

            path = original.Name;
            surface = new Panel { Dock = DockStyle.Fill, BackColor = colors.HeaderBg };
            guidance = new Label { Name = "incident-media-guidance", Visible = false, TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill, BackColor = colors.HeaderBg, UseMnemonic = false, Padding = new Padding(Px(16)),
                Font = UiKit.CachedFont("Microsoft YaHei UI", 11, FontStyle.Regular) };
            surface.Controls.Add(guidance);
            message = new Label { Name = "incident-playback-status", Height = Math.Max(Px(40), Font.Height + Px(16)),
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(Px(12), 0, Px(12), 0), Dock = DockStyle.Bottom,
                ForeColor = colors.TextDim, Text = "正在打开本机视频…" };
            seek = new TrackBar { Name = "incident-viewer-position", AccessibleName = "视频播放位置", Dock = DockStyle.Bottom,
                AutoSize = false, Height = Px(28), TickStyle = TickStyle.None, Visible = false, BackColor = colors.HeaderBg,
                Minimum = 0, Maximum = 1000, SmallChange = 10, LargeChange = 100 };
            seek.Scroll += delegate { if ((MouseButtons & MouseButtons.Left) == 0) SeekToSelection(); };
            seek.MouseUp += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) SeekToSelection(); };
            Controls.Add(surface);
            Controls.Add(seek);
            Controls.Add(message);
            Controls.Add(bar);
            if (NeedsCodec(name))
            {
                Unavailable("HEIF 照片需使用兼容的查看器。", "已核对照片原件");
                return;
            }
            transport.Controls.Add(Command("重播", "restart", colors, () => Transport(() => player.Play(true))));
            pause = Command("暂停", "pause", colors, () => Transport(() => player.Pause()));
            resume = Command("继续", "resume", colors, () => Transport(() => player.Play(false)));
            transport.Controls.AddRange(new Control[] { pause, resume });
            surface.Paint += delegate { if (player != null) player.Repaint(); };
            surface.Resize += delegate { if (player != null) player.Repaint(); };
            check.Tick += delegate { CheckState(); };
            Shown += delegate
            {
                try
                {
                    player = new LocalVideoPlayer(path, surface.Handle);
                    opening.Start();
                    check.Start();
                    CheckState();
                }
                catch (DllNotFoundException) { Unavailable("此电脑未启用 Windows 媒体组件。", "本机无法解码视频"); }
                catch (EntryPointNotFoundException) { Unavailable("当前 Windows 媒体组件不兼容。", "本机无法解码视频"); }
                catch (Exception error) { VideoError(error); }
            };
        }

        private DarkButton Command(string text, string id, Palette colors, Action action, bool primary = false)
        {
            var button = new DarkButton(text) { Name = "incident-viewer-" + id, Palette = colors, Primary = primary,
                Font = Font, AccessibleName = text, Height = Math.Max(Px(35), Font.Height + Px(10)), BackColor = Color.Transparent,
                Width = TextRenderer.MeasureText(text, Font).Width + Px(26), Margin = new Padding(Px(3)) };
            button.Click += delegate { action(); };
            return button;
        }

        private void Transport(Action action)
        {
            if (player == null) return;
            try { action(); }
            catch (Exception error) { VideoError(error); }
        }

        private void SeekToSelection()
        {
            if (player == null || !seek.Visible || seekRejected) return;
            if (!player.TrySeek((double)seek.Value / seek.Maximum))
            {
                seekRejected = true;
                seek.Visible = false;
            }
        }

        private static string Clock(TimeSpan time)
        {
            return (time.TotalHours >= 1 ? (int)time.TotalHours + ":" : "") +
                time.Minutes.ToString("00") + ":" + time.Seconds.ToString("00");
        }

        private void CheckState()
        {
            if (player == null) return;
            try
            {
                Size size;
                var state = player.ReadState(out size);
                pause.Enabled = state == LocalVideoPlayer.State.Playing;
                resume.Enabled = state == LocalVideoPlayer.State.Paused;
                if (state == LocalVideoPlayer.State.Playing || state == LocalVideoPlayer.State.Paused)
                {
                    if (size.Width <= 0 || size.Height <= 0) { Unavailable("无法读取视频画面。", "视频解码失败"); return; }
                    started = true;
                    transport.Visible = true;
                    string status = (state == LocalVideoPlayer.State.Playing ? "本机播放" : "已暂停") + "  ·  " + size.Width + " × " + size.Height;
                    TimeSpan elapsed, length;
                    if (player.ReadTiming(out elapsed, out length))
                    {
                        status += "   " + Clock(elapsed) + " / " + Clock(length);
                        seek.Visible = !seekRejected;
                        if (!seek.Capture)
                            seek.Value = (int)Math.Round((double)elapsed.Ticks / length.Ticks * seek.Maximum);
                    }
                    else seek.Visible = false;
                    message.Text = status + (seekRejected ? "  ·  不支持定位" : "");
                }
                else if (started && state == LocalVideoPlayer.State.Stopped)
                {
                    seek.Visible = false;
                    message.Text = "播放结束";
                }
                else if (state == LocalVideoPlayer.State.Shutdown || (!started && opening.ElapsedMilliseconds >= 8000))
                    Unavailable("本机播放器未能打开该视频。", "无法启动播放");
            }
            catch (Exception error) { VideoError(error); }
        }

        private void VideoError(Exception error)
        {
            Unavailable("Windows 媒体组件无法播放此文件。", "视频解码失败  ·  0x" + error.HResult.ToString("X8"));
        }

        private void Unavailable(string reason, string status)
        {
            ClosePlayer();
            seek.Visible = false;
            transport.Visible = false;
            message.Text = archived ? status + "  ·  可导出原件" : status + "  ·  可继续保存";
            guidance.Text = reason + "\r\n\r\n" + (archived ? "请选择“导出原件”，用兼容的本机应用打开。"
                : "可以继续保存附件，也可用本机应用查看项目内原件。");
            guidance.Visible = true;
        }

        private void ClosePlayer()
        {
            check.Stop();
            if (player != null) { var closing = player; player = null; closing.Dispose(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClosePlayer();
                check.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
