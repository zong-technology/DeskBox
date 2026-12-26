using System;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering.Tia;

namespace DeskBox.Data
{
    internal sealed class CommunicationStore
    {
        private readonly string root;

        internal CommunicationStore(string directory)
        {
            root = Path.GetFullPath(Path.Combine(directory, "communication-catalog"));
        }

        internal T Access<T>(string id, CancellationToken token, Func<string, T> action)
        {
            string path = Path.Combine(root, PlcEngineering.Hash(id).Substring(0, 32) + ".json");
            string lockPath = Path.DirectorySeparatorChar == '\\' ? path.ToUpperInvariant() : path;
            using (var gate = new Mutex(false, "DeskBox.Communication." + PlcEngineering.Hash(lockPath)))
            {
                token.ThrowIfCancellationRequested();
                try { if (WaitHandle.WaitAny(new WaitHandle[] { gate, token.WaitHandle }) != 0) token.ThrowIfCancellationRequested(); }
                catch (AbandonedMutexException ex) { AppLog.Write("warn", "silent", "CommunicationStore.cs " + ex.Message); }
                try { token.ThrowIfCancellationRequested(); return action(path); }
                finally { gate.ReleaseMutex(); }
            }
        }

        internal static CommunicationCatalog Load(string path, string id)
        {
            var current = Read(path, id);
            if (current != null) return current;
            var backup = Read(path + ".bak", id);
            if (backup != null) { backup.Recovered = true; return backup; }
            if (File.Exists(path) || File.Exists(path + ".bak") || Directory.Exists(path) || Directory.Exists(path + ".bak"))
                throw new InvalidDataException("通信台账无法校验且没有可读取的上一版。原文件已保留。");
            return new CommunicationCatalog { ProjectId = id };
        }

        private static CommunicationCatalog Read(string path, string id)
        {
            var envelope = Json.Load<TagEnvelope>(path, null);
            if (envelope == null) return null;
            if (envelope.Version > 1) throw new InvalidDataException("通信台账来自更高版本。");
            if (envelope.Version != 1 || string.IsNullOrEmpty(envelope.Payload) ||
                PlcEngineering.Hash(envelope.Payload) != envelope.Sha256) return null;
            var data = Json.FromJson<CommunicationCatalog>(envelope.Payload);
            if (data == null || data.ProjectId != id || string.IsNullOrEmpty(data.Stamp) || data.Revisions == null ||
                data.Revisions.Any(item => item == null || item.ProjectId != id || string.IsNullOrEmpty(item.Id) ||
                    item.Document == null || item.Document.Source == null || item.Document.Records == null ||
                    item.Document.Records.Any(row => row == null || row.Fields == null))) return null;
            return data;
        }

        internal static void Save(string path, CommunicationCatalog data, CancellationToken token, bool preserve)
        {
            data.Stamp = Guid.NewGuid().ToString("N");
            var payload = Json.ToJson(data);
            if (payload.Length > 16 * 1024 * 1024) throw new IOException("通信台账达到单项目存储上限。变更未保存。");
            token.ThrowIfCancellationRequested();
            Json.SaveAtomic(path, new TagEnvelope { Version = 1, Payload = payload, Sha256 = PlcEngineering.Hash(payload) }, preserve);
        }
    }
}
