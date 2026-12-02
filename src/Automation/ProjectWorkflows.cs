using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Core;
using DeskBox.Data;
using DeskBox.Engineering;
using DeskBox.Integration;

namespace DeskBox.Automation
{
    public partial class WorkflowEngine
    {
        private WorkspaceStore workflowProjects;
        private ProjectWorkflowRunStore projectReceipts;
        private string projectDefinitions;
        private WorkflowFileTriggers fileTriggers;
        private readonly object fileTriggerLifecycle = new object();

        private void InitializeProjectWorkflows(WorkspaceStore projects, string directory)
        {
            workflowProjects = projects;
            projectDefinitions = Path.Combine(directory, "project-workflows.json");
            projectReceipts = new ProjectWorkflowRunStore(directory);
        }

        public List<Workflow> ListFor(ProjectContext project)
        {
            if (project == null) return Workflows.Where(workflow => workflow != null && string.IsNullOrEmpty(workflow.ProjectId)).ToList();
            RequireProjectWorkflowScope(project);
            return WithProjectDefinitions(CancellationToken.None, definitions => definitions.Where(workflow =>
                workflow.ProjectId == project.Id).OrderBy(workflow => workflow.Name).ToList());
        }

        public List<WorkflowRun> HistoryFor(Workflow workflow, ProjectContext project)
        {
            if (workflow == null) return new List<WorkflowRun>();
            if (project == null && string.IsNullOrEmpty(workflow.ProjectId))
                return Runs.Where(run => run.WorkflowId == workflow.Id && string.IsNullOrEmpty(run.ProjectId)).Take(100).ToList();
            RequireProjectWorkflowScope(project);
            if (workflow.ProjectId != project.Id) throw new UnauthorizedAccessException("工作流属于另一工程。");
            return projectReceipts.Read(project.Id, workflow.Id);
        }

        public Workflow CreateProjectWorkflow(ProjectContext project, string name, string pattern, string output)
        {
            RequireProjectWorkflowScope(project);
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 100 || name.Any(char.IsControl)) throw new ArgumentException("请填写 1 至 100 个字符的工作流名称。");
            ScopedWorkflowPath.ValidatePattern(pattern);
            ScopedWorkflowPath.Output(project, output);
            var workflow = new Workflow
            {
                Id = "wf_" + Guid.NewGuid().ToString("N"), Name = name, ProjectId = project.Id, ProjectRoot = project.Root,
                UseNodes = true, CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Nodes = new List<WorkflowNode>
                {
                    new WorkflowNode { Id = "search", Kind = "search", Params = new Dictionary<string, string> { { "root", "." }, { "pattern", pattern } } },
                    new WorkflowNode { Id = "write", Kind = "write", Params = new Dictionary<string, string> { { "path", output }, { "input", "{{prev}}" } } }
                }
            };
            return WithProjectDefinitions(CancellationToken.None, definitions =>
            {
                RequireProjectWorkflowScope(project);
                definitions.Add(workflow);
                Json.SaveAtomic(projectDefinitions, definitions, true);
                return workflow;
            });
        }

        public void UpdateProjectNodeParams(string workflowId, ProjectContext project, string nodeId, Dictionary<string, string> values)
        {
            RequireProjectWorkflowScope(project);
            if (values == null || values.Count > 20 || values.Any(pair => pair.Key.Length > 60 || (pair.Value ?? "").Length > 2048))
                throw new ArgumentException("节点参数超出允许范围。");
            WithProjectDefinitions(CancellationToken.None, definitions =>
            {
                var workflow = RequireDefinition(definitions, workflowId, project);
                var node = workflow.Nodes.SingleOrDefault(item => item != null && item.Id == nodeId);
                if (node == null) throw new InvalidOperationException("节点不存在。");
                node.Params = new Dictionary<string, string>(values);
                workflow.FileTriggerEnabled = false;
                Json.SaveAtomic(projectDefinitions, definitions, true);
                return true;
            });
            DropFileTrigger(workflowId);
        }

        public void ConfigureProjectFileTrigger(ProjectContext project, string workflowId, bool enabled)
        {
            RequireProjectWorkflowScope(project);
            WithProjectDefinitions(CancellationToken.None, definitions =>
            {
                RequireProjectWorkflowScope(project);
                var workflow = enabled ? RequireDefinition(definitions, workflowId, project)
                    : definitions.SingleOrDefault(item => item.Id == workflowId && item.ProjectId == project.Id);
                if (workflow == null) throw new UnauthorizedAccessException("工作流不存在或属于另一工程。");
                if (enabled) WorkflowFileTriggers.Describe(project, workflow);
                workflow.FileTriggerEnabled = enabled;
                Json.SaveAtomic(projectDefinitions, definitions, true);
                return true;
            });
            if (enabled) RefreshWorkflowFileTriggers();
            else DropFileTrigger(workflowId);
        }

        private void DropFileTrigger(string id)
        {
            lock (fileTriggerLifecycle) { if (fileTriggers != null) fileTriggers.Drop(id); }
        }

        public string FileTriggerStatus(ProjectContext project, string workflowId)
        {
            var workflow = ListFor(project).SingleOrDefault(item => item.Id == workflowId);
            if (workflow == null || !workflow.FileTriggerEnabled) return "未启用";
            lock (fileTriggerLifecycle)
                return fileTriggers == null ? "监听暂停 · 调度器未启动" : fileTriggers.Status(workflowId);
        }

        private void StartWorkflowFileTriggers()
        {
            if (workflowProjects == null) return;
            lock (fileTriggerLifecycle) fileTriggers = new WorkflowFileTriggers(workflowProjects, ReadFileTriggerDefinitions, RunFileTrigger);
        }

        private List<Workflow> ReadFileTriggerDefinitions()
        {
            return WithProjectDefinitions(CancellationToken.None, definitions => definitions.Where(item => item.FileTriggerEnabled).ToList());
        }

        private void StopWorkflowFileTriggers()
        {
            lock (fileTriggerLifecycle)
            {
                if (fileTriggers != null) fileTriggers.Dispose();
                fileTriggers = null;
            }
        }

        private void RefreshWorkflowFileTriggers()
        {
            lock (fileTriggerLifecycle) { if (fileTriggers != null) fileTriggers.Refresh(); }
        }

        private void RunFileTrigger(ProjectContext project, string id, string file, CancellationToken token)
        {
            var workflow = WithProjectDefinitions(token, definitions => RequireDefinition(definitions, id, project));
            if (!workflow.FileTriggerEnabled) return;
            var watch = WorkflowFileTriggers.Describe(project, workflow);
            string full = ScopedWorkflowPath.Resolve(project, file);
            if (!watch.Accepts(full)) return;
            workflow.Nodes = workflow.Nodes.Where(node => node != null && node.Enabled && node.Type == "action" &&
                node.Kind == "search").Take(1).ToList();
            if (workflow.Nodes.Count != 1) return;
            RunProjectDefinition(project, workflow, true, file, token);
        }

        public WorkflowRun RunProject(string workflowId, ProjectContext project, bool dryRun, CancellationToken token)
        {
            RequireProjectWorkflowScope(project);
            var workflow = WithProjectDefinitions(token, definitions => RequireDefinition(definitions, workflowId, project));
            return RunProjectDefinition(project, workflow, dryRun, null, token);
        }

        private WorkflowRun RunProjectDefinition(ProjectContext project, Workflow workflow, bool dryRun, string changedFile, CancellationToken token)
        {
            var run = new WorkflowRun { Id = "r_" + Guid.NewGuid().ToString("N"), WorkflowId = workflow.Id, WorkflowName = workflow.Name,
                ProjectId = project.Id, ReceiptState = "running", Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), DryRun = dryRun,
                Trigger = changedFile == null ? "manual" : "file-change", ChangedFile = changedFile ?? "" };
            projectReceipts.Begin(run, token);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (Runner == null) throw new InvalidOperationException("工作流执行器不可用。");
                Runner.RunScoped(workflow, run, project, () => RequireProjectWorkflowScope(project), ConfirmDanger, token);
            }
            catch (OperationCanceledException) { run.Cancelled = true; run.Ok = false; run.Message = "已取消工作流。"; }
            catch (Exception error) { run.Ok = false; run.Message = error.Message; }
            finally
            {
                run.ReceiptState = run.Cancelled ? "cancelled" : run.Ok ? "succeeded" : "failed";
                run.ElapsedMs = timer.ElapsedMilliseconds;
                run.FinishedAt = Math.Max(run.Ts, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                projectReceipts.Complete(run);
            }
            return run;
        }

        private void RequireProjectWorkflowScope(ProjectContext project)
        {
            if (project == null || workflowProjects == null || !project.SameScope(workflowProjects.ContextFor(project.Id)))
                throw new UnauthorizedAccessException("工程范围已变化，请重新选择项目。");
        }

        private Workflow RequireDefinition(List<Workflow> definitions, string id, ProjectContext project)
        {
            RequireProjectWorkflowScope(project);
            var workflow = definitions.SingleOrDefault(row => row.Id == id && row.ProjectId == project.Id);
            if (workflow == null) throw new UnauthorizedAccessException("工作流不存在或属于另一工程。");
            if (!string.Equals(workflow.ProjectRoot, project.Root, StringComparison.Ordinal))
                throw new UnauthorizedAccessException("项目目录已变更，请为新目录重新创建工作流。");
            if (!workflow.Enabled || workflow.Trigger != "manual" || !workflow.UseNodes || workflow.Nodes == null ||
                workflow.Nodes.Count == 0 || workflow.Nodes.Count > 50 || !workflow.Nodes.Any(node => node != null && node.Enabled))
                throw new InvalidOperationException("工作流必须启用并包含手动执行的节点。");
            return workflow;
        }

        private T WithProjectDefinitions<T>(CancellationToken token, Func<List<Workflow>, T> use)
        {
            return ValidationStore.WithDirectory(projectDefinitions, token, path =>
            {
                if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("工作流定义不能为重解析文件。");
                var definitions = Json.Load<List<Workflow>>(path, null);
                if (definitions == null)
                {
                    if (File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".bak"))
                        throw new InvalidDataException("工作流定义不可读取，请检查应用备份。");
                    definitions = new List<Workflow>();
                }
                if (definitions.Any(definition => definition == null || string.IsNullOrWhiteSpace(definition.Id) ||
                    string.IsNullOrWhiteSpace(definition.ProjectId) || string.IsNullOrWhiteSpace(definition.ProjectRoot)) ||
                    definitions.Select(definition => definition.Id).Distinct(StringComparer.Ordinal).Count() != definitions.Count)
                    throw new InvalidDataException("项目工作流定义无效，请检查应用备份。");
                return use(definitions);
            });
        }
    }

    internal static class ScopedWorkflowPath
    {
        private static readonly HashSet<string> ReservedNames = new HashSet<string>(
            new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$" }.Concat(Enumerable.Range(1, 9)
                .SelectMany(number => new[] { "COM" + number, "LPT" + number })), StringComparer.OrdinalIgnoreCase);

        internal static string Resolve(ProjectContext project, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || relative[0] == '\\' || Path.IsPathRooted(relative) || relative.Any(char.IsControl) ||
                relative.IndexOfAny(new[] { ':', '*', '?', '"', '<', '>', '|' }) >= 0 ||
                relative.Split('/', '\\').Any(part => part == ".." || part.EndsWith(" ") || (part != "." && part.EndsWith(".")) ||
                    ReservedNames.Contains(part.Split('.')[0].TrimEnd())))
                throw new UnauthorizedAccessException("仅可使用当前项目内的相对路径。");
            return EngineeringFiles.Require(project, Path.GetFullPath(Path.Combine(project.Root, relative)));
        }

        internal static string Output(ProjectContext project, string relative)
        {
            var path = Resolve(project, relative);
            if (!string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请为项目输出指定 .txt 文件。");
            return path;
        }

        internal static void ValidatePattern(string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > 100 || pattern.Any(char.IsControl)
                || pattern.IndexOfAny(new[] { '/', '\\', ':', '"', '<', '>', '|' }) >= 0 || pattern == "..")
                throw new ArgumentException("请填写文件名匹配规则，可使用 * 和 ?。");
        }
    }
}
