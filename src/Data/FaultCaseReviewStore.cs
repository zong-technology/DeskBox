using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering.Tia;

namespace DeskBox.Data
{
    internal sealed class FaultCaseReviewStore
    {
        internal const string Folder = "fault-case-reviews";
        internal const string FileName = "records.json";
        private const int Schema = 1;

        private sealed class Envelope
        {
            public int Version;
            public string Payload, Sha256;
        }

        internal sealed class Ledger
        {
            public string ProjectId = "";
            public List<FaultCaseReview> Reviews = new List<FaultCaseReview>();
            internal bool Recovered;
        }

        private readonly string root;

        internal FaultCaseReviewStore(string dataDirectory) { root = Path.Combine(dataDirectory, Folder); }

        internal T Access<T>(string projectId, CancellationToken token, Func<string, Ledger, T> action)
        {
            string directory = Path.Combine(root, Key(projectId));
            return ValidationStore.WithDirectory(directory, token, path =>
            {
                RequireOrdinary(root);
                RequireOrdinary(path);
                string file = Path.Combine(path, FileName);
                return action(file, Load(file, projectId));
            });
        }

        private static string Key(string projectId) { return PlcEngineering.Hash(projectId).Substring(0, 32); }

        private static Ledger Load(string path, string projectId)
        {
            var primary = Read(path, projectId);
            if (primary != null) return primary;
            var previous = Read(path + ".bak", projectId);
            if (previous != null) { previous.Recovered = true; return previous; }
            if (File.Exists(path) || File.Exists(path + ".bak") || Directory.Exists(path) || Directory.Exists(path + ".bak"))
                throw new InvalidDataException("无法校验故障案例复核台账，且没有可读取的上一版。");
            return new Ledger { ProjectId = projectId };
        }

        private static Ledger Read(string path, string projectId)
        {
            var envelope = ReadEnvelope(path);
            if (envelope == null || envelope.Version != Schema || string.IsNullOrEmpty(envelope.Payload) ||
                PlcEngineering.Hash(envelope.Payload) != envelope.Sha256) return null;
            var data = Json.FromJson<Ledger>(envelope.Payload);
            if (data == null || string.IsNullOrWhiteSpace(data.ProjectId) || (projectId != null && data.ProjectId != projectId) ||
                Key(data.ProjectId) != Path.GetFileName(Path.GetDirectoryName(path)) || data.Reviews == null) return null;
            Guid id;
            if (data.Reviews.Any(row => row == null || !Guid.TryParseExact(row.Id, "N", out id) ||
                string.IsNullOrWhiteSpace(row.IncidentId) || string.IsNullOrWhiteSpace(row.ReviewedBy) ||
                row.Version < 1 || row.ReviewedAt < 1 || row.Fingerprint == null || row.Fingerprint.Length != 64 ||
                row.Fingerprint.Any(character => !Uri.IsHexDigit(character))) ||
                data.Reviews.Select(row => row.Id).Distinct(StringComparer.Ordinal).Count() != data.Reviews.Count) return null;
            return data;
        }

        private static Envelope ReadEnvelope(string path)
        {
            RequireOrdinary(path);
            var envelope = Json.Load<Envelope>(path, null);
            if (envelope != null && envelope.Version > Schema) throw new InvalidDataException("故障案例复核台账来自更高版本。");
            return envelope;
        }

        private static void RequireOrdinary(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("故障案例复核台账不使用重解析路径。");
            }
            catch (FileNotFoundException ex) { AppLog.Write("warn", "silent", "FaultCaseReviewStore.cs " + ex.Message); }
            catch (DirectoryNotFoundException ex) { AppLog.Write("warn", "silent", "FaultCaseReviewStore.cs " + ex.Message); }
        }

        internal static void Save(string path, Ledger data, CancellationToken token, bool keepPrevious)
        {
            if (keepPrevious) ReadEnvelope(path + ".bak");
            string payload = Json.ToJson(data);
            if (payload.Length > 16 * 1024 * 1024) throw new IOException("故障案例复核台账达到单项目容量上限。");
            token.ThrowIfCancellationRequested();
            Json.SaveAtomic(path, new Envelope { Version = Schema, Payload = payload, Sha256 = PlcEngineering.Hash(payload) }, keepPrevious);
        }

        internal static void Restore(string path, Ledger data, CancellationToken token)
        {
            if (!data.Recovered) throw new InvalidOperationException("此复核台账无需从上一版恢复。");
            token.ThrowIfCancellationRequested();
            try { if (File.Exists(path)) File.Copy(path, path + ".damaged-" + Guid.NewGuid().ToString("N").Substring(0, 12)); } catch (Exception ex) { AppLog.Write("warn", "data", "损坏文件保留失败: " + ex.Message); }
            Save(path, data, token, false);
        }

        internal static IEnumerable<string> Directories(string dataDirectory)
        {
            string root = Path.Combine(dataDirectory, Folder);
            RequireOrdinary(root);
            if (!Directory.Exists(root)) yield break;
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                string name = Path.GetFileName(directory);
                if (name.Length != 32 || name.Any(character => !Uri.IsHexDigit(character))) continue;
                RequireOrdinary(directory);
                yield return directory;
            }
        }

        internal static void CheckBackup(string directory)
        {
            string file = Path.Combine(directory, FileName);
            foreach (var path in new[] { file, file + ".bak" })
                if ((File.Exists(path) || Directory.Exists(path)) && Read(path, null) == null)
                    throw new InvalidDataException("备份中的故障案例复核台账无法校验。");
        }

        internal static void RequireRestorable(string directory)
        {
            RequireOrdinary(Path.GetDirectoryName(directory));
            RequireOrdinary(directory);
            string file = Path.Combine(directory, FileName);
            ReadEnvelope(file);
            ReadEnvelope(file + ".bak");
        }
    }
}
