using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox;
using DeskBox.Automation;
using DeskBox.Core;
using DeskBox.Engineering;

internal static class V5WorkflowFileTriggerAcceptance
{
    private static int checks;
    private static readonly TimeSpan WatchTimeout = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan IgnoreWindow = TimeSpan.FromSeconds(2);

    public static int Main()
    {
        var root = Path.Combine(Path.GetTempPath(), "deskbox-wf-trigger-" + Guid.NewGuid().ToString("N"));
        Store.DataDir = AppPaths.DataDir = Path.Combine(root, "data");
        WorkflowEngine engine = null;
        try
        {
            var store = new Store();
            store.Save();
            var projects = new WorkspaceStore();
            var projectRoot = Directory.CreateDirectory(Path.Combine(root, "project")).FullName;
            var foreignRoot = Directory.CreateDirectory(Path.Combine(projectRoot, "foreign")).FullName;
            var foreignRecord = projects.Add("Synthetic same name", foreignRoot, "DCS");
            var projectRecord = projects.Add("Synthetic same name", projectRoot, "PLC");
            projects.SetCurrent(foreignRecord.Id);
            var foreign = projects.Context;
            projects.SetCurrent(projectRecord.Id);
            var project = projects.Context;
            engine = new WorkflowEngine(store, projects);
            var workflow = engine.CreateProjectWorkflow(project, "Synthetic file trigger", "file*", "file-output.txt");
            int confirmations = 0;
            engine.ConfirmDanger = message => { Interlocked.Increment(ref confirmations); return false; };
            engine.StartScheduler();

            File.WriteAllText(Path.Combine(projectRoot, "file-before-enable.csv"), "synthetic");
            Check(engine.FileTriggerStatus(project, workflow.Id) == "未启用" &&
                NoNewReceipts(engine, workflow, project, 0), "file watches are disabled by default");
            bool denied = false;
            try { engine.ConfigureProjectFileTrigger(foreign, workflow.Id, true); }
            catch (UnauthorizedAccessException) { denied = true; }
            Check(denied, "foreign project cannot enable a workflow watch");

            engine.ConfigureProjectFileTrigger(project, workflow.Id, true);
            Check(IsWatching(engine, workflow, project), "configured workflow attaches real filesystem listener");
            Check(NoNewReceipts(engine, workflow, project, 0), "attaching listener does not replay existing files");

            File.WriteAllText(Path.Combine(projectRoot, "not-matched.csv"), "synthetic");
            File.WriteAllText(Path.Combine(foreignRoot, "file-in-other-project.csv"), "synthetic");
            Check(NoNewReceipts(engine, workflow, project, 0), "nonmatching masks and nested project writes are ignored");

            // An open filename may emit Created and Changed repeatedly. All writes belong to the same short burst.
            string created = Path.Combine(projectRoot, "file-created.csv");
            File.WriteAllText(created, "one");
            File.AppendAllText(created, "two");
            File.AppendAllText(created, "three");
            Check(AwaitReceipt(engine, workflow, project, "file-created.csv"), "real create and change events reach the workflow");
            var first = engine.HistoryFor(workflow, project).Single();
            Check(first.ProjectId == project.Id && first.WorkflowId == workflow.Id && first.Trigger == "file-change" &&
                first.ChangedFile == "file-created.csv" && first.DryRun && first.ReceiptState == "succeeded" &&
                first.FinishedAt >= first.Ts && first.NodeRecords.Select(node => node.Kind).SequenceEqual(new[] { "search" }),
                "durable receipt records the scoped relative name and successful search-only preview");
            Check(NoNewReceipts(engine, workflow, project, 1), "one edit burst does not dispatch duplicate receipts");
            Check(!File.Exists(Path.Combine(projectRoot, "file-output.txt")) && Volatile.Read(ref confirmations) == 0,
                "automatic preview never prompts or writes its configured output");

            string temp = Path.Combine(projectRoot, "rename-pending.tmp");
            File.WriteAllText(temp, "synthetic");
            File.Move(temp, Path.Combine(projectRoot, "file-renamed.csv"));
            Check(AwaitReceipt(engine, workflow, project, "file-renamed.csv"), "rename into a matching name triggers a preview");

            File.WriteAllText(Path.Combine(projectRoot, "file-output.txt"), "existing output");
            Check(NoNewReceipts(engine, workflow, project, 2) &&
                File.ReadAllText(Path.Combine(projectRoot, "file-output.txt")) == "existing output",
                "configured output is excluded from monitoring to avoid feedback");

            engine.StopScheduler();
            File.WriteAllText(Path.Combine(projectRoot, "file-while-stopped.csv"), "synthetic");
            Check(NoNewReceipts(engine, workflow, project, 2), "stopping the scheduler detaches its listener");
            engine = new WorkflowEngine(store, new WorkspaceStore());
            engine.StartScheduler();
            Check(IsWatching(engine, workflow, project) && NoNewReceipts(engine, workflow, project, 2),
                "saved opt-in reloads without replaying writes while stopped");
            File.AppendAllText(created, "changed after restart");
            Check(SpinWait.SpinUntil(() => engine.HistoryFor(workflow, project).Count == 3, WatchTimeout) &&
                engine.HistoryFor(workflow, project).First().ChangedFile == "file-created.csv",
                "modifying an existing file after restart produces another scoped receipt");

            var incoming = Directory.CreateDirectory(Path.Combine(projectRoot, "incoming")).FullName;
            engine.UpdateProjectNodeParams(workflow.Id, project, "search",
                new Dictionary<string, string> { { "root", "incoming/" }, { "pattern", "*.dat" } });
            File.WriteAllText(Path.Combine(incoming, "file-after-edit.dat"), "synthetic");
            Check(engine.FileTriggerStatus(project, workflow.Id) == "未启用" &&
                NoNewReceipts(engine, workflow, project, 3), "editing parameters revokes the previous trigger");
            engine.ConfigureProjectFileTrigger(project, workflow.Id, true);
            Check(IsWatching(engine, workflow, project), "changed mask can be explicitly reapproved");
            File.WriteAllText(Path.Combine(projectRoot, "foreign-fresh.dat"), "synthetic");
            File.WriteAllText(Path.Combine(incoming, "fresh.dat"), "synthetic");
            Check(AwaitReceipt(engine, workflow, project, Path.Combine("incoming", "fresh.dat").Replace(Path.DirectorySeparatorChar, '/')) &&
                NoNewReceipts(engine, workflow, project, 4), "reapproved listener honors new mask and directory with a trailing separator");

            engine.ConfigureProjectFileTrigger(project, workflow.Id, false);
            File.WriteAllText(Path.Combine(incoming, "disabled.dat"), "synthetic");
            Check(engine.FileTriggerStatus(project, workflow.Id) == "未启用" &&
                NoNewReceipts(engine, workflow, project, 4), "explicit disable persists and prevents further previews");

            Console.WriteLine("V5 workflow file triggers: PASS " + checks + " / FAIL 0");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine(error);
            Console.WriteLine("V5 workflow file triggers: PASS " + checks + " / FAIL 1");
            return 1;
        }
        finally
        {
            if (engine != null) engine.StopScheduler();
            try { Directory.Delete(root, true); } catch (IOException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ }
        }
    }

    private static bool IsWatching(WorkflowEngine engine, Workflow workflow, ProjectContext project)
    {
        return SpinWait.SpinUntil(() => engine.FileTriggerStatus(project, workflow.Id) == "监听中", WatchTimeout);
    }

    private static bool AwaitReceipt(WorkflowEngine engine, Workflow workflow, ProjectContext project, string file)
    {
        return SpinWait.SpinUntil(() => engine.HistoryFor(workflow, project).Any(run =>
            run.ChangedFile == file && run.ReceiptState == "succeeded"), WatchTimeout);
    }

    private static bool NoNewReceipts(WorkflowEngine engine, Workflow workflow, ProjectContext project, int count)
    {
        return !SpinWait.SpinUntil(() => engine.HistoryFor(workflow, project).Count != count, IgnoreWindow);
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        checks++;
        Console.WriteLine("PASS " + message);
    }
}
