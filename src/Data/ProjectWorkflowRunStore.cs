using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Automation;
using DeskBox.Core;
using DeskBox.Engineering.Tia;

namespace DeskBox.Data
{
    internal sealed class ProjectWorkflowRunStore
    {
        private const int Schema = 1;
        private const int HistoryLimit = 100;
        internal const string FolderName = "wf-runs";
        private const int TimestampLength = 12;
        private const int NonceLength = 20;
        private static readonly ConcurrentDictionary<string, byte> Active = new ConcurrentDictionary<string, byte>(
            Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        private static readonly int ProcessId;
        private static readonly long ProcessStartedAt;
        private static readonly string Machine = PlcEngineering.Hash(Environment.MachineName);
        private readonly string root;

        private sealed class Envelope
        {
            public int Version, OwnerProcess;
            public long OwnerStartedAt;
            public string OwnerMachine, Payload, Sha256;
        }

        static ProjectWorkflowRunStore()
        {
            using (var current = Process.GetCurrentProcess())
            {
                ProcessId = current.Id;
                ProcessStartedAt = current.StartTime.ToUniversalTime().Ticks;
            }
        }

        internal ProjectWorkflowRunStore(string dataDirectory)
        {
            root = Path.GetFullPath(Path.Combine(dataDirectory, FolderName));
        }

        internal void Begin(WorkflowRun run, CancellationToken token)
        {
            if (run == null) throw new ArgumentNullException("run");
            if (!ValidRecord(run) || run.ReceiptState != "running") throw new ArgumentException("工作流执行回执无效。");
            string path = RecordPath(run);
            Access(run.ProjectId, run.WorkflowId, token, directory =>
            {
                if (File.Exists(path) || File.Exists(path + ".bak") || !Active.TryAdd(path, 0))
                    throw new InvalidOperationException("工作流执行记录 ID 已存在。");
                try
                {
                    token.ThrowIfCancellationRequested();
                    Write(path, run, ProcessId, ProcessStartedAt, Machine, false);
                }
                catch
                {
                    byte ignored;
                    Active.TryRemove(path, out ignored);
                    throw;
                }
                return true;
            });
        }

        internal void Complete(WorkflowRun run)
        {
            if (run == null) throw new ArgumentNullException("run");
            if (!ValidRecord(run) || run.ReceiptState == "running" || run.ReceiptState == "interrupted")
                throw new ArgumentException("工作流终态回执无效。");
            string path = RecordPath(run);
            Access(run.ProjectId, run.WorkflowId, CancellationToken.None, directory =>
            {
                if (!Active.ContainsKey(path)) throw new InvalidOperationException("工作流执行记录已结束或未领取。");
                try
                {
                    var claim = ReadEnvelope(path);
                    var recorded = ReadRun(claim, path, run.ProjectId, run.WorkflowId);
                    if (recorded == null || recorded.ReceiptState != "running" || !OwnedHere(claim))
                        throw new InvalidDataException("工作流运行记录无法核对，请检查执行历史。");
                    var backup = path + ".bak";
                    ReadEnvelope(backup);
                    Write(path, run, 0, 0, "", true);
                }
                finally
                {
                    byte ignored;
                    Active.TryRemove(path, out ignored);
                }
                return true;
            });
        }

        internal List<WorkflowRun> Read(string projectId, string workflowId)
        {
            return Access(projectId, workflowId, CancellationToken.None, directory =>
            {
                var runs = new List<WorkflowRun>();
                if (!Directory.Exists(directory)) return runs;
                var names = Directory.EnumerateFiles(directory).Select(Path.GetFileName)
                    .Select(name => name.EndsWith(".json.bak", StringComparison.Ordinal) ? name.Substring(0, name.Length - 4) : name)
                    .Where(ValidFile).Distinct(StringComparer.Ordinal)
                    .OrderByDescending(name => name, StringComparer.Ordinal).Take(HistoryLimit);
                foreach (var name in names)
                {
                    string path = Path.Combine(directory, name);
                    var envelope = ReadEnvelope(path);
                    var run = ReadRun(envelope, path, projectId, workflowId);
                    if (run == null)
                    {
                        envelope = ReadEnvelope(path + ".bak");
                        run = ReadRun(envelope, path, projectId, workflowId);
                    }
                    if (run == null) throw new InvalidDataException("工作流执行回执损坏，无法读取原件或备份。");
                    if (run.ReceiptState == "running" && !IsActive(path, envelope))
                    {
                        run.ReceiptState = "interrupted";
                        run.Ok = false;
                        run.Message = "运行中断，未取得最终回执。请检查已生成的工程文件。";
                    }
                    runs.Add(run);
                }
                return runs;
            });
        }

        private T Access<T>(string projectId, string workflowId, CancellationToken token, Func<string, T> operation)
        {
            var directory = DirectoryFor(projectId, workflowId);
            return ValidationStore.WithDirectory(directory, token, locked =>
            {
                RequireOrdinary(root);
                RequireOrdinary(locked);
                return operation(locked);
            });
        }

        private string RecordPath(WorkflowRun run)
        {
            return Path.Combine(DirectoryFor(run.ProjectId, run.WorkflowId), FileName(run));
        }

        private string DirectoryFor(string projectId, string workflowId)
        {
            if (string.IsNullOrWhiteSpace(projectId) || string.IsNullOrWhiteSpace(workflowId))
                throw new ArgumentException("需要有效的工程与工作流 ID。");
            // Use one directory level so both the profile and backup staging paths fit on Windows.
            string key = PlcEngineering.Hash(Json.ToJson(new[] { projectId, workflowId })).Substring(0, 24);
            return Path.Combine(root, key);
        }

        private static string FileName(WorkflowRun run)
        {
            return run.Ts.ToString("x" + TimestampLength, CultureInfo.InvariantCulture) + "-" + run.Id.Substring(2, NonceLength) + ".json";
        }

        private static bool ValidFile(string name)
        {
            long timestamp;
            return name.Length == TimestampLength + 1 + NonceLength + 5 && name[TimestampLength] == '-' &&
                name.EndsWith(".json", StringComparison.Ordinal) &&
                long.TryParse(name.Substring(0, TimestampLength), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out timestamp) &&
                timestamp > 0 && name.Substring(TimestampLength + 1, NonceLength).All(Uri.IsHexDigit);
        }

        private static bool ValidId(string id)
        {
            Guid value;
            return id != null && id.Length == 34 && id.StartsWith("r_", StringComparison.Ordinal) &&
                Guid.TryParseExact(id.Substring(2), "N", out value);
        }

        private static bool ValidRecord(WorkflowRun run)
        {
            if (!ValidId(run.Id) || run.Ts <= 0 || string.IsNullOrWhiteSpace(run.ProjectId) ||
                string.IsNullOrWhiteSpace(run.WorkflowId) || run.Steps == null || run.NodeRecords == null ||
                run.NodeRecords.Any(node => node == null)) return false;
            if (run.ReceiptState == "running") return run.FinishedAt == 0 && !run.Ok && !run.Cancelled;
            return run.FinishedAt >= run.Ts && ((run.ReceiptState == "succeeded" && run.Ok && !run.Cancelled) ||
                (run.ReceiptState == "failed" && !run.Ok && !run.Cancelled) ||
                (run.ReceiptState == "cancelled" && !run.Ok && run.Cancelled));
        }

        private static Envelope ReadEnvelope(string path)
        {
            RequireOrdinary(path);
            var envelope = Json.Load<Envelope>(path, null);
            if (envelope != null && envelope.Version > Schema) throw new InvalidDataException("工作流回执来自更高版本。");
            return envelope;
        }

        private static WorkflowRun ReadRun(Envelope envelope, string path, string projectId, string workflowId)
        {
            if (envelope == null || envelope.Version != Schema || string.IsNullOrEmpty(envelope.Payload) ||
                PlcEngineering.Hash(envelope.Payload) != envelope.Sha256) return null;
            var run = Json.FromJson<WorkflowRun>(envelope.Payload);
            if (run == null || !ValidRecord(run) || run.ProjectId != projectId || run.WorkflowId != workflowId ||
                FileName(run) != Path.GetFileName(path)) return null;
            if (run.ReceiptState == "running" &&
                (envelope.OwnerProcess <= 0 || envelope.OwnerStartedAt <= 0 || string.IsNullOrEmpty(envelope.OwnerMachine))) return null;
            return run;
        }

        private static void Write(string path, WorkflowRun run, int owner, long startedAt, string machine, bool keepPrevious)
        {
            string payload = Json.ToJson(run);
            Json.SaveAtomic(path, new Envelope
            {
                Version = Schema, OwnerProcess = owner, OwnerStartedAt = startedAt,
                OwnerMachine = machine, Payload = payload, Sha256 = PlcEngineering.Hash(payload)
            }, keepPrevious);
        }

        private static bool OwnedHere(Envelope value)
        {
            return value.OwnerMachine == Machine && value.OwnerProcess == ProcessId && value.OwnerStartedAt == ProcessStartedAt;
        }

        private static bool IsActive(string path, Envelope value)
        {
            if (OwnedHere(value)) return Active.ContainsKey(path);
            if (value.OwnerMachine != Machine) return false;
            try
            {
                using (var owner = Process.GetProcessById(value.OwnerProcess))
                    return !owner.HasExited && owner.StartTime.ToUniversalTime().Ticks == value.OwnerStartedAt;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            // Access denied cannot establish that a receipt is orphaned.
            catch (Win32Exception) { return true; }
        }

        private static void RequireOrdinary(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("工作流回执不使用重解析路径。");
            }
            catch (FileNotFoundException ex) { AppLog.Write("warn", "silent", "ProjectWorkflowRunStore.cs " + ex.Message); }
            catch (DirectoryNotFoundException ex) { AppLog.Write("warn", "silent", "ProjectWorkflowRunStore.cs " + ex.Message); }
        }
    }
}
