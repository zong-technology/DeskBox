using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering.Tia;

namespace DeskBox.Data
{
    internal sealed class ProjectReportPlanStore
    {
        private const int Schema = 1;
        private readonly string root;
        internal const int HistoryLimit = 20;

        private sealed class Envelope
        {
            public int Version;
            public string Payload, Sha256;
        }

        internal ProjectReportPlanStore(string directory) { root = Path.Combine(directory, "project-report-plans"); }

        internal T Access<T>(string projectId, bool weekly, CancellationToken token, Func<string, ProjectReportPlan, T> callback)
        {
            var directory = Path.Combine(root, PlcEngineering.Hash(projectId).Substring(0, 32));
            return ValidationStore.WithDirectory(directory, token, locked =>
            {
                RequireOrdinary(root);
                RequireOrdinary(locked);
                var path = Path.Combine(locked, weekly ? "weekly.json" : "daily.json");
                var primary = Read(path, projectId, weekly);
                if (primary != null) return callback(path, primary);
                var previous = Read(path + ".bak", projectId, weekly);
                if (previous != null)
                {
                    previous.Recovered = true;
                    return callback(path, previous);
                }
                if (File.Exists(path) || File.Exists(path + ".bak") || Directory.Exists(path) || Directory.Exists(path + ".bak"))
                    throw new InvalidDataException("无法校验报告计划且没有可读取的上一版。请检查应用备份。");
                return callback(path, new ProjectReportPlan { ProjectId = projectId, Weekly = weekly });
            });
        }

        private static ProjectReportPlan Read(string path, string projectId, bool weekly)
        {
            RequireOrdinary(path);
            var envelope = Json.Load<Envelope>(path, null);
            if (envelope == null) return null;
            if (envelope.Version > Schema) throw new InvalidDataException("报告计划来自更高版本。");
            if (envelope.Version != Schema || string.IsNullOrEmpty(envelope.Payload) ||
                PlcEngineering.Hash(envelope.Payload) != envelope.Sha256) return null;
            var plan = Json.FromJson<ProjectReportPlan>(envelope.Payload);
            if (plan == null || plan.ProjectId != projectId || plan.Weekly != weekly || plan.Revision < 1 ||
                plan.MinuteOfDay < 0 || plan.MinuteOfDay >= 1440 || plan.AuthorizedAfter < 1 ||
                (plan.Enabled && string.IsNullOrWhiteSpace(plan.AuthorizedRoot)) ||
                plan.History == null || plan.History.Count > HistoryLimit || plan.History.Any(row => !ValidRun(row)) ||
                plan.History.Select(row => row.SlotDate).Distinct(StringComparer.Ordinal).Count() != plan.History.Count) return null;
            return plan;
        }

        private static bool ValidRun(ProjectReportRun run)
        {
            Guid id;
            DateTime slot, report;
            return run != null && Guid.TryParseExact(run.Id, "N", out id) && run.StartedAt > 0 &&
                DateTime.TryParseExact(run.SlotDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out slot) &&
                DateTime.TryParseExact(run.ReportDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out report) &&
                slot > DateTime.MinValue && report == slot.AddDays(-1) &&
                new[] { "running", "succeeded", "failed", "cancelled", "interrupted" }.Contains(run.State);
        }

        internal static void Save(string path, ProjectReportPlan plan, bool keepPrevious = true)
        {
            if (keepPrevious)
            {
                var backup = path + ".bak";
                RequireOrdinary(backup);
                var envelope = Json.Load<Envelope>(backup, null);
                if (envelope != null && envelope.Version > Schema)
                    throw new InvalidDataException("报告计划备份来自更高版本。");
            }
            string payload = Json.ToJson(plan);
            Json.SaveAtomic(path, new Envelope { Version = Schema, Payload = payload, Sha256 = PlcEngineering.Hash(payload) }, keepPrevious);
        }

        internal static void RestoreDisabled(string path, ProjectReportPlan plan)
        {
            if (File.Exists(path)) File.Copy(path, path + ".damaged-" + Guid.NewGuid().ToString("N").Substring(0, 12));
            Save(path, plan, false);
        }

        private static void RequireOrdinary(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("报告计划台账不使用重解析路径。");
            }
            catch (FileNotFoundException ex) { AppLog.Write("warn", "silent", "ProjectReportPlanStore.cs " + ex.Message); }
            catch (DirectoryNotFoundException ex) { AppLog.Write("warn", "silent", "ProjectReportPlanStore.cs " + ex.Message); }
        }
    }
}
