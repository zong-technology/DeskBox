using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using DeskBox.Ai;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.Engineering.Tia;

namespace DeskBox.AppServices
{
    // Only a scanner can issue a selection. No caller-supplied path is accepted for opening a record.
    public sealed class TiaLegacyRecord
    {
        internal TiaLegacyRecord() { }
        internal TiaLegacyRecords Owner;
        internal string Key;
        public string Kind { get; internal set; }
        public string Path { get; internal set; }
        public string Sha256 { get; internal set; }
        public string RequestSha256 { get; internal set; }
        public string Sources { get; internal set; }
        public string Fingerprint { get; internal set; }
        public DateTime ModifiedUtc { get; internal set; }
        public string ConfirmedUtc { get; internal set; }
        public bool Blocked { get; internal set; }
    }

    public sealed class TiaLegacyRecords
    {
        private sealed class Link
        {
            public string ProjectId, Key, Sha256, RequestSha256, ConfirmedUtc;
        }

        private readonly WorkspaceStore projects;
        private readonly ProjectContext project;
        private readonly CancellationToken environment;
        private readonly string suffix;
        private readonly string dataRoot;

        public TiaLegacyRecords(WorkspaceStore projects)
        {
            if (projects == null) throw new ArgumentNullException("projects");
            this.projects = projects;
            project = projects.Context;
            dataRoot = AppPaths.DataDir;
            string mode;
            environment = AiEnvironment.Capture(out mode);
            suffix = mode == "local" ? "-local" : "";
        }

        public ProjectContext Project { get { return project; } }
        public bool IsCurrent
        {
            get
            {
                var current = projects.Context;
                return dataRoot == AppPaths.DataDir && environment == AiEnvironment.Token &&
                    (project == null ? current == null : project.SameScope(current));
            }
        }

        private void CheckScope(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!IsCurrent) throw new InvalidOperationException("项目或 AI 环境已变化，请重新打开旧版记录。");
        }

        public TiaLegacyRecord[] Scan(CancellationToken token)
        {
            CheckScope(token);
            var rows = new List<TiaLegacyRecord>();
            // V4 stored only a string. A project name or a path typed into that string is never evidence.
            if (project == null)
                TryAdd(rows, TiaRequirementDrafts.DraftPath(null, suffix != ""), token);
            foreach (var folder in Folders(Path.Combine(dataRoot, "tia-programming" + suffix), token))
                TryAdd(rows, Path.Combine(folder, "task.json"), token);
            foreach (var folder in Folders(TiaOpenness.JobRoot(null), token))
            {
                // A checkpoint is evidence of an interrupted operation, never a successful result.
                var result = Path.Combine(folder, TiaOpenness.ResponseFile);
                TryAdd(rows, File.Exists(result) ? result : Path.Combine(folder, TiaOpenness.WriteCheckpoint), token);
            }
            CheckScope(token);
            return rows.OrderByDescending(row => row.ModifiedUtc).ThenBy(row => row.Key).ToArray();
        }

        private static IEnumerable<string> Folders(string root, CancellationToken token)
        {
            root = PlcEngineering.FullLocalPath(root);
            if (!Directory.Exists(root)) yield break;
            foreach (var path in Directory.EnumerateDirectories(root))
            {
                token.ThrowIfCancellationRequested();
                Guid id;
                if (Guid.TryParseExact(Path.GetFileName(path), "N", out id) && id.ToString("N") == Path.GetFileName(path) &&
                    (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) yield return path;
            }
        }

        private void TryAdd(List<TiaLegacyRecord> rows, string file, CancellationToken token)
        {
            CheckScope(token);
            try
            {
                string unused;
                var row = Inspect(file, null, token, out unused);
                if (row != null) rows.Add(row);
            }
            // An unreadable or foreign record must not reveal its contents or prevent review of the others.
            catch (IOException ex) { AppLog.Write("warn", "silent", "TiaLegacyRecords.cs " + ex.Message); }
            catch (UnauthorizedAccessException ex) { AppLog.Write("warn", "silent", "TiaLegacyRecords.cs " + ex.Message); }
            catch (InvalidDataException ex) { AppLog.Write("warn", "silent", "TiaLegacyRecords.cs " + ex.Message); }
            catch (InvalidOperationException ex) { AppLog.Write("warn", "silent", "TiaLegacyRecords.cs " + ex.Message); }
            catch (ArgumentException ex) { AppLog.Write("warn", "silent", "TiaLegacyRecords.cs " + ex.Message); }
            catch (NotSupportedException ex) { AppLog.Write("warn", "silent", "TiaLegacyRecords.cs " + ex.Message); }
        }

        public string Read(TiaLegacyRecord selection, bool confirmProject, CancellationToken token)
        {
            CheckScope(token);
            if (selection == null || selection.Owner != this || selection.Blocked)
                throw new InvalidOperationException("请从当前列表选择可核对的记录。");
            if (project != null && selection.ConfirmedUtc == null && !confirmProject)
                throw new InvalidOperationException("请先核对来源并确认归属。");
            string text;
            var current = Inspect(selection.Path, selection, token, out text);
            if (current == null || current.Blocked)
                throw new InvalidOperationException("记录、来源或归属已变化，无法打开。请刷新后核对。");
            CheckScope(token);
            if (project != null && current.ConfirmedUtc == null)
            {
                if (!confirmProject) throw new InvalidOperationException("请先核对来源并确认归属。");
                var link = new Link { Key = current.Key, ProjectId = project.Id, Sha256 = current.Sha256,
                    RequestSha256 = current.RequestSha256, ConfirmedUtc = DateTime.UtcNow.ToString("O") };
                var path = LinkPath(current);
                // Atomic create, never replace another project's confirmation, even from another process.
                try { Json.SaveAtomic(path, link, createOnly: true); }
                catch (IOException) { if (!File.Exists(path)) throw; }
                if (!CheckLink(current) || current.Blocked || current.ConfirmedUtc == null)
                    throw new InvalidOperationException("归属记录冲突或已损坏，未覆盖原记录。");
            }
            CheckScope(token);
            selection.ConfirmedUtc = current.ConfirmedUtc;
            return text;
        }

        private string LinkPath(TiaLegacyRecord row)
        {
            return PlcEngineering.FullLocalPath(Path.Combine(dataRoot, "tia-legacy-links", row.Key + ".json"));
        }

        private bool CheckLink(TiaLegacyRecord row)
        {
            string path = LinkPath(row);
            if (!File.Exists(path)) return true;
            string hash;
            Link link;
            try { link = Json.FromJson<Link>(ReadFile(path, 4096, out hash)); }
            catch (InvalidDataException) { link = null; }
            catch (DecoderFallbackException) { link = null; }
            if (link != null && !string.IsNullOrEmpty(link.ProjectId) && link.ProjectId != project.Id) return false;
            DateTime stamp;
            row.Blocked = link == null || link.ProjectId != project.Id || link.Key != row.Key || link.Sha256 != row.Sha256 ||
                link.RequestSha256 != row.RequestSha256 || !DateTime.TryParse(link.ConfirmedUtc, out stamp);
            if (!row.Blocked) row.ConfirmedUtc = link.ConfirmedUtc;
            return true;
        }

        private TiaLegacyRecord Inspect(string file, TiaLegacyRecord selection, CancellationToken token, out string text)
        {
            text = "";
            file = PlcEngineering.FullLocalPath(file);
            if (!File.Exists(file)) return null;
            var folder = Path.GetDirectoryName(file);
            string id = Path.GetFileName(folder), name = Path.GetFileName(file), hash;
            var row = new TiaLegacyRecord { Owner = this, Path = file, ModifiedUtc = File.GetLastWriteTimeUtc(file) };
            TiaProgrammingSource source = null;
            TiaProgrammingTask task = null;
            TiaResult result = null;
            if (name == "task.json")
            {
                task = Json.FromJson<TiaProgrammingTask>(ReadFile(file, 4 * 1024 * 1024, out hash));
                if (task == null || task.Id != id || task.Steps == null || task.Steps.Any(step => step == null)) return null;
                row.Kind = "编程历史";
                row.Key = "task" + suffix + "-" + id;
                source = task.Target == null ? null : task.Target.Source;
                if (project != null && (source == null || source.Files == null || task.Steps.Count == 0 ||
                    task.Steps.Any(step => step.Inputs == null || !step.Inputs.SequenceEqual(source.Files, StringComparer.OrdinalIgnoreCase))))
                    return null;
            }
            else if (name == TiaOpenness.ResponseFile || name == TiaOpenness.WriteCheckpoint)
            {
                string requestHash;
                var job = Json.FromJson<TiaJob>(ReadFile(Path.Combine(folder, TiaOpenness.RequestFile), 256 * 1024, out requestHash));
                if (job == null || project != null && (!string.IsNullOrEmpty(job.ProjectId) && job.ProjectId != project.Id ||
                    !Owns(job.ProjectFile) || !string.Equals(Path.GetExtension(job.ProjectFile), ".ap20", StringComparison.OrdinalIgnoreCase)))
                    return null;
                bool checkpoint = name == TiaOpenness.WriteCheckpoint;
                result = Json.FromJson<TiaResult>(ReadFile(file, 64 * 1024 * 1024, out hash));
                if (result == null || checkpoint && !result.WriteStarted) return null;
                row.RequestSha256 = requestHash;
                row.Kind = checkpoint ? "中断检查点" : "作业回执";
                row.Key = (checkpoint ? "checkpoint-" : "job-") + id;
                source = new TiaProgrammingSource { Native = true, Files = new[] { job.ProjectFile }, Fingerprint = result.SourceHash };
                if (project != null)
                {
                    if (job.Operation == "read-open")
                    {
                        if (job.ProjectId != project.Id || !result.OpenedReadOnly || !string.IsNullOrEmpty(result.Copy)) return null;
                    }
                    else if (!new[] { "inspect", "compile", "scale", "scl" }.Contains(job.Operation) ||
                        !string.Equals(result.Copy, Path.Combine(folder, TiaOpenness.CopyFolder, Path.GetFileName(job.ProjectFile)), StringComparison.OrdinalIgnoreCase) ||
                        !string.IsNullOrEmpty(job.ExpectedSource) && job.ExpectedSource != result.SourceHash || !Digest(result.SourceHash))
                        return null;
                }
            }
            else
            {
                if (project != null) return null;
                string raw = ReadFile(file, 256 * 1024, out hash);
                var requirement = Json.FromJson<string>(raw);
                if (requirement == null || !raw.TrimStart().StartsWith("\"", StringComparison.Ordinal)) return null;
                row.Kind = "已保存需求";
                row.Key = "requirement" + suffix;
                if (selection != null) text = requirement;
            }
            row.Sha256 = hash;
            if (selection != null && (row.Sha256 != selection.Sha256 || row.RequestSha256 != selection.RequestSha256 ||
                row.Key != selection.Key)) return null;
            if (source != null && source.Files != null)
            {
                row.Sources = string.Join(Environment.NewLine, source.Files);
                row.Fingerprint = source.Fingerprint;
            }
            if (project != null)
            {
                if (source == null || source.Files == null || source.Files.Length == 0 || source.Files.Length > 200 ||
                    !source.Files.All(Owns) || task != null && !Digest(source.Fingerprint) || !CheckLink(row)) return null;
                if (source.Native && (source.Files.Length != 1 ||
                    !string.Equals(Path.GetExtension(source.Files[0]), ".ap20", StringComparison.OrdinalIgnoreCase) ||
                    project.NestedRoots.Any(path => ProjectContext.Under(path, Path.GetDirectoryName(source.Files[0]))))) return null;
                if (selection != null && !row.Blocked && !string.IsNullOrEmpty(source.Fingerprint)) source.Verify(token);
            }
            if (selection == null || row.Blocked) return row;
            CheckScope(token);
            if (task != null) text = TaskText(task, folder);
            if (result != null)
                text = (name == TiaOpenness.WriteCheckpoint ? "仅有写入开始检查点，未确认完成。\r\n" : "") +
                    "历史编译状态  " + result.CompileState + "\r\n" + result.Error + "\r\n" + result.Report;
            return row;
        }

        private bool Owns(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) && project.IncludesPath(path) &&
                path == PlcEngineering.FullLocalPath(path) && File.Exists(path);
        }

        private static bool Digest(string text)
        {
            return text != null && text.Length == 64 && text.All(Uri.IsHexDigit);
        }

        private static string TaskText(TiaProgrammingTask task, string folder)
        {
            var content = new StringBuilder().AppendLine("历史需求").AppendLine(task.Requirement)
                .AppendLine().AppendLine("编程记录  " + task.State);
            foreach (var step in task.Steps)
            {
                content.AppendLine(step.StartedUtc + "  " + step.State).AppendLine(step.Summary);
                if (!string.IsNullOrEmpty(step.Error)) content.AppendLine(step.Error);
            }
            if (!string.IsNullOrEmpty(task.DraftFile) && Path.GetFileName(task.DraftFile) == task.DraftFile &&
                task.DraftFile.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && task.DraftFile.EndsWith(".scl", StringComparison.OrdinalIgnoreCase))
            {
                var history = new TiaProgrammingStore(Path.GetDirectoryName(folder));
                try { content.AppendLine().AppendLine("历史草稿 · 只读").AppendLine(history.ReadDraft(task)); }
                catch (IOException) { content.AppendLine("草稿文件不可读。"); }
                catch (InvalidDataException) { content.AppendLine("草稿文件未通过校验。"); }
            }
            return content.ToString();
        }

        private static string ReadFile(string path, int max, out string hash)
        {
            using (var stream = new FileStream(PlcEngineering.FullLocalPath(path), FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(stream))
            using (var sha = SHA256.Create())
            {
                if (stream.Length == 0 || stream.Length > max) throw new InvalidDataException("历史文件长度不符合要求。");
                byte[] bytes = reader.ReadBytes((int)stream.Length);
                hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                int bom = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
                return new UTF8Encoding(false, true).GetString(bytes, bom, bytes.Length - bom);
            }
        }
    }
}
