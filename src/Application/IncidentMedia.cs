using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Integration;

namespace DeskBox.AppServices
{
    // A selection is only a fingerprint. The project and bytes are checked again at commit.
    public sealed class IncidentMediaFile
    {
        public const string Photo = "incident-photo";
        public const string Video = "incident-video";
        public const string PhotoPattern = "*.jpg;*.jpeg;*.png;*.heic;*.heif";
        public const string VideoPattern = "*.mp4;*.m4v;*.mov";
        internal readonly ProjectContext Project;
        public string Document { get; private set; }
        public string Sha256 { get; private set; }
        public long Size { get; private set; }
        public string Kind { get; private set; }
        public string FileName { get { return Path.GetFileName(Document); } }

        internal IncidentMediaFile(ProjectContext project, EngineeringSource source, string kind)
        {
            Project = project;
            Document = source.Document;
            Sha256 = source.Sha256;
            Size = source.Bytes;
            Kind = kind;
        }

        public static bool IsMedia(Evidence row)
        {
            return row != null && row.Source != null && (row.Source.Type == Photo || row.Source.Type == Video);
        }

        internal static string Identify(Stream stream, string name, CancellationToken token)
        {
            var ext = Path.GetExtension(name).ToLowerInvariant();
            var header = new byte[32];
            try
            {
                if (stream.Read(header, 0, header.Length) < 16)
                    throw new InvalidDataException("文件为空或不完整。");
                if (ext == ".png" || ext == ".jpg" || ext == ".jpeg")
                {
                    bool png = ext == ".png";
                    bool matches = png ? header.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
                        : header[0] == 255 && header[1] == 216 && header[2] == 255;
                    if (!matches) throw new InvalidDataException("照片格式与扩展名不匹配。");
                    stream.Position = 0;
                    try
                    {
                        using (var image = Image.FromStream(stream, false, false))
                            if (image.Width <= 0 || image.Height <= 0) throw new InvalidDataException("照片尺寸无效。");
                    }
                    catch (ArgumentException) { throw new InvalidDataException("无法读取照片，请检查原件。"); }
                    return Photo;
                }
                if (ext == ".heic" || ext == ".heif" || ext == ".mov" || ext == ".mp4" || ext == ".m4v")
                {
                    bool photo = ext == ".heic" || ext == ".heif";
                    if (CameraContainer.Matches(stream, photo, token)) return photo ? Photo : Video;
                    throw new InvalidDataException(photo ? "不是有效的 HEIC / HEIF 照片。" : "没有可识别的视频轨，或视频文件不完整。");
                }
                throw new InvalidDataException("请选择 JPG、PNG、HEIC、HEIF 照片或 MP4、M4V、MOV 视频。");
            }
            finally { stream.Position = 0; }
        }
    }

    public sealed partial class ValidationService
    {
        public IncidentMediaFile PrepareIncidentMedia(ProjectContext project, string file, CancellationToken token)
        {
            Scope(project);
            EngineeringSource source;
            using (var input = EngineeringFiles.Open(project, file, "incident-media", project.Version, MaxEvidence, token, out source))
                return new IncidentMediaFile(project, source, IncidentMediaFile.Identify(input, source.Document, token));
        }

        internal FileStream OpenIncidentMedia(ProjectContext project, IncidentMediaFile draft, Evidence record, CancellationToken token)
        {
            if (draft == null)
            {
                if (!IncidentMediaFile.IsMedia(record)) throw new InvalidDataException("请选择现场照片或视频。");
                return OpenVerifiedEvidence(project, record, token);
            }
            Scope(project);
            if (!project.SameScope(draft.Project)) throw new UnauthorizedAccessException("附件不属于当前工程范围。");
            EngineeringSource source;
            var input = EngineeringFiles.Open(project, Path.Combine(project.Root, draft.Document), draft.Kind,
                project.Version, MaxEvidence, token, out source);
            if (source.Sha256 == draft.Sha256 && source.Bytes == draft.Size) return input;
            input.Dispose();
            throw new IOException("文件在选择后已变化，请移除并重新添加：" + draft.FileName);
        }

        private void CheckIncidentVersion(ProjectContext project, string id, long version, CancellationToken token)
        {
            var row = LocalIncidentRecords.Read(dataDirectory, project.Id, token).SingleOrDefault(pair => pair.Key.Id == id);
            if (row.Key == null || version <= 0) throw new UnauthorizedAccessException("请先保存当前工程的现场事件。");
            if (row.Value != version) throw new InvalidOperationException("现场事件已更新，请重新打开并核对后再添加附件。");
        }

        public List<Evidence> AttachIncidentMedia(ProjectContext project, string incidentId, long expectedVersion,
            IEnumerable<IncidentMediaFile> files, CancellationToken token, IProgress<string> progress = null)
        {
            var projectId = Scope(project);
            token.ThrowIfCancellationRequested();
            var picks = (files ?? Enumerable.Empty<IncidentMediaFile>()).ToArray();
            if (picks.Length == 0) throw new InvalidOperationException("请先选择照片或视频。");
            if (picks.Any(file => file == null || !project.SameScope(file.Project)))
                throw new UnauthorizedAccessException("附件不属于当前工程范围，请重新选择。");
            CheckIncidentVersion(project, incidentId, expectedVersion, token);
            return ArchiveTransaction(projectId, token, (snapshot, directory, added) =>
            {
                var linked = new HashSet<string>(snapshot.All<TraceLink>().Where(link => link.Kind == "incident"
                    && link.ToId == incidentId && link.TargetProjectId == projectId && link.Status == "active").Select(link => link.FromId));
                var known = snapshot.All<Evidence>().Where(item => linked.Contains(item.Id) && IncidentMediaFile.IsMedia(item))
                    .GroupBy(item => item.Sha256).ToDictionary(group => group.Key, group => group.First());
                var result = new List<Evidence>();
                for (int i = 0; i < picks.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var file = picks[i];
                    if (progress != null) progress.Report("正在复核并归档 " + (i + 1) + " / " + picks.Length + " · " + file.FileName);
                    using (var input = OpenIncidentMedia(project, file, null, token))
                    {
                        Evidence existing;
                        if (known.TryGetValue(file.Sha256, out existing))
                        {
                            if (VerifyBlob(Blob(directory, existing), existing, token) != "verified")
                                throw new IOException("已有附件损坏，请从证据库恢复。");
                            continue;
                        }
                        var draft = new Evidence { Title = file.Kind == IncidentMediaFile.Photo ? "现场照片" : "现场视频" };
                        var origin = new ValidationSource { Document = file.Document, Type = file.Kind,
                            Version = Clean(project.Version, 240), Sha256 = file.Sha256 };
                        var saved = StageEvidence(snapshot, directory, added, draft, input, file.FileName, file.Size, origin, token);
                        known.Add(saved.Sha256, saved);
                        result.Add(saved);
                    }
                }
                // A phone can update, withdraw or move a record while a video is being copied.
                CheckIncidentVersion(project, incidentId, expectedVersion, token);
                foreach (var row in result) LinkIncidentEvidence(snapshot, row, incidentId, expectedVersion);
                token.ThrowIfCancellationRequested();
                return result;
            });
        }
    }
}
