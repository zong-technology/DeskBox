using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using DeskBox.Core;
using DeskBox.Data;
using DeskBox.Domain;

namespace DeskBox
{
    public class BackupResult
    {
        public bool Ok;
        public string Message = "";
        public string Directory = "";
        public int FileCount;
    }

    internal class PendingRestore
    {
        public string BackupDirectory = "";
        public long RequestedAt;
    }

    /// <summary>数据备份与恢复。恢复在下次 Store.Init 前执行，并先做自动安全快照。</summary>
    public static class DataBackupService
    {
        private const string PendingFileName = "restore-pending.json";

        public static BackupResult CreateBackup(string label)
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var safeLabel = string.IsNullOrWhiteSpace(label) ? "manual" : Sanitize(label);
            var dest = Path.Combine(Store.DataDir, "backup", safeLabel + "_" + stamp);
            return CreateSnapshot(Store.DataDir, dest);
        }

        public static BackupResult ScheduleRestore(string backupDirectory)
        {
            var check = ValidateBackup(backupDirectory);
            if (!check.Ok) return check;
            try
            {
                Json.SaveAtomic(Path.Combine(Store.DataDir, PendingFileName), new PendingRestore
                {
                    BackupDirectory = Path.GetFullPath(backupDirectory),
                    RequestedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                });
                return new BackupResult { Ok = true, Directory = Path.GetFullPath(backupDirectory), FileCount = check.FileCount, Message = "已安排在下次启动前恢复" };
            }
            catch (Exception ex) { return new BackupResult { Ok = false, Message = "无法安排恢复：" + ex.Message }; }
        }

        public static bool ApplyPendingRestore(out string message)
        {
            message = "没有待恢复的数据";
            var marker = Path.Combine(Store.DataDir, PendingFileName);
            if (!File.Exists(marker)) return false;
            PendingRestore pending = null;
            try { pending = Json.Load<PendingRestore>(marker, null); }
            catch (Exception ex) { AppLog.Write("warn", "silent", "DataBackupService.cs:63 " + ex.Message); }
            if (pending == null || string.IsNullOrWhiteSpace(pending.BackupDirectory))
            {
                TryDelete(marker);
                message = "恢复请求无效，已取消";
                return false;
            }

            var check = ValidateBackup(pending.BackupDirectory);
            if (!check.Ok)
            {
                TryDelete(marker);
                message = check.Message;
                return false;
            }

            try
            {
                foreach (var folder in ValidationDirectories(pending.BackupDirectory))
                {
                    var destination = Path.Combine(Store.DataDir, ValidationStore.FolderName, Path.GetFileName(folder));
                    ValidationStore.WithDirectory(destination, CancellationToken.None, target =>
                    {
                        ValidationStore.RequireRestorableDirectory(target);
                        return true;
                    });
                }
                foreach (var folder in FaultCaseReviewStore.Directories(pending.BackupDirectory))
                {
                    var destination = Path.Combine(Store.DataDir, FaultCaseReviewStore.Folder, Path.GetFileName(folder));
                    ValidationStore.WithDirectory(destination, CancellationToken.None, target =>
                    {
                        FaultCaseReviewStore.RequireRestorable(target);
                        return true;
                    });
                }
                var safety = Path.Combine(Store.DataDir, "backup", "pre_restore_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                var snapshot = CreateSnapshot(Store.DataDir, safety, false);
                safety = snapshot.Directory;
                if (!snapshot.Ok) throw new IOException("创建恢复前安全快照失败：" + snapshot.Message);

                int restored = CopyTree(pending.BackupDirectory, Store.DataDir, true, null, true);
                TryDelete(marker);
                message = "已恢复 " + restored + " 个文件；恢复前快照：" + safety;
                return true;
            }
            catch (Exception ex)
            {
                TryDelete(marker);
                message = "恢复失败：" + ex.Message;
                return false;
            }
        }

        public static BackupResult ValidateBackup(string backupDirectory)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(backupDirectory)) return new BackupResult { Ok = false, Message = "未选择备份目录" };
                var full = Path.GetFullPath(backupDirectory);
                if (Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar)).StartsWith(".snapshot-", StringComparison.Ordinal))
                    return new BackupResult { Ok = false, Message = "此备份尚未完成" };
                if (!System.IO.Directory.Exists(full)) return new BackupResult { Ok = false, Message = "备份目录不存在：" + full };
                int count = System.IO.Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories).Count();
                if (count == 0) return new BackupResult { Ok = false, Message = "所选目录不包含任何备份文件" };
                bool recognizable = File.Exists(Path.Combine(full, "state.json")) || File.Exists(Path.Combine(full, "tasks.json")) || File.Exists(Path.Combine(full, "ai-providers.json"));
                if (!recognizable) return new BackupResult { Ok = false, Message = "所选目录不是可识别的 DeskBox 数据备份" };
                foreach (var directory in ValidationDirectories(full))
                    ValidationStore.WithDirectory(directory, CancellationToken.None, folder => ReadEvidence(folder, true));
                foreach (var directory in FaultCaseReviewStore.Directories(full))
                    ValidationStore.WithDirectory(directory, CancellationToken.None, folder =>
                    {
                        FaultCaseReviewStore.CheckBackup(folder);
                        return true;
                    });
                return new BackupResult { Ok = true, Directory = full, FileCount = count, Message = "备份有效" };
            }
            catch (Exception ex) { return new BackupResult { Ok = false, Message = "检查备份失败：" + ex.Message }; }
        }

        private static BackupResult CreateSnapshot(string source, string destination, bool validateEvidence = true)
        {
            var staging = Path.Combine(Path.GetDirectoryName(destination), ".snapshot-" + Guid.NewGuid().ToString("N").Substring(0, 12));
            try
            {
                Directory.CreateDirectory(staging);
                string excluded = Path.GetFullPath(Path.Combine(source, "backup"));
                int count = CopyTree(source, staging, false, excluded, validateEvidence);
                if (Directory.Exists(destination)) destination += "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                Directory.Move(staging, destination);
                return new BackupResult { Ok = true, Directory = destination, FileCount = count, Message = "备份完成，共 " + count + " 个文件" };
            }
            catch (Exception ex)
            {
                return new BackupResult { Ok = false, Directory = destination, Message = "备份失败：" + ex.Message };
            }
            finally
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
                catch (IOException ex) { AppLog.Write("warn", "silent", "DataBackupService.cs " + ex.Message); }
                catch (UnauthorizedAccessException ex) { AppLog.Write("warn", "silent", "DataBackupService.cs " + ex.Message); }
            }
        }

        private static int CopyTree(string source, string destination, bool restore, string excludedRoot, bool validateEvidence)
        {
            int count = 0;
            source = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar);
            var sourcePrefixLength = source.Length + 1;
            string validationRoot = Path.Combine(source, ValidationStore.FolderName);
            string reviewRoot = Path.Combine(source, FaultCaseReviewStore.Folder);
            foreach (var file in EnumerateFiles(source, new[] { validationRoot, reviewRoot, excludedRoot }))
            {
                if (string.Equals(Path.GetFileName(file), PendingFileName, StringComparison.OrdinalIgnoreCase)) continue;
                string target = Path.Combine(destination, file.Substring(sourcePrefixLength));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                Copy(file, target, restore);
                count++;
            }
            foreach (var folder in ValidationDirectories(source))
            {
                var target = Path.Combine(destination, ValidationStore.FolderName, Path.GetFileName(folder));
                count += ValidationStore.WithDirectory(folder, CancellationToken.None, directory =>
                    restore
                        ? ValidationStore.WithDirectory(target, CancellationToken.None, ignored => CopyValidation(directory, target, true, validateEvidence))
                        : CopyValidation(directory, target, false, validateEvidence));
            }
            foreach (var folder in FaultCaseReviewStore.Directories(source))
            {
                var target = Path.Combine(destination, FaultCaseReviewStore.Folder, Path.GetFileName(folder));
                count += ValidationStore.WithDirectory(folder, CancellationToken.None, directory =>
                    restore
                        ? ValidationStore.WithDirectory(target, CancellationToken.None, ignored => CopyFaultCaseReviews(directory, target, true, true))
                        : CopyFaultCaseReviews(directory, target, false, validateEvidence));
            }
            return count;
        }

        private static IEnumerable<string> EnumerateFiles(string root, string[] exclusions)
        {
            foreach (var file in Directory.EnumerateFiles(root)) yield return file;
            foreach (var child in Directory.EnumerateDirectories(root))
            {
                if (exclusions.Contains(child, StringComparer.OrdinalIgnoreCase) ||
                    (File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) continue;
                foreach (var file in EnumerateFiles(child, exclusions)) yield return file;
            }
        }

        private static int CopyFaultCaseReviews(string source, string target, bool restore, bool validate)
        {
            if (validate) FaultCaseReviewStore.CheckBackup(source);
            if (restore) FaultCaseReviewStore.RequireRestorable(target);
            string primary = Path.Combine(source, FaultCaseReviewStore.FileName);
            string previous = primary + ".bak";
            foreach (var path in new[] { primary, previous })
                if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("故障案例复核台账不使用重解析路径。");
            bool hasPrimary = File.Exists(primary), hasPrevious = File.Exists(previous);
            if (!hasPrimary && !hasPrevious) return 0;
            Directory.CreateDirectory(target);
            int count = 0;
            string targetPrimary = Path.Combine(target, FaultCaseReviewStore.FileName);
            if (hasPrevious || (restore && hasPrimary && File.Exists(targetPrimary + ".bak")))
            {
                Copy(hasPrevious ? previous : primary, targetPrimary + ".bak", restore);
                count++;
            }
            if (hasPrimary || (restore && hasPrevious))
            {
                Copy(hasPrimary ? primary : previous, targetPrimary, restore);
                count++;
            }
            return count;
        }

        private static IEnumerable<string> ValidationDirectories(string source)
        {
            var root = Path.Combine(source, ValidationStore.FolderName);
            if (!Directory.Exists(root)) yield break;
            RequireOrdinaryDirectory(root);
            foreach (var folder in Directory.EnumerateDirectories(root))
            {
                string name = Path.GetFileName(folder);
                if (name.Length != 32 || name.Any(c => !Uri.IsHexDigit(c))) continue;
                RequireOrdinaryDirectory(folder);
                yield return folder;
            }
        }

        private static int CopyValidation(string source, string target, bool restore, bool validate)
        {
            var directory = Path.Combine(source, "evidence");
            var destination = Path.Combine(target, "evidence");
            RequireOrdinaryDirectory(Path.GetDirectoryName(target));
            RequireOrdinaryDirectory(target);
            RequireOrdinaryDirectory(destination);
            if (restore) ValidationStore.RequireRestorableDirectory(target);
            int count = 0;
            if (validate)
            {
                foreach (var entry in ReadEvidence(source, false))
                {
                    Directory.CreateDirectory(destination);
                    Copy(Path.Combine(directory, entry.Key), Path.Combine(destination, entry.Key), restore, entry.Value);
                    count++;
                }
            }
            else if (Directory.Exists(directory))
            {
                RequireOrdinaryDirectory(directory);
                foreach (var file in Directory.EnumerateFiles(directory, "*.bin"))
                {
                    Directory.CreateDirectory(destination);
                    Copy(file, Path.Combine(destination, Path.GetFileName(file)), false);
                    count++;
                }
            }
            Directory.CreateDirectory(target);
            // The evidence required by both record snapshots is in place before metadata is published.
            string primary = Path.Combine(source, "records.json");
            string previous = Path.Combine(source, "records.json.bak");
            if (restore && File.Exists(primary) && !File.Exists(previous) && File.Exists(Path.Combine(target, "records.json.bak")))
            {
                Copy(primary, Path.Combine(target, "records.json.bak"), true);
                count++;
            }
            foreach (var name in new[] { "records.json.bak", "records.json" })
            {
                var file = Path.Combine(source, name);
                if (!File.Exists(file)) continue;
                Copy(file, Path.Combine(target, name), restore);
                count++;
            }
            if (!restore)
                foreach (var damaged in Directory.EnumerateFiles(source, "records.json.damaged-*"))
                {
                    try { File.Copy(damaged, Path.Combine(target, Path.GetFileName(damaged)), true); }
                    catch (Exception ex) { AppLog.Write("warn", "backup", "损坏文件备份失败: " + ex.Message); continue; }
                    count++;
                }
            if (restore && !File.Exists(primary) && File.Exists(previous))
            {
                Copy(previous, Path.Combine(target, "records.json"), true);
                count++;
            }
            return count;
        }

        private static Dictionary<string, Evidence> ReadEvidence(string directory, bool verifyBytes)
        {
            var evidenceRoot = Path.Combine(directory, "evidence");
            RequireOrdinaryDirectory(evidenceRoot);
            var result = new Dictionary<string, Evidence>(StringComparer.Ordinal);
            foreach (var item in ValidationStore.BackupEvidence(directory))
            {
                if (item.Sha256 == null || item.Sha256.Length != 64 || item.Sha256.Any(c => !Uri.IsHexDigit(c)))
                    throw new InvalidDataException("验证证据哈希格式无效。");
                string name = item.Sha256.ToLowerInvariant() + ".bin";
                Evidence previous;
                if (result.TryGetValue(name, out previous))
                {
                    if (previous.Size != item.Size) throw new InvalidDataException("证据记录的长度冲突。");
                    continue;
                }
                var path = Path.Combine(evidenceRoot, name);
                if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("验证证据缺失或路径无效：" + item.FileName);
                if (verifyBytes) CheckEvidence(path, item);
                result.Add(name, item);
            }
            return result;
        }

        private static void CheckEvidence(string file, Evidence item)
        {
            if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("验证证据缺失或路径无效：" + item.FileName);
            using (var stream = File.OpenRead(file))
            using (var hash = SHA256.Create())
            {
                if (stream.Length != item.Size || !string.Equals(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", ""),
                    item.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("验证证据文件核验失败：" + item.FileName);
            }
        }

        private static void RequireOrdinaryDirectory(string path)
        {
            if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("验证数据目录是重解析点。");
        }

        private static void Copy(string source, string target, bool atomic, Evidence expected = null)
        {
            if (!atomic)
            {
                File.Copy(source, target, true);
                if (expected != null) CheckEvidence(target, expected);
                return;
            }
            var tmp = Path.Combine(Path.GetDirectoryName(target), ".restore-" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".tmp");
            try
            {
                using (var input = File.OpenRead(source))
                using (var output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    input.CopyTo(output);
                    output.Flush(true);
                }
                if (expected != null) CheckEvidence(tmp, expected);
                if (File.Exists(target)) File.Replace(tmp, target, null);
                else File.Move(tmp, target);
            }
            finally { TryDelete(tmp); }
        }

        private static string Sanitize(string value)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Trim();
        }

        private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch (Exception ex) { AppLog.Write("warn", "backup", "清理文件失败 " + path + ": " + ex.Message); } }
    }
}

namespace DeskBox
{
    /// <summary>E365 wiring: NAS backup + project sync behind one real entry.
    /// Reuses NasBackupService/ProjectSyncService cores as-is (no new ExtN);
    /// adds unified project-binding validation, unbound default-deny,
    /// delete-not-propagated, and redacted unified receipts.</summary>
    public class SyncReceipt
    {
        public bool Ok; public string State = ""; public string Summary = "";
    }
    public static class ProjectSyncEntry
    {
        private static readonly DeskBox.Engineering.ProjectSyncService SyncCore =
            new DeskBox.Engineering.ProjectSyncService();
        private static SyncReceipt Receipt(bool ok, string state, string summary)
        {
            var safe = AppLog.Redact(summary ?? "");
            AppLog.Write("ProjectSyncEntry", state, safe);
            return new SyncReceipt { Ok = ok, State = state, Summary = safe };
        }
        private static bool Bound(string boundProjectId)
        {
            return !string.IsNullOrWhiteSpace(boundProjectId);
        }
        public static SyncReceipt RunNasBackup(string boundProjectId, NasBackupConfig cfg)
        {
            if (!Bound(boundProjectId))
                return Receipt(false, "denied", "unbound_default_deny");
            var r = NasBackupService.Run(cfg, System.Threading.CancellationToken.None, null);
            return Receipt(r.Ok, r.Ok ? "succeeded" : "failed",
                "copied=" + r.Copied + " skipped=" + r.Skipped + " " + r.Message);
        }
        public static SyncReceipt SyncItem(string boundProjectId, string idem,
            string item, int version, int current)
        {
            if (!Bound(boundProjectId))
                return Receipt(false, "denied", "unbound_default_deny");
            try
            {
                var state = SyncCore.Sync(true, idem, item, version, current);
                var conflict = SyncCore.Conflicts.Contains(item);
                return Receipt(true, conflict ? "conflict_both_kept" : state, item);
            }
            catch (Exception ex) { return Receipt(false, "failed", ex.Message); }
        }
        public static SyncReceipt DeleteItem(string boundProjectId, string key)
        {
            if (!Bound(boundProjectId))
                return Receipt(false, "denied", "unbound_default_deny");
            return Receipt(true, SyncCore.Delete(key), key);
        }
    }
}

namespace DeskBox
{
    using System.Collections.Generic;
    using DeskBox.Engineering;

    // E368 wiring: industrial/TIA/validation/tag cores behind one entry.
    // Cores reused as-is; unified binding check, online read-only write
    // interception, unified redacted receipt. No new ExtN module.
    public static class EngineeringEntry
    {
        private static SyncReceipt Receipt(bool ok, string state, string summary)
        {
            var safe = AppLog.Redact(summary ?? "");
            AppLog.Write("EngineeringEntry", state, safe);
            return new SyncReceipt { Ok = ok, State = state, Summary = safe };
        }
        private static bool Bound(string id) { return !string.IsNullOrWhiteSpace(id); }
        private static SyncReceipt Denied() { return Receipt(false, "denied", "unbound_default_deny"); }

        public static SyncReceipt DiagnoseProfibus(string boundProjectId, List<ProfibusStation> stations)
        {
            if (!Bound(boundProjectId)) return Denied();
            var errors = ProfibusDiagnostics.Validate(stations);
            return Receipt(errors.Count == 0, errors.Count == 0 ? "ok" : "issues",
                           "profibus:" + string.Join(",", errors));
        }
        public static SyncReceipt AnalyzeTia(string boundProjectId, List<TiaVariable> vars,
                                             List<string> used, Dictionary<string, string> assignments)
        {
            if (!Bound(boundProjectId)) return Denied();
            var issues = TiaEngineeringService.Analyze(vars, used, assignments);
            return Receipt(issues.Count == 0, issues.Count == 0 ? "ok" : "issues",
                           "tia:" + string.Join(",", issues));
        }
        public static SyncReceipt ValidationGaps(string boundProjectId, ValidationTraceService trace)
        {
            if (!Bound(boundProjectId)) return Denied();
            var gaps = trace.Uncovered();
            return Receipt(gaps.Count == 0, gaps.Count == 0 ? "ok" : "gaps",
                           "validation_gaps:" + string.Join(",", gaps));
        }
        public static SyncReceipt TagConflicts(string boundProjectId, List<UnifiedTag> tags)
        {
            if (!Bound(boundProjectId)) return Denied();
            var conflicts = UnifiedTagService.FindConflicts(tags);
            return Receipt(conflicts.Count == 0, conflicts.Count == 0 ? "ok" : "conflict",
                           "tag_conflicts:" + string.Join(",", conflicts));
        }
        public static SyncReceipt TryOnlineWrite(string boundProjectId, UnifiedTag tag, string isolationMarker)
        {
            if (!Bound(boundProjectId)) return Denied();
            // Online read-only: write intercepted without authorized isolation.
            if (!UnifiedTagService.TryWrite(tag, isolationMarker))
                return Receipt(false, "write_blocked_readonly", tag.Source + ":" + tag.Address);
            return Receipt(true, "write_allowed_isolated", tag.Source + ":" + tag.Address);
        }
    }
}

namespace DeskBox {
  using System.Collections.Generic;
  using DeskBox.Engineering;
  // E371 wiring: cockpit/smart-desktop/field-ops/automation cores, same entry.
  public static class WorkspaceEntry {
    private static readonly SmartDesktopService _smart = new SmartDesktopService();
    private static readonly FieldOpsService _field = new FieldOpsService();
    private static readonly AutomationFlowService _flow = new AutomationFlowService();
    private static SyncReceipt Receipt(string state, string summary) {
      var safe = AppLog.Redact(summary);
      AppLog.Write("WorkspaceEntry", state, safe);
      return new SyncReceipt { Ok = state != "denied", State = state, Summary = safe };
    }
    private static bool Bound(string boundProjectId) {
      return !string.IsNullOrWhiteSpace(boundProjectId);
    }
    public static SyncReceipt CockpitSummary(string boundProjectId, IEnumerable<string> entries) {
      if (!Bound(boundProjectId)) return Receipt("denied", "unbound_default_deny");
      if (!CockpitService.NoDuplicateEntries(entries))
        return Receipt("duplicate_entry", "duplicate cockpit entry blocked");
      var counts = CockpitService.Aggregate(entries);
      return Receipt("ok", "cockpit kinds=" + counts.Count);
    }
    public static SyncReceipt SmartSearch(string boundProjectId, string project, List<string> files) {
      if (!Bound(boundProjectId)) return Receipt("denied", "unbound_default_deny");
      try {
        var hits = _smart.Search(boundProjectId, project, files);
        return Receipt("ok", "smart hits=" + hits.Count);
      } catch (System.UnauthorizedAccessException) {
        return Receipt("denied", "unbound_default_deny");
      }
    }
    public static SyncReceipt FieldCase(string boundProjectId, string symptom, string cause, string action) {
      if (!Bound(boundProjectId)) return Receipt("denied", "unbound_default_deny");
      _field.AddCase(symptom, cause, action);
      var hits = _field.SearchCase(symptom);
      return Receipt("ok", "field cases=" + hits.Count);
    }
    public static SyncReceipt FlowStep(string boundProjectId, string project, string step) {
      if (!Bound(boundProjectId)) return Receipt("denied", "unbound_default_deny");
      try { _flow.CreateFlow(boundProjectId, project); }
      catch (System.UnauthorizedAccessException) { return Receipt("denied", "unbound_default_deny"); }
      if (!_flow.ReadOnlyStep(step)) return Receipt("write_blocked_readonly", "non-readonly step blocked");
      return Receipt("ok", "readonly step accepted");
    }
  }
}

namespace DeskBox {
  using System.Collections.Generic;
  using DeskBox.Engineering;
  // E395 wiring: IndustrialDiag/NasRestore/Cockpit unified services behind
  // one cross entry; binding/readonly/conflict/delete-not-propagated and
  // redacted unified receipts reused, cores not reimplemented. No new ExtN.
  public static class OperationsEntry {
    private static SyncReceipt Receipt(string state, string summary) {
      var safe = AppLog.Redact(summary ?? "");
      AppLog.Write("OperationsEntry", state, safe);
      return new SyncReceipt { Ok = state != "denied" && state != "readonly_blocked",
                               State = state, Summary = safe };
    }
    private static bool Bound(string id) { return !string.IsNullOrWhiteSpace(id); }
    private static SyncReceipt Denied() { return Receipt("denied", "unbound_default_deny"); }

    public static SyncReceipt DiagWrite(string boundProjectId, string marker) {
      if (!Bound(boundProjectId)) return Denied();
      try { return Receipt(IndustrialDiagService.Write(true, marker), "diag write " + marker); }
      catch (System.UnauthorizedAccessException) { return Denied(); }
    }
    public static SyncReceipt DiagQuality(string boundProjectId, int quality, int a, int b) {
      if (!Bound(boundProjectId)) return Denied();
      var conflicts = IndustrialDiagService.Conflicts(a, b);
      return Receipt(conflicts > 0 ? "conflict" : "ok",
                     "quality=" + IndustrialDiagService.Quality(quality) + " conflicts=" + conflicts);
    }
    public static SyncReceipt NasRestore(string boundProjectId, int localCount, int nasCount) {
      if (!Bound(boundProjectId)) return Denied();
      try {
        var state = NasRestoreService.Restore(true);
        return Receipt(state, "diff=" + NasRestoreService.DiffCount(localCount, nasCount));
      } catch (System.UnauthorizedAccessException) { return Denied(); }
    }
    public static SyncReceipt NasDelete(string boundProjectId, string key) {
      if (!Bound(boundProjectId)) return Denied();
      return Receipt(NasRestoreService.Delete(key), key);
    }
    public static SyncReceipt CockpitBatches(string boundProjectId, IEnumerable<string> entries,
                                             int total, int size, double value, double factor) {
      if (!Bound(boundProjectId)) return Denied();
      if (!CockpitService.NoDup(entries))
        return Receipt("duplicate_entry", "duplicate cockpit entry blocked");
      return Receipt("ok", "batches=" + CockpitService.Batches(total, size) +
                           " scaled=" + CockpitService.Scale(value, factor));
    }
  }
}

namespace DeskBox {
  using System.Collections.Generic;
  using DeskBox.Engineering;
  // E398 wiring: Toolbox/Compliance unified services behind one cross
  // entry; binding/readonly/conflict/delete-not-propagated and redacted
  // unified receipts reused, cores not reimplemented. No new ExtN.
  public static class QualityEntry {
    private static readonly ProjectSyncService _sync = new ProjectSyncService();
    private static SyncReceipt Receipt(string state, string summary) {
      var safe = AppLog.Redact(summary ?? "");
      AppLog.Write("QualityEntry", state, safe);
      return new SyncReceipt { Ok = state != "denied" && state != "readonly_blocked",
                               State = state, Summary = safe };
    }
    private static bool Bound(string id) { return !string.IsNullOrWhiteSpace(id); }
    private static SyncReceipt Denied() { return Receipt("denied", "unbound_default_deny"); }

    public static SyncReceipt ToolboxUse(string boundProjectId, string tool, string marker) {
      if (!Bound(boundProjectId)) return Denied();
      if (marker == null || !marker.StartsWith("isolated:"))
        return Receipt("readonly_blocked", "toolbox write blocked " + tool);
      try { return Receipt("ok", ToolboxService.Use(true, tool)); }
      catch (System.UnauthorizedAccessException) { return Denied(); }
    }
    public static SyncReceipt ToolboxScaleCrc(string boundProjectId, double v,
        double inMin, double inMax, double outMin, double outMax, byte[] data) {
      if (!Bound(boundProjectId)) return Denied();
      var scaled = ToolboxService.Scale(v, inMin, inMax, outMin, outMax);
      return Receipt("ok", "scaled=" + scaled + " crc=" + ToolboxService.Crc16(data));
    }
    public static SyncReceipt ComplianceCheck(string boundProjectId, string project,
        IEnumerable<string> required, IEnumerable<string> covered, string payload) {
      if (!Bound(boundProjectId)) return Denied();
      string report;
      try { report = ComplianceService.Report(boundProjectId, project); }
      catch (System.UnauthorizedAccessException) { return Denied(); }
      var gaps = ComplianceService.Gaps(required, covered);
      var fp = ComplianceService.Fingerprint(payload ?? "");
      var verified = ComplianceService.Verify(payload ?? "", fp);
      return Receipt(gaps.Count > 0 ? "conflict" : "ok",
                     report + " gaps=" + gaps.Count + " verified=" + verified);
    }
    public static SyncReceipt QualityDelete(string boundProjectId, string key) {
      if (!Bound(boundProjectId)) return Denied();
      return Receipt(_sync.Delete(key), key);
    }
  }
}

namespace DeskBox
{
    using System.Collections.Generic;
    using DeskBox.Engineering;

    // E401 wiring: ProjectCloudBindingService (last unwired unified service;
    // ProjectControlService already wired in EngineerHomeView) behind a real
    // entry. Reuses binding/conflict/delete cores; unbound default-deny,
    // redacted unified receipt. No new ExtN.
    public static class BindingEntry
    {
        private static readonly ProjectCloudBindingService _bind = new ProjectCloudBindingService();
        private static readonly ProjectSyncService _sync = new ProjectSyncService();
        private static SyncReceipt Receipt(string state, string summary)
        {
            var safe = AppLog.Redact(summary ?? "");
            AppLog.Write("BindingEntry", state, safe);
            return new SyncReceipt { Ok = state != "denied" && state != "readonly_blocked",
                                     State = state, Summary = safe };
        }
        private static bool Bound(string id) { return !string.IsNullOrWhiteSpace(id); }
        private static SyncReceipt Denied() { return Receipt("denied", "unbound_default_deny"); }

        public static SyncReceipt PairBind(string boundProjectId, string localId)
        {
            if (!Bound(boundProjectId)) return Denied();
            _bind.Pair(); _bind.Bind();
            return Receipt("bound", "cloud_id=" + _bind.CreateOnce(localId) + " state=" + _bind.State);
        }
        public static SyncReceipt CreateOnce(string boundProjectId, string localId)
        {
            if (!Bound(boundProjectId)) return Denied();
            var id = _bind.CreateOnce(localId);
            var resolved = _bind.ResolveOld(localId);
            return Receipt(id == resolved ? "ok" : "conflict", "cloud_id=" + id);
        }
        public static SyncReceipt SyncBound(string boundProjectId, string key, string value,
            int version, int remoteVersion, string marker)
        {
            if (!Bound(boundProjectId)) return Denied();
            if (marker == null || !marker.StartsWith("isolated:"))
                return Receipt("readonly_blocked", "binding sync blocked " + key);
            if (_bind.Conflict(version, remoteVersion))
                return Receipt("conflict", key + " conflict_both_kept");
            try { return Receipt("ok", _bind.Sync(key, value, version)); }
            catch (System.UnauthorizedAccessException) { return Denied(); }
        }
        public static SyncReceipt Revoke(string boundProjectId)
        {
            if (!Bound(boundProjectId)) return Denied();
            _bind.Revoke();
            return Receipt("revoked", "state=" + _bind.State);
        }
        public static SyncReceipt BindingDelete(string boundProjectId, string key)
        {
            if (!Bound(boundProjectId)) return Denied();
            return Receipt(_sync.Delete(key), key);
        }
    }
}

namespace DeskBox
{
    using System.Collections.Generic;
    using DeskBox.Engineering;

    // E404 wiring: existing entries truly chained (Binding/ProjectSync,
    // Quality/Operations, Workspace/Operations). Cores and entry receipts
    // reused as-is; no reimplementation, no new ExtN.
    public static class PipelineEntry
    {
        private static SyncReceipt Receipt(string state, string summary)
        {
            var safe = AppLog.Redact(summary ?? "");
            AppLog.Write("PipelineEntry", state, safe);
            return new SyncReceipt { Ok = state != "denied" && state != "readonly_blocked",
                                     State = state, Summary = safe };
        }
        private static bool Bound(string id) { return !string.IsNullOrWhiteSpace(id); }
        private static SyncReceipt Denied() { return Receipt("denied", "unbound_default_deny"); }

        public static SyncReceipt BindSyncDelete(string boundProjectId, string localId,
            string key, string value, int version, int remoteVersion, string marker)
        {
            if (!Bound(boundProjectId)) return Denied();
            var bind = BindingEntry.PairBind(boundProjectId, localId);
            if (!bind.Ok) return Receipt(bind.State, bind.Summary);
            var sync = BindingEntry.SyncBound(boundProjectId, key, value, version, remoteVersion, marker);
            if (sync.State == "readonly_blocked" || sync.State == "conflict")
                return Receipt(sync.State, sync.Summary);
            var del = BindingEntry.BindingDelete(boundProjectId, key);
            return Receipt(del.State, bind.Summary + " " + sync.Summary + " " + del.Summary);
        }

        public static SyncReceipt QualityOps(string boundProjectId, string tool, string marker,
            string project, IEnumerable<string> required, IEnumerable<string> covered,
            string payload, int quality, int a, int b)
        {
            if (!Bound(boundProjectId)) return Denied();
            var use = QualityEntry.ToolboxUse(boundProjectId, tool, marker);
            if (use.State == "readonly_blocked") return Receipt(use.State, use.Summary);
            var comp = QualityEntry.ComplianceCheck(boundProjectId, project, required, covered, payload);
            var diag = OperationsEntry.DiagQuality(boundProjectId, quality, a, b);
            var state = comp.State == "conflict" || diag.State == "conflict" ? "conflict" : "ok";
            return Receipt(state, use.Summary + " " + comp.Summary + " " + diag.Summary);
        }

        public static SyncReceipt WorkspaceCockpit(string boundProjectId,
            IEnumerable<string> entries, int total, int size, double value, double factor,
            string project, List<string> files)
        {
            if (!Bound(boundProjectId)) return Denied();
            var summary = WorkspaceEntry.CockpitSummary(boundProjectId, entries);
            if (summary.State == "duplicate_entry") return Receipt(summary.State, summary.Summary);
            var batches = OperationsEntry.CockpitBatches(boundProjectId, entries, total, size, value, factor);
            var search = WorkspaceEntry.SmartSearch(boundProjectId, project, files);
            return Receipt(search.State, summary.Summary + " " + batches.Summary + " " + search.Summary);
        }

        public static SyncReceipt RestoreDelete(string boundProjectId, int localCount,
            int nasCount, string key)
        {
            if (!Bound(boundProjectId)) return Denied();
            var restore = OperationsEntry.NasRestore(boundProjectId, localCount, nasCount);
            var del = OperationsEntry.NasDelete(boundProjectId, key);
            var qdel = QualityEntry.QualityDelete(boundProjectId, key);
            return Receipt(qdel.State, restore.Summary + " " + del.Summary + " " + qdel.Summary);
        }
    }
}
