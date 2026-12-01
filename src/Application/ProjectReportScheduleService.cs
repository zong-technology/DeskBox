using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Core;
using DeskBox.Data;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Integration;

namespace DeskBox.AppServices
{
    public sealed class ProjectReportScheduleService
    {
        public const string OutputDirectory = "DeskBox-Reports";
        private readonly WorkspaceStore projects;
        private readonly ProjectReportPlanStore store;
        private readonly ProjectWorkReportService reports;

        public ProjectReportScheduleService(WorkspaceStore projects, string dataDirectory)
        {
            if (projects == null) throw new ArgumentNullException("projects");
            this.projects = projects;
            store = new ProjectReportPlanStore(Path.GetFullPath(dataDirectory));
            reports = new ProjectWorkReportService(dataDirectory);
        }

        public ProjectReportPlan Read(ProjectContext project, bool weekly, CancellationToken token)
        {
            var id = RequireProject(project);
            return store.Access(id, weekly, token, (path, plan) =>
            {
                RequireCurrent(project);
                foreach (var run in plan.History.Where(row => row.State == "running")) Interrupt(run);
                return plan;
            });
        }

        public ProjectReportPlan Configure(ProjectContext project, bool weekly, long expectedRevision, bool enabled, int minuteOfDay,
            DateTimeOffset now, CancellationToken token)
        {
            var id = RequireProject(project);
            if (minuteOfDay < 0 || minuteOfDay >= 1440) throw new ArgumentOutOfRangeException("minuteOfDay", "请选择 00:00–23:59 的执行时间。");
            long timestamp = now.ToUnixTimeMilliseconds();
            if (timestamp <= 0) throw new ArgumentOutOfRangeException("now");
            return store.Access(id, weekly, token, (path, plan) =>
            {
                RequireCurrent(project);
                if (plan.Recovered) throw new InvalidOperationException("正使用只读备份。请先恢复为停用状态。");
                if (plan.Revision != expectedRevision) throw new InvalidOperationException("计划已变化，请重新读取后保存。");
                if (enabled)
                {
                    EngineeringFiles.Require(project, Path.Combine(project.Root, OutputDirectory));
                    if (!Directory.Exists(project.Root)) throw new DirectoryNotFoundException("当前项目目录不存在。");
                }
                if (plan.Revision > 0 && plan.Enabled == enabled && plan.MinuteOfDay == minuteOfDay &&
                    (!enabled || plan.AuthorizedRoot == project.Root)) return plan;
                foreach (var run in plan.History.Where(row => row.State == "running")) Interrupt(run);
                token.ThrowIfCancellationRequested();
                plan.Enabled = enabled;
                plan.MinuteOfDay = minuteOfDay;
                plan.AuthorizedRoot = enabled ? project.Root : "";
                plan.AuthorizedAfter = timestamp;
                plan.Revision = checked(plan.Revision + 1);
                ProjectReportPlanStore.Save(path, plan);
                return plan;
            });
        }

        public ProjectReportPlan RecoverDisabled(ProjectContext project, bool weekly, CancellationToken token)
        {
            return store.Access(RequireProject(project), weekly, token, (path, plan) =>
            {
                RequireCurrent(project);
                if (!plan.Recovered) throw new InvalidOperationException("没有待恢复的报告计划。");
                token.ThrowIfCancellationRequested();
                plan.Enabled = false;
                plan.AuthorizedRoot = "";
                plan.Revision = checked(plan.Revision + 2);
                foreach (var run in plan.History.Where(row => row.State == "running")) Interrupt(run);
                ProjectReportPlanStore.RestoreDisabled(path, plan);
                plan.Recovered = false;
                return plan;
            });
        }

        public ProjectReportRun RunDue(ProjectContext project, bool weekly, DateTimeOffset now, TimeZoneInfo zone, CancellationToken token)
        {
            if (zone == null) throw new ArgumentNullException("zone");
            var id = RequireProject(project);
            return store.Access(id, weekly, token, (path, plan) =>
            {
                if (!plan.CanRunIn(project)) return null;
                RequireCurrent(project);
                DateTime wallTime = TimeZoneInfo.ConvertTime(now, zone).DateTime;
                DateTime slot = wallTime.Date.AddMinutes(plan.MinuteOfDay);
                if (weekly) slot = slot.AddDays(-(((int)slot.DayOfWeek + 6) % 7));
                if (slot > wallTime) slot = slot.AddDays(weekly ? -7 : -1);
                if (slot <= TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(plan.AuthorizedAfter), zone).DateTime) return null;
                string slotDate = Date(slot);
                if (plan.History.Any(row => string.CompareOrdinal(row.SlotDate, slotDate) >= 0)) return null;

                var reportDate = slot.Date.AddDays(-1);
                var fileName = (weekly ? "weekly-" : "daily-") + Date(reportDate) + ".docx";
                var run = new ProjectReportRun { Id = Guid.NewGuid().ToString("N"), SlotDate = slotDate,
                    ReportDate = Date(reportDate), FileName = fileName, StartedAt = now.ToUnixTimeMilliseconds() };
                foreach (var prior in plan.History.Where(row => row.State == "running")) Interrupt(prior);
                plan.History.Insert(0, run);
                if (plan.History.Count > ProjectReportPlanStore.HistoryLimit) plan.History.RemoveAt(plan.History.Count - 1);
                // Publish the slot claim first. An interrupted slot is never repeated automatically.
                token.ThrowIfCancellationRequested();
                ProjectReportPlanStore.Save(path, plan);
                var timer = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var draft = reports.Build(project, weekly, reportDate, zone, now, token);
                    RequireCurrent(project);
                    var directory = EngineeringFiles.Require(project, Path.Combine(project.Root, OutputDirectory));
                    if (!Directory.Exists(project.Root)) throw new DirectoryNotFoundException("授权的项目目录不可用。");
                    token.ThrowIfCancellationRequested();
                    Directory.CreateDirectory(directory);
                    reports.Export(project, draft, Path.Combine(directory, fileName), token);
                    run.State = "succeeded";
                    run.Detail = draft.ValidationRecovered ? "草稿已保存，验证资料来自可读取的上一版。" : "已保存待审核 Word 草稿。";
                }
                catch (OperationCanceledException)
                {
                    run.State = "cancelled";
                    run.Detail = "执行已取消。";
                }
                catch (Exception error)
                {
                    run.State = "failed";
                    run.Detail = EngineeringDocuments.Clip(error.Message, 300);
                }
                run.FinishedAt = now.Add(timer.Elapsed).ToUnixTimeMilliseconds();
                ProjectReportPlanStore.Save(path, plan);
                return run;
            });
        }

        internal void Poll(DateTimeOffset now, TimeZoneInfo zone, CancellationToken token)
        {
            foreach (var item in projects.Items)
            {
                token.ThrowIfCancellationRequested();
                var project = projects.ContextFor(item.Id);
                if (project == null) continue;
                foreach (bool weekly in new[] { false, true })
                {
                    try { RunDue(project, weekly, now, zone, token); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception error) { AppLog.Write("warn", "automation", "项目报告计划 " + project.Id + " 读取或保存失败 · " + error.Message); }
                }
            }
        }

        private static string RequireProject(ProjectContext project)
        {
            if (project == null || string.IsNullOrWhiteSpace(project.Id)) throw new UnauthorizedAccessException("请先选择工程项目。");
            return project.Id;
        }

        private void RequireCurrent(ProjectContext project)
        {
            if (!project.SameScope(projects.ContextFor(project.Id)))
                throw new UnauthorizedAccessException("项目范围已变化。请刷新并重新授权报告计划。");
        }

        private static string Date(DateTime value) { return value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        private static void Interrupt(ProjectReportRun run)
        {
            run.State = "interrupted";
            run.Detail = "上次运行没有完成回执，请查询目标文件。";
        }
    }
}
