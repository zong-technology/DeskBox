using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Engineering;
using DeskBox.Integration;

namespace DeskBox.Automation
{
    internal sealed class WorkflowFileTriggers : IDisposable
    {
        private readonly WorkspaceStore projects;
        private readonly Func<List<Workflow>> definitions;
        private readonly Action<ProjectContext, string, string, CancellationToken> execute;
        private readonly object gate = new object();
        private readonly Timer timer;
        private readonly Dictionary<string, Subscription> active = new Dictionary<string, Subscription>();
        private readonly Dictionary<string, string> status = new Dictionary<string, string>();
        private bool stopped, refreshing;
        private int generation;

        internal sealed class WatchedDirectory
        {
            internal string Directory, Pattern, Output;
            internal bool Accepts(string file)
            {
                try
                {
                    return string.Equals(ComparableDirectory(Path.GetDirectoryName(file)), ComparableDirectory(Directory), Comparison) &&
                        !string.Equals(file, Output, Comparison) && MatchesPattern(Path.GetFileName(file), Pattern);
                }
                catch (ArgumentException) { return false; }
                catch (PathTooLongException) { return false; }
                catch (NotSupportedException) { return false; }
            }
        }

        private static string ComparableDirectory(string path)
        {
            return (path ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static readonly StringComparison Comparison = Path.DirectorySeparatorChar == '\\'
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        internal static bool MatchesPattern(string file, string mask)
        {
            int index = 0, pattern = 0, star = -1, retry = 0;
            while (index < file.Length)
            {
                if (pattern < mask.Length && mask[pattern] == '*') { star = pattern++; retry = index; }
                else if (pattern < mask.Length && (mask[pattern] == '?' ||
                    char.ToUpperInvariant(mask[pattern]) == char.ToUpperInvariant(file[index]))) { index++; pattern++; }
                else if (star >= 0) { pattern = star + 1; index = ++retry; }
                else return false;
            }
            while (pattern < mask.Length && mask[pattern] == '*') pattern++;
            return pattern == mask.Length;
        }

        internal static WatchedDirectory Describe(ProjectContext project, Workflow workflow)
        {
            var node = (workflow.Nodes ?? new List<WorkflowNode>()).FirstOrDefault(item => item != null && item.Enabled &&
                item.Type == "action" && item.Kind == "search");
            if (!workflow.Enabled || workflow.Trigger != "manual" || !workflow.UseNodes || node == null)
                throw new InvalidOperationException("需要一个启用的项目文件检索节点。");
            if (!string.Equals(project.Root, workflow.ProjectRoot, StringComparison.Ordinal))
                throw new UnauthorizedAccessException("工程目录已变更。");
            string pattern = node.Get("pattern", "*");
            ScopedWorkflowPath.ValidatePattern(pattern);
            string directory = ScopedWorkflowPath.Resolve(project, node.Get("root", "."));
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("监听目录不存在。");
            var output = workflow.Nodes.LastOrDefault(item => item != null && item.Enabled && item.Kind == "write");
            return new WatchedDirectory { Directory = directory, Pattern = pattern,
                Output = output == null ? "" : ScopedWorkflowPath.Output(project, output.Get("path", "")) };
        }

        internal WorkflowFileTriggers(WorkspaceStore projects, Func<List<Workflow>> definitions,
            Action<ProjectContext, string, string, CancellationToken> execute)
        {
            this.projects = projects;
            this.definitions = definitions;
            this.execute = execute;
            timer = new Timer(state => Update(), null, 0, 10000);
            projects.Changed += Refresh;
        }

        internal void Refresh()
        {
            lock (gate)
            {
                if (stopped) return;
                generation++;
                timer.Change(0, 10000);
            }
        }

        internal string Status(string id)
        {
            lock (gate)
            {
                Subscription watcher;
                if (active.TryGetValue(id, out watcher)) return watcher.Failed ? "监听暂停 · 文件事件丢失，等待重新连接"
                    : watcher.LastError ?? "监听中";
                string reason;
                return status.TryGetValue(id, out reason) ? reason : "正在建立监听";
            }
        }

        internal void Drop(string id)
        {
            lock (gate)
            {
                Remove(id);
                Refresh();
            }
        }

        private void Update()
        {
            int refreshGeneration;
            lock (gate)
            {
                if (stopped || refreshing) return;
                refreshing = true;
                refreshGeneration = generation;
            }
            try
            {
                var rows = definitions();
                lock (gate)
                {
                    if (stopped || refreshGeneration != generation) return;
                    foreach (var obsolete in active.Keys.Except(rows.Select(workflow => workflow.Id)).ToArray()) Remove(obsolete);
                    status.Clear();
                    foreach (var workflow in rows)
                    {
                        try
                        {
                            var project = projects.ContextFor(workflow.ProjectId);
                            if (project == null) throw new InvalidOperationException("工程已移除。");
                            var watch = Describe(project, workflow);
                            Subscription old;
                            if (active.TryGetValue(workflow.Id, out old) && old.Matches(project, watch)) continue;
                            Remove(workflow.Id);
                            active.Add(workflow.Id, new Subscription(project, workflow.Id, watch, execute));
                        }
                        catch (Exception error)
                        {
                            Remove(workflow.Id);
                            status[workflow.Id] = "监听暂停 · " + error.Message;
                        }
                    }
                }
            }
            catch
            {
                lock (gate) { foreach (var id in active.Keys.ToArray()) { Remove(id); status[id] = "监听暂停 · 项目工作流配置无法读取"; } }
            }
            finally
            {
                lock (gate)
                {
                    refreshing = false;
                    if (!stopped && refreshGeneration != generation) timer.Change(0, 10000);
                }
            }
        }

        private void Remove(string id)
        {
            Subscription old;
            if (!active.TryGetValue(id, out old)) return;
            active.Remove(id);
            old.Dispose();
        }

        public void Dispose()
        {
            projects.Changed -= Refresh;
            lock (gate)
            {
                stopped = true;
                timer.Dispose();
                foreach (var id in active.Keys.ToArray()) Remove(id);
            }
        }

        private sealed class Subscription : IDisposable
        {
            private readonly ProjectContext project;
            private readonly string id;
            private readonly WatchedDirectory watch;
            private readonly Action<ProjectContext, string, string, CancellationToken> execute;
            private readonly FileSystemWatcher watcher;
            private readonly Timer delay;
            private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
            private readonly object gate = new object();
            private string pending;
            private readonly System.Diagnostics.Stopwatch quietWindow = new System.Diagnostics.Stopwatch();
            private bool stopped, running;
            internal volatile bool Failed;
            internal volatile string LastError;

            internal Subscription(ProjectContext project, string id, WatchedDirectory watch,
                Action<ProjectContext, string, string, CancellationToken> execute)
            {
                this.project = project;
                this.id = id;
                this.watch = watch;
                this.execute = execute;
                delay = new Timer(state => Dispatch(), null, Timeout.Infinite, Timeout.Infinite);
                try
                {
                    watcher = new FileSystemWatcher(watch.Directory) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
                    watcher.Created += (sender, args) => Add(args.FullPath);
                    watcher.Changed += (sender, args) => Add(args.FullPath);
                    watcher.Renamed += (sender, args) => Add(args.FullPath);
                    watcher.Error += (sender, args) => Failed = true;
                    watcher.EnableRaisingEvents = true;
                }
                catch
                {
                    if (watcher != null) watcher.Dispose();
                    delay.Dispose();
                    cancellation.Dispose();
                    throw;
                }
            }

            internal bool Matches(ProjectContext scope, WatchedDirectory other)
            {
                return !Failed && project.SameScope(scope) &&
                    string.Equals(ComparableDirectory(other.Directory), ComparableDirectory(watch.Directory), Comparison)
                    && other.Pattern == watch.Pattern && string.Equals(other.Output, watch.Output, Comparison);
            }

            private void Add(string file)
            {
                if (Failed || !watch.Accepts(file)) return;
                lock (gate)
                {
                    if (stopped) return;
                    if (pending == null) quietWindow.Restart();
                    pending = file;
                    // A burst is represented by its latest file. The quiet period is capped during continuous writes.
                    delay.Change(quietWindow.Elapsed >= TimeSpan.FromSeconds(3) ? 1 : 600, Timeout.Infinite);
                }
            }

            private void Dispatch()
            {
                string file;
                lock (gate)
                {
                    if (stopped || Failed || running || pending == null) return;
                    file = pending;
                    pending = null;
                    running = true;
                }
                try
                {
                    var token = cancellation.Token;
                    token.ThrowIfCancellationRequested();
                    if (File.Exists(file) && watch.Accepts(file) && project.CanAccessPath(file))
                    {
                        execute(project, id, EngineeringFiles.Relative(project, file), token);
                        LastError = null;
                    }
                }
                catch (OperationCanceledException ex) { AppLog.Write("warn", "silent", "WorkflowFileTriggers.cs " + ex.Message); }
                catch (Exception error) { LastError = "监听中 · 最近预演失败 · " + error.Message; }
                finally
                {
                    lock (gate)
                    {
                        running = false;
                        if (stopped) cancellation.Dispose();
                        else if (pending != null) delay.Change(600, Timeout.Infinite);
                    }
                }
            }

            public void Dispose()
            {
                lock (gate)
                {
                    stopped = true;
                    cancellation.Cancel();
                    delay.Dispose();
                    if (!running) cancellation.Dispose();
                }
                watcher.Dispose();
            }
        }
    }
}
