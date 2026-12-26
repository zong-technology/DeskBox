using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.Sync;

namespace DeskBox.UI.Views
{
    public partial class IncidentsView
    {
        private CancellationTokenSource currentPreview;
        private DarkButton attachmentSummary;
        private PictureBox attachmentPhoto;

        private void AddAttachmentSummary()
        {
            attachmentSummary = new DarkButton("") { Name = "incident-selected-media", Dock = DockStyle.Top,
                Height = Px(36), Font = UiKit.CachedFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular),
                Palette = Palette, Visible = false };
            attachmentPhoto = new PictureBox { Name = "incident-selected-photo", Dock = DockStyle.Top,
                SizeMode = PictureBoxSizeMode.Zoom, BackColor = Palette.HeaderBg, Visible = false, Cursor = Cursors.Hand };
            EventHandler open = delegate
            {
                if (SelectedProjectIncident() != null) Edit(_list.SelectedRow.Tag as SyncRecord, true);
            };
            attachmentPhoto.Click += open;
            attachmentSummary.Click += open;
            inspector.Controls.AddRange(new Control[] { attachmentPhoto, attachmentSummary });
            inspector.SizeChanged += delegate { FitAttachments(); };
            VisibleChanged += delegate
            {
                if (IsDisposed || Disposing) return;
                if (Visible) ShowSelection();
                else ClearAttachmentPreview();
            };
        }

        private void FitAttachments()
        {
            var width = inspector.ClientSize.Width - inspector.Padding.Horizontal;
            var height = inspector.ClientSize.Height - inspector.Padding.Vertical;
            var label = attachmentSummary.AccessibleName ?? "";
            attachmentSummary.Visible = label.Length > 0 && height >= Px(99) && width >= Px(105);
            attachmentSummary.Text = TextRenderer.MeasureText(label, attachmentSummary.Font).Width + Px(12) <= width
                ? label : "照片与视频";
            // Reserve readable lines for the incident first. A scaled 1080p desktop can
            // fit a useful preview even after the toolbar wraps onto a second row.
            int room = height - attachmentSummary.Height - _detailText.Font.Height * 4 - Px(8);
            int preferred = Math.Min(height / 3, width * 9 / 16);
            attachmentPhoto.Height = Math.Max(1, Math.Min(room, preferred));
            attachmentPhoto.Visible = attachmentPhoto.Image != null && attachmentPhoto.Height >= Px(64);
        }

        private void ClearAttachmentPreview()
        {
            if (currentPreview != null) { currentPreview.Cancel(); currentPreview = null; }
            if (attachmentPhoto == null || attachmentPhoto.IsDisposed) return;
            var prior = attachmentPhoto.Image;
            attachmentPhoto.Image = null;
            if (prior != null) prior.Dispose();
            attachmentPhoto.AccessibleName = "";
            attachmentPhoto.Visible = false;
            attachmentSummary.AccessibleName = "";
            attachmentSummary.Visible = false;
        }

        private async void ShowAttachments(IncidentDto item)
        {
            ClearAttachmentPreview();
            var project = _project;
            if (item == null || project == null || item.ProjectId != project.Id || !Visible || !IsHandleCreated) return;
            using (var request = new CancellationTokenSource())
            {
                currentPreview = request;
                var token = request.Token;
                try
                {
                    // Arrow keys and live filtering can move through many rows before the reader settles.
                    await Task.Delay(120, token);
                    var snapshot = await Task.Run(() => new ScreenEvidenceService().ReadIncidentEvidence(project, item.Id, token), token);
                    if (currentPreview != request || !project.SameScope(_projects.Context)) return;
                    var files = snapshot.All<Evidence>().Where(IncidentMediaFile.IsMedia).ToArray();
                    var photos = files.Where(file => file.Source.Type == IncidentMediaFile.Photo).ToArray();
                    attachmentSummary.AccessibleName = files.Length == 0 ? "添加照片或视频" :
                        (snapshot.Recovered ? "备份  " : "查看  ") + "照片 " + photos.Length + "  ·  视频 " + (files.Length - photos.Length);
                    FitAttachments();
                    var photo = photos.Where(file => !IncidentMediaPreview.NeedsCodec(file.FileName))
                        .OrderByDescending(file => file.ArchivedAt).FirstOrDefault();
                    if (photo == null) return;
                    var preview = await Task.Run(() => IncidentMediaPreview.Photo(new ValidationService(), project, null, photo, token, 800), token);
                    if (currentPreview != request || !project.SameScope(_projects.Context)) { preview.Dispose(); return; }
                    attachmentPhoto.AccessibleName = "查看现场照片 " + photo.FileName;
                    attachmentPhoto.Image = preview;
                    FitAttachments();
                }
                catch (OperationCanceledException ex) { AppLog.Write("warn", "silent", "IncidentsView.Media.cs " + ex.Message); }
                catch (Exception)
                {
                    if (currentPreview != request || IsDisposed) return;
                    attachmentSummary.AccessibleName = "影像未载入，点击核对";
                    FitAttachments();
                }
                finally { if (currentPreview == request) currentPreview = null; }
            }
        }
    }
}
