using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeskBox;
using DeskBox.Automation;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.Engineering.Tia;

internal static class V5ProjectWorkflowAcceptance
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static int checks;

    public static int Main()
    {
        var root = Path.Combine(Path.GetTempPath(), "deskbox-project-workflow-" + Guid.NewGuid().ToString("N"));
        Store.DataDir = AppPaths.DataDir = Path.Combine(root, "data");
        try
        {
            var store = new Store();
            store.Save();
            var projects = new WorkspaceStore();
            var aRecord = projects.Add("Synthetic identical names", Directory.CreateDirectory(Path.Combine(root, "parent")).FullName, "PLC");
            var bRecord = projects.Add("Synthetic identical names", Directory.CreateDirectory(Path.Combine(aRecord.Root, "second")).FullName, "DCS");
            projects.SetCurrent(aRecord.Id);
            var a = projects.Context;
            projects.SetCurrent(bRecord.Id);
            var b = projects.Context;
            File.WriteAllText(Path.Combine(a.Root, "b.csv"), "Synthetic contents omitted from index.");
            File.WriteAllText(Path.Combine(a.Root, "a.csv"), "Synthetic contents omitted from receipts.");
            File.WriteAllText(Path.Combine(b.Root, "nested.csv"), "Synthetic other project.");
            Directory.CreateDirectory(Path.Combine(a.Root, "exports"));

            var engine = new WorkflowEngine(store, projects);
            var global = engine.Add("Same workflow name", "manual", 60);
            var first = engine.CreateProjectWorkflow(a, global.Name, "*.csv", "exports/index.txt");
            var second = engine.CreateProjectWorkflow(b, global.Name, "*.csv", "index.txt");
            Check(engine.ListFor(a).Single().Id == first.Id && engine.ListFor(b).Single().Id == second.Id &&
                engine.ListFor(null).Single().Id == global.Id && first.ProjectRoot == a.Root, "same-name workflows resolve by exact project ID");
            Check(new WorkflowEngine(store).Workflows.Single().Id == global.Id, "global definitions remain separately readable by old entry point");
            Expect<UnauthorizedAccessException>(() => engine.RunProject(first.Id, b, false, None), "foreign project cannot run the workflow");
            Expect<UnauthorizedAccessException>(() => engine.HistoryFor(first, b), "foreign project cannot read receipts");
            Check(!engine.Run(first.Id, false).Ok && !engine.RunV2(first.Id, false).Ok &&
                !engine.Runner.Run(first, first.Nodes, false, null).Ok, "global engine and runner entry points reject project execution");
            Expect<ArgumentException>(() => engine.CreateProjectWorkflow(a, "Invalid filter", "../*.csv", "other.txt"), "path-bearing mask is rejected");
            Expect<UnauthorizedAccessException>(() => engine.CreateProjectWorkflow(a, "Invalid path", "*.csv", "../other.txt"), "relative escape is rejected");
            Expect<UnauthorizedAccessException>(() => engine.CreateProjectWorkflow(a, "Nested project", "*.csv", "second/other.txt"), "nested project is excluded from output paths");
            Expect<UnauthorizedAccessException>(() => engine.CreateProjectWorkflow(a, "Reserved device", "*.csv", "NUL.txt"), "reserved Windows output name cannot target a device");
            Expect<OperationCanceledException>(() => engine.RunProject(first.Id, a, false, new CancellationToken(true)), "pre-cancelled run leaves no claim");
            Check(engine.HistoryFor(first, a).Count == 0, "denied and pre-cancelled requests leave no execution receipts");

            string output = Path.Combine(a.Root, "exports", "index.txt");
            var preview = engine.RunProject(first.Id, a, true, None);
            Check(preview.DryRun && preview.ReceiptState == "succeeded" && !File.Exists(output), "preview uses real search without publishing output");
            var deny = engine.RunProject(first.Id, a, false, None);
            Check(deny.ReceiptState == "failed" && !File.Exists(output), "absent confirmation fails closed with a receipt");

            using (var asked = new ManualResetEventSlim())
            using (var unblock = new ManualResetEventSlim())
            using (var cancel = new CancellationTokenSource())
            {
                engine.ConfirmDanger = message => { asked.Set(); return unblock.Wait(TimeSpan.FromSeconds(8)); };
                var running = Task.Run(() => engine.RunProject(first.Id, a, false, cancel.Token));
                try
                {
                    Check(asked.Wait(TimeSpan.FromSeconds(8)), "actual workflow reached write confirmation");
                    Check(engine.HistoryFor(first, a).Any(run => run.ReceiptState == "running"), "running receipt is visible before output");
                }
                finally { cancel.Cancel(); unblock.Set(); }
                Check(running.Result.ReceiptState == "cancelled" && running.Result.Cancelled && !File.Exists(output),
                    "in-flight cancellation preserves cancelled receipt and prevents publication");
            }
            int approvals = 0;
            engine.ConfirmDanger = message => { approvals++; return true; };
            var success = engine.RunProject(first.Id, a, false, None);
            Check(success.ReceiptState == "succeeded" && success.FinishedAt >= success.Ts && approvals == 1 &&
                File.ReadAllLines(output).SequenceEqual(new[] { "a.csv", "b.csv" }), "one confirmation publishes a deterministic project-local filename index");
            Check(engine.RunProject(first.Id, a, false, None).ReceiptState == "failed" && approvals == 1 &&
                File.ReadAllLines(output).SequenceEqual(new[] { "a.csv", "b.csv" }), "existing output cannot be overwritten");
            engine.UpdateProjectNodeParams(first.Id, a, "search", new System.Collections.Generic.Dictionary<string, string>
            { { "root", "second" }, { "pattern", "*.csv" } });
            Check(engine.RunProject(first.Id, a, true, None).ReceiptState == "failed", "editing the search root cannot enter a nested project");
            var reopened = new WorkflowEngine(store, new WorkspaceStore());
            var history = reopened.HistoryFor(reopened.ListFor(a).Single(), a);
            Check(history.Count == 6 && history.Any(run => run.Id == success.Id && run.ReceiptState == "succeeded") &&
                reopened.HistoryFor(second, b).Count == 0 && history.All(run => run.ProjectId == a.Id),
                "actual final receipts reload without mixing projects or the global history");
            var definitionsPath = Path.Combine(AppPaths.DataDir, "project-workflows.json");
            var savedDefinitions = File.ReadAllBytes(definitionsPath);
            var definitions = Json.Load<System.Collections.Generic.List<Workflow>>(definitionsPath, null);
            definitions.Single(row => row.Id == first.Id).Nodes[1].Kind = "generate";
            Json.Save(definitionsPath, definitions);
            Check(engine.RunProject(first.Id, a, true, None).ReceiptState == "failed", "saved project definitions cannot dispatch an AI node");
            File.WriteAllBytes(definitionsPath, savedDefinitions);

            string key = PlcEngineering.Hash(Json.ToJson(new[] { a.Id, first.Id })).Substring(0, 24);
            string receiptDirectory = Path.Combine(AppPaths.DataDir, "wf-runs", key);
            string receipt = Directory.GetFiles(receiptDirectory, "*-" + success.Id.Substring(2, 20) + ".json").Single();
            var original = File.ReadAllBytes(receipt);
            var backup = DataBackupService.CreateBackup("project-workflow-fixture");
            Check(backup.Ok && File.Exists(Path.Combine(backup.Directory, "project-workflows.json")) &&
                File.ReadAllBytes(Path.Combine(backup.Directory, "wf-runs", key, Path.GetFileName(receipt))).SequenceEqual(original),
                "application backup preserves project definitions and byte-identical final receipts: " + backup.Message);
            File.WriteAllText(receipt, "{corrupt");
            Check(reopened.HistoryFor(first, a).Single(run => run.Id == success.Id).ReceiptState == "interrupted",
                "corrupt final data falls back to the earlier claim without fabricating success");
            File.WriteAllBytes(receipt, original);
            projects.SetCurrent(a.Id);
            projects.SaveValidation(a.Id, ValidationProgress.Create(), "", "", "", Directory.CreateDirectory(Path.Combine(root, "moved")).FullName);
            Expect<UnauthorizedAccessException>(() => engine.RunProject(first.Id, a, true, None), "stale root is denied after project moves");
            Expect<UnauthorizedAccessException>(() => engine.RunProject(first.Id, projects.Context, true, None), "new root requires explicit remapping");
            Console.WriteLine("V5 project workflows: PASS " + checks + " / FAIL 0");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine(error);
            Console.WriteLine("V5 project workflows: PASS " + checks + " / FAIL 1");
            return 1;
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ } }
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        checks++;
        Console.WriteLine("PASS " + message);
    }

    private static void Expect<T>(Action action, string message) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true, message); return; }
        Check(false, message);
    }
}
