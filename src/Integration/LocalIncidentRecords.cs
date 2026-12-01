using System.Collections.Generic;
using System.IO;
using System.Threading;
using DeskBox.Core;
using DeskBox.Sync;

namespace DeskBox.Integration
{
    internal static class LocalIncidentRecords
    {
        internal static IEnumerable<KeyValuePair<IncidentDto, long>> Read(string dataDirectory, string projectId, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string path = SyncStore.RecordPath(dataDirectory);
            if (!File.Exists(path)) yield break;
            List<SyncRecord> records;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            using (var reader = new StreamReader(stream))
                records = Json.FromJson<List<SyncRecord>>(reader.ReadToEnd());
            if (records == null) throw new InvalidDataException("无法读取现场事件存储。");

            foreach (var record in records)
            {
                token.ThrowIfCancellationRequested();
                if (record == null || record.EntityType != "incident" || record.Deleted || record.Version < 1) continue;
                var incident = Json.FromJson<IncidentDto>(record.Json);
                if (incident == null || incident.ProjectId != projectId || string.IsNullOrWhiteSpace(record.Id) || incident.Id != record.Id) continue;
                yield return new KeyValuePair<IncidentDto, long>(incident, record.Version);
            }
        }
    }
}
