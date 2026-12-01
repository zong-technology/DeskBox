using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Integration;
using DeskBox.Sync;

namespace DeskBox.AppServices
{
    public sealed class ProjectWorkReportService
    {
        private readonly string dataDirectory;
        private readonly ValidationService validation;

        public ProjectWorkReportService() : this(AppPaths.DataDir) { }

        public ProjectWorkReportService(string dataDirectory)
        {
            this.dataDirectory = Path.GetFullPath(dataDirectory);
            validation = new ValidationService(this.dataDirectory);
        }

        public ProjectWorkReportDraft Build(ProjectContext project, bool weekly, DateTime date, TimeZoneInfo zone,
            DateTimeOffset generatedAt, CancellationToken token)
        {
            if (project == null || string.IsNullOrWhiteSpace(project.Id)) throw new UnauthorizedAccessException("请先选择工程项目。");
            if (zone == null) throw new ArgumentNullException("zone");
            var localNow = TimeZoneInfo.ConvertTime(generatedAt, zone);
            var today = localNow.Date;
            var from = date.Date;
            if (from < new DateTime(1753, 1, 1) || from > today || from > DateTime.MaxValue.Date.AddDays(-14))
                throw new ArgumentOutOfRangeException("date", "请选择今天或更早的有效报告日期。");
            if (weekly) from = from.AddDays(-(((int)from.DayOfWeek + 6) % 7));
            var through = from.AddDays(weekly ? 6 : 0);
            var plannedFrom = through.AddDays(1);
            var plannedThrough = through.AddDays(weekly ? 7 : 1);
            long at = generatedAt.ToUnixTimeMilliseconds();
            Func<long, DateTimeOffset?> local = time => time <= 0 || time > at ? (DateTimeOffset?)null
                : TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(time), zone);
            Func<long, bool> inPeriod = time =>
            {
                token.ThrowIfCancellationRequested();
                var moment = local(time);
                return moment.HasValue && moment.Value.Date >= from && moment.Value.Date <= through;
            };

            var tasks = ReadTasks(project, token);
            var incidents = LocalIncidentRecords.Read(dataDirectory, project.Id, token).ToArray();
            var records = validation.Read(project, token);
            var completed = tasks.Where(task => task.Done && inPeriod(task.DoneAt))
                .OrderByDescending(task => task.DoneAt).ThenBy(task => task.Id, StringComparer.Ordinal);
            var pending = tasks.Where(task => !task.Done).Select(task => new { Task = task, Due = DueDate(task.Due) })
                .OrderBy(item => item.Due ?? DateTime.MaxValue).ThenByDescending(item => item.Task.Priority == "high")
                .ThenBy(item => item.Task.Id, StringComparer.Ordinal).ToArray();
            var updated = incidents.Where(row => inPeriod(row.Key.UpdatedAt))
                .OrderByDescending(row => row.Key.UpdatedAt).ThenBy(row => row.Key.Id, StringComparer.Ordinal);
            var currentExecutions = records.All<TestExecution>().ToDictionary(row => row.Id, StringComparer.Ordinal);
            // Each execution is counted once at its last recorded revision inside the selected dates.
            var executions = currentExecutions.Values.Concat(records.History.OfType<TestExecution>())
                .Where(row => inPeriod(row.UpdatedAt)).GroupBy(row => row.Id, StringComparer.Ordinal)
                .Select(group => group.OrderByDescending(row => row.Revision).First())
                .OrderByDescending(row => row.UpdatedAt).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();
            var issues = incidents.Where(row => row.Key.Status != "closed").OrderBy(row => row.Key.Severity, StringComparer.Ordinal)
                .ThenByDescending(row => row.Key.UpdatedAt).ThenBy(row => row.Key.Id, StringComparer.Ordinal).ToArray();
            var deviations = records.All<Deviation>().Where(row => row.Status != "closed" && row.Status != "withdrawn")
                .OrderByDescending(row => row.UpdatedAt).ThenBy(row => row.Id, StringComparer.Ordinal);
            var risks = records.All<RiskAssessment>().Where(row => row.Status != "withdrawn")
                .OrderByDescending(row => row.UpdatedAt).ThenBy(row => row.Id, StringComparer.Ordinal);

            var lines = new List<string>
            {
                (weekly ? "工程周报" : "工程日报") + " · 待审核草稿",
                "项目 " + Text(project.Name) + " [项目 ID " + project.Id + "]",
                "报告日期 " + Range(from, through) + "（" + zone.Id + "）",
                "生成时间 " + Timestamp(localNow),
                "生成时项目阶段 " + Text(project.Stage) + " · 工程版本 " + Text(project.Version),
                "历史区间按现有记录取数；当前事项按生成时台账列出。"
            };
            if (records.Recovered) lines.Add("来源提示 · 验证台账使用可读取的上一版，相关结果可能滞后。");
            int untimed = tasks.Count(task => task.Done && task.DoneAt <= 0);
            if (untimed > 0) lines.Add(untimed + " 项已完成任务缺少可用完成时间，未计入本期。");
            int future = tasks.Count(task => task.Done && task.DoneAt > at);
            if (future > 0) lines.Add(future + " 项任务的完成时间晚于生成时间，未计入本期。");

            AddSection(lines, "本期完成任务", completed.Select(task => Timestamp(local(task.DoneAt).Value) + " · " + TaskText(task)), token);
            AddSection(lines, "本期现场事件更新", updated.Select(row => Timestamp(local(row.Key.UpdatedAt).Value) + " · " + IncidentText(row)), token);
            AddSection(lines, "本期验证执行记录", executions.Select(item =>
            {
                TestExecution current;
                string currentStatus = currentExecutions.TryGetValue(item.Id, out current) && current.Revision > item.Revision && current.UpdatedAt <= at
                    ? " · 生成时状态 " + State(current.Status) + " / r" + current.Revision : "";
                return Timestamp(local(item.UpdatedAt).Value) + " · " + ValidationText(item) + " · " + State(item.Status) +
                    " · 用例 ID " + item.TestCaseId + " / r" + item.TestCaseRevision + currentStatus;
            }), token);
            if (executions.Length > 0)
                lines.Add("本期验证记录状态 · " + string.Join(" · ", executions.GroupBy(item => item.Status, StringComparer.Ordinal)
                    .Select(group => State(group.Key) + " " + group.Count() + " 项")));
            AddSection(lines, "当前未完成任务", pending.Select(item => TaskText(item.Task) + DueText(item.Due, today)
                + (item.Task.Priority == "high" ? " · 高优先级" : "")), token);
            AddSection(lines, "当前未关闭现场事件", issues.Select(IncidentText), token);
            AddSection(lines, "当前开放验证偏差", deviations.Select(item =>
                ValidationText(item) + " · " + State(item.Status) + " · 记录风险 " + Text(item.RiskLevel)), token);
            AddSection(lines, "当前已登记风险", risks.Select(item =>
                ValidationText(item) + " · 记录等级 " + Text(item.Level) + " · 剩余风险 " + Text(item.ResidualRisk)), token);
            lines.Add("跟进信号 · 逾期待办 " + pending.Count(item => item.Due < today) +
                " 项 · 高严重度未关闭事件 " + issues.Count(row => row.Key.Severity == "S1" || row.Key.Severity == "S2") + " 项");
            AddSection(lines, "下期到期待办 · " + Range(plannedFrom, plannedThrough), pending
                .Where(item => item.Due.HasValue && item.Due.Value >= plannedFrom && item.Due.Value <= plannedThrough)
                .Select(item => TaskText(item.Task) + DueText(item.Due, today)), token);
            lines.Add("人工补充计划 · 待填写");
            token.ThrowIfCancellationRequested();
            return new ProjectWorkReportDraft(project, weekly, from, through, generatedAt, zone.Id, records.Recovered, lines);
        }

        public void Export(ProjectContext project, ProjectWorkReportDraft draft, string destination, CancellationToken token)
        {
            if (draft == null) throw new ArgumentNullException("draft");
            if (!draft.Scope.SameScope(project)) throw new UnauthorizedAccessException("报告草稿与当前工程范围不同，请重新生成。");
            if (!string.Equals(Path.GetExtension(destination), ".docx", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("工作报告草稿需保存为 .docx。");
            EngineeringFiles.Export(project, destination, stream => ValidationWord.Write(stream, draft.Paragraphs, token), token);
        }

        private List<TaskItem> ReadTasks(ProjectContext project, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var file = Path.Combine(dataDirectory, "tasks.json");
            List<TaskItem> rows;
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                    rows = Json.FromJson<List<TaskItem>>(reader.ReadToEnd());
            }
            catch (FileNotFoundException) { return new List<TaskItem>(); }
            catch (DirectoryNotFoundException) { return new List<TaskItem>(); }
            if (rows == null) throw new InvalidDataException("任务台账无法读取，请检查应用备份。");
            var result = new List<TaskItem>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                if (!project.IncludesTask(row) || string.IsNullOrWhiteSpace(row.Id)) continue;
                if (!ids.Add(row.Id)) throw new InvalidDataException("项目任务存在重复 ID，请检查任务台账。");
                result.Add(row);
            }
            return result;
        }

        private static void AddSection(List<string> lines, string title, IEnumerable<string> records, CancellationToken token)
        {
            const int limit = 100;
            int count = 0;
            lines.Add("");
            int heading = lines.Count;
            lines.Add(title);
            foreach (var record in records)
            {
                token.ThrowIfCancellationRequested();
                if (++count <= limit) lines.Add(record);
            }
            lines[heading] = title + "（" + count + " 项）";
            if (count == 0) lines.Add("暂无匹配记录。");
            if (count > limit) lines.Add("显示前 " + limit + " 项，其余 " + (count - limit) + " 项可查原台账。");
        }

        private static DateTime? DueDate(string raw)
        {
            DateTime date;
            return DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
                ? date : (DateTime?)null;
        }

        private static string DueText(DateTime? date, DateTime today)
        {
            return date.HasValue ? " · 截止 " + Day(date.Value) + (date.Value < today ? "（已逾期）" : "") : " · 截止日期未设置或无效";
        }

        private static string TaskText(TaskItem task)
        {
            return Text(task.Title) + " [任务 ID " + task.Id + "]" +
                (string.IsNullOrWhiteSpace(task.Owner) ? "" : " · 负责人 " + Text(task.Owner));
        }

        private static string IncidentText(KeyValuePair<IncidentDto, long> row)
        {
            var item = row.Key;
            return Text(item.Description) + " [事件 ID " + item.Id + " / v" + row.Value + "] · " +
                FaultCaseService.StatusLabel(item.Status) + " · " + Text(item.Severity) +
                (string.IsNullOrWhiteSpace(item.Equipment) ? "" : " · " + Text(item.Equipment));
        }

        private static string ValidationText(ValidationRecord row)
        {
            return Text(row.Number) + " · " + Text(row.Title) + " [验证记录 ID " + row.Id + " / r" + row.Revision + "]";
        }

        private static string State(string state)
        {
            switch (state)
            {
                case "running": return "执行中";
                case "passed": return "通过";
                case "failed": return "失败";
                case "blocked": return "阻塞";
                case "not-applicable": return "不适用";
                case "withdrawn": return "已撤回";
                case "draft": return "草稿";
                case "new": return "新建";
                case "assessing": return "待评估";
                case "investigating": return "调查中";
                case "handling": return "待处理";
                case "retest-pending": return "待重新测试";
                case "review-pending": return "待审核";
                default: return Text(state);
            }
        }

        private static string Text(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "未记录";
            var line = value.Trim().Replace('\r', ' ').Replace('\n', ' ');
            if (line.Length <= 240) return line;
            int count = char.IsHighSurrogate(line[239]) ? 239 : 240;
            return line.Substring(0, count) + "…";
        }

        private static string Day(DateTime value) { return value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        private static string Range(DateTime from, DateTime through) { return from == through ? Day(from) : Day(from) + " 至 " + Day(through); }

        private static string Timestamp(DateTimeOffset value) { return value.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture); }
    }
}
