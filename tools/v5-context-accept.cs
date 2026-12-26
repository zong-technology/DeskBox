using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using DeskBox;
using DeskBox.Ai;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.Engineering.Tia;
using DeskBox.Fs;
using DeskBox.Native;
using DeskBox.Shell;
using DeskBox.Sync;
using DeskBox.UI;
using DeskBox.UI.Views;

public static class V5ContextAcceptance
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static int passed;
    private static string root;
    private static string aFile, bFile, dcsFile;
    private static Store store;
    private static WorkspaceStore projects;
    private static EngineerWorkspace a, b;
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr key, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr dialog, int id);
    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr ReadListText(IntPtr window, uint message, IntPtr key, StringBuilder text);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    [STAThread]
    public static int Main(string[] args)
    {
        root = Path.Combine(Path.GetTempPath(), "DeskBoxV5-Accept-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            CheckLegacyProjectIds();
            CheckProjectOrganization();
            SetUp();
            string mode = args.Length > 2 ? args[2] : "";
            if (mode != "--dark-routes" && mode != "--light-routes") CheckCore();
            if (args.Length > 0)
                CheckUi(Path.GetFullPath(args[0]), args.Length > 1 ? uint.Parse(args[1]) : 96, mode);
            Console.WriteLine("V5 context: PASS " + passed + " / FAIL 0");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine(error);
            Console.WriteLine("V5 context: PASS " + passed + " / FAIL 1");
            return 1;
        }
        finally
        {
            try { Directory.Delete(root, true); }
            catch (IOException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ }
            catch (UnauthorizedAccessException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ }
        }
    }

    private static void CheckLegacyProjectIds()
    {
        AppPaths.DataDir = Directory.CreateDirectory(Path.Combine(root, "legacy projects")).FullName;
        string path = AppPaths.File("engineering-workspaces.json");
        string state = AppPaths.File("engineering-current.json");
        File.WriteAllText(path, Json.ToJson(new object[] {
            new { Name = "Same", Root = "first", Extension = new { Kept = true } },
            new { Name = "Same", Root = "second", Id = " " },
            new { Root = "third", Id = "existing" }, new { Root = "fourth", ProjectId = "historic" },
            new { Root = "", Notes = "unlisted" }
        }), Encoding.UTF8);
        var original = File.ReadAllBytes(path);
        File.WriteAllText(path + ".bak", "[]");
        File.WriteAllText(state, Json.ToJson(new { Unbound = true }));
        var migrated = new WorkspaceStore();
        var ids = migrated.Items.ToDictionary(x => x.Root, x => x.Id);
        Check(migrated.Current == null && ids.Count == 4 && ids.Values.Distinct().Count() == 4
            && !ids.Values.Any(string.IsNullOrWhiteSpace) && ids["third"] == "existing" && ids["fourth"] == "historic",
            "missing IDs are distinct and existing bindings and global mode survive");
        var saved = File.ReadAllBytes(path);
        migrated.SetCurrent(ids["second"]);
        var reopened = new WorkspaceStore();
        Check(reopened.Context.Id == ids["second"] && reopened.Items.All(x => ids[x.Root] == x.Id)
            && saved.SequenceEqual(File.ReadAllBytes(path)), "legacy selection and IDs survive reload without rewriting");
        string backup = Directory.GetFiles(AppPaths.DataDir, "engineering-workspaces.json.pre-id-*.bak").Single();
        Check(File.ReadAllText(path).Contains("unlisted") && File.ReadAllText(path).Contains("Kept")
            && File.ReadAllText(path + ".bak") == "[]" && original.SequenceEqual(File.ReadAllBytes(backup)),
            "migration preserves unknown fields, hidden rows, rotating backup and original bytes");
        reopened.Touch(ids["second"]);
        File.Replace(backup, path, null);
        Check(original.SequenceEqual(File.ReadAllBytes(path)), "rollback restores original bytes after another save");

        File.Delete(path);
        Directory.CreateDirectory(path);
        File.WriteAllBytes(path + ".bak", original);
        bool failed = false;
        try { new WorkspaceStore(); }
        catch (IOException) { failed = true; }
        catch (UnauthorizedAccessException) { failed = true; }
        Check(failed && original.SequenceEqual(File.ReadAllBytes(path + ".bak"))
            && !Directory.GetFiles(AppPaths.DataDir, ".deskbox-*.tmp").Any(), "blocked publication leaves recovery data intact");
        Directory.Delete(path);
        Check(new WorkspaceStore().Items.Count == 4 && File.Exists(path), "retry publishes recovered legacy bindings");

        string conflict = Json.ToJson(new object[] { new { Root = "one", Id = "taken" }, new { Root = "two", ProjectId = "taken" } });
        File.WriteAllText(path, conflict);
        failed = false;
        try { new WorkspaceStore(); }
        catch (InvalidDataException) { failed = true; }
        Check(failed && File.ReadAllText(path) == conflict, "conflicting legacy binding cannot overwrite a project");
    }

    private static void CheckProjectOrganization()
    {
        AppPaths.DataDir = Directory.CreateDirectory(Path.Combine(root, "organization")).FullName;
        var folder = Directory.CreateDirectory(Path.Combine(root, "portfolio")).FullName;
        var child = Directory.CreateDirectory(Path.Combine(folder, "nested")).FullName;
        string path = AppPaths.File("engineering-workspaces.json");
        File.WriteAllText(path, Json.ToJson(new[] {
            new { Id = "one", Name = "Same", Root = folder, Pinned = true },
            new { Id = "two", Name = "Same", Root = child, Pinned = true }
        }));
        var catalog = new WorkspaceStore();
        catalog.TogglePin("one");
        Check(catalog.Items.First().Id == "two" && catalog.Current.Id == "one" && !catalog.Current.Archived,
            "old profiles default to active and pin order does not switch the implicit current ID");
        catalog.SetArchived("two", true);
        catalog = new WorkspaceStore();
        var archived = catalog.Items.Single(x => x.Id == "two");
        Check(archived.Archived && !archived.Pinned && catalog.Current.Id == "one" && !catalog.Context.CanAccessPath(child),
            "archive survives reload, clears pin and preserves nested project isolation");
        ExpectFailure(() => catalog.TogglePin("two"), "archived project cannot be pinned");
        catalog.SetCurrent("two");
        catalog.SetArchived("two", false);
        catalog.TogglePin("two");
        catalog.SetArchived("two", true);
        catalog = new WorkspaceStore();
        Check(catalog.Current.Id == "two" && catalog.Current.Archived && catalog.Current.Root == child && Directory.Exists(child),
            "archiving the current project preserves its ID, root and directory");
        catalog.SetArchived("two", false);
        catalog = new WorkspaceStore();
        Check(!catalog.Current.Archived && !catalog.Current.Pinned, "restore keeps the project unpinned after restart");
        int changes = 0;
        catalog.Changed += () => changes++;
        File.Move(path, path + ".saved");
        Directory.CreateDirectory(path);
        ExpectFailure(() => catalog.TogglePin("two"), "pin reports write failure");
        ExpectFailure(() => catalog.SetArchived("two", true), "archive reports write failure");
        Check(changes == 0 && !catalog.Current.Pinned && !catalog.Current.Archived,
            "failed updates roll back both flags without a success event");
    }

    private static void SetUp()
    {
        Store.DataDir = AppPaths.DataDir = Path.Combine(root, "data");
        Directory.CreateDirectory(AppPaths.DataDir);
        var first = Path.Combine(root, "Export A");
        var second = Path.Combine(first, "Separate project B");
        Directory.CreateDirectory(second);
        aFile = Path.Combine(first, "A_Review.scl");
        bFile = Path.Combine(second, "B_Review.scl");
        dcsFile = Path.Combine(second, "离线验收_公用工程循环水系统_循环泵出口压力与回水流量_联锁及测点清单_第二次校核_工程资料导出.fhx");
        File.WriteAllText(aFile, "FUNCTION_BLOCK A_Review\r\nBEGIN\r\nEND_FUNCTION_BLOCK\r\n");
        File.WriteAllText(bFile, "FUNCTION_BLOCK B_Review\r\nBEGIN\r\nEND_FUNCTION_BLOCK\r\n");
        File.WriteAllText(dcsFile, "/* 离线验收样本。以下说明用于复核一行较长的交接记录：" +
            "循环泵出口压力和回水流量应逐项核对来源文件、工程单位、对象层级以及资料版本；" +
            "工作窗口收窄或放大文字时，操作人员仍应能连续阅读整段说明，定位测点，再返回文件列表。" +
            "原文换行校验结束。 */\r\nMODULE_INSTANCE NAME=\"B_Review\"\r\n{\r\n" +
            "  TAG NAME=\"Flow.PV\" SYSTEM_ID=DeltaV DATA_TYPE=REAL {}\r\n}\r\n", Encoding.GetEncoding(54936));
        store = new Store();
        store.Init();
        store.Settings.ReferenceUi = true;
        store.Settings.TakeoverIcons = false;
        store.Settings.DesktopDir = first;
        store.Settings.LocalSyncEnabled = false;
        projects = new WorkspaceStore();
        projects.SetCurrent("");
        a = projects.Add("Name collision", first, "PLC");
        Check(new WorkspaceStore().Current.Id == a.Id, "first project replaces global mode after reload");
        var changes = new List<string>();
        Action observe = () => changes.Add(projects.Context.Id);
        projects.Changed += observe;
        b = projects.Add("Name collision", second, "DCS");
        projects.Changed -= observe;
        Check(changes.SequenceEqual(new[] { b.Id }), "creation broadcasts only the new project");
        Check(new WorkspaceStore().Current.Id == b.Id, "created project selection survives reload despite identical names");
        projects.SetCurrent(a.Id);
        string due = DateTime.Today.ToString("yyyy-MM-dd");
        store.Tasks.Add(new TaskItem { Id = "task-a", Project = a.Id, Title = "Review PLC A", Due = due, Priority = "high" });
        store.Tasks.Add(new TaskItem { Id = "task-b", Project = b.Id, Title = "Review DCS B", Due = due });
        store.Tasks.Add(new TaskItem { Id = "legacy", Project = "Name collision", Title = "Legacy name task", Due = due });
        store.Save();
        var index = FileIndex.Instance;
        index.Configure(new List<string> { first }, new List<string>());
        index.Rebuild();
        WaitFor(() => !index.IsIndexing, "file index", false);
        Check(index.Count >= 3, "real fixture files indexed");
    }

    private static void CheckCore()
    {
        var probeDirectory = Directory.CreateDirectory(Path.Combine(root, "existing profile")).FullName;
        var sentinel = Path.Combine(probeDirectory, ".write-probe");
        File.WriteAllText(sentinel, "pre-existing file");
        string previousHome = Environment.GetEnvironmentVariable(DataPaths.EnvHome);
        try
        {
            Environment.SetEnvironmentVariable(DataPaths.EnvHome, probeDirectory);
            Check(DataPaths.Resolve() == probeDirectory && File.ReadAllText(sentinel) == "pre-existing file" &&
                Directory.GetFiles(probeDirectory).Length == 1, "data directory check preserves existing files and removes its own probe");
        }
        finally { Environment.SetEnvironmentVariable(DataPaths.EnvHome, previousHome); }

        var first = projects.Context;
        Check(first.CanAccessPath(aFile) && !first.CanAccessPath(bFile), "nested workspace stays isolated");
        Check(!first.IncludesPath(a.Root + "-sibling" + Path.DirectorySeparatorChar + "file.txt"), "path prefix is component bounded");
        Check(!first.IncludesTask(store.Tasks.Single(task => task.Id == "legacy")), "ambiguous historical task is excluded");
        CheckTiaRequirementDrafts(first);
        CheckLegacyTiaRecords();
        projects.Update(b.Id, "DCS engineering B", "DCS", "B customer", "DCS", "");
        first = projects.Context;
        Check(first.IncludesTask(store.Tasks.Single(task => task.Id == "legacy")), "unique historical task still resolves");
        ExpectFailure(() => projects.SaveContext(a.Id, "FAT", bFile, "", "", "1", "", false), "cannot configure foreign PLC file");
        projects.SaveContext(a.Id, "FAT", aFile, "", a.Root, "R03", "task-a", false);
        projects.SaveContext(b.Id, "OQ", bFile, dcsFile, b.Root, "R08", "task-b", false);
        first = projects.Context;
        Check(first.PlcPath == aFile && first.Version == "R03" && !first.AllowExternalAi, "version and external AI policy persisted");
        Check(!first.PermitsModel(new AiProvider { BaseUrl = "https://example.invalid/v1" }) &&
            first.PermitsModel(new AiProvider { BaseUrl = "http://127.0.0.1:8080/v1" }), "project model rule defaults to numeric loopback");
        var validation = ValidationProgress.Create();
        validation[0].Percent = 100;
        projects.SaveValidation(a.Id, validation, "", "", "Evidence for A", a.Root);
        validation[0].Percent = 10;
        projects.SaveValidation(b.Id, validation, "", "", "Evidence for B", b.Root);

        using (var sync = new LocalSyncCoordinator(store, projects))
        {
            sync.SaveIncident(new IncidentDto { Id = "incident-a", ProjectId = a.Id, Description = "Issue A" }, 0);
            sync.SaveIncident(new IncidentDto { Id = "incident-b", ProjectId = b.Id, Description = "Issue B" }, 0);
            var registry = ToolRegistry.Instance;
            var context = new ToolContext { Store = store, Projects = projects, Project = first, Sync = sync,
                AllowedRoots = new List<string> { a.Root }, FileAccessEnabled = () => true, Confirm = detail => true };
            var tasks = registry.Invoke("task.list", new Dictionary<string, string> { { "project_id", a.Id } }, context);
            Check(tasks.Ok && tasks.Output.Contains("task-a") && tasks.Output.Contains("legacy") && !tasks.Output.Contains("task-b"), "AI task results follow project ID");
            var write = registry.Invoke("task.update", new Dictionary<string, string> { { "id", "task-b" },
                { "title", "Foreign change" }, { "expected", ApplicationTool.TaskStamp(store.Tasks.Single(item => item.Id == "task-b")) } }, context);
            Check(!write.Ok && store.Tasks.Any(item => item.Title == "Review DCS B"), "AI cannot change a different project's task");
            Check(!registry.Invoke("incident.list", null, context).Output.Contains("Issue B"), "AI incident results stay in scope");
            Check(!registry.Invoke("project.list", null, context).Output.Contains(b.Id), "AI project listing stays in scope");
            Check(!registry.Invoke("workflow.run", null, context).Ok, "project AI rejects unscoped workflow execution");
            var hit = registry.Invoke("fs.search", new Dictionary<string, string> { { "root", a.Root }, { "keyword", "Review" } }, context);
            Check(hit.Ok && hit.Output.Contains("A_Review.scl") && !hit.Output.Contains("B_Review.scl"), "AI file search excludes the nested project");
            Check(!registry.Invoke("fs.read", new Dictionary<string, string> { { "path", bFile } }, context).Ok, "AI file read rejects an outside attachment");
        }

        var providers = new ProviderStore();
        var chat = new ChatService(store, providers);
        var globalId = chat.Current.Id;
        chat.SetProjectContext(first);
        Check(chat.Current.Id != globalId && chat.Current.ProjectId == a.Id, "existing unbound session remains separate");
        Check(chat.AttachPath(aFile) && !chat.AttachPath(bFile), "attachment authorizations checked");
        chat.Send("查找：Review");
        WaitFor(() => !chat.Busy, "AI local fallback", false);
        string answer = chat.Current.Messages.Last().Content;
        Check(answer.Contains("本地文件名检索") && answer.Contains(aFile) && !answer.Contains(bFile), "actual local search fallback and source path");
        string aSession = chat.Current.Id;
        var oldReader = Json.Load(AppPaths.File("chats.json"), new List<ChatSession>());
        Check(oldReader.Any(session => session.Id == globalId) && oldReader.All(session => string.IsNullOrEmpty(session.ProjectId)),
            "older release history file contains only unbound conversations");
        var scopedOnDisk = Json.Load(AppPaths.File("chats-projects.json"), new List<ChatSession>());
        Check(scopedOnDisk.Any(session => session.Id == aSession && session.ProjectId == a.Id),
            "project conversation is isolated on disk");
        projects.SetCurrent(b.Id);
        chat.SetProjectContext(projects.Context);
        Check(chat.AllowedFiles.Count == 0 && chat.Sessions.All(session => session.ProjectId == b.Id), "switch clears temporary grants and shows only B sessions");
        chat.SwitchSession(aSession);
        Check(chat.Current.ProjectId == b.Id, "cannot force a different project's session ID");
        chat.Send("Review");
        WaitFor(() => !chat.Busy, "B local fallback", false);
        Check(chat.Current.Messages.Last().Content.Contains(bFile) && !chat.Current.Messages.Last().Content.Contains(aFile), "B search has its own scope");
        var restored = new WorkspaceStore();
        chat = new ChatService(store, providers);
        chat.SetProjectContext(restored.Context);
        Check(restored.Current.Id == b.Id && restored.Current.ValidationSteps[0].Percent == 10 && chat.Current.ProjectId == b.Id, "project, validation and session survive reload");
        projects.SetCurrent(a.Id);
        chat.SetProjectContext(projects.Context);
        Check(chat.Current.Id == aSession && chat.Current.Messages.Last().Content.Contains(aFile), "A history restored without B messages");
        projects.SetCurrent("");
        Check(new WorkspaceStore().Current == null, "explicit global mode survives reload");
        projects.SetCurrent(a.Id);

        var statePath = AppPaths.File("engineering-current.json");
        var shadow = statePath + ".fixture";
        File.Move(statePath, shadow);
        Directory.CreateDirectory(statePath);
        try
        {
            ExpectFailure(() => projects.SetCurrent(b.Id), "failed write reports actual storage error");
            Check(projects.Current.Id == a.Id, "failed write preserves in-memory selection");
        }
        finally { Directory.Delete(statePath); File.Move(shadow, statePath); }
        projects.SetCurrent(b.Id);
        File.WriteAllText(statePath, "{corrupt");
        projects = new WorkspaceStore();
        Check(projects.Current.Id == a.Id && Directory.GetFiles(AppPaths.DataDir, "engineering-current.json.bad-*").Length == 1,
            "corrupt selection recovered from previous commit and input preserved");
        projects.SetCurrent(a.Id);

        new TiaMcpPolicy { Enabled = false, OfflineEngineeringEnabled = false }.Save();
        ExpectFailure(() => TiaOpenness.Run(new TiaJob { Operation = "discover", ProjectId = a.Id }, CancellationToken.None, projects.Context), "MCP disable enforced before starting child");
        new TiaMcpPolicy { Enabled = true, OfflineEngineeringEnabled = false }.Save();
        ExpectFailure(() => TiaOpenness.Run(new TiaJob { Operation = "read-open", ProjectFile = bFile, ProjectId = a.Id, PortalProcessId = 123 }, CancellationToken.None, projects.Context), "foreign engineering file rejected by TIA job boundary");
        Check(!TiaMcpPolicy.Load().OfflineEngineeringEnabled, "MCP capability policy reloads");
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            var foreign = Path.Combine(b.Root, "deliberately-not-a-TIA-project.ap20");
            ExpectFailure(() => TiaOpenness.Run(new TiaJob { Operation = "read-open", ProjectFile = foreign,
                ProjectId = a.Id, PortalProcessId = 1 }, CancellationToken.None, projects.Context), "project scope blocks foreign native jobs before Openness");
        }
    }

    // The legacy store implementation is the same source blob as V4.3 (1930b40). Only the parent directory changed.
    private static string WriteLegacyTask(string requirement, params string[] inputs)
    {
        var history = new TiaProgrammingStore(AppPaths.File("tia-programming" + AiEnvironment.Suffix));
        var target = inputs.Length == 0 ? null : new TiaProgrammingTarget
        {
            BindingId = Guid.NewGuid().ToString("N"), Scope = "Analyze",
            Source = new TiaProgrammingSource { Name = "Name collision", Files = inputs,
                Fingerprint = TiaProgrammingSource.ExportFingerprint(inputs, CancellationToken.None) }
        };
        var task = history.Start(requirement, target, target == null);
        task.DraftFile = "legacy.scl";
        string draft = "// 旧版只读草稿 · 隔离测试资料";
        history.Write(task, task.DraftFile, draft);
        task.DraftHash = PlcEngineering.Hash(draft);
        history.Step(task, TiaProgrammingState.AWAITING_REVIEW, "人工复核资料来源", "等待确认");
        return Path.Combine(history.Folder(task), "task.json");
    }

    private static void CheckLegacyTiaRecords()
    {
        const string note = "仅存于全局的需求 · Name collision";
        var none = CancellationToken.None;
        var saved = AppPaths.File("tia-requirement" + AiEnvironment.Suffix + ".json");
        File.WriteAllText(saved, Json.ToJson(note), new UTF8Encoding(true));
        var aTask = WriteLegacyTask("历史 A · 未经确认不能读取正文", aFile);
        var bTask = WriteLegacyTask("历史 B", bFile);
        WriteLegacyTask("无来源", new string[0]);
        WriteLegacyTask("跨项目", aFile, bFile);
        string extra = WriteLegacyTask("多来源不一致", aFile);
        var inconsistent = Json.Load<TiaProgrammingTask>(extra, null);
        inconsistent.Steps[0].Inputs = new[] { bFile };
        File.WriteAllText(extra, Json.ToJson(inconsistent));
        File.WriteAllText(WriteLegacyTask("损坏", aFile), "{not-json");
        var data = File.ReadAllBytes(aTask);
        // Start with a timestamp that survives Mono's microsecond-precision restore.
        File.SetLastWriteTimeUtc(aTask, DateTime.UtcNow.Date.AddDays(-1));
        var originalTime = File.GetLastWriteTimeUtc(aTask);
        var savedData = File.ReadAllBytes(saved);

        string native = Directory.CreateDirectory(Path.Combine(a.Root, "Offline receipt")).FullName;
        string file = Path.Combine(native, "Fixture.ap20");
        File.WriteAllText(file, "Offline test fixture only. Not a TIA project.");
        string fingerprint = PlcEngineering.Hash(string.Join("\n", TiaOpenness.CopyTree(native, null, none)));
        var folder = Directory.CreateDirectory(Path.Combine(AppPaths.File("tia-jobs"), Guid.NewGuid().ToString("N"))).FullName;
        string requestPath = Path.Combine(folder, "approved-operation.json"), receiptPath = Path.Combine(folder, "result.json");
        var request = new TiaJob { ProjectId = b.Id, ProjectFile = file, ExpectedSource = fingerprint };
        File.WriteAllText(requestPath, Json.ToJson(request));
        var receipt = new TiaResult { SourceHash = fingerprint, Error = "隔离测试 · 无 Openness 会话",
            Copy = Path.Combine(folder, "work", Path.GetFileName(file)) };
        File.WriteAllText(receiptPath, Json.ToJson(receipt), new UTF8Encoding(true));
        var receiptBytes = File.ReadAllBytes(receiptPath);

        var aReview = new TiaLegacyRecords(projects);
        var aRow = aReview.Scan(none).Single();
        Check(aRow.Path == aTask && aRow.Sources == aFile && aRow.ConfirmedUtc == null &&
            aRow.Sha256 == PlcEngineering.Hash(File.ReadAllText(aTask)),
            "legacy TIA scan excludes other IDs, mixed and nested sources, unbound text, bad JSON and inconsistent step inputs");
        var links = AppPaths.File("tia-legacy-links");
        ExpectFailure(() => aReview.Read(aRow, false, none), "legacy TIA content requires explicit attribution");
        Check(!Directory.Exists(links), "legacy TIA scan and declined review leave profile untouched");
        try { aReview.Read(aRow, true, new CancellationToken(true)); Check(false, "cancelled review"); }
        catch (OperationCanceledException) { Check(!Directory.Exists(links), "cancelled review creates no link"); }

        request.ProjectId = a.Id;
        File.WriteAllText(requestPath, Json.ToJson(request));
        var job = aReview.Scan(none).Single(row => row.Kind == "作业回执");
        Check(job.Sha256 != PlcEngineering.Hash(File.ReadAllText(receiptPath)) && job.RequestSha256 == PlcEngineering.Hash(Json.ToJson(request)),
            "legacy TIA SHA-256 covers original BOM bytes and the paired request");
        File.AppendAllText(requestPath, " ");
        ExpectFailure(() => aReview.Read(job, true, none), "changed request cannot be confirmed from stale preview");
        File.WriteAllText(requestPath, Json.ToJson(request));
        File.AppendAllText(aTask, " ");
        ExpectFailure(() => aReview.Read(aRow, true, none), "changed legacy bytes reject confirmation");
        File.WriteAllBytes(aTask, data);
        File.SetLastWriteTimeUtc(aTask, originalTime);
        var oldSource = File.ReadAllBytes(aFile);
        File.AppendAllText(aFile, "// modified");
        ExpectFailure(() => aReview.Read(aRow, true, none), "legacy export fingerprint is rechecked before consent is recorded");
        File.WriteAllBytes(aFile, oldSource);
        Check(!Directory.Exists(links), "stale records never publish ownership");

        projects.SetCurrent(b.Id);
        ExpectFailure(() => aReview.Read(aRow, true, none), "project switch invalidates a pending legacy review");
        var bReview = new TiaLegacyRecords(projects);
        Check(bReview.Scan(none).Single().Path == bTask, "same-name B cannot reference A's TIA history or receipt");
        ExpectFailure(() => bReview.Read(aRow, true, none), "B cannot use a selection from A");
        projects.SetCurrent("");
        var global = new TiaLegacyRecords(projects);
        var globals = global.Scan(none);
        Check(global.Read(globals.Single(row => row.Kind == "已保存需求"), false, none) == note &&
            globals.Any(row => row.Kind == "编程历史" && row.Sources == null) && !Directory.Exists(links),
            "global legacy review retains plain requirements and histories without any assignment");
        projects.SetCurrent(a.Id);
        ExpectFailure(() => global.Read(globals[0], false, none), "global review is invalid after binding a project");
        string mode = AiEnvironment.Mode;
        try
        {
            AiEnvironment.Select(mode == "local" ? "network" : "local");
            ExpectFailure(() => aReview.Read(aRow, true, none), "stale AI environment cannot publish a legacy link");
            Check(new TiaLegacyRecords(projects).Scan(none).Single().Path == receiptPath,
                "legacy requirements and programming histories are environment specific, job receipts are shared");
        }
        finally { AiEnvironment.Select(mode); }

        var fresh = new TiaLegacyRecords(projects);
        job = fresh.Scan(none).Single(row => row.Path == receiptPath);
        Check(fresh.Read(job, true, none).Contains(receipt.Error) && job.ConfirmedUtc != null,
            "legacy offline error receipt can be reviewed without running or restoring a job");
        var link = Directory.GetFiles(links, "*.json").Single();
        byte[] confirmation = File.ReadAllBytes(link);
        var reopened = new TiaLegacyRecords(new WorkspaceStore());
        var reloaded = reopened.Scan(none).Single(row => row.Path == receiptPath);
        Check(reloaded.ConfirmedUtc == job.ConfirmedUtc && reopened.Read(reloaded, false, none).Contains(receipt.Error) &&
            confirmation.SequenceEqual(File.ReadAllBytes(link)) && !File.ReadAllText(link).Contains(receipt.Error),
            "reopening confirmed legacy history is idempotent and saves no body in the link");
        File.WriteAllText(link, "{");
        Check(reopened.Scan(none).Single(row => row.Path == receiptPath).Blocked, "damaged link prevents use of a legacy receipt");
        ExpectFailure(() => reopened.Read(reloaded, true, none), "a broken ownership record cannot be silently overwritten");
        File.WriteAllBytes(link, confirmation);
        File.AppendAllText(receiptPath, " ");
        Check(reopened.Scan(none).Single(row => row.Path == receiptPath).Blocked, "changed confirmed bytes remain blocked");
        File.WriteAllBytes(receiptPath, receiptBytes);
        Check(File.ReadAllBytes(saved).SequenceEqual(savedData) && File.ReadAllBytes(aTask).SequenceEqual(data) &&
            File.GetLastWriteTimeUtc(aTask) == originalTime && File.ReadAllBytes(receiptPath).SequenceEqual(receiptBytes),
            "legacy history, saved text and job receipt remain byte-identical");
        var backup = DataBackupService.CreateBackup("legacy-tia-test");
        Check(backup.Ok && File.ReadAllBytes(Path.Combine(backup.Directory, "tia-legacy-links", Path.GetFileName(link))).SequenceEqual(confirmation)
            && File.ReadAllBytes(Path.Combine(backup.Directory, "tia-jobs", Path.GetFileName(folder), "result.json")).SequenceEqual(receiptBytes),
            "profile backup includes original TIA receipts and confirmation links");
    }

    private static void CheckTiaRequirementDrafts(ProjectContext first)
    {
        projects.SetCurrent(b.Id);
        var second = projects.Context;
        projects.SetCurrent(a.Id);
        var directory = Directory.CreateDirectory(Path.Combine(AppPaths.DataDir, "project-tia-" + Uri.EscapeDataString(first.Id)));
        string path = Path.Combine(directory.FullName, "tia-requirement-local.json");
        File.WriteAllText(path, "  \"previous explicit save\"  ");
        var original = File.ReadAllBytes(path);
        var drafts = new TiaRequirementDrafts();
        Check(drafts.Read(first, true) == "previous explicit save", "PLC session reads the existing project and environment file format");
        drafts.Remember(first, true, "unsent local");
        drafts.Remember(first, false, "unsent network");
        drafts.Remember(null, true, "unbound local");
        Check(drafts.Read(second, true) == "" && drafts.Read(second, false) == "" && drafts.Read(null, false) == "",
            "same-name projects, unbound work and AI environments have separate PLC input");
        Check(drafts.Read(projects.Context, true) == "unsent local" && drafts.Read(first, false) == "unsent network"
            && drafts.Read(null, true) == "unbound local", "fresh project snapshots restore each PLC input by stable identity");
        drafts.Remember(first, true, "");
        Check(drafts.Read(first, true) == "" && File.ReadAllBytes(path).SequenceEqual(original)
            && new TiaRequirementDrafts().Read(first, false) == "", "clearing input takes precedence over a saved draft without writing it");
        drafts.Save(first, true, "explicit update");
        Check(new TiaRequirementDrafts().Read(first, true) == "explicit update" && Json.Load(path, "") == "explicit update",
            "an explicit PLC save survives a new session in the original file");
        File.WriteAllText(path, "\t\"  padded draft  \"\r\n");
        Check(new TiaRequirementDrafts().Read(first, true) == "  padded draft  ",
            "PLC draft loading preserves whitespace inside the JSON string");
        File.Delete(path);
    }

    private static void CheckUi(string output, uint expectedDpi, string mode)
    {
        Directory.CreateDirectory(output);
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool lightRoutes = mode == "--light-routes";
        if (lightRoutes) store.Settings.Theme = "daylight";
        using (var form = new MainForm(store))
        {
            form.TopMost = true;
            Exception failure = null;
            form.Shown += delegate
            {
                form.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        if (lightRoutes || mode == "--dark-routes")
                        {
                            uint dpi = GetDpiForWindow(form.Handle);
                            Check(dpi == expectedDpi && form.Palette.IsLight == lightRoutes,
                                "actual Windows DPI " + dpi + " and " + (lightRoutes ? "daylight" : "dark") + " palette");
                            VerifyPrimaryRoutes(form, form.Controls.OfType<ReferenceWorkspace>().Single(), output, dpi);
                        }
                        else CheckUiOnShown(form, output, expectedDpi, mode != "--flows-only");
                    }
                    catch (Exception error) { failure = error; }
                    finally { form.Close(); }
                }));
            };
            Application.Run(form);
            if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static void CheckUiOnShown(MainForm form, string output, uint expectedDpi, bool captureRoutes)
    {
        form.Activate();
        Pump();
        uint dpi = GetDpiForWindow(form.Handle);
        Check(dpi == expectedDpi, "actual Windows DPI " + dpi + " (requested " + expectedDpi + ")");
        var workspace = form.Controls.OfType<ReferenceWorkspace>().Single();
        var picker = (DarkSelect)Find(workspace, "active-project");
        var scopes = (WorkspaceStore)Field(form, "_workspaces");
        VerifyLaunchAndSearchUi(form, workspace, scopes, output, dpi);
        VerifyRecoveryDesktopUi(form, workspace, scopes, output, dpi);
        VerifyDashboardUi(form, workspace, scopes, output, dpi);
        VerifyEngineeringTools(form, workspace, scopes, output, dpi);
        form.SwitchView("tasks");
        var taskView = Find(workspace, "page-tasks").Controls.OfType<TasksView>().Single();
        var tasks = (DarkList)Field(taskView, "_list");
        Check(tasks.Rows.Any(row => (string)row.Tag == "task-a") && tasks.Rows.All(row => (string)row.Tag != "task-b"), "task page initially shows A");
        picker.SelectedIndex = picker.Inner.FindStringExact("DCS engineering B");
        Check(scopes.Current.Id == b.Id && tasks.Rows.Count == 1 && (string)tasks.Rows[0].Tag == "task-b", "header selector updates the visible task page");
        form.SwitchView("incidents");
        var issues = Descendants(Find(workspace, "page-incidents")).OfType<DarkList>().Single(list => list.Rows.Any(row => row.Tag is SyncRecord));
        Check(issues.Rows.Count == 1 && ((SyncRecord)issues.Rows[0].Tag).Id == "incident-b", "incident page follows selected project");
        form.SwitchView("search");
        var search = Descendants(Find(workspace, "page-search")).OfType<SearchView>().Single();
        var knowledge = Descendants(search).OfType<DarkButton>().FirstOrDefault(button => button.Text == "工程文档正文检索");
        Check(knowledge != null && knowledge.Enabled && knowledge.AccessibleName.Contains("当前工程"), "knowledge search entry is available for the active project");
        VerifyKnowledgePagination(search, knowledge, output, dpi);
        search.SetProjectScope(a.Root, "foreign folder");
        Check(search.FolderScope == b.Root && ((DarkList)Field(search, "_list")).Rows.All(row => ((FileEntry)row.Tag).Path != aFile), "search cannot keep scope from A");
        VerifyDcsPreviewUi(form, workspace, picker, output, dpi);
        CheckHistorianUi(workspace, scopes.Context, output, dpi);
        form.SwitchView("tia");
        var tia = (TiaEngineerView)Find(workspace, "page-tia");
        tia.LoadExports(new[] { bFile });
        WaitFor(() => Field(tia, "snapshot") != null, "offline TIA export", true);
        Press(Find(tia, "tia-focus-requirement"), Keys.Enter);
        ((RichTextBox)Find(tia, "tia-requirement")).SelectedText = "B unsent requirement";
        picker.SelectedIndex = picker.Inner.FindStringExact("Name collision");
        var newTia = (TiaEngineerView)Find(workspace, "page-tia");
        Check(tia.IsDisposed && newTia != tia && Field(newTia, "snapshot") == null, "PLC switch discards previous workbench");
        var aInput = (RichTextBox)Find(newTia, "tia-requirement");
        Check(aInput.TextLength == 0, "project A does not show project B's unsent PLC requirement");
        Press(Find(newTia, "tia-focus-requirement"), Keys.Enter);
        aInput.SelectedText = "A unsent requirement";
        picker.SelectedIndex = picker.Inner.FindStringExact("DCS engineering B");
        var reopenedB = (TiaEngineerView)Find(workspace, "page-tia");
        var bInput = (RichTextBox)Find(reopenedB, "tia-requirement");
        Check(bInput.Text == "B unsent requirement" && Field(reopenedB, "snapshot") == null &&
            Field(reopenedB, "programmingTarget") == null, "returning to B restores text without reusing previously open engineering material");
        string originalEnvironment = AiEnvironment.Mode;
        try
        {
            form.SwitchView("home");
            AiEnvironment.Select(originalEnvironment == "local" ? "network" : "local");
            form.SwitchView("tia");
            Check(bInput.TextLength == 0, "switching AI environment opens separate PLC input in the same project");
            bInput.Text = "B alternate environment";
        }
        finally { AiEnvironment.Select(originalEnvironment); }
        form.SwitchView("tia");
        Check(bInput.Text == "B unsent requirement", "returning to the original AI environment restores its input");
        picker.SelectedIndex = picker.Inner.FindStringExact("Name collision");
        newTia = (TiaEngineerView)Find(workspace, "page-tia");
        aInput = (RichTextBox)Find(newTia, "tia-requirement");
        Press(Find(newTia, "tia-focus-requirement"), Keys.Enter);
        Check(aInput.Focused && aInput.Text == "A unsent requirement", "switching back to A restores A's own editable requirement");
        CaptureWindow(form, Path.Combine(output, "plc-requirement-restore-dpi" + dpi + ".png"));
        VerifyPlcTabs(form, newTia, output, dpi);
        VerifyLegacyTiaUi(newTia, output, dpi);
        aInput.Clear();
        newTia.LoadExports(new[] { aFile });
        WaitFor(() => Field(newTia, "snapshot") != null, "A export after scope switch", true);
        ((TabControl)Field(newTia, "tabs")).SelectedIndex = 4;
        Pump();
        var plcData = Descendants(newTia).OfType<DarkButton>().Single(button => button.Text == "统一 Tag 与比较");
        UseDialog(plcData, "engineering-data-dialog", panel =>
        {
            var list = (ListView)Find(panel, "engineering-document-list");
            WaitFor(() => list.Items.Count == 1, "loaded PLC file reaches engineering-data entry", true);
            Check(list.Items[0].SubItems[1].Text == "A_Review", "PLC structured view links current export and preserves block name");
            CaptureWindow(panel, Path.Combine(output, "plc-export-source-dpi" + dpi + ".png"));
        });
        VerifyPlcAssetText(form, newTia, output, dpi);
        VerifyBoundPlcWorkspace(form, newTia, output, dpi);
        new TagCenter().Save(scopes.Context, new EngineeringTag
            { TagName = "A-MANUAL", SystemId = "PLC-A", DataType = "Bool" }, 0, CancellationToken.None);
        form.SwitchView("ai");
        var pairChat = (ChatService)Field(form, "_chat");
        var pairEditor = (TextBox)Find(workspace, "ai-compose-input");
        string earlierSession = pairChat.Current.Id;
        pairEditor.Text = "earlier draft · 保留";
        form.SwitchView("project-context");
        UseDialog(Find(workspace, "project-tag-center"), "engineering-data-dialog", panel =>
        {
            var list = (ListView)Find(panel, "engineering-tags-list");
            WaitFor(() => list.Items.Count == 1, "project Tag ledger loads", true);
            Check(list.Items[0].SubItems[1].Text == "A-MANUAL", "project route queries actual project Tag data");
            CaptureWindow(panel, Path.Combine(output, "project-tags-dpi" + dpi + ".png"));
            VerifyTagPairUi(panel, scopes.Context, pairChat, output, dpi);
        });
        Pump();
        string localSession = pairChat.Current.Id;
        Check(pairEditor.Visible && pairEditor.Focused && pairEditor.Text.Contains("engineering.compare_tags") &&
            pairEditor.Text.Contains("位号末尾") && pairEditor.Text.Contains("snapshot") && pairChat.Current.ContainsValidationData &&
            pairChat.Current.ProjectId == scopes.Context.Id && pairChat.Current.Messages.Count == 0 && !pairChat.Busy &&
            localSession != earlierSession, "Tag handoff opens an unsent local-only draft in the correct project");
        string command = pairEditor.Text;
        var pairModel = Find(workspace, "ai-current-model");
        Point finalCharacter = pairEditor.GetPositionFromCharIndex(command.Length - 1);
        Check(pairModel.Text.Contains("不调用模型") && pairEditor.ClientRectangle.Contains(finalCharacter) &&
            finalCharacter.Y + pairEditor.Font.Height <= pairEditor.ClientSize.Height,
            "Tag draft shows the full last line of the command and indicates no model call at " +
            finalCharacter + " / " + pairEditor.ClientSize + " font " + pairEditor.Font.Height);
        CaptureWindow(form, Path.Combine(output, "tag-comparison-draft-dpi" + dpi + ".png"));
        pairChat.SwitchSession(earlierSession);
        Pump();
        Check(pairEditor.Text == "earlier draft · 保留", "Tag handoff preserves the previous conversation draft");
        pairChat.SwitchSession(localSession);
        Pump();
        Check(pairEditor.Text == command && pairEditor.Focus(), "returning to the protected Tag session restores the exact command");
        SendKeys.SendWait("{ENTER}");
        WaitFor(() => !pairChat.Busy && pairChat.Current.Messages.Any(item => item.Role == "assistant" &&
            item.Content.Contains("字段差异") && item.Content.Contains("RangeHigh")), "user sends prepared Tag comparison", true);
        Check(pairChat.ActiveTask.Mode == "local" && pairChat.ActiveTask.State == "succeeded" &&
            pairChat.ActiveTask.Steps.Single().Name == "engineering.compare_tags" &&
            Find(workspace, "ai-current-receipt").Text.Contains(pairChat.ActiveTask.Id),
            "explicit Tag submission records a real local task with its own visible receipt");
        var pairBoard = Find(workspace, "ai-message-board");
        var answer = pairChat.Current.Messages.Last();
        int answerTop = (int)Field(pairBoard, "_lastMessageTop");
        int boardScroll = (int)Field(pairBoard, "_scroll");
        int scrollLimit = Math.Max(0, (int)Field(pairBoard, "_contentH") - pairBoard.ClientSize.Height);
        Check(answer.ToolName == "engineering.compare_tags" && answer.Content.Contains("工程单位 (EngineeringUnit)") &&
            answer.Content.Contains("量程上限 (RangeHigh)") && pairModel.Text.Contains("未调用模型") &&
            pairChat.Current.Title.StartsWith("Tag 核对") &&
            boardScroll == Math.Min(answerTop, scrollLimit) && answerTop - boardScroll + pairEditor.Font.Height <= pairBoard.ClientSize.Height,
            "Tag local report opens on the comparison rather than source hashes, at " +
            boardScroll + " / " + answerTop + " limit " + scrollLimit + " " + pairModel.Text);
        CaptureWindow(form, Path.Combine(output, "tag-comparison-answer-dpi" + dpi + ".png"));
        VerifyCommandLookup(workspace, scopes.Context, output, dpi);
        var validation = new ValidationService();
        validation.Save(scopes.Context, new ValidationRequirement { Number = "URS-UI", Stage = "URS",
            Description = "Synthetic validation input for native UI acceptance." }, 0, CancellationToken.None);
        var projectWithStages = scopes.Current;
        var savedSteps = ValidationProgress.Create();
        savedSteps[0].Percent = 65;
        savedSteps[0].End = "2027-01-15";
        savedSteps[1].Percent = null;
        scopes.SaveValidation(projectWithStages.Id, savedSteps, projectWithStages.Start, projectWithStages.Deadline,
            projectWithStages.Notes, projectWithStages.Root);
        form.SwitchView("validation");
        var validationLedger = (DarkList)Find(workspace, "validation-ledger");
        WaitFor(() => validationLedger.Rows.Any(row => row.Cells[0] == "需求管理" && row.Cells[1] == "1"),
            "validation landing reads the current project's saved requirement count", true);
        var stageList = (DarkList)Find(workspace, "validation-stages");
        var flowToggle = Find(workspace, "validation-flow-toggle");
        Check(stageList.Visible && stageList.RowCount == savedSteps.Count && stageList.Rows[0].Cells[1] == "65%" &&
            stageList.Rows[0].Cells[2] == savedSteps[0].End && stageList.Rows[1].Cells[1] == "不适用",
            "validation stage list displays saved progress, due dates and applicability");
        Press(flowToggle, Keys.Enter);
        Check(!stageList.Visible && Find(workspace, "validation-flow").Visible, "keyboard opens the recorded project flow");
        Press(flowToggle, Keys.Enter);
        CaptureWindow(form, Path.Combine(output, "r31-validation-ledger-dpi" + dpi + ".png"));
        validationLedger.SelectIndex(validationLedger.Rows.FindIndex(row => row.Cells[0] == "需求管理"));
        UseDialog(Find(workspace, "validation-ledger-open"), "validation-workbench", panel =>
        {
            var table = (DataGridView)Find(panel, "validation-records");
            var section = (ComboBox)Find(panel, "validation-section");
            WaitFor(() => section.Enabled && table.Rows.Count == 1, "selected ledger opens directly to its records", true);
            Check(section.Text == "需求管理" && Convert.ToString(table.Rows[0].Cells[0].Value).Contains("URS-UI"),
                "ledger shortcut opens the saved requirement in the right section");
        });
        string populatedProject = scopes.Context.Id;
        scopes.SetCurrent(populatedProject == a.Id ? b.Id : a.Id);
        WaitFor(() => validationLedger.Rows.Any(row => row.Cells[0] == "需求管理" && row.Cells[1] == "0"),
            "switching projects replaces validation counts", true);
        Check(stageList.Visible && stageList.Rows[0].Cells[1] == scopes.Current.ValidationSteps[0].Percent.Value.ToString("0.#") + "%",
            "a project without requirement records still displays its own saved stage progress");
        var emptyValidation = scopes.Add("Uninitialized validation", Directory.CreateDirectory(Path.Combine(root, "Empty validation stages")).FullName, "PLC");
        try
        {
            scopes.SetCurrent(emptyValidation.Id);
            WaitFor(() => validationLedger.Rows.Any(row => row.Cells[0] == "需求管理" && row.Cells[1] == "0"),
                "new project's empty validation ledger can be read", true);
            Check(!stageList.Visible && !flowToggle.Enabled && Find(workspace, "validation-stage-empty").Visible,
                "a project with no saved stages replaces the progress list with its entry action");
        }
        finally { scopes.SetCurrent(populatedProject); scopes.Remove(emptyValidation.Id); }
        WaitFor(() => validationLedger.Rows.Any(row => row.Cells[0] == "需求管理" && row.Cells[1] == "1"),
            "returning to the populated project restores its own ledger", true);
        UseDialog(Find(workspace, "validation-workbench-open"), "validation-workbench", panel =>
        {
            var table = (DataGridView)Find(panel, "validation-records");
            var sectionPicker = (ComboBox)Find(panel, "validation-section");
            WaitFor(() => sectionPicker.Enabled && table.Rows.Count >= 14, "validation overview uses persisted data", true);
            CaptureWindow(panel, Path.Combine(output, "validation-overview-dpi" + dpi + ".png"));
            sectionPicker.SelectedIndex = sectionPicker.FindStringExact("需求管理");
            WaitFor(() => table.Rows.Count == 1, "validation requirements are readable", true);
            Check(table.Rows[0].Cells[0].Value.ToString() == "URS-UI", "validation workbench opens current project's real ledger");
            sectionPicker.SelectedIndex = sectionPicker.FindStringExact("RTM");
            WaitFor(() => sectionPicker.Enabled && table.Rows.Count == 1, "validation RTM computes persisted uncovered requirement", true);
            Check(table.Rows[0].Cells[0].Value.ToString() == "URS-UI", "RTM surfaces uncovered requirement through native route");
            CaptureWindow(panel, Path.Combine(output, "validation-rtm-dpi" + dpi + ".png"));
        });
        var instruments = new InstrumentService();
        var asset = instruments.Save(scopes.Context, new InstrumentAsset { Number = "PT-UI", Name = "Synthetic pressure transmitter",
            Kind = "压力变送器" }, 0, CancellationToken.None);
        var date = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        instruments.Record(scopes.Context, new InstrumentActivity { AssetId = asset.Id, Kind = "calibration", Date = date, DueDate = date,
            Notes = "Synthetic native UI record." }, CancellationToken.None);
        form.SwitchView("incidents");
        CheckCommunicationUi(workspace, scopes.Context, output, dpi);
        UseDialog(Find(workspace, "instrument-workbench-open"), "instrument-workbench", panel =>
        {
            var list = (DataGridView)Find(panel, "instrument-assets");
            var records = (DataGridView)Find(panel, "instrument-history");
            WaitFor(() => list.Rows.Count == 1, "instrument ledger loads from field operations", true);
            list.CurrentCell = list.Rows[0].Cells[0];
            Check(list.Rows[0].Cells[0].Value.ToString() == "PT-UI" && list.Rows[0].Cells[5].Value.ToString() == "今日到期",
                "instrument ledger shows the recorded calibration due date");
            WaitFor(() => records.Rows.Count == 1, "instrument calibration history is visible", true);
            CaptureWindow(panel, Path.Combine(output, "instrument-ledger-dpi" + dpi + ".png"));
            var entryButton = Find(panel, "instrument-links-open");
            Check(entryButton.CanSelect && entryButton.Focus(), "instrument link entry accepts keyboard focus");
            UseDialog(entryButton, "instrument-links", linked =>
            {
                var filter = (TextBox)Find(linked, "instrument-link-filter");
                var add = (Button)Find(linked, "instrument-link-add");
                var candidates = (DataGridView)Find(linked, "instrument-link-candidates");
                var history = (DataGridView)Find(linked, "instrument-link-history");
                WaitFor(() => candidates.Rows.Count == 2, "project link options load", true);
                filter.Text = "Issue A";
                WaitFor(() => candidates.Rows.Count == 1 && add.Enabled, "find actual current incident", true);
                add.PerformClick();
                WaitFor(() => history.Rows.Count == 1, "incident link was saved", true);
                filter.Text = "URS-UI";
                WaitFor(() => candidates.Rows.Count == 1 && add.Enabled, "find actual current validation requirement", true);
                add.PerformClick();
                WaitFor(() => history.Rows.Count == 2, "validation link was saved", true);
                filter.Clear();
                Check(history.Rows.Cast<DataGridViewRow>().Any(row => Convert.ToString(row.Cells[0].Value).Contains("URS-UI"))
                    && history.Rows.Cast<DataGridViewRow>().Any(row => Convert.ToString(row.Cells[0].Value).Contains("Issue A")),
                    "saved sources appear in link history");
                var empty = Find(linked, "instrument-link-empty");
                Check(empty.Visible && empty.ClientSize.Width >= TextRenderer.MeasureText(empty.Text, empty.Font).Width + empty.Padding.Horizontal,
                    "instrument association empty-state guidance fits without clipping");
                CaptureWindow(linked, Path.Combine(output, "instrument-links-dpi" + dpi + ".png"));
            });
        });
        var incidentList = Descendants(Find(workspace, "page-incidents")).OfType<DarkList>()
            .Single(list => list.Rows.Any(row => row.Tag is SyncRecord));
        incidentList.SelectIndex(0);
        UseDialog(Find(workspace, "instrument-incident-reverse"), "instrument-workbench", table =>
            CheckLinkedAsset(table, "field-event reverse route"));
        form.SwitchView("validation");
        UseDialog(Find(workspace, "validation-workbench-open"), "validation-workbench", panel =>
        {
            var sectionPicker = (ComboBox)Find(panel, "validation-section");
            var table = (DataGridView)Find(panel, "validation-records");
            WaitFor(() => sectionPicker.Enabled && table.Rows.Count >= 14, "validation overview reload", true);
            sectionPicker.SelectedIndex = sectionPicker.FindStringExact("需求管理");
            WaitFor(() => table.Rows.Count == 1, "validation requirement reload", true);
            var reverse = Descendants(panel).OfType<Button>().Single(button => button.Text == "关联仪表…");
            UseDialog(reverse, "instrument-workbench", linked => CheckLinkedAsset(linked, "validation reverse route"));
        });
        var notices = (NotificationStore)Field(form, "_notifications");
        scopes.SetCurrent(b.Id);
        Check(!notices.Items.Any(item => item.Kind == "calibration"), "calibration notices are scoped on project change");
        scopes.SetCurrent(a.Id);
        WaitFor(() => notices.Items.Any(item => item.Kind == "calibration"), "automatic calibration notice for active project", true);
        form.SwitchView("home");
        var entry = Find(workspace, "dashboard-notifications-open");
        Check(entry.Text.StartsWith("通知 ", StringComparison.Ordinal), "dashboard displays unread notification count");
        UseDialog(entry, "notifications-dialog", panel =>
        {
            var list = (DarkList)Find(panel, "notification-list");
            list.SelectIndex(list.Rows.FindIndex(row => ((AppNotification)row.Tag).Kind == "calibration"));
            var open = Find(panel, "notification-open-calibration");
            Check(open.Enabled && open.Focus(), "calibration action is reachable by keyboard");
            Check(open.Parent.Controls.OfType<DarkButton>().All(button =>
                button.ClientSize.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width + 10),
                "notification toolbar leaves room for Chinese labels");
            CaptureWindow(panel, Path.Combine(output, "calibration-notification-dpi" + dpi + ".png"));
            UseDialog(open, "instrument-workbench", ledger =>
            {
                Check(((CheckBox)Find(ledger, "instrument-due-only")).Checked, "notification opens the due-only ledger");
                var table = (DataGridView)Find(ledger, "instrument-assets");
                WaitFor(() => table.Rows.Count == 1, "instrument notice opens real ledger rows", true);
                Check(table.Rows[0].Cells[0].Value.ToString() == "PT-UI", "notice shows only the current project's due asset");
            });
        });
        form.SwitchView("ai");
        var chat = (ChatService)Field(form, "_chat");
        Check(chat.Current.ProjectId == a.Id, "AI page and header share project");
        VerifyAiComposerUi(form, workspace, chat, output, dpi);
        UseDialog(Find(workspace, "agent-tasks-open"), "agent-tasks-dialog", panel =>
        {
            var log = Find(panel, "agent-task-receipt");
            WaitFor(() => log.Text.Contains("local.tool"), "agent tasks read from persistent store", true);
            Check(log.Text.Contains("engineering-calculator") && log.Text.Contains("完成"), "execution record shows real successful step");
            Check(log.ClientSize.Height > panel.ClientSize.Height / 2, "execution record has room to display steps");
            CaptureWindow(panel, Path.Combine(output, "agent-task-record-dpi" + dpi + ".png"));
        });
        VerifyLiveAgentHistory(form, workspace, chat, output, dpi);
        VerifyAiAttachmentUi(form, workspace, chat, output, dpi);
        VerifyAiOptions(form, workspace, output, dpi);
        form.SwitchView("mcp");
        var mcp = Find(workspace, "page-mcp");
        var probe = Descendants(mcp).OfType<DarkButton>().Single(button => button.Text == "检测 MCP 协议");
        Press(probe, Keys.Enter);
        var receipt = Find(workspace, "mcp-actual-receipt");
        WaitFor(() => receipt.Text.Contains("probe_succeeded") || receipt.Text.Contains("检测失败"), "MCP handshake", true);
        Check(receipt.Text.Contains("probe_succeeded"), "actual stdio MCP initialize and tool discovery");
        CaptureWindow(form, Path.Combine(output, "mcp-probe-dpi" + dpi + ".png"));
        string python = Environment.GetEnvironmentVariable("DESKBOX_MCP_TEST_PYTHON");
        if (string.IsNullOrEmpty(python)) throw new InvalidOperationException("CI must provide the Python stdio fixture executable.");
        VerifyThirdPartyDialog(Find(mcp, "mcp-gateway-open"), output, dpi, python);
        form.SwitchView("incidents");
        VerifyScreenshotUi(form, workspace, scopes.Context, output, dpi);
        VerifyWorkReportUi(form, workspace, scopes, output, dpi);
        VerifyReportScheduleUi(form, workspace, scopes, output, dpi);
        VerifyProjectWorkflowUi(form, workspace, scopes, output, dpi);
        VerifyMediaUi(form, workspace, scopes.Context, output, dpi);
        if (captureRoutes) VerifyPrimaryRoutes(form, workspace, output, dpi);
    }

    private static string SelectedHistoryText(ListBox list)
    {
        // Inspect the actual native row rather than re-running the formatter against the latest snapshot.
        const uint getTextLength = 0x018a, getText = 0x0189;
        var index = (IntPtr)list.SelectedIndex;
        int length = SendMessage(list.Handle, getTextLength, index, IntPtr.Zero).ToInt32();
        if (length < 0) return "";
        var value = new StringBuilder(length + 1);
        ReadListText(list.Handle, getText, index, value);
        return value.ToString();
    }

    private static void VerifyLiveAgentHistory(MainForm form, ReferenceWorkspace workspace, ChatService chat, string output, uint dpi)
    {
        var status = (TextBox)Find(workspace, "ai-conversation-status");
        var model = (TextBox)Find(workspace, "ai-current-model");
        var receipt = Find(workspace, "ai-current-receipt");
        var stop = Find(workspace, "ai-reply-stop");
        var previous = chat.ActiveTask.Id;
        using (var resume = new ManualResetEventSlim(false))
        {
            // Hold a real worker after its local step is persisted to inspect both sides of cancellation.
            Action observe = delegate
            {
                if (AgentRunStatus.Phase(chat.ActiveTask, chat.CancellationPending) == AgentRunPhase.Executing)
                    resume.Wait(30000);
            };
            chat.AgentTaskChanged += observe;
            try
            {
                Check(chat.Send("工具 {\"name\":\"eng.scale_4_20\",\"args\":{\"mA\":16,\"low\":0,\"high\":100}}", AgentIntent.Task),
                    "a second local calculation starts in the same conversation");
                WaitFor(() => AgentRunStatus.Phase(chat.ActiveTask) == AgentRunPhase.Executing &&
                    receipt.Text.Contains(chat.ActiveTask.Id) && stop.Visible, "actual local step and visible receipt", true);
                string current = chat.ActiveTask.Id;
                Check(!receipt.Text.Contains(previous) && stop.Enabled && !stop.Bounds.IntersectsWith(status.Bounds) &&
                    !stop.Bounds.IntersectsWith(model.Bounds) && !status.Bounds.IntersectsWith(model.Bounds),
                    "active state, model and stop action are separate and show the new run only");
                CaptureWindow(form, Path.Combine(output, "agent-live-dpi" + dpi + ".png"));
                UseDialog(Find(workspace, "agent-tasks-open"), "agent-tasks-dialog", panel =>
                {
                    panel.Size = new Size(500, 380);
                    var list = (ListBox)Find(panel, "agent-tasks-list");
                    var details = (TextBox)Find(panel, "agent-task-receipt");
                    var cancel = (Button)Find(panel, "agent-tasks-stop");
                    var refresh = (Button)Find(panel, "agent-tasks-refresh");
                    WaitFor(() => refresh.Enabled && details.Text.Contains(current) && cancel.Enabled, "select running task by ID", true);
                    Check(details.WordWrap && details.ReadOnly && !details.Text.Contains("0 ms") &&
                        cancel.Parent.ClientRectangle.Contains(cancel.Bounds) && !cancel.Bounds.IntersectsWith(refresh.Bounds) &&
                        cancel.ClientSize.Width >= TextRenderer.MeasureText(cancel.Text, cancel.Font).Width,
                        "compact history wraps its receipt and does not invent a duration for an active step");
                    list.SelectedIndex = list.Items.Cast<AgentTask>().ToList().FindIndex(item => item.Id == previous);
                    Check(details.Text.Contains(previous) && !cancel.Enabled, "a historical receipt cannot stop the active task");
                    refresh.PerformClick();
                    WaitFor(() => refresh.Enabled, "history refresh", true);
                    Check(details.Text.Contains(previous) && !cancel.Enabled && chat.ActiveTaskId == current,
                        "manual refresh preserves the selected history ID while another task is running");
                    list.SelectedIndex = list.Items.Cast<AgentTask>().ToList().FindIndex(item => item.Id == current);
                    Check(cancel.Focus() && cancel.Enabled, "keyboard focus reaches stop for the matching live task");
                    cancel.PerformClick();
                    WaitFor(() => details.Text.Contains("正在请求取消") && status.Text.Contains("正在请求取消"), "shared pending state", true);
                    Check(!cancel.Enabled && !stop.Enabled && chat.Busy && !details.Text.Contains("已取消") &&
                        chat.ActiveTask.State == "running", "both stop actions wait for a real terminal receipt");
                    Check(SelectedHistoryText(list).Contains("正在请求取消") && details.ClientRectangle.Contains(
                        details.GetPositionFromCharIndex(details.TextLength - 1)),
                        "the native history row and full last step stay visible while cancellation is pending");
                    CaptureWindow(panel, Path.Combine(output, "agent-stop-pending-dpi" + dpi + ".png"));
                    resume.Set();
                    WaitFor(() => !chat.Busy && details.Text.Contains("已取消") && status.Text.Contains("已取消"), "automatic history terminal update", true);
                    Check(details.Text.Contains(current) && details.Text.Contains("local.tool") && !cancel.Enabled &&
                        SelectedHistoryText(list).Contains("已取消") && ((AgentTask)list.SelectedItem).State == "cancelled" &&
                        receipt.Text.Contains(current) && !stop.Visible,
                        "both views receive the same terminal task without a refresh");
                    CaptureWindow(panel, Path.Combine(output, "agent-stop-receipt-dpi" + dpi + ".png"));
                });
            }
            finally
            {
                chat.AgentTaskChanged -= observe;
                resume.Set();
            }
        }

        var original = form.Bounds;
        var providers = (ProviderStore)Field(chat, "_providers");
        string originalProvider = chat.Current.ProviderId, originalModel = chat.Current.Model;
        var provider = providers.Add(new AiProvider { Name = "本机长名称显示检查", BaseUrl = "http://127.0.0.1:1/v1",
            Model = new string('M', 175) + "-END-标识末尾" });
        try
        {
            chat.SetProvider(provider.Id, provider.Model);
            foreach (int width in new[] { 800, 1366 })
            {
                form.Bounds = new Rectangle(0, 0, width, 768);
                Pump();
                Check(model.Text.EndsWith("-END-标识末尾") && model.Visible && model.WordWrap && model.ReadOnly &&
                    model.ScrollBars == ScrollBars.Vertical && model.TabStop && model.Focus(),
                    "long model names are readable with keyboard scrolling at " + width);
                model.Select(model.TextLength - 1, 0);
                model.ScrollToCaret();
                Pump();
                Check(model.ClientRectangle.Contains(model.GetPositionFromCharIndex(model.TextLength - 1)) &&
                    !model.Bounds.IntersectsWith(status.Bounds) && status.Parent.ClientRectangle.Contains(model.Bounds),
                    "the last model character is reachable without overlapping the run state at " + width);
                var hints = new[] { Find(workspace, "ai-compose-title"), Find(workspace, "ai-compose-shortcuts") };
                string hintText = string.Join(" ", hints.Select(label => label.Text));
                Check(hintText.Contains("Enter 发送") && hintText.Contains("Shift+Enter 换行") &&
                    hints.All(label => label.Text.Length == 0 || (label.Visible &&
                        TextRenderer.MeasureText(label.Text, label.Font).Width + label.Padding.Horizontal <= label.ClientSize.Width)),
                    "both composer shortcuts fit in full at " + width + " " +
                    string.Join(", ", hints.Select(label => label.Text + " (" + label.Width + ")")));
                var board = Find(workspace, "ai-message-board");
                var last = ((System.Collections.IEnumerable)Field(board, "_bubbles")).Cast<object>().Last();
                var bubble = (Rectangle)last.GetType().GetField("Rect").GetValue(last);
                Check(board.ClientRectangle.Contains(bubble), "the cancellation reply fits below the model readout at " + width +
                    " (bubble " + bubble + ", viewport " + board.ClientRectangle + ")");
                if (width == 800) CaptureWindow(form, Path.Combine(output, "agent-model-compact-dpi" + dpi + ".png"));
            }
        }
        finally
        {
            providers.Remove(provider.Id);
            chat.Current.ProviderId = originalProvider;
            chat.Current.Model = originalModel;
            chat.SetProvider(originalProvider, originalModel);
            form.Bounds = original;
            Pump();
        }
    }

    private static void VerifyAiOptions(MainForm form, ReferenceWorkspace workspace, string output, uint dpi)
    {
        var original = form.Bounds;
        var panel = (FlowLayoutPanel)Find(workspace, "ai-session-settings");
        var options = Find(workspace, "ai-session-options");
        var history = Find(workspace, "ai-history-toggle");
        var editor = (TextBox)Find(workspace, "ai-compose-input");
        var actions = Find(panel, "ai-setting-actions");
        var safety = panel.Controls.OfType<Label>().Single(label => label.Text.Contains("确定性工具"));
        string draft = editor.Text;
        const string marker = "未发送的工程问题 · keep draft";
        try
        {
            form.Bounds = new Rectangle(0, 0, 800, 768);
            editor.Text = marker;
            Press(options, Keys.Enter);
            Pump();
            Check(panel.Visible && options.Text == "收起设置", "session options open from the compact keyboard action");
            foreach (int width in new[] { 800, 1366, 1920 })
            {
                form.Bounds = new Rectangle(0, 0, width, width == 1920 ? 1008 : 768);
                panel.AutoScrollPosition = Point.Empty;
                Pump();
                var rows = panel.Controls.Cast<Control>().ToArray();
                var buttons = actions.Controls.Cast<Control>().ToArray();
                Check(rows.All(row => row.Visible) && rows.SelectMany((row, index) => rows.Skip(index + 1)
                    .Select(next => row.Bottom <= next.Top)).All(clear => clear) &&
                    rows.OfType<Label>().All(label => label.Height >= label.GetPreferredSize(new Size(label.Width, 0)).Height),
                    "settings labels wrap above their fields at " + width);
                Check(panel.Controls.OfType<DarkSelect>().All(SelectLabelsFit) && buttons.Length == 6 &&
                    buttons.All(button => actions.ClientRectangle.Contains(button.Bounds)) &&
                    buttons.SelectMany((button, index) => buttons.Skip(index + 1)
                        .Select(next => !button.Bounds.IntersectsWith(next.Bounds))).All(clear => clear) &&
                    Descendants(panel).OfType<DarkButton>().All(button =>
                        TextRenderer.MeasureText(button.Text, button.Font).Width <= button.ClientSize.Width),
                    "settings controls fit their full names and prompt buttons do not overlap at " + width);
                if (width != 1366) CaptureWindow(form, Path.Combine(output, "agent-options-" + width + "-dpi" + dpi + ".png"));
                VerifyComposerActions(workspace, width, marker);
                panel.AutoScrollPosition = new Point(0, panel.VerticalScroll.Maximum);
                Pump();
                Check(safety.Bottom <= panel.ClientRectangle.Bottom && safety.Bottom > 0 &&
                    safety.Left >= 0 && safety.Right <= panel.ClientRectangle.Right,
                    "the last line of session guidance can be scrolled into view at " + width + " " + safety.Bounds + " / " + panel.ClientRectangle);
                if (width == 800) CaptureWindow(form, Path.Combine(output, "agent-guidance-dpi" + dpi + ".png"));
            }
            form.Bounds = new Rectangle(0, 0, 800, 768);
            Pump();
            Press(history, Keys.Enter);
            Pump();
            Check(!panel.Visible && options.Text == "会话设置" && Find(workspace, "ai-history-pane").Visible,
                "compact history restores the correct settings action");
            CaptureWindow(form, Path.Combine(output, "agent-history-compact-dpi" + dpi + ".png"));
            var search = Descendants(Find(workspace, "ai-history-pane")).OfType<DarkInput>().Single();
            Check(search.Inner.Focused && search.Placeholder.Contains("会话") &&
                search.Inner.Left - 10 >= TextRenderer.MeasureText(search.Placeholder, search.Inner.Font).Width &&
                search.Inner.Right <= search.ClientSize.Width,
                "history search prompt and caret fit together without truncation");
            VerifyComposerActions(workspace, 800, marker);
            Press(history, Keys.Enter);
            Press(options, Keys.Enter);
            Pump();
            var prompt = actions.Controls.Cast<Control>().Single(item => item.Text == "OQ 用例");
            editor.Select(editor.TextLength, 0);
            Press(prompt, Keys.Enter);
            Pump();
            Check(editor.Text.StartsWith(marker) && editor.Text.Contains("接受标准") && editor.Focused,
                "inserting an engineering prompt retains unselected draft text and returns focus");
        }
        finally
        {
            if (panel.Visible) Press(options, Keys.Enter);
            form.Bounds = original;
            editor.Text = draft;
            Pump();
        }
    }

    private static void VerifyComposerActions(Control workspace, int width, string draft)
    {
        var editor = (TextBox)Find(workspace, "ai-compose-input");
        var controls = new[] { "ai-compose-input", "ai-compose-attach", "ai-compose-model", "ai-compose-send",
            "ai-compose-title", "ai-compose-shortcuts", "ai-interaction-mode" }.Select(name => Find(workspace, name))
            .Where(control => control.Name != "ai-compose-shortcuts" || control.Text.Length > 0).ToArray();
        var composer = Find(workspace, "ai-composer");
        var boundary = composer.RectangleToScreen(composer.ClientRectangle);
        var board = Find(workspace, "ai-message-board");
        var viewport = board.RectangleToScreen(board.ClientRectangle);
        var visible = boundary;
        for (Control ancestor = composer.Parent; ancestor != null; ancestor = ancestor.Parent)
            visible.Intersect(ancestor.RectangleToScreen(ancestor.ClientRectangle));
        Check(visible == boundary && board.Visible && viewport.Height > 0 && !boundary.IntersectsWith(viewport),
            "whole composer is on screen and separate from conversation at " + width +
            " composer " + boundary + " visible " + visible + " conversation " + viewport);
        var last = ((System.Collections.IEnumerable)Field(board, "_bubbles")).Cast<object>().Last();
        var bounds = (Rectangle)last.GetType().GetField("Rect").GetValue(last);
        var message = (ChatMessage)last.GetType().GetField("Message").GetValue(last);
        var bodyFont = UiKit.CachedFont("Microsoft YaHei UI", DesignTokens.BodySm, FontStyle.Regular);
        var bylineFont = UiKit.CachedFont("Microsoft YaHei UI", DesignTokens.Caption, FontStyle.Regular);
        int lastLine = bounds.Bottom - Dpi.D(board, 24) - bylineFont.Height - 3 - 4 - bodyFont.Height - 3 + Dpi.D(board, 10);
        Check(message.Role == "assistant" && lastLine >= 0 && bounds.Bottom <= board.ClientSize.Height &&
            editor.ClientSize.Height >= editor.Font.Height * 2, "reply ending and author are fully visible above a multiline draft at " +
            width + " line " + lastLine + ", reply " + bounds + ", board " + board.ClientRectangle);
        var areas = controls.Select(control => control.RectangleToScreen(control.ClientRectangle)).ToArray();
        string hints = string.Join(" ", controls.OfType<Label>().Select(label => label.Text));
        Check(editor.Text == draft && controls.All(item => item.Visible) && areas.All(boundary.Contains) &&
            areas.SelectMany((area, index) => areas.Skip(index + 1).Select(other => !area.IntersectsWith(other))).All(clear => clear) &&
            hints.Contains("Enter 发送") && hints.Contains("Shift+Enter 换行") &&
            controls.OfType<DarkSelect>().All(SelectLabelsFit) &&
            controls.Where(item => item is Label || item is DarkButton).All(item => {
                var size = TextRenderer.MeasureText(item.Text, item.Font);
                return item.ClientSize.Width >= size.Width + item.Padding.Horizontal &&
                    item.ClientSize.Height >= size.Height + item.Padding.Vertical;
            }),
            "composer retains the draft and clear action bounds with a side pane at " + width + " " +
            string.Join(" ", controls.Select(item => item.Name + item.Bounds + "/" +
                TextRenderer.MeasureText(item.Text, item.Font))));
    }

    private static void VerifyAiAttachmentUi(MainForm form, ReferenceWorkspace workspace, ChatService chat, string output, uint dpi)
    {
        var path = Path.Combine(a.Root, "R1 native attachment.txt");
        const string sourceLine = "Synthetic attachment evidence R1-AUTH-001";
        const string lastLine = "第 180 行 · 末行可见";
        File.WriteAllLines(path, new[] { sourceLine }.Concat(Enumerable.Range(2, 178).Select(i => "资料行 " + i))
            .Concat(new[] { lastLine }), new UTF8Encoding(false));
        bool previous = store.Settings.AiFileAccess;
        try
        {
            store.Settings.AiFileAccess = true;
            chat.RefreshPermissions();
            Press(Find(workspace, "ai-new-conversation"), Keys.Enter);
            var view = Descendants(Find(workspace, "page-ai")).OfType<ChatView>().Single();
            Check(chat.AttachPath(path) && !chat.AttachPath(bFile), "AI accepts the current project attachment and rejects another project");
            view.SetPrompt("读取附件");
            SendKeys.SendWait("{ENTER}");
            WaitFor(() => !chat.Busy && chat.Current.Messages.Any(message => message.Role == "assistant" &&
                message.Content.Contains("1/1 个附件已读取正文")), "local attachment reading completes in the AI workbench", true);
            var source = chat.Current.Messages.Single(message => message.Role == "tool" && message.ToolName == "attachment.read");
            Check(source.Content.Contains(sourceLine) && source.Content.Contains("SHA256=") && source.Content.Contains("[行 1]"),
                "attachment receipt includes actual text, source line, and SHA-256");
            var receipt = Find(workspace, "ai-current-receipt");
            var status = Find(workspace, "ai-conversation-status");
            WaitFor(() => status.Text.Contains("附件读取完成") && receipt.Text.Contains(source.AgentTaskId),
                "the visible task state and ID refer to the verified attachment receipt", true);
            Check(!string.IsNullOrEmpty(source.AgentTaskId) && receipt.Visible, "active context shows a real persisted task identity");
            CaptureWindow(form, Path.Combine(output, "recovery-r1-ai-attachment-dpi" + dpi + ".png"));
            Check(source.ToolResult == "succeeded" && source.Content.Contains(lastLine),
                "the stored attachment tool message has its structured outcome and final input line");
            var board = Find(workspace, "ai-message-board");
            Check(board.Focus(), "keyboard focus reaches the conversation board");
            Press(board, Keys.Enter);
            Pump();
            Press(board, Keys.End);
            Pump();
            var measurements = (System.Collections.IDictionary)Field(board, "_measurements");
            var layout = measurements[source.Id];
            var lines = (List<string>)layout.GetType().GetField("ToolLines").GetValue(layout);
            int row = lines.FindIndex(line => line.Contains(lastLine));
            Check(row > 140 && lines[0].Contains("已完成"), "keyboard expansion preserves the real result beyond the former 140-line cut");
            var bubbles = ((System.Collections.IEnumerable)Field(board, "_bubbles")).Cast<object>().ToList();
            var tool = bubbles.Single(item => ((ChatMessage)item.GetType().GetField("Message").GetValue(item)).Id == source.Id);
            var bounds = (Rectangle)tool.GetType().GetField("Rect").GetValue(tool);
            int padding = (int)Math.Round(7 * dpi / 96d);
            int lineHeight = (int)Math.Round((bounds.Height - 2 * padding) / (double)lines.Count);
            int top = bounds.Top + padding + lineHeight * row;
            Check(top >= 0 && top + lineHeight <= board.ClientSize.Height && bubbles.Where(item => item != tool).All(item =>
                !bounds.IntersectsWith((Rectangle)item.GetType().GetField("Rect").GetValue(item))),
                "the final attachment line is visible above the next bubble without overlap");
            CaptureWindow(form, Path.Combine(output, "agent-long-receipt-dpi" + dpi + ".png"));
            int end = (int)Field(board, "_scroll");
            Press(board, Keys.PageUp);
            Pump();
            int page = end - (int)Field(board, "_scroll");
            Press(board, Keys.PageDown);
            Pump();
            Check(page > 0 && page <= board.ClientSize.Height - lineHeight && (int)Field(board, "_scroll") == end,
                "paging overlaps by a readable line and returns to the last receipt row");
            Press(board, Keys.Enter);
            Pump();
            Check(!((HashSet<string>)Field(board, "_expandedTools")).Contains(source.Id), "keyboard collapses the same long result");
        }
        finally
        {
            store.Settings.AiFileAccess = previous;
            chat.RefreshPermissions();
        }
    }

    private static void VerifyDcsPreviewUi(MainForm form, ReferenceWorkspace workspace, DarkSelect picker, string output, uint dpi)
    {
        var original = form.Bounds;
        try
        {
            form.Bounds = new Rectangle(0, 0, 900, 700);
            form.SwitchView("dcs");
            Pump();
            var files = (DataGridView)Find(workspace, "dcs-project-files");
            var source = (RichTextBox)Find(workspace, "dcs-export-preview");
            var caption = (Label)Find(workspace, "dcs-preview-source");
            var charset = (DarkSelect)Find(workspace, "dcs-text-encoding");
            var header = Find(workspace, "engineering-header");
            var rail = (Panel)Find(workspace, "engineering-navigation");
            var toolbar = (FlowLayoutPanel)Find(workspace, "dcs-actions");
            var back = Find(workspace, "dcs-return-files");
            string name = Path.GetFileName(dcsFile);
            Check(files.Visible && !source.Visible && files.Rows.Count == 1 && (string)files.Rows[0].Tag == dcsFile &&
                (string)files.Rows[0].Cells[0].Value == name, "compact DCS file list shows the configured project export");
            files.CurrentCell = files.Rows[0].Cells[0];
            files.Focus();
            CheckHeaderLayout(header, form.Size);
            CheckNavigationBounds(rail, form.Size);
            Check(SelectLabelsFit(charset), "DCS encoding selector fits every encoding name and the dropdown arrow");
            CheckDcsLayout(toolbar, files);
            CaptureWindow(form, Path.Combine(output, "dcs-files-compact-dpi" + dpi + ".png"));
            Press(files, Keys.Enter);
            WaitFor(() => source.Text.Contains("读取失败"), "DCS reports incompatible automatic decoding", true);
            charset.SelectedIndex = charset.Inner.FindStringExact("gb18030");
            WaitFor(() => source.Text.Contains("原文换行校验结束"), "manual DCS encoding reloads original text", true);
            string decoded = source.Text;
            Check(!files.Visible && source.Visible && source.WordWrap && source.ReadOnly && back.Visible &&
                caption.Text.StartsWith(name) && caption.Text.IndexOf("GB18030", StringComparison.OrdinalIgnoreCase) >= 0 && caption.Text.Contains("1–5"),
                "compact source displays real encoding, complete filename and physical line range");
            Check(source.GetPositionFromCharIndex(decoded.IndexOf("原文换行校验结束", StringComparison.Ordinal)).Y >
                source.GetPositionFromCharIndex(0).Y && source.Top >= caption.Bottom &&
                caption.Height >= caption.GetPreferredSize(new Size(caption.Width, 0)).Height, "long source line and caption wrap above the reader");
            CheckDcsLayout(toolbar, files);
            CaptureWindow(form, Path.Combine(output, "dcs-source-compact-dpi" + dpi + ".png"));
            Press(back, Keys.Enter);
            Check(files.Visible && files.Focused && files.CurrentRow.Tag as string == dcsFile, "keyboard returns to the same source row");
            Press(files, Keys.Enter);
            WaitFor(() => source.Text == decoded, "reopen selected source", true);
            foreach (var size in new[] { new Size(800, 700), new Size(1366, 768), new Size(1600, 900), new Size(1920, 1080) })
            {
                form.Bounds = new Rectangle(Point.Empty, size);
                Pump();
                var panes = Find(workspace, "dcs-panes");
                bool sideBySide = panes.ClientSize.Width * 96L >= 840L * dpi;
                Check(source.Visible && files.Visible == sideBySide && back.Visible != sideBySide &&
                    source.Text == decoded && source.Top >= caption.Bottom, "resizing preserves open DCS text at " + size);
                CheckHeaderLayout(header, size);
                CheckNavigationBounds(rail, size);
                CheckDcsLayout(toolbar, files);
                if (size.Width == 800)
                {
                    int last = source.Text.TrimEnd().Length - 1;
                    source.Select(last, 0);
                    source.ScrollToCaret();
                    Pump();
                    Check(source.ClientRectangle.Contains(source.GetPositionFromCharIndex(last)),
                        "keyboard caret reaches the final source character in a narrow reader");
                }
                CaptureWindow(form, Path.Combine(output, "dcs-source-" + size.Width + "x" + size.Height + "-dpi" + dpi + ".png"));
            }
            Check(files.Visible && source.Visible, "wide DCS view shows list and source together");
            var analyze = Find(workspace, "dcs-structured-analysis");
            UseDialog(analyze, "engineering-data-dialog", panel =>
            {
                panel.Width = Math.Min(760, panel.Width);
                var list = (ListView)Find(panel, "engineering-document-list");
                WaitFor(() => list.Items.Count == 2, "DCS structured parser visible", true);
                var choice = Descendants(panel).OfType<ComboBox>().Single(box => box.AccessibleName == "文本编码");
                var location = (Label)Find(panel, "engineering-document-location");
                Check(choice.Text == "gb18030" && location.Text.Contains(name) && location.Text.Contains("SHA-256 ") &&
                    location.Height >= location.GetPreferredSize(new Size(location.Width, 0)).Height &&
                    list.Items.Cast<ListViewItem>().Any(item => item.SubItems[1].Text == "B_Review") &&
                    list.Items.Cast<ListViewItem>().Any(item => item.SubItems[1].Text == "Flow.PV"),
                    "structured view inherits source encoding and shows the full source identity and both FHX objects");
                var import = Descendants(panel).OfType<Button>().Single(button => button.Text == "映射并预览 Tag…");
                import.PerformClick();
                WaitFor(() => list.Items.Count == 1 && list.Items[0].SubItems[1].Text == "Flow.PV", "DCS Tag preview visible", true);
                Check(Descendants(panel).OfType<Button>().Single(button => button.Text == "导入／补充来源").Enabled, "DCS can preview an actual Tag import");
                var details = Descendants(panel).OfType<TextBox>().Single(box => box.AccessibleName == "资料原文和报告");
                string digest = location.Text.Substring(location.Text.IndexOf("SHA-256 ", StringComparison.Ordinal) + 8);
                int hashStart = details.Text.IndexOf(digest, StringComparison.Ordinal);
                Check(digest.Length == 64 && hashStart > 0 && details.WordWrap && details.ScrollBars == ScrollBars.Vertical &&
                    details.ClientRectangle.Contains(details.GetPositionFromCharIndex(hashStart + digest.Length - 1)),
                    "last source hash character is visible in the wrapped Tag preview without horizontal scrolling");
                CaptureWindow(panel, Path.Combine(output, "dcs-structured-tag-preview-dpi" + dpi + ".png"));
                choice.SelectedItem = "windows-1252";
            });
            Check(charset.SelectedText == "gb18030", "unapplied dialog encoding does not replace the working preview selection");
            charset.SelectedIndex = 0;
            WaitFor(() => source.Text.Contains("读取失败"), "explicit return to automatic decoding", true);
            UseDialog(analyze, "engineering-data-dialog", panel =>
            {
                var status = (Label)Find(panel, "engineering-data-status");
                WaitFor(() => status.Text.Contains("失败"), "structured decoding error shown", true);
                Descendants(panel).OfType<ComboBox>().Single(box => box.AccessibleName == "文本编码").SelectedItem = "gb18030";
                Descendants(panel).OfType<Button>().Single(button => button.Text == "加载／重读").PerformClick();
                WaitFor(() => ((ListView)Find(panel, "engineering-document-list")).Items.Count == 2, "retry structured read", true);
            });
            WaitFor(() => charset.SelectedText == "gb18030" && source.Text == decoded, "successful dialog encoding flows back to raw preview", true);
            picker.SelectedIndex = picker.Inner.FindStringExact("Name collision");
            Check(source.TextLength == 0 && charset.SelectedText == "auto" && !caption.Text.Contains(name),
                "switching project clears prior DCS content, encoding and source identity");
            picker.SelectedIndex = picker.Inner.FindStringExact("DCS engineering B");
        }
        finally { form.Bounds = original; }
    }

    private static bool SelectLabelsFit(DarkSelect select)
    {
        var font = UiKit.CachedFont("Microsoft YaHei UI", DesignTokens.Caption, FontStyle.Regular);
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        return select.Inner.Items.Cast<string>().All(label => TextRenderer.MeasureText(label, font, Size.Empty, flags).Width
            <= select.ClientSize.Width - Dpi.D(select, 32));
    }

    private static void CheckHeaderLayout(Control header, Size size)
    {
        var visible = header.Controls.Cast<Control>().Where(control => control.Visible).ToArray();
        Check(visible.All(control => header.ClientRectangle.Contains(control.Bounds)) &&
            visible.SelectMany((left, index) => visible.Skip(index + 1).Select(right => !left.Bounds.IntersectsWith(right.Bounds))).All(ok => ok),
            "header contained and no overlaps at " + size);
        Check(SelectLabelsFit((DarkSelect)Find(header, "engineering-mode")), "all engineering mode names fit beside the arrow at " + size);
    }

    private static void CheckNavigationBounds(Panel rail, Size size)
    {
        var viewport = rail.RectangleToScreen(rail.ClientRectangle);
        var buttons = ReferenceWorkspace.ReferencePages.Select(id => Find(rail, "nav-" + id)).ToArray();
        Check(!rail.VerticalScroll.Visible && buttons.All(button => button.Visible && button.Height >= button.Font.Height &&
            viewport.Contains(button.RectangleToScreen(button.ClientRectangle))) &&
            buttons.Zip(buttons.Skip(1), (above, below) => above.Bottom <= below.Top).All(clear => clear),
            "all twelve navigation labels fit in order above the status bar at " + size);
    }

    private static void CheckDcsLayout(FlowLayoutPanel toolbar, DataGridView files)
    {
        var controls = toolbar.Controls.Cast<Control>().Where(item => item.Visible).ToArray();
        Check(controls.All(item => toolbar.ClientRectangle.Contains(item.Bounds)) &&
            controls.All(first => controls.All(other => first == other || !first.Bounds.IntersectsWith(other.Bounds))) &&
            controls.OfType<DarkButton>().All(button => button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width),
            "DCS toolbar fits all visible actions without overlap");
        if (!files.Visible) return;
        var row = files.Rows[0];
        Check(row.Height >= row.GetPreferredHeight(0, DataGridViewAutoSizeRowMode.AllCellsExceptHeader, true) &&
            files.Columns[1].Width >= TextRenderer.MeasureText(Convert.ToString(row.Cells[1].Value), files.Font).Width,
            "DCS row fits wrapped filename and full modification time");
    }

    private static void CheckToolRows(EngineeringToolkitView tools, string size)
    {
        var scroll = (Panel)Find(tools, "engineering-tool-viewport");
        var surface = (Panel)Field(tools, "_page");
        var cards = surface.Controls.OfType<Panel>().ToArray();
        Console.WriteLine("Tool viewport " + scroll.ClientSize + ", surface " + surface.Bounds +
            ", scrollbars H=" + scroll.HorizontalScroll.Visible + " V=" + scroll.VerticalScroll.Visible);
        Check(cards.Length >= 2 && !scroll.HorizontalScroll.Visible && cards.All(card => surface.ClientRectangle.Contains(card.Bounds)) &&
            cards.All(card => cards.All(other => card == other || !card.Bounds.IntersectsWith(other.Bounds))),
            "tool panels reflow vertically without overlap or horizontal overflow at " + size);
        foreach (var card in cards)
        {
            var items = card.Controls.Cast<Control>().Where(item => item.Visible).ToArray();
            Check(items.Length >= 3 && items.All(item => card.ClientRectangle.Contains(item.Bounds) &&
                items.All(other => other == item || !other.Bounds.IntersectsWith(item.Bounds))) &&
                items.OfType<Label>().All(label => !label.AutoEllipsis &&
                    label.Height >= label.GetPreferredSize(new Size(label.Width, 0)).Height) &&
                items.OfType<DarkButton>().All(button => button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width) &&
                items.OfType<DarkSelect>().All(picker => picker.Width >= TextRenderer.MeasureText(picker.SelectedText, picker.Font).Width + 18),
                "field captions, controls and wrapped results fit " + card.Controls[0].Text + " at " + size);
        }
    }

    private static void VerifyEngineeringTools(MainForm form, ReferenceWorkspace workspace, WorkspaceStore scopes, string output, uint dpi)
    {
        var previous = form.Bounds;
        try
        {
            form.Bounds = new Rectangle(0, 0, 1920, 1080);
            form.SwitchView("incidents");
            var entry = Find(workspace, "section-engineering");
            entry.Focus();
            Press(entry, Keys.Enter);
            Pump();
            Check(!entry.IsDisposed && entry.Focused && entry == Find(workspace, "section-engineering"),
                "keyboard navigation retains the activated field tab and its focus through key-up");
            var page = Find(workspace, "page-engineering");
            var menu = (DarkList)Find(page, "engineering-tool-list");
            var picker = (DarkSelect)Find(page, "engineering-tool-mode");
            var range = Find(page, "engineering-range");
            var tools = Descendants(page).OfType<EngineeringToolkitView>().Single();
            var current = Descendants(range).OfType<DarkInput>().Single(i => i.Placeholder == "输入电流 / mA");
            var slider = Find(range, "instrument-slider");
            Check(workspace.CurrentPage == "engineering" && range.Visible && menu.Visible && !picker.Visible &&
                menu.Rows.All(item => menu.Width >= TextRenderer.MeasureText(item.Cells[0], menu.Font).Width + 32),
                "field engineering opens a single directory with readable category labels");
            Press(slider, Keys.Right);
            Pump();
            Check(current.Text == "12.16" && Find(range, "instrument-result").Text == "51",
                "keyboard increments the real range slider and recalculates the engineering value");
            current.Text = "16";
            Press(current.Inner, Keys.Enter);
            Check(Find(range, "instrument-result").Text == "75", "range calculator retains the current project's local calculation");
            menu.Focus();
            Press(menu, Keys.Down);
            Pump();
            Check(picker.SelectedIndex == 1 && tools.Visible && Descendants(tools).OfType<DarkButton>().Any(button => button.Text == "换算压力"),
                "keyboard opens instrumentation and unit conversion");
            CheckToolRows(tools, "wide instruments");
            Press(menu, Keys.Down);
            Pump();
            var plc = Find(page, "tool-plc-address");
            var modbus = Find(page, "tool-modbus");
            Check(plc.Visible && modbus.Visible && !range.Visible && picker.SelectedIndex == 2,
                "PLC and Modbus are directly reachable from field engineering");
            var address = plc.Controls.OfType<DarkInput>().Single();
            address.Text = "DB12.DBX7.3";
            Press(plc.Controls.OfType<DarkButton>().Single(), Keys.Enter);
            var words = modbus.Controls.OfType<DarkInput>().ToArray();
            words[0].Text = "0x3F80";
            words[1].Text = "0";
            Press(modbus.Controls.OfType<DarkButton>().Single(), Keys.Enter);
            Pump();
            Check(plc.Controls.OfType<Label>().Any(label => label.Text.StartsWith("DB12.DBX7.3")) &&
                modbus.Controls.OfType<Label>().Any(label => label.Text.StartsWith("FLOAT32 = 1\r\n")),
                "offline S7 address and Modbus calculations return the expected values");
            foreach (var size in new[] { new Size(1920, 1080), new Size(1600, 900), new Size(1366, 768),
                new Size(900, 700), new Size(800, 700) })
            {
                form.Size = size;
                Pump();
                CheckToolRows(tools, size.ToString());
                Check(menu.Visible != picker.Visible && picker.SelectedIndex == menu.SelectedIndex && address.Text == "DB12.DBX7.3" &&
                    (!picker.Visible || picker.Parent.ClientRectangle.Contains(picker.Bounds) &&
                        picker.Width >= TextRenderer.MeasureText(picker.SelectedText, picker.Font).Width + 18),
                    "one active tool selector, same PLC input and no clipped controls at " + size);
                if (size.Width == 1920 || size.Width == 800)
                    CaptureWindow(form, Path.Combine(output, "tools-plc-" + size.Width + "-dpi" + dpi + ".png"));
            }
            Check(picker.Visible, "compact engineering directory stays selectable");
            picker.SelectedIndex = 3;
            Pump();
            var diagnostics = Find(page, "tool-communications");
            Check(diagnostics.Visible && diagnostics.Controls.OfType<Label>().Any(label => label.Text.Contains("未执行诊断")),
                "communication view opens idle without starting any network operation");
            CheckToolRows(tools, "compact communications");
            CaptureWindow(form, Path.Combine(output, "tools-communications-dpi" + dpi + ".png"));
            picker.SelectedIndex = 4;
            Pump();
            Press(Descendants(tools).OfType<DarkButton>().Single(item => item.Text == "生成预览"), Keys.Enter);
            Pump();
            var editor = (TextBox)Find(tools, "tool-validation-preview");
            Check(editor.TextLength > 0 && editor.WordWrap && !editor.ReadOnly, "validation template is editable with wrapping");
            editor.AppendText("\r\nA unsaved template review");
            CheckToolRows(tools, "compact validation");
            form.SwitchView("tool-workspace");
            Pump();
            Check(workspace.CurrentPage == "engineering" && picker.SelectedIndex == 2 &&
                Find(tools, "tool-plc-address").Controls.OfType<DarkInput>().Single().Text == "DB12.DBX7.3",
                "old tool-workspace route reopens the same PLC tools with the current input");
            form.SwitchView("calculator");
            Pump();
            Check(workspace.CurrentPage == "engineering" && range.Visible && current.Text == "16" &&
                Find(range, "instrument-result").Text == "75", "calculator alias reuses range inputs and result");
            var rangePanels = range.Controls.Cast<Control>().ToArray();
            Check(!((Panel)range.Parent).HorizontalScroll.Visible && rangePanels.Length == 2 &&
                rangePanels[0].Bottom <= rangePanels[1].Top && rangePanels.All(panel => range.ClientRectangle.Contains(panel.Bounds)) &&
                Descendants(range).OfType<DarkButton>().All(button => button.Parent.ClientRectangle.Contains(button.Bounds) &&
                    button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width),
                "compact range inputs and result are stacked with complete buttons");
            CaptureWindow(form, Path.Combine(output, "tools-range-dpi" + dpi + ".png"));
            picker.SelectedIndex = 4;
            Check(Find(tools, "tool-validation-preview").Text.Contains("A unsaved"), "changing tool category preserves unsaved validation text");
            scopes.SetCurrent(b.Id);
            Pump();
            Check(!Find(tools, "tool-validation-preview").Text.Contains("A unsaved") && current.Text == "12",
                "switching projects clears foreign validation text and range inputs");
            scopes.SetCurrent(a.Id);
            Pump();
            Check(Find(tools, "tool-validation-preview").Text.Contains("A unsaved") && current.Text == "16",
                "returning to A restores A's temporary tool input without creating a task");
            Press(Find(page, "engineering-open-launcher"), Keys.Enter);
            Pump();
            Check(workspace.CurrentPage == "operations", "engineering tools still open the software launcher directly");
        }
        catch
        {
            CaptureWindow(form, Path.Combine(output, "tools-failure-dpi" + dpi + ".png"));
            throw;
        }
        finally { scopes.SetCurrent(a.Id); form.Bounds = previous; Pump(); }
    }

    private static void CheckFullCommandText(TextBox box, string name)
    {
        int end = box.TextLength - 1;
        Point first = box.GetPositionFromCharIndex(0);
        Point last = box.GetPositionFromCharIndex(end);
        int pitch = box.GetPositionFromCharIndex(box.GetFirstCharIndexFromLine(1)).Y - first.Y;
        Check(pitch > 0 && box.ClientRectangle.Contains(first) && box.ClientRectangle.Contains(last) &&
            last.Y + pitch <= box.ClientSize.Height, name + " first " + first + " last " + last +
            " pitch " + pitch + " viewport " + box.ClientSize);
    }

    private static void VerifyCommandLookup(Control workspace, ProjectContext project, string output, uint dpi)
    {
        var entry = Find(workspace, "workspace-commands");
        var target = new TagCenter().SearchNames(project, "位号末尾", 20, CancellationToken.None).Items.Single(t => t.SystemId == "PLC-A");
        var editor = (TextBox)Find(workspace, "ai-compose-input");
        editor.Text = "保留草稿 · Ctrl+K";
        workspace.FindForm().Activate();
        editor.Focus();
        Form palette = null;
        UseDialog(editor, "command-palette", panel =>
        {
            palette = panel;
            var query = (TextBox)Find(panel, "command-query");
            Check(query.Focused && query.TextLength == 0, "Ctrl+K opens the command editor from a focused AI draft");
            query.Text = "Tag P-";
            keybd_event((byte)Keys.Escape, 0, 0, UIntPtr.Zero);
            keybd_event((byte)Keys.Escape, 0, 2, UIntPtr.Zero);
            WaitFor(() => panel.DialogResult == DialogResult.Cancel, "Escape requests cancellation", true);
        }, allowSelfClose: true, trigger: delegate
        {
            byte[] keys = { (byte)Keys.ControlKey, (byte)Keys.K };
            foreach (byte key in keys) keybd_event(key, 0, 0, UIntPtr.Zero);
            foreach (byte key in keys.Reverse()) keybd_event(key, 0, 2, UIntPtr.Zero);
        });
        Pump();
        Check(palette != null && !palette.Visible && !Application.OpenForms.Cast<Form>().Contains(palette),
            "Escape closes command search while lookup is pending");
        Check(editor.Text == "保留草稿 · Ctrl+K", "command shortcut preserves the active AI draft");
        editor.Clear();
        UseDialog(entry, "command-palette", panel =>
        {
            var query = (TextBox)Find(panel, "command-query");
            var rows = (DarkList)Find(panel, "command-results");
            var detail = (TextBox)Find(panel, "command-detail");
            Check(query.Focused && rows.RowCount > 5, "command palette opens with keyboard focus and existing commands");
            query.SelectedText = "跨系统";
            Check(rows.SelectedRow.Cells[0].Contains("跨系统 Tag 核对"), "typing in the native command editor filters real actions");
            query.Text = "Tag P-";
            Press(query, Keys.Enter);
            Check(panel.Visible && rows.RowCount == 0, "early Enter cannot submit a pending Tag search to an AI session");
            WaitFor(() => detail.Text.Contains("仅显示前"), "bounded command hits", true);
            Check(rows.RowCount == 20 && detail.Text.Contains("位号 105"), "command hits disclose the bounded total including both systems " + detail.Text);
            query.Text = "位号：P-OK";
            query.Text = "Tag NO_MATCH";
            WaitFor(() => detail.Text.Contains("未找到匹配位号"), "empty name lookup", true);
            Check(rows.RowCount == 0 && !detail.Text.Contains(target.TagId), "new command query clears the prior list and detail");
            query.Text = "位号末尾";
            WaitFor(() => rows.RowCount >= 2 && detail.Text.Contains("DCS-B"), "ordinary keyword lookup", true);
            Check(rows.SelectedRow.Cells[0].Contains(target.TagName) && detail.Text.Contains("DCS-B"),
                "unprefixed command search offers matching current-project records");
            query.Text = "Tag 位号末尾";
            WaitFor(() => rows.RowCount == 2 && detail.Text.Contains("DCS-B"), "two same-name command hits", true);
            Press(query, Keys.Down);
            Check(rows.SelectedIndex == 1 && detail.Text.Contains(target.TagName) && detail.Text.Contains(target.TagId) &&
                detail.Text.Contains("PLC-A") && !detail.Text.Contains("DCS-B"), "command arrow keys distinguish identical names and preserve the full system ID");
            foreach (int width in new[] { panel.Width, 560 })
            {
                if (width == 560) panel.ClientSize = new Size(width, 420);
                Pump();
                var search = Find(panel, "command-search");
                var title = Find(panel, "command-title");
                var hint = Find(panel, "command-keys");
                var controls = new[] { title, hint, search, rows, detail };
                Check(controls.All(c => c.Visible && c.Parent.ClientRectangle.Contains(c.Bounds)) &&
                    !controls.Any(c => controls.Any(other => other != c && c.Bounds.IntersectsWith(other.Bounds))) &&
                    hint.Width >= hint.PreferredSize.Width && title.Width >= title.PreferredSize.Width &&
                    search.ClientRectangle.Contains(query.Bounds) && rows.Height >= 2 * rows.RowHeight &&
                    detail.ClientSize.Height >= 3 * detail.Font.Height && detail.Text.Contains(target.TagId),
                    "command controls fit and retain selection at " + width + " " +
                    string.Join(" ", controls.Select(c => c.Name + " " + c.Bounds)));
                CheckFullCommandText(detail, "command preview exposes the whole last line before scrolling at " + width);
                CaptureWindow(panel, Path.Combine(output, "command-tag-" + (width == 560 ? "compact" : "normal") + "-dpi" + dpi + ".png"));
            }
            detail.Focus();
            Press(detail, Keys.End);
            detail.Select(detail.TextLength, 0);
            detail.ScrollToCaret();
            Pump();
            Check(detail.ClientRectangle.Contains(detail.GetPositionFromCharIndex(detail.TextLength - 1)),
                "command result text is selectable to the last ID digit");
            query.Focus();
            UseDialog(query, "engineering-data-dialog", ledger =>
            {
                var table = (ListView)Find(ledger, "engineering-tags-list");
                var fields = (TextBox)Find(ledger, "engineering-tag-details");
                WaitFor(() => table.SelectedItems.Count == 1, "command opens the selected Tag", true);
                Check(table.Items.Count == 1 && ((EngineeringTag)table.SelectedItems[0].Tag).TagId == target.TagId &&
                    fields.Text.Contains(target.TagName) && fields.Text.Contains(target.SourceSha256) && fields.Text.Contains("PLC-A"),
                    "command opens the exact Tag revision, system and source without choosing the other system");
                CheckFullCommandText(fields, "command ledger exposes the whole source digest before scrolling");
                CaptureWindow(ledger, Path.Combine(output, "command-tag-ledger-dpi" + dpi + ".png"));
                var split = Descendants(ledger).OfType<SplitContainer>().Single(item => item.Panel1.Controls.Contains(table));
                int distance = split.SplitterDistance + 16;
                split.SplitterDistance = distance;
                Descendants(ledger).OfType<Button>().Single(button => button.Visible && button.Text == "查找").PerformClick();
                WaitFor(() => Find(ledger, "engineering-data-status").Text.StartsWith("共 1 条"), "repeat ledger query", true);
                Check(split.SplitterDistance == distance, "command ledger keeps a manually adjusted splitter after searching");
            });
        });
        UseDialog(entry, "command-palette", panel =>
        {
            var query = (TextBox)Find(panel, "command-query");
            query.Text = "跨系统";
            UseDialog(query, "engineering-data-dialog", ledger =>
            {
                var left = (ComboBox)Find(ledger, "tag-left-system");
                WaitFor(() => left.Visible && left.Items.Count == 2, "command opens the comparison tab", true);
                Check(Find(ledger, "tag-compare").Enabled && ((ListView)Find(ledger, "tag-matches")).Items.Count == 0,
                    "direct comparison command selects the page without starting a comparison");
            });
        });
    }

    private static void VerifyTagPairUi(Form panel, ProjectContext project, ChatService chat, string output, uint dpi)
    {
        var tabs = Descendants(panel).OfType<TabControl>().Single(item => item.TabPages.ContainsKey("tag-comparison-page"));
        tabs.SelectedTab = tabs.TabPages["tag-comparison-page"];
        Pump();
        var left = (ComboBox)Find(panel, "tag-left-system");
        var right = (ComboBox)Find(panel, "tag-right-system");
        var start = (Button)Find(panel, "tag-compare");
        var list = (ListView)Find(panel, "tag-matches");
        var details = (TextBox)Find(panel, "tag-match-details");
        var status = Find(panel, "engineering-data-status");
        var keyword = (TextBox)Find(panel, "tag-match-name");
        var state = (ComboBox)Find(panel, "tag-match-filter");
        var back = (Button)Find(panel, "tag-match-previous");
        var forward = (Button)Find(panel, "tag-match-next");
        WaitFor(() => left.Items.Count == 1, "one registered system in the ledger", true);
        Check(!start.Enabled && status.Text.Contains("至少两个系统") && list.Items.Count == 0,
            "one system alone cannot start or simulate a match");
        var service = new TagCenter();
        string longName = "原料温度_" + new string('W', 68) + "_位号末尾";
        var csv = new StringBuilder("Tag,system,type,unit,low,high,Address\n");
        csv.AppendLine(longName + ",PLC-A,REAL,°C,0,80,%ID32");
        csv.AppendLine(longName + ",DCS-B,REAL,K,0,100,CHANNEL2");
        csv.AppendLine("P-OK,PLC-A,BOOL,,,,");
        csv.AppendLine("P-OK,DCS-B,Bool,,,,");
        csv.AppendLine("P-REVIEW,PLC-A,REAL,bar,0,2,");
        csv.AppendLine("P-REVIEW,DCS-B,REAL,,0,2,");
        csv.AppendLine("P-ONLY,DCS-B,INT,,,,");
        for (int i = 0; i < 100; i++) csv.AppendLine("P-" + i.ToString("000") + ",PLC-A,INT,,,,");
        string path = Path.Combine(project.Root, "cross-system-qa.csv");
        File.WriteAllText(path, csv.ToString(), new UTF8Encoding(false));
        var imported = service.Commit(project, service.Preview(project, path, "UI-R1", "", CancellationToken.None), false, CancellationToken.None);
        var expected = service.CompareSystems(project, "PLC-A", "DCS-B", CancellationToken.None);
        var first = expected.Rows.Single(row => row.Name == longName);
        ((Button)Find(panel, "tag-reload-systems")).PerformClick();
        WaitFor(() => left.Items.Count == 2 && right.Items.Count == 2, "reload real ledger system IDs", true);
        left.SelectedItem = right.SelectedItem = "PLC-A";
        Check(!start.Enabled && list.Items.Count == 0, "choosing the same system twice disables the comparison");
        right.SelectedItem = "DCS-B";
        Check(start.Enabled && start.Focus(), "a distinct pair makes the keyboard compare action available");
        Press(start, Keys.Space);
        WaitFor(() => list.Items.Count > 0 || status.Text.Contains("失败"), "actual comparison finishes", true);
        Check(list.Items.Count == 100 && forward.Enabled && !back.Enabled && status.Text.Contains("位号 105") &&
            status.Text.Contains("字段差异 1") && status.Text.Contains("资料不足 1") && status.Text.Contains("仅 A 101") &&
            status.Text.Contains("仅 B 1") && status.Text.Contains("可比字段相同 1"), "whole comparison totals are independent of the current page " + status.Text);
        Check(list.Items[0].SubItems[1].Text == longName && details.Text.Contains(first.Left.TagId) &&
            details.Text.Contains(first.Right.TagId) && details.Text.Contains(imported.Source.Sha256) &&
            details.Text.Contains(expected.LedgerStamp) && details.Text.Contains("RangeHigh") && details.Text.Contains("EngineeringUnit"),
            "selected Tag difference has both revisions, source digest and same snapshot as the service");
        foreach (int width in new[] { 1180, 600 })
        {
            panel.Bounds = new Rectangle(0, 0, width, width == 600 ? 470 : 748);
            Pump();
            CaptureWindow(panel, Path.Combine(output, "tag-comparison-" + width + "-dpi" + dpi + ".png"));
            var selectors = Find(panel, "tag-comparison-systems");
            var filters = Find(panel, "tag-comparison-filters");
            var controls = new[] { selectors, filters, list, details, status };
            var areas = controls.Select(item => item.RectangleToScreen(item.ClientRectangle)).ToArray();
            var window = panel.RectangleToScreen(panel.ClientRectangle);
            Check(controls.All(item => item.Visible && item.Height > 0) && areas.All(window.Contains) &&
                areas.SelectMany((box, i) => areas.Skip(i + 1).Select(other => !box.IntersectsWith(other))).All(clear => clear) &&
                new[] { selectors, filters }.All(bar => {
                    var actions = bar.Controls.Cast<Control>().ToArray();
                    return actions.All(control => bar.ClientRectangle.Contains(control.Bounds)) &&
                        actions.SelectMany((control, index) => actions.Skip(index + 1)
                            .Select(other => !control.Bounds.IntersectsWith(other.Bounds))).All(clear => clear) &&
                        actions.Where(item => item is Button || item is Label).All(item =>
                            TextRenderer.MeasureText(item.Text, item.Font).Width <= item.ClientSize.Width);
                }) && status.Height >= status.GetPreferredSize(new Size(status.Width, 0)).Height,
                "Tag selectors, filters, list, details and summary fit without overlap at " + width +
                " " + string.Join(" ", areas.Select(area => area.ToString())));
            Check(list.Columns[1].Width >= TextRenderer.MeasureText(longName, list.Font).Width &&
                details.ReadOnly && details.WordWrap && details.Text.Contains("_位号末尾") && list.Focus(),
                "full Tag label and always-readable detail survive resizing to " + width);
            Press(list, Keys.Enter);
            Pump();
            details.Select(details.TextLength - 1, 0);
            details.ScrollToCaret();
            Pump();
            Check(details.Focused && details.ClientRectangle.Contains(details.GetPositionFromCharIndex(details.TextLength - 1)) &&
                details.Text.EndsWith(imported.Source.Sha256), "keyboard reaches final Tag source digit at " + width);
            if (width == 600) CaptureWindow(panel, Path.Combine(output, "tag-comparison-source-dpi" + dpi + ".png"));
        }
        var sourcePicker = (ComboBox)Find(panel, "tag-match-source");
        var verifySource = (Button)Find(panel, "tag-verify-source");
        var stop = Find(panel, "engineering-data-cancel");
        var toolbar = sourcePicker.Parent;
        Check(sourcePicker.Enabled && sourcePicker.Items.Count == 3 && !verifySource.Enabled &&
            toolbar.ClientRectangle.Contains(sourcePicker.Bounds) && toolbar.ClientRectangle.Contains(verifySource.Bounds) &&
            !sourcePicker.Bounds.IntersectsWith(verifySource.Bounds) && !sourcePicker.Bounds.IntersectsWith(stop.Bounds) &&
            TextRenderer.MeasureText(verifySource.Text, verifySource.Font).Width <= verifySource.ClientSize.Width &&
            !toolbar.Bounds.IntersectsWith(tabs.Bounds), "Tag source picker fits the narrow header and starts in field view " +
            sourcePicker.Items.Count + " options, enabled " + sourcePicker.Enabled + ", " +
            toolbar.Bounds + " " + sourcePicker.Bounds + " " + verifySource.Bounds);
        sourcePicker.SelectedIndex = 1;
        Check(verifySource.Enabled && details.Text.Contains("A 来源 1") && details.Text.Contains(" · L2") &&
            !details.Text.Contains("文件摘要与台账一致"), "Tag source metadata alone never claims a verified file");
        verifySource.PerformClick();
        WaitFor(() => !stop.Enabled, "finish A source lookup", true);
        Check(details.Text.Contains("文件摘要与台账一致") && details.Text.Contains(imported.Source.Sha256) &&
            details.Text.Contains("PLC-A,REAL,°C,0,80,%ID32") && details.Focused, "Tag source A opens the exact CSV location and digest " +
            status.Text.Replace("\r\n", " ") + ", focused " + details.Focused);
        sourcePicker.SelectedIndex = 2;
        Check(!details.Text.Contains("文件摘要与台账一致") && !details.Text.Contains("%ID32") && details.Text.Contains(" · L3"),
            "Tag source change clears the previous excerpt before any read");
        verifySource.PerformClick();
        WaitFor(() => !stop.Enabled, "finish B source lookup", true);
        Check(details.Text.Contains("B 来源 1") && details.Text.Contains("DCS-B,REAL,K,0,100,CHANNEL2") &&
            !details.Text.Contains("%ID32") && status.Text.Contains("位号 105"), "Tag source B reads from its own row without losing totals");
        CaptureWindow(panel, Path.Combine(output, "tag-comparison-proof-dpi" + dpi + ".png"));
        try
        {
            File.AppendAllText(path, "\r\n", new UTF8Encoding(false));
            verifySource.PerformClick();
            WaitFor(() => !stop.Enabled, "finish changed source lookup", true);
            Check(status.Text.Contains("原始来源已变化") && !details.Text.Contains("文件摘要与台账一致") &&
                !details.Text.Contains("CHANNEL2"), "Tag source recheck removes prior evidence when the file changed");
        }
        finally { File.WriteAllText(path, csv.ToString(), new UTF8Encoding(false)); }
        sourcePicker.SelectedIndex = 0;
        Check(details.Text.Contains(first.Left.TagId) && details.Text.Contains(first.Right.TagId) &&
            !verifySource.Enabled && status.Text.Contains("位号 105"), "Tag source to fields returns to the selected pair");
        forward.PerformClick();
        Check(list.Items.Count == 5 && back.Enabled && !forward.Enabled && status.Text.Contains("101–105"),
            "next page reaches the last five real matches");
        back.PerformClick();
        state.SelectedItem = "资料不足";
        Check(list.Items.Count == 1 && details.Text.Contains("P-REVIEW") && details.Text.Contains("待补 EngineeringUnit"),
            "missing data filter preserves the actual missing field");
        keyword.Text = "not-present";
        Check(list.Items.Count == 0 && details.Text.Contains("没有符合") && !details.Text.Contains(first.Left.TagId) &&
            !sourcePicker.Enabled && !verifySource.Enabled && sourcePicker.Items.Count == 1,
            "empty filtered results clear the previous Tag details");
        keyword.Text = "位号末尾";
        state.SelectedIndex = 0;
        Check(list.Items.Count == 1 && details.Text.Contains(first.Left.TagId), "suffix search returns the complete matching name");
        right.SelectedItem = "PLC-A";
        Check(!start.Enabled && list.Items.Count == 0 && !details.Text.Contains(first.Left.TagId) &&
            expected.LedgerStamp == service.CompareSystems(project, "PLC-A", "DCS-B", CancellationToken.None).LedgerStamp,
            "changing systems drops the stale comparison and leaves the ledger untouched");
        right.SelectedItem = "DCS-B";
        start.PerformClick();
        var draft = (Button)Find(panel, "tag-match-draft");
        WaitFor(() => draft.Visible && draft.Enabled && details.Text.Contains(first.Left.TagId), "selected Tag can be handed to AI", true);
        string existingSession = chat.Current.Id;
        Check(chat.AttachPath(path), "queue a project attachment before switching tasks");
        draft.PerformClick();
        Check(status.Text.Contains("待发附件") && chat.Current.Id == existingSession && panel.Visible &&
            chat.PendingFiles.Single() == path, "Tag handoff does not discard another task's pending attachment");
        chat.ClearPendingFiles();
        draft.PerformClick();
    }

    private static void VerifyPlcTabs(MainForm form, TiaEngineerView view, string output, uint dpi)
    {
        var previous = form.Bounds;
        var tabs = (TabControl)Find(view, "tia-work-tabs");
        var input = Find(view, "tia-requirement");
        try
        {
            foreach (var size in new[] { new Size(1366, 768), new Size(1600, 900), new Size(1920, 1008) })
            {
                form.Bounds = new Rectangle(Point.Empty, size);
                Press(Find(view, "tia-focus-requirement"), Keys.Enter);
                Pump();
                var boxes = Enumerable.Range(0, tabs.TabCount).Select(tabs.GetTabRect).ToArray();
                Check(tabs.TabCount == 7 && boxes.Select((rect, i) =>
                    tabs.ClientRectangle.Contains(rect) && rect.Width >= TextRenderer.MeasureText(tabs.TabPages[i].Text,
                        tabs.Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width &&
                    rect.Height >= tabs.Font.Height && boxes.Where((other, j) => i != j).All(other => !other.IntersectsWith(rect))).All(ok => ok),
                    "all seven PLC tab titles fit in the work area without overlapping at " + size);
                var buttons = new[] { "tia-send-requirement", "tia-cancel-task", "tia-composer-more" }.Select(name => Find(view, name)).ToArray();
                Check(input.Visible && buttons.All(item => item.Visible && item.Parent.ClientRectangle.Contains(item.Bounds) &&
                    item.Width >= TextRenderer.MeasureText(item.Text, item.Font).Width && item.Height >= item.Font.Height &&
                    !item.RectangleToScreen(item.ClientRectangle).IntersectsWith(input.RectangleToScreen(input.ClientRectangle))),
                    "PLC send, stop and additional actions fit their rows and stay outside the input at " + size);
                if (size.Width == 1920) CaptureWindow(form, Path.Combine(output, "plc-legacy-tabs-dpi" + dpi + ".png"));
                const uint TcmSetCurFocus = 0x1300 + 48;
                SendMessage(tabs.Handle, TcmSetCurFocus, (IntPtr)5, IntPtr.Zero);
                Pump();
                Check(tabs.SelectedIndex == 5 && tabs.TabPages[5].Visible && !tabs.TabPages[0].Visible &&
                    boxes.SequenceEqual(Enumerable.Range(0, tabs.TabCount).Select(tabs.GetTabRect)),
                    "native focus selects engineering comparison without moving PLC tabs at " + size);
                tabs.Focus();
                Press(tabs, Keys.Right);
                Pump();
                Check(tabs.SelectedIndex == 6 && tabs.TabPages[6].Visible && !tabs.TabPages[5].Visible,
                    "right arrow opens the visible validation page at " + size);
                Press(tabs, Keys.Left);
                Pump();
                Check(tabs.SelectedIndex == 5 && tabs.TabPages[5].Visible && !tabs.TabPages[6].Visible,
                    "left arrow returns to the comparison page at " + size);
                tabs.SelectedIndex = 0;
            }
        }
        catch
        {
            CaptureWindow(form, Path.Combine(output, "plc-legacy-tabs-failure-dpi" + dpi + ".png"));
            throw;
        }
        finally
        {
            form.Bounds = previous;
            Press(Find(view, "tia-focus-requirement"), Keys.Enter);
            Pump();
        }
    }

    private static void VerifyLegacyTiaUi(TiaEngineerView view, string output, uint dpi)
    {
        var requirement = (RichTextBox)Find(view, "tia-requirement");
        string before = requirement.Text;
        var more = Find(view, "tia-more-project-actions");
        var entry = Find(view, "tia-legacy-records");
        bool expand = !entry.Visible;
        if (expand) { Press(more, Keys.Enter); Pump(); }
        Check(entry.Visible && entry.Enabled && entry.Parent.ClientRectangle.Contains(entry.Bounds) &&
            entry.Width >= TextRenderer.MeasureText(entry.Text, entry.Font).Width, "legacy TIA route fits the project toolbar");
        UseDialog(entry, "tia-legacy-dialog", panel =>
        {
            var list = (ListBox)Find(panel, "tia-legacy-list");
            var details = (RichTextBox)Find(panel, "tia-legacy-detail");
            var note = (Label)Find(panel, "tia-legacy-hint");
            var open = Find(panel, "tia-legacy-open");
            var refresh = Find(panel, "tia-legacy-refresh");
            WaitFor(() => list.Enabled && list.Items.Count == 2, "legacy TIA scan in A", true);
            list.SelectedIndex = Enumerable.Range(0, list.Items.Count).Single(i => list.Items[i].ToString().Contains("编程历史"));
            panel.Bounds = new Rectangle(12, 12, 700, 590);
            Pump();
            Check(open.Enabled && open.Text.Contains("确认归属") && details.ReadOnly && details.WordWrap && !details.DetectUrls &&
                details.Text.Contains(aFile) && details.Text.Contains(a.Id) && !details.Text.Contains(bFile) &&
                !details.Text.Contains("历史 A") && !details.Text.Contains("全局的需求") && note.Text.Contains("未绑定工程"),
                "legacy TIA preview shows source and current project only, with a route to global records");
            var buttons = open.Parent.Controls.OfType<DarkButton>().ToArray();
            Check(note.Height >= note.GetPreferredSize(new Size(note.Width, 0)).Height &&
                !note.Bounds.IntersectsWith(list.Parent.Bounds) && !list.Parent.Bounds.IntersectsWith(open.Parent.Bounds) &&
                list.Bottom <= details.Top && details.Height >= details.Font.Height * 4 &&
                buttons.All(button => button.Visible && button.Parent.ClientRectangle.Contains(button.Bounds) &&
                    button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width &&
                    buttons.All(other => other == button || !other.Bounds.IntersectsWith(button.Bounds))) &&
                list.Items.Cast<string>().All(item => TextRenderer.MeasureText(item, list.Font).Width <= list.ClientSize.Width),
                "legacy TIA hint, title, list, source and action labels fit without overlap at " + dpi + " DPI");
            string digest = details.Text.Substring(details.Text.LastIndexOf("SHA-256", StringComparison.Ordinal) + 7).Trim();
            Check(digest.Length == 64 && digest.All(Uri.IsHexDigit), "full unabridged SHA-256 is available in the wrapped evidence");
            CaptureWindow(panel, Path.Combine(output, "plc-legacy-preview-dpi" + dpi + ".png"));
            int last = details.TextLength - 1;
            details.Select(last, 1);
            details.ScrollToCaret();
            Pump();
            Check(details.ClientRectangle.Contains(details.GetPositionFromCharIndex(last)),
                "scrolling within the legacy evidence reveals the last hash digit");
            Press(open, Keys.Enter);
            WaitFor(() => refresh.Enabled && details.Text.Contains("历史 A"), "confirm legacy task attribution", true);
            Check(details.Text.Contains("已确认归属") && details.Text.Contains("旧版只读草稿") && details.Text.Contains(digest) &&
                open.Text == "只读查看" && list.SelectedItem.ToString().Contains("已确认"),
                "confirmed TIA history displays its own draft, original evidence and confirmation status");
            CaptureWindow(panel, Path.Combine(output, "plc-legacy-review-dpi" + dpi + ".png"));
            Press(refresh, Keys.Enter);
            WaitFor(() => list.Enabled && list.Items.Count == 2 && open.Enabled, "reload legacy TIA history", true);
            Check(list.Items.Cast<string>().All(title => title.Contains("已确认")) && !details.Text.Contains("旧版只读草稿"),
                "refresh retains ownership without leaving old content visible");
        });
        if (expand) { Press(more, Keys.Enter); Pump(); }
        Check(requirement.Text == before && Field(view, "savedJob") == null && Field(view, "programmingTarget") == null,
            "read-only legacy TIA review does not replace current input, approve a job or restore a target");
    }

    private static void VerifyPlcAssetText(MainForm form, TiaEngineerView view, string output, uint dpi)
    {
        var previous = form.Bounds;
        string source = Path.Combine(a.Root, "导出测试_机架与端点.aml");
        const string module = "Unpositioned module 末位";
        const string port = "CommunicationPort_末位";
        const string role = "<SupportedRoleClass RefRoleClassPath='AutomationProjectConfigurationRoleClassLib/";
        File.WriteAllText(source, "<CAEXFile><InstanceHierarchy><InternalElement Name='测试机架'>" + role + "Device'/>" +
            "<InternalElement Name='" + module + "'>" + role + "DeviceItem'/>" +
            "<InternalElement ID='a' Name='" + port + "'>" + role + "CommunicationPort'/><ExternalInterface Name='P'/></InternalElement>" +
            "</InternalElement></InternalElement><InternalElement ID='b' Name='Port B'>" + role +
            "CommunicationPort'/><ExternalInterface Name='P'/></InternalElement>" +
            "<InternalLink RefPartnerSideA='a:P' RefPartnerSideB='b:P'/></InstanceHierarchy></CAEXFile>");
        var hardware = (ListView)Field(view, "hardwareInventory");
        var network = (ListView)Field(view, "networkLinks");
        var tabs = (TabControl)Field(view, "tabs");
        try
        {
            view.LoadExports(new[] { source });
            WaitFor(() => network.Items.Count == 1 && Field(view, "operation") == null, "offline rack and endpoint sample", true);
            foreach (var size in new[] { new Size(1920, 1008), new Size(1366, 768) })
            {
                form.Bounds = new Rectangle(Point.Empty, size);
                tabs.SelectedIndex = 2;
                Pump();
                var viewport = (Panel)Find(tabs.SelectedTab, "tia-asset-viewport");
                viewport.AutoScrollPosition = Point.Empty;
                var slot = Descendants((Control)Field(view, "rack")).OfType<Button>().Single();
                Check(slot.Text.EndsWith(module) && !slot.AutoEllipsis && slot.Width >= TextRenderer.MeasureText(module, slot.Font).Width &&
                    slot.Height >= 2 * slot.Font.Height, "rack slot fits the complete imported module name at " + size);
                slot.PerformClick();
                Pump();
                Check(hardware.SelectedItems.Count == 1 && hardware.SelectedItems[0].Text == module &&
                    ((RichTextBox)Field(view, "hardware")).Text.Contains(Path.GetFileName(source)),
                    "rack selection keeps the full name and source details at " + size);
                CheckAssetColumns(hardware, size);
                CaptureWindow(form, Path.Combine(output, "plc-rack-" + size.Width + "-dpi" + dpi + ".png"));
                ReadAssetDetail(viewport, (RichTextBox)Field(view, "hardware"), Path.GetFileName(source), size);
                CaptureWindow(form, Path.Combine(output, "plc-rack-details-" + size.Width + "-dpi" + dpi + ".png"));
                tabs.SelectedIndex = 3;
                Pump();
                viewport = (Panel)Find(tabs.SelectedTab, "tia-asset-viewport");
                viewport.AutoScrollPosition = Point.Empty;
                CheckAssetColumns(network, size);
                var canvas = Find(view, "tia-topology-canvas");
                var nodes = Descendants(canvas).OfType<DarkButton>().ToArray();
                Check(nodes.Length == 2 && nodes.All(node => node.Width >= TextRenderer.MeasureText(node.Text, node.Font).Width) &&
                    !nodes[0].Bounds.IntersectsWith(nodes[1].Bounds), "topology nodes fit endpoint names without overlap at " + size);
                var first = nodes.Single(node => node.Text == port);
                var bounds = first.RectangleToScreen(first.ClientRectangle);
                Check(canvas.RectangleToScreen(canvas.ClientRectangle).Contains(bounds) &&
                    viewport.RectangleToScreen(viewport.ClientRectangle).Contains(bounds),
                    "the long endpoint is fully visible inside the actual canvas and viewport at " + size);
                network.Items[0].Selected = true;
                Pump();
                Check(network.Items[0].SubItems[1].Text.EndsWith(port) &&
                    ((RichTextBox)Field(view, "topology")).Text.Contains(module + " / " + port),
                    "selecting a connection shows the complete endpoint path at " + size);
                var endpoints = new[] { (DarkButton)Field(view, "networkFrom"), (DarkButton)Field(view, "networkTo") };
                var positions = endpoints.Select(item => item.RectangleToScreen(item.ClientRectangle)).ToArray();
                var visible = viewport.RectangleToScreen(viewport.ClientRectangle);
                var page = tabs.SelectedTab.RectangleToScreen(tabs.SelectedTab.ClientRectangle);
                Check(endpoints[0].Enabled && !endpoints[1].Enabled && endpoints.All(item => item.Visible &&
                    item.Width >= TextRenderer.MeasureText(item.Text, item.Font).Width && item.Height >= item.Font.Height) &&
                    positions.All(rect => page.Contains(rect) && !visible.IntersectsWith(rect)) &&
                    !positions[0].IntersectsWith(positions[1]) && visible.Contains(first.RectangleToScreen(first.ClientRectangle)),
                    "endpoint actions fit outside the scroll area without obscuring the long node at " + size);
                CaptureWindow(form, Path.Combine(output, "plc-topology-" + size.Width + "-dpi" + dpi + ".png"));
                ReadAssetDetail(viewport, (RichTextBox)Field(view, "topology"), port, size);
                Check(positions.SequenceEqual(endpoints.Select(item => item.RectangleToScreen(item.ClientRectangle))),
                    "endpoint actions stay in place when scrolling to the path ending at " + size);
                CaptureWindow(form, Path.Combine(output, "plc-topology-details-" + size.Width + "-dpi" + dpi + ".png"));
            }
        }
        catch
        {
            CaptureWindow(form, Path.Combine(output, "plc-assets-failure-dpi" + dpi + ".png"));
            throw;
        }
        finally { form.Bounds = previous; Pump(); }
    }

    private static void ReadAssetDetail(Panel viewport, RichTextBox box, string expected, Size size)
    {
        int index = box.Text.IndexOf(expected, StringComparison.Ordinal);
        if (index < 0) throw new InvalidOperationException("Missing asset detail: " + expected);
        int last = index + expected.Length - 1;
        box.Select(last, 1);
        box.ScrollToCaret();
        Pump();
        var point = viewport.PointToClient(box.PointToScreen(box.GetPositionFromCharIndex(last)));
        viewport.AutoScrollPosition = new Point(0, Math.Max(0, point.Y - viewport.AutoScrollPosition.Y - viewport.ClientSize.Height / 2));
        Pump();
        var cell = box.RectangleToScreen(new Rectangle(box.GetPositionFromCharIndex(last), new Size(1, box.Font.Height)));
        Check(box.WordWrap && box.RectangleToScreen(box.ClientRectangle).Contains(cell) &&
            viewport.RectangleToScreen(viewport.ClientRectangle).Contains(cell),
            box.AccessibleName + " scrolls to the last character inside the visible detail area at " + size);
    }

    private static void CheckAssetColumns(ListView list, Size size)
    {
        Check(list.Visible && list.ClientSize.Height >= list.Font.Height * 2 &&
            list.Columns.Cast<ColumnHeader>().All(column =>
                list.Items.Cast<ListViewItem>().Select(item => item.SubItems[column.Index].Text)
                .Concat(new[] { column.Text }).All(text => column.Width >= 8 +
                    TextRenderer.MeasureText(text, list.Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width)),
            list.AccessibleName + " shows complete column headings and values at " + size);
    }

    private static void VerifyBoundPlcWorkspace(MainForm form, TiaEngineerView view, string output, uint dpi)
    {
        var previous = form.Bounds;
        try
        {
            form.Bounds = new Rectangle(0, 0, 1366, 768);
            Pump();
            var inputs = new[] { "Line A", "Line B" }.Select(folder =>
                Path.Combine(Directory.CreateDirectory(Path.Combine(a.Root, folder)).FullName, "Sample.scl")).ToArray();
            string preface = "FUNCTION_BLOCK Header\r\nBEGIN\r\nEND_FUNCTION_BLOCK\r\n";
            string block = "   FUNCTION_BLOCK FB_Review\r\nVAR_OUTPUT\r\n Result : Real;\r\nEND_VAR\r\nBEGIN\r\n" +
                string.Concat(Enumerable.Repeat("// offline fixture line\r\n", 720)) +
                "// LINE_ID\r\n #Result := #Missing;\r\nEND_FUNCTION_BLOCK\r\n";
            File.WriteAllText(inputs[0], (preface + block.Replace("LINE_ID", "source Alpha")).Replace("\r\n", "\n"));
            File.WriteAllText(inputs[1], preface + block.Replace("LINE_ID", "source Bravo"));
            var list = (ListView)Field(view, "diagnosticList");
            view.LoadExports(inputs);
            WaitFor(() => list.Items.Count == 2 && Field(view, "operation") == null, "two exported blocks produce independent diagnostic rows", true);
            UseDialog(Find(view, "tia-bind-project"), "tia-bind-target-dialog", dialog =>
            {
                ((ComboBox)Find(dialog, "tia-bind-scope")).SelectedItem = "程序分析";
                Descendants(dialog).OfType<CheckBox>().Single(box => box.Text == "标记为测试资料").Checked = true;
                var confirm = Descendants(dialog).OfType<Button>().Single(button => button.Text == "确认绑定");
                Check(confirm.Enabled, "offline analysis target is available for the loaded files");
                confirm.PerformClick();
            }, true);
            var target = (TiaProgrammingTarget)Field(view, "programmingTarget");
            Check(target != null && target.Source.Files.SequenceEqual(inputs) && !target.Source.Native &&
                target.Scope == "Analyze", "bound analysis uses both actual fixture paths");

            var query = (DarkInput)Field(view, "treeQuery");
            var tree = (TreeView)Field(view, "tree");
            var tabs = (TabControl)Field(view, "tabs");
            var prompt = (RichTextBox)Find(view, "tia-requirement");
            var draft = (RichTextBox)Field(view, "editor");
            var source = (RichTextBox)Field(view, "analysis");
            query.Text = "Header";
            tree.SelectedNode = tree.Nodes[0].Nodes[0];
            Press(Descendants(view).OfType<DarkButton>().Single(button => button.Text == "创建 SCL 草稿"), Keys.Enter);
            string savedDraft = draft.Text;
            Check(savedDraft.Contains("FUNCTION_BLOCK Header"), "independent local draft opened from the engineering tree");
            Press(Find(view, "tia-focus-requirement"), Keys.Enter);
            Check(prompt.Focused, "composer can be opened from the bound workspace");
            prompt.SelectedText = "pending offline review";
            tabs.SelectedIndex = 1;
            Press(Descendants(view).OfType<DarkButton>().Single(button => button.Text == "诊断"), Keys.Enter);
            Pump();

            // The review must continue to locate the imported bytes even if this export is replaced on disk.
            File.WriteAllText(inputs[1], "// later disk version");
            foreach (var path in inputs)
            {
                var row = list.Items.Cast<ListViewItem>().Single(item => item.ToolTipText.StartsWith(path + Environment.NewLine));
                list.Focus();
                row.Selected = row.Focused = true;
                row.EnsureVisible();
                Pump();
                Check(list.Visible && row.Bounds.Top >= 0 && row.Bounds.Bottom <= list.ClientSize.Height,
                    "a complete selected diagnostic row fits at " + dpi + " DPI");
                Press(Find(view, "tia-locate-diagnostic"), Keys.Enter);
                Pump();
                string marker = path == inputs[0] ? "source Alpha" : "source Bravo";
                Check(source.Focused && source.ReadOnly && source.SelectedText == "#Missing" && source.Text.Contains(path) &&
                    source.Text.Contains(marker) && ((PlcObject)tree.SelectedNode.Tag).Content.Contains(marker),
                    "diagnostic locates exact token, block and file in imported " + marker);
                var caret = source.GetPositionFromCharIndex(source.SelectionStart);
                Console.WriteLine("Bound PLC " + dpi + " DPI / " + marker + ": tree " + tree.ClientSize +
                    ", source " + source.ClientSize + ", line height " + source.Font.Height + ", caret " + caret + ", diagnostics " + list.ClientSize);
                CaptureWindow(form, Path.Combine(output, "recovery-r16-plc-located-dpi" + dpi + ".png"));
                Check(tree.Visible && tree.Height >= tree.ItemHeight * 3 && source.ClientSize.Height >= source.Font.Height * 3 &&
                    source.ClientRectangle.Contains(caret), "bound tree, source lines and selected location are visible together");
                Check(Find(view, "tia-state-1").Text.Contains(row.SubItems[1].Text), "the source path and line stay visible above the excerpt");
            }
            Check(draft.Text == savedDraft && prompt.Text == "pending offline review" &&
                File.ReadAllText(inputs[1]) == "// later disk version", "locating a snapshot preserves the SCL draft, unsent request and newer disk content");
            var more = Find(view, "tia-more-project-actions");
            if (more.Visible)
            {
                Press(more, Keys.Enter);
                Check(Find(view, "tia-reset-layout").Visible, "secondary workbench actions expand with Enter");
                Press(more, Keys.Enter);
            }
            var toggle = Find(view, "tia-toggle-references");
            if (toggle.Visible)
            {
                Press(toggle, Keys.Enter);
                Check(((ListView)Field(view, "referenceGraph")).Focused && !source.Visible, "compact analysis opens the reference list");
                Press(toggle, Keys.Enter);
                Check(source.Focused && source.SelectedText == "#Missing", "returning to the source preserves its location");
            }
            query.Text = "Header";
            tree.SelectedNode = tree.Nodes[0].Nodes[0];
            Check(Find(view, "tia-state-1").Text.Contains("Header") && source.Text.Contains("FUNCTION_BLOCK Header"),
                "selecting another block replaces the previous diagnostic position and body together");
            Press(Find(view, "tia-focus-requirement"), Keys.Enter);
            Check(prompt.Focused && prompt.Text == "pending offline review", "returning to input restores the unsent request");
            var closeComposer = Find(view, "tia-close-composer");
            if (closeComposer.Visible)
            {
                Press(closeComposer, Keys.Enter);
                Check(draft.Focused && draft.ClientSize.Height >= draft.Font.Height * 3 && !prompt.Visible &&
                    prompt.Text == "pending offline review", "closing compact input restores the editor and preserves unsent text");
            }
            var editorTools = Find(view, "tia-editor-tools");
            if (editorTools.Visible)
            {
                Press(editorTools, Keys.Enter);
                var highlight = Descendants(view).OfType<DarkButton>().Single(button => button.Text == "高亮");
                Check(highlight.Visible && !draft.Visible, "compact editor offers the original commands");
                Press(highlight, Keys.Enter);
                Check(draft.Focused && draft.Text == savedDraft, "using an editor command returns to the same code");
            }
            view.LoadExports(new[] { aFile });
            WaitFor(() => list.Items.Count == 0 && Field(view, "operation") == null, "replacing the export clears old diagnostic locations", true);
            Check(Field(view, "programmingTarget") == null && !source.Text.Contains("source Bravo"), "replaced files discard the old binding and source");
        }
        finally { form.Bounds = previous; }
    }

    private static void VerifyLaunchAndSearchUi(MainForm form, ReferenceWorkspace workspace, WorkspaceStore scopes, string output, uint dpi)
    {
        var initial = form.Bounds;
        var markerDirectory = Directory.CreateDirectory(Path.Combine(root, "Launch markers")).FullName;
        var fixture = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "recovery-launch-fixture.exe");
        var programs = new[] { "TIA Portal", "WinCC", "DeltaV", "Kepware OPC UA" };
        var ids = new[] { "tia", "wincc", "deltav", "kepware" };
        var entries = new Dictionary<string, string>();
        for (int i = 0; i < ids.Length; i++)
        {
            string target = Path.Combine(markerDirectory, ids[i] + ".exe");
            File.Copy(fixture, target);
            entries[programs[i]] = target;
        }
        Json.Save(AppPaths.File("engineering-launchers.json"), entries);
        try
        {
            form.Bounds = new Rectangle(0, 0, 1366, 768);
            form.SwitchView("desktop");
            Pump();
            var page = Find(workspace, "page-desktop");
            foreach (var id in ids)
            {
                var launcher = Find(page, "engineering-launch-" + id);
                Check(launcher.Visible && launcher.Parent.ClientRectangle.Contains(launcher.Bounds), "configured launcher is directly reachable: " + id);
                Press(launcher, Keys.Enter);
                var marker = Path.Combine(markerDirectory, id + ".started");
                WaitFor(() => File.Exists(marker), "configured executable starts: " + id, true);
                Check(workspace.CurrentPage == "desktop", "launcher does not change the desktop route: " + id);
            }
            CaptureWindow(form, Path.Combine(output, "recovery-r1-desktop-launchers-dpi" + dpi + ".png"));

            var searchField = (DarkInput)Find(workspace, "engineering-global-search");
            var searchButton = Find(workspace, "engineering-global-search-open");
            Check(searchField.Visible != searchButton.Visible, "one visible global search entry at 1366 x 768");
            form.Activate();
            SendKeys.SendWait("^+f");
            Pump();
            if (searchField.Visible)
            {
                Check(searchField.Inner.Focused, "global search shortcut focuses the header field");
                searchField.Text = "A_Review";
                Press(searchField.Inner, Keys.Enter);
            }
            else Check(workspace.CurrentPage == "search", "global search shortcut opens the compact search page");
            var search = Descendants(Find(workspace, "page-search")).OfType<SearchView>().Single();
            var query = (DarkInput)Field(search, "_query");
            Check(query.Inner.Focused, "result page keyboard focus reaches the search input");
            if (!searchField.Visible)
            {
                query.Text = "A_Review";
                Press(query.Inner, Keys.Enter);
            }
            var matches = (List<FileEntry>)Field(search, "_current");
            Check(matches.Count == 1 && matches[0].Path == aFile && search.FolderScope == scopes.Context.Root,
                "global search finds the real file in the current project");
            var filters = Find(search, "search-filters-toggle");
            var type = (DarkSelect)Field(search, "_ext");
            Check(!type.Visible, "search starts with query and results before optional filters");
            Press(filters, Keys.Enter);
            Check(type.Visible, "keyboard opens search filters");
            Press(filters, Keys.Enter);
            var preview = (PreviewPanel)Find(workspace, "search-preview");
            var previewButton = Find(workspace, "search-preview-toggle");
            Check(!preview.Visible && !previewButton.Enabled, "results take the preview space before selection");
            var list = (DarkList)Field(search, "_list");
            list.SelectIndex(0);
            if (!preview.Visible) Press(previewButton, Keys.Enter);
            Check(preview.Visible && preview.IsOpen && (string)Field(preview, "_path") == aFile, "file preview opens the selected project source");
            Press(previewButton, Keys.Enter);
            Check(!preview.Visible && !preview.IsOpen && list.Visible, "keyboard returns the preview space to the results");
            var folders = Find(workspace, "search-folders");
            var directory = Find(workspace, "search-folders-toggle");
            bool initialFolders = folders.Visible;
            Press(directory, Keys.Enter);
            Check(folders.Visible != initialFolders && matches[0].Path == aFile, "directory disclosure keeps the search result");
            Press(directory, Keys.Enter);
            CaptureWindow(form, Path.Combine(output, "recovery-r1-global-search-dpi" + dpi + ".png"));
        }
        finally
        {
            form.Bounds = initial;
        }
    }

    private static void CheckPortfolio(Control page, WorkspaceStore catalog)
    {
        var list = (DarkList)Find(page, "portfolio-list");
        var query = (DarkInput)Find(page, "portfolio-search");
        var kind = (DarkSelect)Find(page, "portfolio-kind");
        var state = (DarkSelect)Find(page, "portfolio-state");
        var pin = Find(page, "portfolio-pin");
        var archive = Find(page, "portfolio-archive");
        var view = Find(page, "portfolio-view");
        string current = catalog.Current.Id;
        var target = catalog.Items.First(x => x.Id != current && !x.Archived);
        bool pinned = target.Pinned;
        query.Text = "missing-" + Guid.NewGuid();
        Check(list.RowCount == 0 && !pin.Enabled && !archive.Enabled && !Find(page, "portfolio-stages").Visible &&
            list.AccessibleDescription.Contains("没有匹配"), "empty search clears selection, chart and project actions");
        Press(Find(page, "portfolio-reset"), Keys.Enter);
        kind.SelectedIndex = kind.Inner.Items.IndexOf(target.Kind);
        query.Text = " " + target.Name.ToUpperInvariant() + " ";
        Check(list.RowCount == 1 && list.SelectedRow.Tag == target && catalog.Current.Id == current,
            "trimmed search and type select the matching ID without switching project");
        Press(pin, Keys.Enter);
        Check(list.SelectedRow.Tag == target && target.Pinned != pinned && pin.Text == (target.Pinned ? "取消置顶" : "置顶"),
            "pin action keeps selection and reflects the new state");
        Press(archive, Keys.Enter);
        Check(list.RowCount == 0 && target.Archived && catalog.Current.Id == current, "archive removes only the matching active row");
        state.SelectedIndex = 2;
        Press(view, Keys.Enter);
        Check(list.ShowHeader && list.SelectedRow.Tag == target && list.SelectedRow.Cells[1].Contains("已归档") &&
            !pin.Enabled && archive.Text == "恢复", "archived table shows status and restore action");
        Press(archive, Keys.Enter);
        Press(view, Keys.Enter);
        Press(Find(page, "portfolio-reset"), Keys.Enter);
        list.SelectIndex(list.Rows.FindIndex(row => row.Tag == target));
        if (pinned) Press(pin, Keys.Enter);
        Check(!target.Archived && target.Pinned == pinned && list.SelectedRow.Tag == target && catalog.Current.Id == current,
            "restored card is selectable and can be pinned again");
        list.SelectIndex(list.Rows.FindIndex(row => ((EngineerWorkspace)row.Tag).Id == current));
    }

    private static void VerifyPrimaryRoutes(MainForm form, ReferenceWorkspace workspace, string output, uint dpi)
    {
        foreach (var size in new[] { new Size(1366, 768), new Size(1600, 900), new Size(1920, 1080),
            new Size(2560, 1440), new Size(3840, 2160) })
        {
            if (Screen.PrimaryScreen.Bounds.Width < size.Width || Screen.PrimaryScreen.Bounds.Height < size.Height)
            { Console.WriteLine("BLOCKED capture " + size + " display " + Screen.PrimaryScreen.Bounds.Size); continue; }
            form.Bounds = new Rectangle(Point.Empty, size);
            Pump();
            var header = Find(workspace, "engineering-header");
            var rail = (Panel)Find(workspace, "engineering-navigation");
            Check(!rail.HorizontalScroll.Visible, "primary navigation has no horizontal overflow at " + size);
            if (!store.Settings.EngineeringNavExpanded.HasValue)
                Check((rail.Width >= 140 * dpi / 96) == (workspace.ClientSize.Width >= 1170 * dpi / 96),
                    "primary navigation adapts labels to logical width at " + size);
            var destinations = ReferenceWorkspace.ReferencePages.Select(id => (DarkButton)Find(rail, "nav-" + id)).ToArray();
            if (rail.ClientSize.Height * 96L >= 400L * dpi) CheckNavigationBounds(rail, size);
            if (rail.Width < 140 * dpi / 96)
                Check(destinations.All(button => TextRenderer.MeasureText((string)Field(button, "ShortNavigationText"), button.Font,
                    Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + 34 * dpi / 96 <= button.Width),
                    "two-character navigation labels fit beside their icons at " + size);
            var firstNav = Find(rail, "nav-home");
            firstNav.Focus();
            Press(firstNav, Keys.Down);
            Check(Find(rail, "nav-desktop").Focused, "arrow key moves to the next named destination at " + size);
            Check(header.Height >= (54 * dpi / 96), "header height follows measured DPI at " + size);
            Check(Find(header, "engineering-global-search").Visible != Find(header, "engineering-global-search-open").Visible,
                "global search remains visible as a field or button at " + size);
            var brand = Find(header, "engineering-brand");
            Check(!brand.Visible || brand.Width >= brand.Padding.Horizontal + TextRenderer.MeasureText(brand.Text, brand.Font).Width + 8 * dpi / 96,
                "header leaves room for the complete product name at " + size);
            CheckHeaderLayout(header, size);
            foreach (var route in ReferenceWorkspace.ReferencePages)
            {
                var nav = Find(workspace, "nav-" + route);
                nav.Focus();
                Press(nav, Keys.Enter);
                Pump();
                var page = Find(workspace, "page-" + route);
                Check(workspace.CurrentPage == route && page.Visible && page.Width > 0 && page.Height > 0, "keyboard route " + route + " at " + size);
                if (new[] { "home", "dcs", "validation" }.Contains(route))
                {
                    var title = Find(page, "engineering-page-title");
                    Check(title.Height >= title.Font.Height, "page title room at " + route + " " + size);
                }
                if (route == "home")
                {
                    var totals = Find(page, "dashboard-totals");
                    var task = Find(page, "dashboard-task-card");
                    var scroll = Find(page, "dashboard-content");
                    Check(totals.Bottom <= task.Top && scroll.RectangleToScreen(scroll.ClientRectangle)
                        .Contains(task.PointToScreen(new Point(8, 8))), "dashboard work queue starts in the first viewport at " + size);
                }
                if (route == "desktop" && !store.Settings.ReferenceDesktopDetails.HasValue)
                {
                    var grid = (TableLayoutPanel)Field(form, "_referenceDesktopGrid");
                    var side = (Panel)Field(form, "_referenceRight");
                    Check(side.Visible == (grid.ClientSize.Width * 96L >= 1040L * dpi),
                        "default desktop details respect actual window DPI " + dpi + " at " + size);
                }
                if (route == "projects")
                {
                    var stages = Find(page, "portfolio-stages");
                    var catalog = (Panel)stages.Parent;
                    var details = Find(page, "portfolio-details");
                    var kind = (DarkSelect)Find(page, "portfolio-kind");
                    var query = (DarkInput)Find(page, "portfolio-search");
                    var referenceButton = Find(page, "project-work-report-open");
                    Check(kind.Height == referenceButton.Height && query.Height == referenceButton.Height &&
                        kind.Width >= TextRenderer.MeasureText(kind.SelectedText, referenceButton.Font).Width + 30 * dpi / 96,
                        "project filter and query align with actions and leave room for the type name at " + size);
                    Check(details.Visible == (details.Parent.ClientSize.Width * 96L >= 1010L * dpi),
                        "portfolio defaults to the catalog on narrow windows at " + size);
                    Check(stages.Height >= stages.Font.Height * 8 && catalog.AutoScroll,
                        "project phases have real row height with scrolling at " + size);
                }
                if (route == "ai")
                {
                    var history = Find(page, "ai-history-pane");
                    Check(history.Visible == (history.Parent.ClientSize.Width * 96L >= 1040L * dpi),
                        "AI keeps the composer ahead of history on narrow windows at " + size);
                }
                string name = Path.Combine(output, size.Width + "x" + size.Height + "-dpi" + dpi + "-" + route + ".png");
                CaptureWindow(form, name);
                if (route == "incidents")
                {
                    var bar = Find(page, "incident-toolbar");
                    Check(bar.Controls.Cast<Control>().All(child => bar.ClientRectangle.Contains(child.Bounds)),
                        "all incident toolbar actions remain reachable at " + size);
                    if (size.Width == 1366)
                        UseDialog(Find(page, "incident-create"), "incident-editor", dialog =>
                        {
                            CheckMediaCommands(dialog);
                            CaptureWindow(dialog, Path.Combine(output, "editor-dpi" + dpi + "-incidents.png"));
                            dialog.Size = dialog.MinimumSize;
                            Pump();
                            Press(Find(dialog, "incident-media-tab"), Keys.Enter);
                            Pump();
                            CheckMediaCommands(dialog);
                            CaptureWindow(dialog, Path.Combine(output, "empty-dpi" + dpi + "-incidents.png"));
                        });
                }
            }
        }
        workspace.Navigate("projects");
        var portfolio = Find(workspace, "page-projects");
        CheckPortfolio(portfolio, (WorkspaceStore)Field(form, "_workspaces"));
        var catalogPanel = Find(portfolio, "portfolio-stages").Parent;
        var detailPanel = Find(portfolio, "portfolio-details");
        bool initiallyOpen = detailPanel.Visible;
        int originalWidth = catalogPanel.Width;
        Press(Find(portfolio, "portfolio-details-toggle"), Keys.Enter);
        Check(detailPanel.Visible != initiallyOpen && (detailPanel.Visible ? catalogPanel.Width < originalWidth : catalogPanel.Width > originalWidth),
            "project detail toggle reallocates catalog space");
        var toggle = Find(workspace, "engineering-navigation-toggle");
        var navPanel = Find(workspace, "engineering-navigation");
        bool wasWide = navPanel.Width >= 140 * dpi / 96;
        Press(toggle, Keys.Enter);
        var reopened = new Store();
        reopened.Init();
        Check(reopened.Settings.EngineeringNavExpanded == !wasWide && (navPanel.Width >= 140 * dpi / 96) != wasWide,
            "manual navigation width applies and reloads from preferences");
        Press(Find(workspace, "engineering-more"), Keys.Enter);
        var menu = (ContextMenuStrip)ToolStripManager.FindToolStrip("engineering-tools-menu");
        Check(menu != null && menu.Visible, "tools menu exposes the automatic navigation option");
        menu.Items["navigation-automatic"].PerformClick();
        menu.Close();
        reopened.Load();
        Check(!reopened.Settings.EngineeringNavExpanded.HasValue && (navPanel.Width >= 140 * dpi / 96) == wasWide,
            "automatic navigation can be restored and reloaded after an explicit preference");
    }

    private static void VerifyRecoveryDesktopUi(MainForm form, ReferenceWorkspace workspace, WorkspaceStore scopes, string output, uint dpi)
    {
        var previousProject = scopes.Context.Id;
        var library = (FileLibrary)Field(form, "_library");
        library.Touch(aFile);
        library.Touch(bFile);
        try
        {
            scopes.SetCurrent(a.Id);
            form.SwitchView("desktop");
            Pump();
            var recent = (DarkList)Find(workspace, "desktop-recent-files");
            var detailsToggle = Find(workspace, "desktop-toggle-details");
            var grid = (TableLayoutPanel)Field(form, "_referenceDesktopGrid");
            var side = (Panel)Field(form, "_referenceRight");
            var files = (Panel)Field(form, "_referenceFilePanel");
            bool defaultOpen = grid.ClientSize.Width * 96L >= 1040L * dpi;
            Check(side.Visible == defaultOpen, "desktop context adapts to the available width before any explicit choice");
            if (!side.Visible) Press(detailsToggle, Keys.Enter);
            Pump();
            int splitWidth = files.Width;
            var aiShortcut = Find(side, "desktop-open-ai");
            Check(aiShortcut.Visible && aiShortcut.Width >= TextRenderer.MeasureText(aiShortcut.Text,
                UiKit.CachedFont("Microsoft YaHei UI", 10, FontStyle.Bold)).Width + 50, "desktop AI shortcut has room for the complete label");
            Press(detailsToggle, Keys.Enter);
            Pump();
            Check(!side.Visible && files.Width > splitWidth, "collapsing desktop details gives the space to actual files");
            CaptureWindow(form, Path.Combine(output, "recovery-r15-files-dpi" + dpi + ".png"));
            Press(detailsToggle, Keys.Enter);
            Pump();
            Check(side.Visible && files.Width == splitWidth, "keyboard restores desktop project details and the original board width");
            var taskNames = (Label[])Field(form, "_referenceTaskNames");
            var filter = (TextBox)Find(workspace, "desktop-folder-filter");
            var folder = (FolderSession)Field(form, "_folderSession");
            var board = (IconBoard)Field(form, "_board");
            filter.Text = Path.GetFileName(b.Root);
            recent.Focus();
            SendKeys.SendWait("^f");
            WaitFor(() => filter.Focused && filter.SelectionLength == filter.TextLength,
                "Ctrl+F focuses and selects the visible desktop filter", true);
            Check(board.Focus(), "desktop file board can receive keyboard focus");
            SendKeys.SendWait("^a");
            WaitFor(() => board.SelectedItems.Count == 1 && board.SelectedItems[0].Path == b.Root,
                "board Ctrl+A selects the real folder matching the filter", true);
            SendKeys.SendWait("{ENTER}");
            WaitFor(() => folder.Current == b.Root, "board Enter opens the real folder", true);
            filter.Text = "folder filter fixture";
            filter.Focus();
            filter.SelectAll();
            SendKeys.SendWait("{BACKSPACE}");
            WaitFor(() => filter.TextLength == 0 && folder.Current == b.Root,
                "Backspace edits the filter without changing the folder", true);
            filter.Text = "temporary filter text";
            SendKeys.SendWait("^a{DELETE}");
            WaitFor(() => filter.TextLength == 0 && folder.Current == b.Root,
                "Ctrl+A and Delete edit the filter without acting on files", true);
            Check(File.Exists(bFile), "editing the filter preserves the actual files in the folder");
            board.Focus();
            SendKeys.SendWait("{BACKSPACE}");
            WaitFor(() => folder.Current == FolderSession.DesktopHome, "board Backspace returns to the desktop", true);
            filter.Clear();
            Check(recent.Visible && recent.Rows.Any(row => (string)row.Tag == aFile) &&
                recent.Rows.All(row => (string)row.Tag != bFile),
                "desktop engineer mode lists A's recent files and excludes a nested project");
            Check(taskNames.Any(label => label.Visible && label.Text == "Legacy name task"),
                "desktop engineer mode recognizes an unambiguous historical task");

            var nativeMode = (DarkButton)Field(form, "_referenceDesktopMode");
            var engineerMode = (DarkButton)Field(form, "_referenceEngineeringMode");
            Press(nativeMode, Keys.Enter);
            Check(recent.Rows.Any(row => (string)row.Tag == aFile) && recent.Rows.Any(row => (string)row.Tag == bFile),
                "desktop mode still shows general Windows file history");
            Press(engineerMode, Keys.Enter);
            Check(recent.Rows.All(row => (string)row.Tag != bFile), "returning to engineering mode restores A's file boundary");

            scopes.SetCurrent(b.Id);
            Check(workspace.CurrentPage == "desktop" && recent.Rows.Any(row => (string)row.Tag == bFile) &&
                recent.Rows.All(row => (string)row.Tag != aFile), "switching projects refreshes the visible desktop file list");
            Check(taskNames.Any(label => label.Visible && label.Text == "Review DCS B") &&
                taskNames.All(label => !label.Visible || label.Text != "Legacy name task"),
                "switching projects updates visible tasks without leaking A's item");
            int originalCount = library.Recent.Single(entry => entry.Path == aFile).OpenCount;
            recent.SetRows(new List<ListRow> { new ListRow { Cells = new[] { Path.GetFileName(aFile), "" }, Tag = aFile } });
            recent.SelectIndex(0);
            Press(recent, Keys.Enter);
            Check(library.Recent.Single(entry => entry.Path == aFile).OpenCount == originalCount &&
                recent.Rows.All(row => (string)row.Tag != aFile), "stale desktop row cannot open a file from another project");
            CaptureWindow(form, Path.Combine(output, "recovery-desktop-project-dpi" + dpi + ".png"));
        }
        finally { scopes.SetCurrent(previousProject); }
    }

    private static void VerifyDashboardUi(MainForm form, ReferenceWorkspace workspace, WorkspaceStore scopes, string output, uint dpi)
    {
        var previousBounds = form.Bounds;
        var previousProject = scopes.Context.Id;
        var emptyRoot = Path.Combine(root, "Dashboard fixtures");
        Directory.CreateDirectory(emptyRoot);
        var fixture = scopes.Add("Dashboard layout fixture", emptyRoot, "PLC");
        try
        {
            form.Bounds = new Rectangle(0, 0, 1366, 768);
            scopes.SetCurrent(fixture.Id);
            form.SwitchView("home");
            Pump();
            var tasks = (DarkList)Find(workspace, "dashboard-tasks");
            var issues = (DarkList)Find(workspace, "dashboard-issues");
            var taskCard = Find(workspace, "dashboard-task-card");
            var issueCard = Find(workspace, "dashboard-issue-card");
            var filesCard = Find(workspace, "dashboard-files-card");
            var taskRoute = Find(workspace, "dashboard-task-open");
            Check(!tasks.Visible && !issues.Visible && taskRoute.Visible,
                "empty dashboard hides bare tables and keeps the task route available");
            Press(taskRoute, Keys.Enter);
            Check(workspace.CurrentPage == "tasks", "empty task section opens the real task page by keyboard");
            form.SwitchView("home");
            var sync = (LocalSyncCoordinator)Field(form, "_localSync");
            const string description = "Synthetic dashboard incident with a long inspection summary. " +
                "The full text records the actual observation and the next inspection step. Reference QA-DASH-007.";
            sync.SaveIncident(new IncidentDto { Id = "dashboard-long-incident", ProjectId = fixture.Id,
                Description = description, Equipment = "Test equipment" }, 0);
            form.SwitchView("home");
            WaitFor(() => issues.Visible && issues.RowCount == 1, "long current-project incident appears in the dashboard", true);
            int precedingBottom = filesCard.Left == issueCard.Left ? issueCard.Bottom : taskCard.Bottom;
            Check(!tasks.Visible && taskCard.Height < issueCard.Height && filesCard.Top >= precedingBottom &&
                filesCard.Top - precedingBottom < tasks.RowHeight,
                "empty tasks use a compact section while populated issues remain visible");
            issues.SelectIndex(0);
            var detail = Find(workspace, "dashboard-issues-detail");
            Check(detail.Visible && detail.Text.Contains(description) &&
                issueCard.RectangleToScreen(issueCard.ClientRectangle).Contains(detail.RectangleToScreen(detail.ClientRectangle)),
                "long issue text is reachable inside the dashboard without a floating tooltip");
            CaptureWindow(form, Path.Combine(output, "dashboard-compact-long-issue-dpi" + dpi + ".png"));
            sync.SaveIncident(new IncidentDto { Id = "dashboard-other-incident", ProjectId = fixture.Id,
                Description = description, Equipment = "Different fixture equipment" }, 0);
            form.SwitchView("home");
            issues.SelectIndex(issues.Rows.FindIndex(row => (string)row.Tag == "dashboard-long-incident"));
            Press(issues, Keys.Enter);
            var incidentList = (DarkList)Find(workspace, "project-incident-list");
            Check(workspace.CurrentPage == "incidents" && incidentList.SelectedRow != null &&
                ((SyncRecord)incidentList.SelectedRow.Tag).Id == "dashboard-long-incident",
                "dashboard opens the exact field record even with identical descriptions");
            workspace.RefreshCurrentPage();
            Check(((SyncRecord)incidentList.SelectedRow.Tag).Id == "dashboard-long-incident",
                "refreshing the field page retains the selected record");
            CaptureWindow(form, Path.Combine(output, "dashboard-opened-issue-dpi" + dpi + ".png"));

            foreach (var id in new[] { "dashboard-target-task", "dashboard-other-task" })
                store.Tasks.Add(new TaskItem { Id = id, Project = fixture.Id, Title = "Synthetic duplicate task",
                    Notes = id, Due = DateTime.Today.ToString("yyyy-MM-dd"), CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds() });
            store.SaveTasksOnly();
            form.SwitchView("home");
            tasks.SelectIndex(tasks.Rows.FindIndex(row => (string)row.Tag == "dashboard-other-task"));
            Press(tasks, Keys.Enter);
            var taskList = (DarkList)Find(workspace, "project-task-list");
            Check(workspace.CurrentPage == "tasks" && taskList.SelectedRow != null &&
                (string)taskList.SelectedRow.Tag == "dashboard-other-task",
                "dashboard opens the exact due task even with identical titles");
            scopes.SetCurrent(previousProject);
            form.SwitchView("home");
            WaitFor(() => tasks.Visible && tasks.Rows.Any(row => row.Cells[0] == "Review PLC A"),
                "restored project shows real due tasks", true);
            Check(issues.Rows.All(row => row.Cells[0] != description) &&
                tasks.Rows.All(row => row.Cells[0] != "Synthetic duplicate task"),
                "dashboard drops the earlier project's incidents and tasks on switch");
            CaptureWindow(form, Path.Combine(output, "dashboard-populated-dpi" + dpi + ".png"));
        }
        finally
        {
            scopes.SetCurrent(previousProject);
            form.Bounds = previousBounds;
        }
    }

    private static void VerifyAiComposerUi(MainForm form, ReferenceWorkspace workspace, ChatService chat, string output, uint dpi)
    {
        var previousBounds = form.Bounds;
        try
        {
            form.Bounds = new Rectangle(0, 0, 1366, 768);
            var newChat = Find(workspace, "ai-new-conversation");
            string beforeSession = chat.Current.Id;
            Press(newChat, Keys.Enter);
            Pump();
            Check(chat.Current.Id != beforeSession && chat.Current.Messages.Count == 0,
                "starting a new conversation through the AI toolbar opens an empty session");
            var composer = Find(workspace, "ai-composer");
            var input = (TextBox)Find(workspace, "ai-compose-input");
            var send = Find(workspace, "ai-compose-send");
            var attach = Find(workspace, "ai-compose-attach");
            var model = Find(workspace, "ai-compose-model");
            var messageBoard = Find(workspace, "ai-message-board");
            var areas = new[] { input, send, attach, model }.Select(control => control.RectangleToScreen(control.ClientRectangle)).ToArray();
            var boundary = composer.RectangleToScreen(composer.ClientRectangle);
            var page = Find(workspace, "page-ai");
            Check(input.Multiline && input.ClientSize.Height >= 3 * input.Font.Height && input.Focused,
                "starting a conversation puts keyboard focus in an input for at least three lines");
            var history = Find(page, "ai-history-pane");
            var historyButton = Find(page, "ai-history-toggle");
            int editorWidth = composer.Width;
            bool historyWasOpen = history.Visible;
            input.Text = "Draft retained while browsing history";
            Press(historyButton, Keys.Enter);
            Check(history.Visible != historyWasOpen && (history.Visible ? composer.Width < editorWidth : composer.Width > editorWidth)
                && input.Text.Contains("Draft retained"), "history disclosure preserves the draft and resizes the conversation");
            Press(historyButton, Keys.Enter);
            Check(history.Visible == historyWasOpen && (history.Visible ? history.ContainsFocus : input.Focused),
                "history keyboard toggle returns focus to the visible working area");
            input.Clear();
            input.Focus();
            Check(new Control[] { input, send, attach, model }.All(control => control.Visible) &&
                page.RectangleToScreen(page.ClientRectangle).Contains(boundary) && areas.All(boundary.Contains) &&
                areas.SelectMany((area, index) => areas.Skip(index + 1)
                    .Select(other => !area.IntersectsWith(other))).All(clear => clear),
                "composer input, send, attachment and model controls fit without overlap");
            var center = composer.Parent.RectangleToScreen(composer.Parent.ClientRectangle);
            Check(!messageBoard.Visible && composer.Dock == DockStyle.Top && boundary.Top - center.Top <= center.Height / 3,
                "new conversation has its editor near the top without an empty message panel");
            CaptureWindow(form, Path.Combine(output, "ai-compose-empty-dpi" + dpi + ".png"));
            input.Text = "synthetic draft";
            input.SelectionStart = input.TextLength;
            SendKeys.SendWait("+{ENTER}");
            WaitFor(() => input.Text.EndsWith(Environment.NewLine, StringComparison.Ordinal) && chat.Current.Messages.Count == 0,
                "Shift+Enter adds a line without submitting the draft", true);
            string firstDraft = input.Text;
            string draftSession = chat.Current.Id;
            Press(newChat, Keys.Enter);
            Check(input.Focused && input.Text.Length == 0, "new session focuses a separate empty draft");
            chat.SwitchSession(draftSession);
            Pump();
            Check(input.Text == firstDraft && input.Focus(), "returning to the same session restores the unsubmitted draft");
            input.Text = "工具 {\"name\":\"eng.scale_4_20\",\"args\":{\"mA\":12,\"low\":0,\"high\":100}}";
            SendKeys.SendWait("{ENTER}");
            WaitFor(() => !chat.Busy && chat.Current.Messages.Any(message => message.Role == "assistant" &&
                message.Content.Contains("工程值=50")), "local Agent command via composer Enter", true);
            var resultEditor = composer.RectangleToScreen(composer.ClientRectangle);
            var boardBounds = messageBoard.RectangleToScreen(messageBoard.ClientRectangle);
            Check(input.Text.Length == 0 && composer.Dock == DockStyle.Bottom && messageBoard.Visible &&
                resultEditor.Top >= boardBounds.Bottom && messageBoard.Height >= input.Font.Height * 4 &&
                page.RectangleToScreen(page.ClientRectangle).Contains(boardBounds),
                "sending clears the input and shows the reply area above the same editor");
            CaptureWindow(form, Path.Combine(output, "ai-compose-result-dpi" + dpi + ".png"));
            var paintedBubbles = ((System.Collections.IEnumerable)Field(messageBoard, "_bubbles")).Cast<object>();
            var reply = paintedBubbles.SingleOrDefault(bubble =>
                ((ChatMessage)bubble.GetType().GetField("Message").GetValue(bubble)).Role == "assistant");
            var replyBounds = reply == null ? Rectangle.Empty : (Rectangle)reply.GetType().GetField("Rect").GetValue(reply);
            Check(!replyBounds.IsEmpty && messageBoard.ClientRectangle.Contains(replyBounds),
                "the completed local reply fits in the visible message area (reply " + replyBounds + ", board " + messageBoard.ClientRectangle + ")");
        }
        finally { form.Bounds = previousBounds; }
    }

    private static void VerifyKnowledgePagination(SearchView search, DarkButton entry, string output, uint dpi)
    {
        for (int i = 0; i < 105; i++)
            File.WriteAllText(Path.Combine(b.Root, "pagination-ui-" + i.ToString("D3") + ".txt"),
                "PaginationUiMarker fixture " + i, new System.Text.UTF8Encoding(false));
        ((DarkInput)Field(search, "_query")).Text = "PaginationUiMarker";

        int modalCount = 0;
        Exception failure = null;
        using (var timer = new System.Windows.Forms.Timer { Interval = 80 })
        {
            timer.Tick += delegate
            {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(candidate =>
                    candidate != search.FindForm() && candidate.Visible && candidate.Text.StartsWith("工程知识检索"));
                if (dialog == null) return;
                try
                {
                    var next = Descendants(dialog).OfType<DarkButton>().FirstOrDefault(button => button.Text == "继续扫描下一批");
                    if (modalCount == 0)
                    {
                        Check(next != null && next.Visible && next.AccessibleName.Contains("当前工程"), "first search batch offers an accessible continuation action");
                        var rows = Descendants(dialog).OfType<DarkList>().Single(list => list.AccessibleName == "工程知识检索结果");
                        Check(rows.RowCount == 99, "first UI search page displays all matches from its 100-file batch");
                        CaptureWindow(dialog, Path.Combine(output, "knowledge-first-batch-dpi" + dpi + ".png"));
                        modalCount = 1;
                        ((DarkInput)Field(search, "_query")).Text = "DifferentQuery";
                        Check(entry.Text == "工程文档正文检索", "changing the query clears the old continuation state");
                        ((DarkInput)Field(search, "_query")).Text = "PaginationUiMarker";
                        Press(next, Keys.Enter);
                        return;
                    }
                    if (modalCount == 1)
                    {
                        Check(next != null && next.Visible, "changed query restarts at a fresh first batch");
                        var restartedRows = Descendants(dialog).OfType<DarkList>().Single(list => list.AccessibleName == "工程知识检索结果");
                        Check(restartedRows.RowCount == 99, "restarted query returns the first batch without skipping files");
                        modalCount = 2;
                        Press(next, Keys.Enter);
                        return;
                    }
                    Check(next == null || !next.Visible, "final UI search page no longer offers a continuation action");
                    var finalRows = Descendants(dialog).OfType<DarkList>().Single(list => list.AccessibleName == "工程知识检索结果");
                    Check(finalRows.RowCount == 6, "final UI search page displays the remaining six matches");
                    CaptureWindow(dialog, Path.Combine(output, "knowledge-final-batch-dpi" + dpi + ".png"));
                    var close = Descendants(dialog).OfType<DarkButton>().First(button => button.Text == "关闭");
                    modalCount = 3;
                    Press(close, Keys.Enter);
                    timer.Stop();
                }
                catch (Exception error)
                {
                    failure = error;
                    try { dialog.Close(); } catch {  /* tools acceptance script: best-effort cleanup/probe, ignore */ }
                    timer.Stop();
                }
            };
            timer.Start();
            Press(entry, Keys.Enter);
            try { WaitFor(() => modalCount == 3 || failure != null, "engineering knowledge pagination dialogs", true); }
            finally
            {
                timer.Stop();
                foreach (var dialog in Application.OpenForms.Cast<Form>().Where(candidate => candidate != search.FindForm()).ToArray())
                    try { dialog.Close(); } catch {  /* tools acceptance script: best-effort cleanup/probe, ignore */ }
            }
        }
        if (failure != null) throw failure;
        Check(modalCount == 3, "engineering knowledge UI completed query reset and both result pages");
    }

    private static void DropMedia(Control target, params string[] paths)
    {
        var data = new DataObject(DataFormats.FileDrop, paths);
        var args = new DragEventArgs(data, 1, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy);
        typeof(Control).GetMethod("OnDragDrop", Private).Invoke(target, new object[] { args });
    }

    private static void CheckMediaCommands(Form dialog)
    {
        var visible = Descendants(dialog).OfType<DarkButton>().Where(button => button.Visible).ToArray();
        Check(visible.All(button => button.Parent.ClientRectangle.Contains(button.Bounds) &&
            button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width &&
            button.Height >= button.Font.Height), "incident actions fit their actual fonts and visible parent area");
        Check(visible.All(button => !visible.Any(other => other != button && other.Parent == button.Parent &&
            other.Bounds.IntersectsWith(button.Bounds))), "incident actions do not overlap");
    }

    private static void CheckWideIncidentFields(Form dialog, string lastValue)
    {
        var fields = Find(dialog, "incident-fields");
        var area = fields.RectangleToScreen(fields.ClientRectangle);
        Check(new[] { "project", "description", "cause", "solution" }.All(id =>
        {
            var input = Find(dialog, "incident-" + id);
            return input.Visible && area.Contains(input.RectangleToScreen(input.ClientRectangle));
        }), "the wide editor shows the full project, description, investigation and solution inputs together");
        var information = (TextBox)Find(dialog, "incident-media-information");
        int line = information.GetPositionFromCharIndex(information.GetFirstCharIndexFromLine(1)).Y;
        var last = information.GetPositionFromCharIndex(information.TextLength - 1);
        Check(information.Visible && information.Text.EndsWith(lastValue) && line > 0 &&
            information.ClientSize.Height == 4 * line && last.Y + line <= information.ClientSize.Height &&
            information.GetPositionFromCharIndex(0).Y == 0,
            "attachment metadata fits whole lines through the last source or SHA-256 character: " +
            information.ClientSize.Height + " px, line " + line + ", last " + last.Y);
    }

    private static void VerifyMediaUi(MainForm main, ReferenceWorkspace workspace, ProjectContext project, string output, uint dpi)
    {
        main.SwitchView("incidents");
        var page = Find(workspace, "page-incidents");
        var description = "现场检查记录 · 仅用于隔离测试\r\n附现场照片与短片";
        var shot = Path.Combine(project.Root, "现场观察-长文件名-" + new string('A', 45) + "-附图.png");
        var movie = Path.Combine(project.Root, "现场短片.mp4");
        File.Copy(Path.Combine("assets", "engineering-factory.png"), shot);
        File.Copy(Path.Combine("tools", "fixtures", "incident-test.mp4"), movie);
        var sync = (LocalSyncCoordinator)Field(main, "_localSync");
        int original = sync.Incidents.Count;
        UseDialog(Find(page, "incident-create"), "incident-editor", dialog =>
        {
            var grid = (DataGridView)Find(dialog, "incident-media-list");
            var photo = (PictureBox)Find(dialog, "incident-media-preview");
            var save = Find(dialog, "incident-save");
            var message = Find(dialog, "incident-editor-status");
            try
            {
                Press(save, Keys.Enter);
                Check(message.Text.Contains("现象") && sync.Incidents.Count == original, "empty description cannot create an event");
                Find(dialog, "incident-description").Text = description;
                using (var cancelDiscard = new System.Windows.Forms.Timer { Interval = 65 })
                {
                    bool asked = false;
                    cancelDiscard.Tick += delegate
                    {
                        // Only drive the No button of this test editor's own native confirmation.
                        var prompt = GetActiveWindow();
                        if (prompt == IntPtr.Zero || GetWindow(prompt, 4) != dialog.Handle) return;
                        var no = GetDlgItem(prompt, 7);
                        if (no == IntPtr.Zero) return;
                        cancelDiscard.Stop();
                        asked = true;
                        SendMessage(prompt, 0x0111, (IntPtr)7, no);
                    };
                    cancelDiscard.Start();
                    Press(Find(dialog, "incident-back"), Keys.Enter);
                    Check(asked && dialog.Visible && Find(dialog, "incident-description").Text == description &&
                        sync.Incidents.Count == original, "declining discard keeps text-only incident draft without saving");
                }
                Find(dialog, "incident-equipment").Text = "TEST-A";
                Find(dialog, "incident-owner").Text = "本机测试";
                DropMedia(grid, movie, shot, shot);
                WaitFor(() => save.Enabled, "selection hashing", true);
                Check(grid.RowCount == 2 && message.Text.Contains("重复"), "photo and movie staged with duplicates suppressed: " + message.Text);
                WaitFor(() => photo.Image != null, "pending photo is visible", true);
                Check(sync.Incidents.Count == original, "staging and preview do not persist incomplete events");
                CheckMediaCommands(dialog);
                CheckWideIncidentFields(dialog, Path.GetFileName(shot));
                CaptureWindow(dialog, Path.Combine(output, "incident-edit-wide-dpi" + dpi + ".png"));
                var wide = dialog.Size;
                var rejected = Path.Combine(project.Root, "错误样本-" + new string('长', 72) + ".mp4");
                File.WriteAllText(rejected, "invalid video container");
                DropMedia(grid, rejected);
                WaitFor(() => save.Enabled, "invalid selection report", true);
                File.Delete(rejected);
                var note = (TextBox)message;
                var failure = note.Text;
                Check(failure.StartsWith("本次选择未添加。") && failure.EndsWith(Path.GetFileName(rejected)) && grid.RowCount == 2,
                    "a bad file is identified without losing previously selected files");
                dialog.Size = dialog.MinimumSize;
                Pump();
                Press(Find(dialog, "incident-media-tab"), Keys.Enter);
                Pump();
                Check(note.Text == failure && note.ScrollBars == ScrollBars.Vertical &&
                    (note.GetLineFromCharIndex(note.TextLength - 1) + 1) * note.Font.Height > note.ClientSize.Height,
                    "long media error becomes scrollable when the window shrinks");
                int firstLine = note.GetPositionFromCharIndex(0).Y;
                int lineStep = note.GetPositionFromCharIndex(note.GetFirstCharIndexFromLine(1)).Y - firstLine;
                int thirdLine = note.GetPositionFromCharIndex(note.GetFirstCharIndexFromLine(2)).Y;
                Check(firstLine >= 0 && lineStep > 0 && Math.Abs(note.ClientSize.Height - thirdLine - lineStep) <= 1,
                    "the compact warning shows three whole text lines at native DPI: " + firstLine + "/" + lineStep +
                    "/" + thirdLine + "/" + note.ClientSize.Height);
                CaptureWindow(dialog, Path.Combine(output, "incident-error-compact-dpi" + dpi + ".png"));
                note.Select(note.TextLength - 1, 0);
                note.ScrollToCaret();
                Pump();
                var lastChar = note.GetPositionFromCharIndex(note.TextLength - 1);
                Check(note.ClientRectangle.Contains(lastChar) && lastChar.Y + lineStep <= note.ClientSize.Height + 1,
                    "the end of a long rejected file name can be read in the same status field");
                DropMedia(grid, shot);
                WaitFor(() => save.Enabled && message.Text.Contains("重复"), "rechecking original after rejected pick", true);
                Check(grid.CurrentRow.Cells[1].Value.ToString() == Path.GetFileName(shot) && grid.RowCount == 2,
                    "duplicate selection keeps the previously focused photo");
                Check(grid.Visible && !Find(dialog, "incident-fields").Visible && grid.DisplayedRowCount(false) > 0 &&
                    grid.GetRowDisplayRectangle(grid.CurrentCell.RowIndex, true).Height >= grid.CurrentRow.Height,
                    "compact media tab keeps a reachable file list");
                CheckMediaCommands(dialog);
                CaptureWindow(dialog, Path.Combine(output, "incident-media-compact-dpi" + dpi + ".png"));
                grid.CurrentCell = grid.Rows[0].Cells[1];
                Press(Find(dialog, "incident-media-remove"), Keys.Enter);
                Check(grid.RowCount == 1 && File.Exists(movie) && File.Exists(shot), "remove pending media without removing original");
                DropMedia(grid, movie);
                WaitFor(() => save.Enabled && grid.RowCount == 2, "reselect pending video", true);
                Press(Find(dialog, "incident-edit-tab"), Keys.Enter);
                Check(Find(dialog, "incident-description").Text == description && !grid.Visible, "compact tab switch preserves incident draft");
                CaptureWindow(dialog, Path.Combine(output, "incident-fields-compact-dpi" + dpi + ".png"));
                dialog.Size = wide;
                Pump();
                File.AppendAllText(movie, "changed");
                Press(save, Keys.Enter);
                WaitFor(() => save.Enabled || !dialog.Visible, "changed video error", true);
                Check(dialog.Visible && message.Text.Contains("事件已保存") && message.Text.Contains("变化") && grid.RowCount == 2 &&
                    sync.Incidents.Count == original + 1, "failed attachment keeps picks and identifies already committed text");
                File.Copy(Path.Combine("tools", "fixtures", "incident-test.mp4"), movie, true);
                Press(save, Keys.Enter);
                // The modal loop can only hide the form after this timer callback returns.
                WaitFor(() => dialog.DialogResult == DialogResult.OK || save.Enabled, "save photos and video", true);
                Check(dialog.DialogResult == DialogResult.OK, "media retry returns a success receipt: " + message.Text);
            }
            finally
            {
                if (!dialog.IsDisposed && dialog.Visible && dialog.DialogResult != DialogResult.OK)
                {
                    // Do not leave an unattended discard prompt if a UI assertion fails.
                    dialog.Dispose();
                }
            }
        }, true);
        var created = sync.Incidents.Single(row => row.Description == description);
        var current = ((DarkList)Find(page, "project-incident-list")).SelectedRow;
        Check(created.ProjectId == project.Id && current != null && ((SyncRecord)current.Tag).Id == created.Id &&
            sync.Incidents.Count == original + 1 && sync.Sync.Records.Single(r => r.EntityType == "incident" && r.Id == created.Id).Version == 1,
            "retry creates no duplicate or redundant incident revision and selects by id");
        File.Delete(movie);
        File.Delete(shot);
        var selected = (DarkList)Find(page, "project-incident-list");
        var summary = Find(page, "incident-selected-media");
        var thumbnail = (PictureBox)Find(page, "incident-selected-photo");
        WaitFor(() => thumbnail.Image != null, "incident inspector loads the verified local photo", true);
        var detail = Find(page, "incident-detail");
        Console.WriteLine("Incident inspector at " + dpi + " DPI: " + summary.Text + " / summary " + summary.Bounds +
            " / thumbnail " + thumbnail.Bounds + " / detail " + detail.Bounds + " / line " + detail.Font.Height);
        CaptureWindow(main, Path.Combine(output, "incident-inspector-dpi" + dpi + ".png"));
        Check(summary.Text.Contains("照片 1") && summary.Text.Contains("视频 1") && summary.Visible && thumbnail.Visible,
            "selected incident shows attachment counts and verified photo after the source files are gone");
        Check(summary.Bottom <= thumbnail.Top && thumbnail.Bottom <= detail.Top && detail.Height >= 4 * detail.Font.Height,
            "selected media, its thumbnail and four lines of incident details fit without overlap");
        int index = selected.SelectedIndex;
        selected.SelectIndex(index == 0 ? 1 : 0);
        Check(thumbnail.Image == null && !thumbnail.Visible && !summary.Visible, "other incident clears previous image and counts immediately");
        selected.SelectIndex(index);
        WaitFor(() => thumbnail.Image != null, "selected incident restores its own image", true);
        CaptureWindow(main, Path.Combine(output, "incident-list-dpi" + dpi + ".png"));
        var originalWindow = main.Bounds;
        try
        {
            main.Bounds = new Rectangle(0, 0, 1366, 768);
            Pump();
            Check(selected.SelectedRow != null && ((SyncRecord)selected.SelectedRow.Tag).Id == created.Id &&
                summary.Visible && summary.Text.Contains("照片 1") && summary.Text.Contains("视频 1"),
                "1366x768 keeps selection and media totals for a populated project");
            Check(selected.SelectedRow.Cells[2] == "TEST-A" && selected.SelectedRow.Cells[3] == description &&
                selected.SelectedRow.Tip.Contains(project.Name) && selected.RowHeight >= 2 * selected.Font.Height + 3,
                "project rows give the equipment its own column and reserve space for two lines");
            Check(detail.Text.Contains(description) && detail.Height >= 3 * detail.Font.Height &&
                (thumbnail.Visible ? summary.Bottom <= thumbnail.Top && thumbnail.Bottom <= detail.Top : summary.Bottom <= detail.Top),
                "1366x768 keeps the selected description readable after media reflow");
            var bar = Find(page, "incident-toolbar");
            var controls = bar.Controls.Cast<Control>().Where(c => c.Visible).ToArray();
            Check(controls.All(c => bar.ClientRectangle.Contains(c.Bounds) &&
                controls.All(other => c == other || !c.Bounds.IntersectsWith(other.Bounds))),
                "1366x768 populated toolbar actions do not overlap after resizing");
            CaptureWindow(main, Path.Combine(output, "incident-list-compact-dpi" + dpi + ".png"));
        }
        finally { main.Bounds = originalWindow; Pump(); }
        Check(thumbnail.Visible && thumbnail.Image != null && detail.Text.Contains(description),
            "restoring the window also restores the thumbnail without losing selected text");
        var entry = dpi == 120 ? summary : Find(page, "incident-media-open-editor");
        UseDialog(entry, "incident-editor", dialog =>
        {
            var grid = (DataGridView)Find(dialog, "incident-media-list");
            var photo = (PictureBox)Find(dialog, "incident-media-preview");
            WaitFor(() => Find(dialog, "incident-save").Enabled, "archived media loaded", true);
            Check(grid.RowCount == 2 && grid.Rows.Cast<DataGridViewRow>().All(row => row.Tag is Evidence) &&
                !Find(dialog, "incident-media-remove").Enabled && Find(dialog, "incident-media-export").Enabled,
                "archived originals cannot be mistaken for removable pending files");
            var rowPhoto = grid.Rows.Cast<DataGridViewRow>().Single(row => ((Evidence)row.Tag).Source.Type == IncidentMediaFile.Photo);
            grid.CurrentCell = rowPhoto.Cells[1];
            WaitFor(() => photo.Image != null, "archived photo decoded from verified bytes", true);
            CheckWideIncidentFields(dialog, ((Evidence)rowPhoto.Tag).Sha256);
            CaptureWindow(dialog, Path.Combine(output, "incident-archive-dpi" + dpi + ".png"));
            var open = Find(dialog, "incident-media-open");
            UseDialog(open, "incident-media-viewer", viewer =>
            {
                Check(Descendants(viewer).OfType<PictureBox>().Any(box => box.Image != null), "verified archive opens in a photo viewer");
                Check(Find(viewer, "incident-viewer-export").Enabled, "photo viewer offers explicit original export");
                CheckMediaCommands(viewer);
            }, trigger: () => Press(open, Keys.Enter));
            WaitFor(() => Find(dialog, "incident-save").Enabled, "photo viewer closed", true);
            grid.CurrentCell = grid.Rows.Cast<DataGridViewRow>().Single(row => ((Evidence)row.Tag).Source.Type == IncidentMediaFile.Video).Cells[1];
            UseDialog(open, "incident-media-viewer", viewer =>
            {
                var report = Find(viewer, "incident-playback-status");
                WaitFor(() => !report.Text.Contains("正在打开"), "video decoder status", true);
                var state = report.Text;
                Console.WriteLine("Windows media components: " + string.Join(", ", new[] { "mfplay.dll", "mfplat.dll", "mciqtz32.dll" }
                    .Select(file => file + "=" + File.Exists(Path.Combine(Environment.SystemDirectory, file)))));
                Console.WriteLine("Incident video renderer: " + state);
                var movieRecord = (Evidence)grid.CurrentRow.Tag;
                var path = new ValidationService().EvidencePath(project, movieRecord, CancellationToken.None);
                ExpectFailure(() => { using (File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { } },
                    "verified original cannot be replaced during playback or export choice");
                CheckMediaCommands(viewer);
                CaptureWindow(viewer, Path.Combine(output, "incident-video-dpi" + dpi + ".png"));
                Check((state.StartsWith("本机播放") && state.Contains("320 × 180") && Find(viewer, "incident-viewer-pause").Visible) ||
                    (state.Contains("导出原件") && Find(viewer, "incident-viewer-export").Visible &&
                     Find(viewer, "incident-media-guidance").Visible && !Find(viewer, "incident-viewer-pause").Visible),
                    "video viewer shows a confirmed local picture size or explicit export fallback");
                if (state.StartsWith("本机播放"))
                {
                    var seek = (TrackBar)Find(viewer, "incident-viewer-position");
                    var pause = Find(viewer, "incident-viewer-pause");
                    var resume = Find(viewer, "incident-viewer-resume");
                    Console.WriteLine("Incident timeline: " + report.Text + " / visible " + seek.Visible + " / position " + seek.Value);
                    WaitFor(() => seek.Visible && seek.Value > 0 && report.Text.Contains("00:06"), "read the actual media clock", true);
                    Press(pause, Keys.Enter);
                    WaitFor(() => report.Text.StartsWith("已暂停"), "pause the video", true);
                    Check(!pause.Enabled && resume.Enabled && seek.Value > 0 && seek.Value < seek.Maximum,
                        "paused video has a real position and its six second duration");
                    var initial = report.Text;
                    int previousTime = seek.Value;
                    seek.Focus();
                    for (int jump = 0; jump < 4; jump++) Press(seek, Keys.PageDown);
                    Console.WriteLine("Incident seek: " + initial + " / requested " + previousTime + " -> " + seek.Value);
                    WaitFor(() => report.Text.StartsWith("已暂停") && report.Text != initial && seek.Value > previousTime + 150,
                        "keyboard seek updates the decoded position while paused", true);
                    int position = seek.Value;
                    Check(report.Text.Contains("00:06"), "paused frame can be located using the keyboard: " + report.Text);
                    CaptureWindow(viewer, Path.Combine(output, "incident-video-paused-dpi" + dpi + ".png"));
                    Press(resume, Keys.Enter);
                    WaitFor(() => report.Text.StartsWith("本机播放") && seek.Value > position, "resume advances from paused frame", true);
                    Press(Find(viewer, "incident-viewer-restart"), Keys.Enter);
                    WaitFor(() => report.Text.StartsWith("本机播放") && seek.Value < position && seek.Value < 200, "restart from the beginning", true);
                    Check(pause.Enabled && !resume.Enabled, "native video resumes and restarts from the beginning: " + report.Text);
                }
            }, trigger: () => Press(open, Keys.Enter));
            WaitFor(() => Find(dialog, "incident-save").Enabled, "video viewer closed", true);
        });
        UseDialog(Find(page, "incident-evidence-open"), "incident-evidence", dialog =>
        {
            var table = (DataGridView)Find(dialog, "validation-records");
            WaitFor(() => table.RowCount == 2, "two media entries on existing evidence route", true);
            Check(new HashSet<string>(table.Rows.Cast<DataGridViewRow>().Select(row => Convert.ToString(row.Cells[0].Value)))
                .SetEquals(new[] { "现场照片", "现场视频" }), "distinct photo and video types on existing incident evidence route");
            CaptureWindow(dialog, Path.Combine(output, "incident-evidence-dpi" + dpi + ".png"));
            var query = Find(dialog, "incident-evidence-search");
            query.Text = "短片.mp4";
            Press(query, Keys.Enter);
            WaitFor(() => table.RowCount == 1, "media filename filter", true);
            Check(((Evidence)table.Rows[0].Tag).FileName == Path.GetFileName(movie), "related evidence can be found by the archived filename");
            query.Text = "附图.png";
            Press(query, Keys.Enter);
            Pump();
            var preview = Descendants(dialog).OfType<Button>().Single(button => button.Text == "预览或定位原件…");
            UseDialog(preview, "incident-media-viewer",
                viewer => Check(Descendants(viewer).OfType<PictureBox>().Any(box => box.Image != null),
                    "photo preview also works from the original evidence list"), trigger: () => preview.PerformClick());
        });
        var camera = Path.Combine(project.Root, "手机原片.heic");
        File.Copy(Path.Combine("tools", "fixtures", "incident-camera.heic"), camera);
        var beforeText = sync.Sync.Records.Single(r => r.EntityType == "incident" && r.Id == created.Id).Json;
        UseDialog(Find(page, "incident-update"), "incident-editor", dialog =>
        {
            try
            {
                var save = Find(dialog, "incident-save");
                var grid = (DataGridView)Find(dialog, "incident-media-list");
                WaitFor(() => save.Enabled, "open existing event to append", true);
                DropMedia(grid, camera);
                WaitFor(() => save.Enabled, "HEIF pending selection", true);
                Check(grid.RowCount == 3 && grid.CurrentRow.Tag is IncidentMediaFile,
                    "adding a phone photo to an existing event preserves both earlier originals");
                Check(Find(dialog, "incident-preview-hint").Text.Contains("可保存原件") &&
                    !Find(dialog, "incident-media-export").Enabled, "pending HEIF guidance only offers available actions");
                var open = Find(dialog, "incident-media-open");
                UseDialog(open, "incident-media-viewer", viewer =>
                {
                    Check(Find(viewer, "incident-playback-status").Text.Contains("可继续保存") &&
                        !viewer.Controls.Find("incident-viewer-export", true).Any(), "pending HEIF can be saved without offering a nonexistent archive");
                }, trigger: () => Press(open, Keys.Enter));
                WaitFor(() => save.Enabled, "pending HEIF viewer closed", true);
                Press(save, Keys.Enter);
                WaitFor(() => dialog.DialogResult == DialogResult.OK || save.Enabled, "append archive only", true);
                Check(dialog.DialogResult == DialogResult.OK, "attachment-only event save completed");
            }
            finally { if (dialog.DialogResult != DialogResult.OK) dialog.Dispose(); }
        }, true);
        var after = sync.Sync.Records.Single(r => r.EntityType == "incident" && r.Id == created.Id);
        Check(after.Version == 1 && after.Json == beforeText, "adding a camera original changes neither synchronized JSON nor its version");
        File.Delete(camera);
        WaitFor(() => thumbnail.Image != null && summary.Text.Contains("照片 2") && summary.Text.Contains("视频 1"),
            "attachment counts and first decodable photo refresh after append", true);
        Check(thumbnail.AccessibleName.Contains(Path.GetFileName(shot)), "inspector identifies the actual PNG when the newest photo is HEIF");
    }


    private static void VerifyScreenshotUi(MainForm main, ReferenceWorkspace workspace, ProjectContext project, string output, uint dpi)
    {
        var incidentsPage = Find(workspace, "page-incidents");
        var incidentList = Descendants(incidentsPage).OfType<DarkList>().Single(control => control.Rows.Any(row => row.Tag is SyncRecord));
        var currentIncident = (SyncRecord)incidentList.Rows.Single(row => row.Tag is SyncRecord).Tag;
        var validation = new ValidationService();
        var test = (TestCase)validation.Save(project, new TestCase { Number = "FAT-SCREEN", Title = "Synthetic UI capture", Stage = "FAT" },
            0, CancellationToken.None);
        var execution = validation.RecordExecution(project, new TestExecution { TestCaseId = test.Id, Status = "running" },
            0, CancellationToken.None);
        var screen = Screen.PrimaryScreen.WorkingArea;
        Exception failure = null;
        bool finished = false;
        using (var fixture = new Form { StartPosition = FormStartPosition.Manual, FormBorderStyle = FormBorderStyle.None,
            Bounds = new Rectangle(screen.Left + 50, screen.Top + 75, 450, 270), BackColor = Color.FromArgb(17, 89, 139),
            TopMost = true, ShowInTaskbar = false, Text = "Synthetic capture source" })
        using (var timer = new System.Windows.Forms.Timer { Interval = 70 })
        {
            fixture.Controls.Add(new Label { Text = "SYNTHETIC FAT FIXTURE\r\nPump feedback simulation\r\nReference value: 12.0 mA",
                ForeColor = Color.White, BackColor = Color.Transparent, Location = new Point(32, 32), AutoSize = true,
                Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 14F) });
            fixture.Show();
            fixture.Activate();
            Win32.SetForegroundWindow(fixture.Handle);
            Pump();
            Check(Win32.GetForegroundWindow() == fixture.Handle, "synthetic source is the foreground window for the screenshot shortcut");
            timer.Tick += delegate
            {
                var panel = Application.OpenForms.Cast<Form>().FirstOrDefault(form => form.Name == "screen-evidence" && form.Visible);
                if (panel == null) return;
                timer.Stop();
                try
                {
                    fixture.Hide();
                    panel.Activate();
                    var save = (Button)Find(panel, "screen-evidence-save");
                    WaitFor(() => save.Enabled, "screenshot project targets loaded", true);
                    Check(panel.Text.Contains(project.Name) && panel.Controls.Count > 0, "global screenshot shortcut opened a project-bound preview");
                    ((NumericUpDown)Find(panel, "screen-x1")).Value = 12;
                    ((NumericUpDown)Find(panel, "screen-y1")).Value = 15;
                    ((NumericUpDown)Find(panel, "screen-x2")).Value = 387;
                    ((NumericUpDown)Find(panel, "screen-y2")).Value = 234;
                    ((Button)Find(panel, "screen-evidence-crop")).PerformClick();
                    var status = Find(panel, "screen-evidence-status");
                    WaitFor(() => status.Text.Contains("成为本次截图原图"), "keyboard-coordinate crop is ready", true);
                    Check(((NumericUpDown)Find(panel, "screen-x2")).Maximum == 375, "region coordinates use source pixels");
                    ((NumericUpDown)Find(panel, "screen-x1")).Value = 18;
                    ((NumericUpDown)Find(panel, "screen-y1")).Value = 68;
                    ((NumericUpDown)Find(panel, "screen-x2")).Value = 354;
                    ((NumericUpDown)Find(panel, "screen-y2")).Value = 135;
                    ((ComboBox)Find(panel, "screen-mark-kind")).SelectedIndex = (int)ScreenEvidenceMarkKind.Redact;
                    ((Button)Find(panel, "screen-evidence-add")).PerformClick();
                    var executions = (ComboBox)Find(panel, "screen-evidence-execution");
                    var incidents = (ComboBox)Find(panel, "screen-evidence-incident");
                    var executionOption = executions.Items.Cast<ScreenEvidenceTarget>().SingleOrDefault(item => item.Id == execution.Id);
                    var incidentOption = incidents.Items.Cast<ScreenEvidenceTarget>().SingleOrDefault(item => item.Id == currentIncident.Id);
                    Check(executionOption != null && incidentOption != null && incidents.Items.Count == 2,
                        "association controls show the actual execution and only the active project's event");
                    executions.SelectedItem = executionOption;
                    incidents.SelectedItem = incidentOption;
                    Check(save.CanSelect && save.Focus() && save.Text == "归档原图与副本", "archive action identifies both files and accepts keyboard focus");

                    CaptureWindow(panel, Path.Combine(output, "engineering-screenshot-preview-dpi" + dpi + ".png"));
                    ((Button)Find(panel, "screen-evidence-copy")).PerformClick();
                    WaitFor(() => status.Text.Contains("标注副本已复制"), "annotated preview copy to Windows clipboard", true);
                    using (var clipboardImage = Clipboard.GetImage())
                    {
                        Check(clipboardImage != null && clipboardImage.Size == new Size(376, 220), "clipboard contains the cropped annotated image");
                        using (var bitmap = new Bitmap(clipboardImage))
                            Check(bitmap.GetPixel(44, 103).ToArgb() == Color.Black.ToArgb(), "clipboard pixels include the opaque mask");
                    }
                    Clipboard.Clear();

                    save.PerformClick();
                    WaitFor(() => status.Text.Contains("归档完成"), "screenshot archive receipt", true);
                    var evidence = validation.Read(project, CancellationToken.None).All<Evidence>().ToArray();
                    Check(evidence.Length == 2 && evidence.All(item => item.ExecutionId == execution.Id) &&
                        evidence.Any(item => evidence.Any(original => item.ParentEvidenceId == original.Id)),
                        "UI archived distinct original and derivative for the selected execution");
                    Check(!save.Enabled && status.Text.Contains(evidence[0].Id), "archive receipt shows persisted ID and prevents a second save of this capture");
                    finished = true;
                }
                catch (Exception error) { failure = error; Console.WriteLine(error); }
                finally { panel.Close(); }
            };
            timer.Start();
            // Exercise Windows hotkey registration while the separate fixture window owns focus.
            byte[] keys = { (byte)Keys.ControlKey, (byte)Keys.Menu, (byte)Keys.ShiftKey, (byte)Keys.S };
            foreach (byte key in keys) keybd_event(key, 0, 0, UIntPtr.Zero);
            foreach (byte key in keys.Reverse()) keybd_event(key, 0, 2, UIntPtr.Zero);
            WaitFor(() => finished || failure != null, "capture through Windows global shortcut", true);
        }
        if (failure != null) throw failure;
        incidentList.SelectIndex(incidentList.Rows.FindIndex(row => ((SyncRecord)row.Tag).Id == currentIncident.Id));
        main.Activate();
        UseDialog(Find(incidentsPage, "incident-evidence-open"), "incident-evidence", panel =>
        {
            var table = (DataGridView)Find(panel, "validation-records");
            WaitFor(() => table.Rows.Count == 2, "field event linked evidence list", true);
            table.Refresh();
            Check(table.Visible && table.DisplayedRowCount(false) >= 2,
                "both linked evidence rows are fully visible before capture");
            Check(table.Rows.Cast<DataGridViewRow>().All(row => ((Evidence)row.Tag).ExecutionId == execution.Id),
                "field-event route opens only its recorded evidence");
            Check(new HashSet<string>(table.Rows.Cast<DataGridViewRow>().Select(row => Convert.ToString(row.Cells[0].Value)))
                .SetEquals(new[] { "截图原图", "截图标注副本" }), "original and annotated copy are distinct in the evidence list");
            var details = (TextBox)Find(panel, "validation-details");
            CaptureWindow(panel, Path.Combine(output, "engineering-screenshot-incident-dpi" + dpi + ".png"));
            VerifyEvidenceLayout(table, details);
            var originalSize = panel.Size;
            panel.Size = panel.MinimumSize;
            Pump();
            table.CurrentCell = table.Rows[1].Cells[1];
            Pump();
            CaptureWindow(panel, Path.Combine(output, "engineering-screenshot-incident-compact-dpi" + dpi + ".png"));
            VerifyEvidenceLayout(table, details);
            Check(Descendants(panel).OfType<Button>().Where(button => button.Visible).All(button =>
                button.Parent.ClientRectangle.Contains(button.Bounds) && TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width),
                "compact evidence window keeps all toolbar labels inside their buttons");
            var selected = table.CurrentRow.Tag;
            panel.Size = originalSize;
            Pump();
            Check(table.CurrentRow.Tag == selected, "widening the evidence window keeps the selected record");
            VerifyEvidenceLayout(table, details);
        });
        VerifyFaultCaseUi(main, incidentsPage, currentIncident, output, dpi);
    }

    private static void VerifyEvidenceLayout(DataGridView table, TextBox details)
    {
        var row = table.CurrentRow;
        var evidence = (Evidence)row.Tag;
        var visible = table.GetRowDisplayRectangle(row.Index, true);
        var full = table.GetRowDisplayRectangle(row.Index, false);
        int needed = row.GetPreferredHeight(row.Index, DataGridViewAutoSizeRowMode.AllCellsExceptHeader, true);
        Console.WriteLine("Evidence grid {0} row {1}, visible {2}, required height {3}, column widths {4}",
            table.ClientSize, full, visible, needed, string.Join("/", table.Columns.Cast<DataGridViewColumn>().Select(column => column.Width)));
        Check(visible.Top == full.Top && visible.Height == full.Height && full.Height >= needed && full.Top >= table.ColumnHeadersHeight &&
            table.Columns.GetColumnsWidth(DataGridViewElementStates.Visible) <= table.ClientSize.Width &&
            !table.Controls.OfType<HScrollBar>().Any(bar => bar.Visible) &&
            row.Cells[1].InheritedStyle.WrapMode == DataGridViewTriState.True && row.Cells[5].InheritedStyle.WrapMode == DataGridViewTriState.True,
            "selected evidence row fits its measured text and available width at " + table.Width + " px");
        foreach (var cell in new[] { row.Cells[1], row.Cells[5] })
        {
            var lines = Convert.ToString(cell.FormattedValue).Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            var font = cell.InheritedStyle.Font;
            Check(string.Concat(lines) == Convert.ToString(cell.Value) && lines.All(line =>
                TextRenderer.MeasureText(line, font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width <= cell.Size.Width - 4) &&
                lines.Length * font.Height <= full.Height,
                "evidence identifier fits in full without clipping in column " + cell.ColumnIndex);
            if (cell.ColumnIndex == 1)
            {
                var suffix = evidence.FileName.Substring(evidence.FileName.LastIndexOf('-') + 1);
                Check(lines.Last().EndsWith(suffix, StringComparison.Ordinal),
                    "evidence file keeps the original or annotated suffix and extension together");
            }
        }
        var copied = table.GetClipboardContent().GetText();
        Check(evidence.Sha256.Length == 64 && copied.Contains(evidence.Sha256) && copied.Contains(evidence.FileName),
            "evidence clipboard contains the file name and unbroken SHA-256");
        Check(details.Text.Contains(evidence.Id) && details.Text.Contains(evidence.FileName) && details.Text.Contains(evidence.Sha256),
            "evidence details match the current record ID, file name and hash");
        Check(details.ReadOnly && details.WordWrap && details.ScrollBars == ScrollBars.Vertical &&
            !table.RectangleToScreen(table.ClientRectangle).IntersectsWith(details.RectangleToScreen(details.ClientRectangle)),
            "scrollable evidence details do not cover the grid");
    }

    private static void VerifyWorkReportUi(MainForm main, ReferenceWorkspace workspace, WorkspaceStore scopes, string output, uint dpi)
    {
        store.Tasks.Add(new TaskItem { Id = "daily-finished", Project = a.Id, Title = "Synthetic test loop checked",
            Done = true, DoneAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        store.Tasks.Add(new TaskItem { Id = "daily-planned", Project = a.Id, Title = "Review synthetic trend",
            Due = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) });
        store.SaveTasksOnly();
        ((LocalSyncCoordinator)Field(main, "_localSync")).SaveIncident(new IncidentDto { Id = "daily-follow-up", ProjectId = a.Id,
            Description = "Synthetic verification follow-up", Severity = "S2", Status = "investigating" }, 0);
        main.SwitchView("projects");
        var entry = Find(workspace, "project-work-report-open");
        UseDialog(entry, "project-work-report", panel =>
        {
            var report = (TextBox)Find(panel, "work-report-preview");
            var export = Find(panel, "work-report-export");
            var period = (ComboBox)Find(panel, "work-report-period");
            var date = (DateTimePicker)Find(panel, "work-report-date");
            var create = (Button)Find(panel, "work-report-generate");
            WaitFor(() => export.Enabled, "actual daily report acquired", true);
            Check(GetDpiForWindow(panel.Handle) == dpi && report.Text.Contains("工程日报 · 待审核草稿") &&
                report.Text.Contains("daily-finished") && report.Text.Contains("daily-follow-up") &&
                report.Text.Contains(date.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)) &&
                report.Text.Contains("工程版本 R03") && !report.Text.Contains("Review DCS B"),
                "report reflects current project, selected period and stable source IDs");
            CaptureWindow(panel, Path.Combine(output, "project-daily-report-dpi" + dpi + ".png"));
            period.SelectedIndex = 1;
            Check(!export.Enabled && report.Text.Length == 0, "period edit clears prior draft and prevents stale export");
            panel.Activate();
            create.Focus();
            SendKeys.SendWait("{ENTER}");
            WaitFor(() => export.Enabled && report.Text.Contains("工程周报"), "weekly draft generated from keyboard", true);
            Check(report.Text.Contains("本期验证执行记录") && report.Text.Contains("人工补充计划 · 待填写"), "weekly draft contains validation activity and manual plan");
            Check(report.Height > panel.ClientSize.Height / 2 && Descendants(panel).OfType<Button>().Where(button => button.Visible).All(button =>
                button.Parent.ClientRectangle.Contains(button.Bounds) && button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width),
                "report preview and visible action labels fit the measured DPI");
            CaptureWindow(panel, Path.Combine(output, "project-weekly-report-dpi" + dpi + ".png"));
            date.Value = DateTime.Today.AddYears(-1);
            Check(!export.Enabled && !report.Text.Contains("daily-finished"), "date edit clears prior data");
            create.PerformClick();
            WaitFor(() => export.Enabled && report.Text.Contains("本期完成任务（0 项）"), "historical empty period safely generates a draft", true);
            Check(report.Text.Contains("暂无匹配记录") && report.Text.Contains("当前未完成任务"), "empty period gives explicit data state and preserves current follow-up");
            scopes.SetCurrent(b.Id);
            WaitFor(() => panel.DialogResult == DialogResult.Cancel, "report revokes its modal result when the active project changes", true);
            Check(report.Text.Length == 0 && !export.Enabled, "project switch clears the old draft and revokes export");
        }, allowSelfClose: true);
        Check(!Application.OpenForms.Cast<Form>().Any(window => window.Name == "project-work-report" && window.Visible),
            "report window closed without assistance when its project changed");
        UseDialog(entry, "project-work-report", panel =>
        {
            var preview = Find(panel, "work-report-preview");
            WaitFor(() => Find(panel, "work-report-export").Enabled, "switched project has its own report", true);
            Check(preview.Text.Contains("Review DCS B") && preview.Text.Contains("incident-b") &&
                !preview.Text.Contains("daily-finished") && !preview.Text.Contains("daily-follow-up"), "no earlier project report data shown after switch");
        });
        scopes.SetCurrent("");
        Check(!entry.Enabled, "work report action is disabled without a project");
        scopes.SetCurrent(a.Id);
    }

    private static void VerifyProjectWorkflowUi(MainForm main, ReferenceWorkspace workspace, WorkspaceStore scopes, string output, uint dpi)
    {
        main.SwitchView("automation");
        var create = Find(workspace, "project-workflow-create");
        var rows = (DarkList)Find(workspace, "workflow-list");
        var preview = Find(workspace, "workflow-preview");
        var history = (ComboBox)Find(workspace, "workflow-receipts");
        var trigger = Find(workspace, "workflow-file-trigger");
        var triggerStatus = Find(workspace, "workflow-file-trigger-status");
        var runStatus = Find(workspace, "workflow-status");
        var parameters = (DataGridView)Find(workspace, "workflow-node-parameters");
        string relative = "synthetic-workflow-output.txt";
        UseDialog(create, "project-workflow-form", window =>
        {
            Find(window, "project-workflow-name").Text = "Synthetic engineering inventory";
            Find(window, "project-workflow-pattern").Text = "*.csv";
            Find(window, "project-workflow-output").Text = relative;
            CaptureWindow(window, Path.Combine(output, "project-workflow-create-dpi" + dpi + ".png"));
            ((Button)Find(window, "project-workflow-form-save")).PerformClick();
        });
        var selected = (DeskBox.Automation.Workflow)rows.SelectedRow.Tag;
        Check(rows.Rows.Count == 1 && selected.ProjectId == scopes.Context.Id, "new definition is selected under the current project only");
        Press(preview, Keys.Enter);
        WaitFor(() => history.Items.Count == 1 && preview.Enabled, "scoped preview written to durable receipts", true);
        Check(history.Items[0].ToString().Contains("已完成") && history.Items[0].ToString().Contains("r_") &&
            !File.Exists(Path.Combine(scopes.Context.Root, relative)), "preview displays a stable receipt without a file write");
        CaptureWindow(main, Path.Combine(output, "project-workflow-receipt-dpi" + dpi + ".png"));
        Check(!selected.FileTriggerEnabled && triggerStatus.Text.Contains("未启用"), "file triggers start disabled");
        WaitFor(() => trigger.Visible && trigger.Enabled && trigger.Text == "启用文件触发",
            "enable action becomes available after manual preview", true);
        UseDialog(trigger, "workflow-file-trigger-confirm", window => window.CancelButton.PerformClick());
        Check(triggerStatus.Text.Contains("未启用"), "cancelling confirmation leaves monitoring disabled");
        UseDialog(trigger, "workflow-file-trigger-confirm", window =>
        {
            CaptureWindow(window, Path.Combine(output, "project-workflow-file-trigger-confirm-dpi" + dpi + ".png"));
            ((Button)Find(window, "workflow-file-trigger-confirm-save")).PerformClick();
        });
        WaitFor(() => trigger.Enabled && trigger.Text == "停用文件触发" && triggerStatus.Text.Contains("监听中"),
            "file trigger listens after explicit confirmation", true);
        var pattern = parameters.Rows.Cast<DataGridViewRow>().Single(row => Convert.ToString(row.Cells[0].Value) == "pattern");
        pattern.Cells[1].Value = "unsaved-*.csv";
        const string changedFile = "native-file-trigger.csv";
        File.WriteAllText(Path.Combine(b.Root, "foreign-native-file-trigger.csv"), "foreign engineering fixture");
        File.WriteAllText(Path.Combine(scopes.Context.Root, changedFile), "scope,fixture" + Environment.NewLine + "project,current");
        WaitFor(() => history.Items.Count >= 2 && runStatus.Text.Contains(changedFile) &&
            history.Items[0].ToString().Contains("文件触发预演") && history.Items[0].ToString().Contains("已完成"),
            "matching file produces a read-only preview receipt with its relative path", true);
        Check(history.Items.Count == 2 && !runStatus.Text.Contains("foreign-native-file-trigger.csv") &&
            !File.Exists(Path.Combine(scopes.Context.Root, relative)),
            "file change previews ignore nested files and never save output");
        Check(Convert.ToString(pattern.Cells[1].Value) == "unsaved-*.csv" && parameters.Rows.Cast<DataGridViewRow>().Contains(pattern),
            "background receipt refresh preserves edited node parameters");
        CaptureWindow(main, Path.Combine(output, "project-workflow-file-trigger-dpi" + dpi + ".png"));
        UseDialog(trigger, "workflow-file-trigger-confirm", window =>
            ((Button)Find(window, "workflow-file-trigger-confirm-save")).PerformClick());
        WaitFor(() => trigger.Enabled && trigger.Text == "启用文件触发" && triggerStatus.Text.Contains("未启用"),
            "file trigger is disabled after explicit confirmation", true);
        string active = scopes.Context.Id;
        scopes.SetCurrent(b.Id);
        WaitFor(() => rows.Rows.Count == 0 && history.Items.Count == 0, "workflow list and preview clear on project change", true);
        Check(!preview.Enabled && !trigger.Visible, "another project's selected workflow cannot be previewed or monitored");
        scopes.SetCurrent(active);
        WaitFor(() => rows.Rows.Count == 1 && history.Items.Count == 2, "manual and automatic preview receipts return with original project", true);
    }

    private static void VerifyReportScheduleUi(MainForm main, ReferenceWorkspace workspace, WorkspaceStore scopes, string output, uint dpi)
    {
        main.SwitchView("automation");
        var entry = Find(workspace, "project-report-plan-open");
        UseDialog(entry, "project-report-plan-dialog", panel =>
        {
            var status = Find(panel, "report-plan-status");
            var history = Find(panel, "report-plan-history");
            var period = (ComboBox)Find(panel, "report-plan-period");
            var hour = (DateTimePicker)Find(panel, "report-plan-time");
            var enabled = (CheckBox)Find(panel, "report-plan-enabled");
            var save = (Button)Find(panel, "report-plan-save");
            WaitFor(() => save.Enabled, "loaded daily schedule plan", true);
            Check(!enabled.Checked && history.Text.Contains("暂无运行回执") && status.Text.Contains("停用"), "default daily plan has no authorization or fabricated runs");
            hour.Value = DateTime.Today.AddHours(15).AddMinutes(45);
            enabled.Checked = true;
            save.PerformClick();
            WaitFor(() => save.Enabled && status.Text.Contains("已保存 · 计划已启用"), "plan authorization persisted", true);
            Check(GetDpiForWindow(panel.Handle) == dpi && Descendants(panel).OfType<Button>().Where(button => button.Visible).All(button =>
                button.Parent.ClientRectangle.Contains(button.Bounds) && button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width),
                "schedule uses visible controls and unclipped labels at the measured DPI");
            CaptureWindow(panel, Path.Combine(output, "project-report-plan-dpi" + dpi + ".png"));
            period.SelectedIndex = 1;
            WaitFor(() => save.Enabled && !enabled.Checked, "weekly plan remains independently disabled", true);
            period.SelectedIndex = 0;
            WaitFor(() => save.Enabled && enabled.Checked, "daily plan reloads", true);
            Check(hour.Value.Hour == 15 && hour.Value.Minute == 45, "saved local execution time is restored");
            var plans = new ProjectReportScheduleService(scopes, AppPaths.DataDir);
            var project = scopes.Context;
            Check(plans.Read(project, false, CancellationToken.None).CanRunIn(project) &&
                !plans.Read(project, true, CancellationToken.None).Enabled, "revision and project authorization are on disk");
            enabled.Checked = false;
            save.PerformClick();
            WaitFor(() => save.Enabled && status.Text.Contains("已保存 · 计划停用"), "plan disabling persisted", true);
            Check(!plans.Read(project, false, CancellationToken.None).Enabled, "disabling revokes the next scheduled execution");
            var now = DateTimeOffset.UtcNow;
            plans.Configure(project, true, 0, true, 0, now.AddDays(-8), CancellationToken.None);
            plans.RunDue(project, true, now, TimeZoneInfo.Local, CancellationToken.None);
            var run = plans.Read(project, true, CancellationToken.None).History.Single();
            period.SelectedIndex = 1;
            WaitFor(() => save.Enabled && history.Text.Contains(run.Id), "configured weekly plan shows actual persisted receipt", true);
            Check(history.Text.Contains("已保存") && history.Text.Contains(run.FileName) && File.Exists(Path.Combine(project.Root,
                ProjectReportScheduleService.OutputDirectory, run.FileName)), "receipt refers to an actual published Word draft");
            CaptureWindow(panel, Path.Combine(output, "project-report-receipt-dpi" + dpi + ".png"));
            enabled.Checked = false;
            save.PerformClick();
            WaitFor(() => save.Enabled && status.Text.Contains("已保存 · 计划停用"), "weekly plan is disabled after acceptance", true);
        });
    }

    private static void VerifyFaultCaseUi(MainForm main, Control incidentsPage, SyncRecord source, string output, uint dpi)
    {
        var sync = (LocalSyncCoordinator)Field(main, "_localSync");
        var episode = Json.FromJson<IncidentDto>(source.Json);
        episode.Status = "closed";
        episode.Equipment = "PT-UI";
        episode.Cause = "Synthetic feedback connector defect";
        episode.Solution = "Inspect connector and repeat the simulated test";
        sync.SaveIncident(episode, source.Version);
        UseDialog(Find(incidentsPage, "incident-case-library-open"), "incident-case-library", panel =>
        {
            var table = (DataGridView)Find(panel, "incident-case-rows");
            var details = Find(panel, "incident-case-details");
            var query = Find(panel, "incident-case-search");
            var search = (Button)Find(panel, "incident-case-search-run");
            var review = (Button)Find(panel, "incident-case-review");
            var instruments = (Button)Find(panel, "incident-case-instruments");
            var evidence = (Button)Find(panel, "incident-case-evidence");
            var export = Find(panel, "incident-case-export");
            WaitFor(() => review.Enabled, "fault case details loaded on a worker", true);
            Check(table.Rows.Count == 1 && details.Text.Contains(episode.Cause) && details.Text.Contains("待人工复核"),
                "case entry presents current-project filed cause and distinct pending review");
            Check(instruments.Enabled && evidence.Enabled && export.Enabled, "existing instrument, evidence and real draft actions are enabled");
            UseDialog(instruments, "instrument-workbench", linked => CheckLinkedAsset(linked, "fault case instrument link"));
            UseDialog(evidence, "incident-evidence", linked =>
            {
                var proofs = (DataGridView)Find(linked, "validation-records");
                WaitFor(() => proofs.Rows.Count == 2, "fault case evidence links", true);
            });

            query.Text = "zz-irrelevant-query-9811";
            query.Focus();
            Press(query, Keys.Enter);
            WaitFor(() => search.Enabled && table.Rows.Count == 0, "keyboard search returns no cases", true);
            Check(!review.Enabled && !export.Enabled && details.Text.Contains("没有匹配案例"), "empty state has no executable review or draft");
            query.Text = "connector";
            search.PerformClick();
            WaitFor(() => review.Enabled && table.Rows.Count == 1, "case restored by source text", true);
            UseDialog(review, "incident-case-review-confirm", modal =>
            {
                Check(modal.CancelButton == Find(modal, "incident-case-review-confirm-back"), "manual review provides a cancel action");
                ((Button)Find(modal, "incident-case-review-confirm-back")).PerformClick();
            });
            Check(review.Enabled && !details.Text.Contains("人工已复核的记录根因"), "closing confirmation makes no review");
            UseDialog(review, "incident-case-review-confirm", modal =>
            {
                CaptureWindow(modal, Path.Combine(output, "fault-case-review-dpi" + dpi + ".png"));
                ((Button)Find(modal, "incident-case-review-confirm-save")).PerformClick();
            });
            WaitFor(() => export.Enabled && !review.Enabled && details.Text.Contains("人工已复核的记录根因"),
                "human review persisted for this version", true);
            var headerFont = table.ColumnHeadersDefaultCellStyle.Font ?? table.Font;
            Check(table.ColumnHeadersHeight >= TextRenderer.MeasureText("事件版本", headerFont).Height + 6 &&
                table.ClientSize.Height < details.ClientSize.Height / 2, "column headers have vertical clearance and short result sets leave room for details");
            Check(Descendants(panel).OfType<Button>().Where(button => button.Visible).All(button =>
                button.Parent.ClientRectangle.Contains(button.Bounds) && button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width),
                "buttons stay inside their container and labels fit");
            CaptureWindow(panel, Path.Combine(output, "fault-case-library-dpi" + dpi + ".png"));
        });
    }

    private static void CheckLinkedAsset(Form panel, string label)
    {
        var table = (DataGridView)Find(panel, "instrument-assets");
        WaitFor(() => table.Rows.Count == 1, label, true);
        Check(Convert.ToString(table.Rows[0].Cells[0].Value) == "PT-UI", label + " shows the persisted instrument ID");
    }

    private static void CheckHistorianUi(ReferenceWorkspace workspace, ProjectContext project, string output, uint dpi)
    {
        string input = Path.Combine(project.Root, "historian-ui.csv");
        string ufl = Path.Combine(project.Root, "historian-ui.ini");
        File.WriteAllText(input, "Timestamp,Tag,Value,Quality\r\n" +
            "2026-11-30T09:00:00Z,Flow,10,Good\r\n2026-11-30T09:01:00Z,Flow,12,Good\r\n" +
            "2026-11-30T09:01:00Z,Flow,,Good\r\n2026-11-30T09:02:00Z,Flow,13,Good\r\n" +
            "2026-11-30T09:00:00Z,Pressure,20,Good\r\n2026-11-30T09:01:00Z,Pressure,21,Good\r\n" +
            "2026-11-30T09:02:00Z,Pressure,22,Good\r\n");
        File.WriteAllText(ufl, "[FIELD]\r\nFIELD(1).NAME=Clock\r\nFIELD(1).TYPE=DateTime\r\n" +
            "FIELD(1).FORMAT=\"yyyy-MM-dd HH:mm:ss\"\r\n[MSG]\r\nMSG(1).NAME=Reading\r\n[Reading]\r\nReading.FILTER=C1==\"D*\"\r\n");
        UseDialog(Find(workspace, "dcs-historian-open"), "engineering-data-dialog", panel =>
        {
            var file = (TextBox)Find(panel, "historian-path");
            var rows = (ListView)Find(panel, "historian-records");
            var details = (TextBox)Find(panel, "historian-details");
            var view = (ComboBox)Find(panel, "historian-view");
            var preview = (Button)Find(panel, "historian-preview");
            var analyze = (Button)Find(panel, "historian-analyze");
            string path = Path.GetFileName(input);
            Check(file.CanSelect && file.Focus() && !analyze.Enabled, "historian file input has keyboard focus and no implicit mapping");
            file.Text = path;
            preview.PerformClick();
            WaitFor(() => analyze.Enabled && rows.Items.Count == 7, "historian previews real rows", true);
            Check(rows.Items[0].Text == "L2" && rows.Items[0].SubItems[1].Text.Contains("Flow"), "historian preview retains physical source line");
            UseDialog(analyze, "historian-mapping-dialog", mapping =>
            {
                var timestamp = Descendants(mapping).OfType<ComboBox>().Single(control => control.AccessibleName == "时间戳列");
                var value = Descendants(mapping).OfType<TextBox>().Single(control => control.AccessibleName == "值列号（逗号分隔）");
                Check(timestamp.Text == "1 · Timestamp" && value.Text == "3", "historian mapping suggests explicit actual columns");
                ((Button)mapping.AcceptButton).PerformClick();
            });
            WaitFor(() => view.Text == "质量统计" && rows.Items.Count == 2, "historian analysis reads two real series", true);
            Check(rows.Items[0].SubItems[2].Text == "1" && rows.Items[0].SubItems[4].Text == "1" &&
                Find(panel, "historian-export").Enabled, "historian exposes actual missing and duplicate counts");
            CaptureWindow(panel, Path.Combine(output, "historian-quality-dpi" + dpi + ".png"));
            view.SelectedIndex = view.FindStringExact("趋势");
            Pump();
            Check(Find(panel, "historian-plot").Visible && ((CheckedListBox)Find(panel, "historian-series")).CheckedItems.Count == 2,
                "historian trend displays two selected variables");
            CaptureWindow(panel, Path.Combine(output, "historian-trend-dpi" + dpi + ".png"));
            view.SelectedIndex = view.FindStringExact("趋势样本");
            Check(rows.Items.Count == 6 && rows.Items[0].SubItems[3].Text == "L2", "trend sample table has actual source rows");
            view.SelectedIndex = view.FindStringExact("诊断");
            var missing = rows.Items.Cast<ListViewItem>().Single(row => row.Text == "缺值");
            missing.Selected = true;
            ((Button)Find(panel, "historian-locate")).PerformClick();
            WaitFor(() => details.Text.Contains("4  2026-11-30T09:01:00Z,Flow,,Good"), "historian diagnostic locates hashed raw source", true);
            file.Text = ufl;
            preview.PerformClick();
            WaitFor(() => view.Text == "UFL 定义" && rows.Items.Count == 2, "UFL inspection renders real definitions", true);
            Check(rows.Items[1].SubItems[3].Text == "L8", "UFL message filter shows its actual location");
            CaptureWindow(panel, Path.Combine(output, "historian-ufl-dpi" + dpi + ".png"));
        });
    }

    private static void CheckCommunicationUi(ReferenceWorkspace workspace, ProjectContext project, string output, uint dpi)
    {
        string head = "PointId,Protocol,Device,UnitId,Table,Offset,Width,NodeId,DataType,ByteOrder\r\n";
        string v1 = Path.Combine(project.Root, "communication-ui-r1.csv");
        string v2 = Path.Combine(project.Root, "communication-ui-r2.csv");
        string invalid = Path.Combine(project.Root, "communication-ui-invalid.csv");
        string modbus = "Pressure,Modbus TCP,Test rig,1,holding,0,2,,FLOAT32,CDAB\r\n";
        string opc = "Flow,OPC UA,Test rig,,,,,ns=2;s=Flow,Double,\r\n";
        File.WriteAllText(v1, head + modbus + opc);
        File.WriteAllText(v2, head + modbus.Replace("holding,0", "holding,14") + opc);
        File.WriteAllText(invalid, head + modbus.Replace("holding,0,2", "holding,65535,2"));
        UseDialog(Find(workspace, "communication-workbench-open"), "engineering-data-dialog", panel =>
        {
            var file = (TextBox)Find(panel, "communication-path");
            var version = (TextBox)Find(panel, "communication-input-version");
            var preview = (Button)Find(panel, "communication-preview");
            var add = (Button)Find(panel, "communication-commit");
            var rows = (ListView)Find(panel, "communication-records");
            var current = (ComboBox)Find(panel, "communication-current");
            var details = (TextBox)Find(panel, "communication-details");
            WaitFor(() => !Find(panel, "engineering-data-cancel").Enabled && details.Text.Contains("PointId"), "communication empty state loads", true);
            Check(file.CanSelect && file.Focus(), "communication source field is keyboard accessible");
            version.Text = "R1";
            file.Text = invalid;
            preview.PerformClick();
            WaitFor(() => details.Text.Contains("L2") && details.Text.Contains("65535"), "range error shows source row in the native preview", true);
            Check(!add.Enabled, "invalid communication preview blocks confirmation");
            file.Text = v1;
            preview.PerformClick();
            WaitFor(() => add.Enabled && rows.Items.Count == 2, "communication preview validates actual Modbus and OPC source", true);
            add.PerformClick();
            WaitFor(() => current.Text == "R1" && !Find(panel, "engineering-data-cancel").Enabled, "communication first revision persisted", true);
            rows.Items[0].Selected = true;
            ((Button)Find(panel, "communication-locate")).PerformClick();
            WaitFor(() => details.Text.Contains(modbus.Trim()), "communication opens hashed source excerpt", true);
            file.Text = v2;
            version.Text = "R2";
            preview.PerformClick();
            WaitFor(() => add.Enabled, "communication second preview", true);
            add.PerformClick();
            WaitFor(() => current.Text == "R2" && !Find(panel, "engineering-data-cancel").Enabled, "communication second revision persisted", true);
            Check(rows.Items.Count == 2 && rows.Items[1].SubItems[3].Text == "ns=2;s=Flow", "communication workbench lists canonical NodeId");
            rows.Items[1].Selected = true;
            Pump();
            CaptureWindow(panel, Path.Combine(output, "communication-register-dpi" + dpi + ".png"));
            ((Button)Find(panel, "communication-compare")).PerformClick();
            WaitFor(() => rows.Items.Count == 1 && rows.Items[0].SubItems[2].Text == "Offset", "communication diff shows changed offset", true);
            Check(rows.Items[0].SubItems[3].Text == "0 → 14", "communication diff identifies both field values");
            Check(rows.Columns[2].Text == "变更字段" && rows.Columns[3].Text == "旧值 → 新值",
                "communication diff labels field and value columns");
            CaptureWindow(panel, Path.Combine(output, "communication-diff-dpi" + dpi + ".png"));
        });
    }

    private static void VerifyThirdPartyDialog(Control entry, string output, uint dpi, string python)
    {
        var gateway = new McpGateway();
        string fixture = Path.GetFullPath("tools/v5-mcp-stdio-fixture.py");
        AiEnvironment.Select("network");
        var draft = gateway.SaveServer(a.Id, new McpServer { Name = "Acceptance stdio", Transport = "stdio",
            Address = python, Arguments = "\"" + fixture + "\"" });
        draft.Enabled = true;
        gateway.SaveServer(a.Id, draft);
        UseDialog(entry, "mcp-gateway-dialog", panel =>
        {
            var status = Find(panel, "mcp-operation-status");
            var discover = (Button)Find(panel, "mcp-discover");
            Check(discover.Visible && discover.Enabled, "third-party MCP entry and discover button are usable");
            discover.PerformClick();
            var tools = (ListBox)Find(panel, "mcp-discovered-tools");
            WaitFor(() => tools.Items.Count == 1 || status.Text.StartsWith("操作结束"), "native third-party stdio discovery", true);
            Check(tools.Items.Count == 1 && ((McpTool)tools.Items[0]).Name == "echo" && status.Text.Contains("发现完成") &&
                Find(panel, "mcp-call-receipt").Text.Contains("succeeded"),
                "third-party MCP dialog displays actual discovered tool and receipt");
            Check(!Find(panel, "mcp-invoke").Enabled && Find(panel, "mcp-allow-tool").Enabled, "manual call UI respects stored grant");
            CaptureWindow(panel, Path.Combine(output, "third-party-mcp-dpi" + dpi + ".png"));
            UseDialog(Find(panel, "mcp-register"), "mcp-registration-dialog", registration =>
            {
                Find(registration, "mcp-name").Text = "Registered from Windows UI";
                Find(registration, "mcp-address").Text = "https://fixture.invalid/mcp";
                ((Button)Find(registration, "mcp-save")).PerformClick();
            });
            bool recovered;
            Check(gateway.Servers(a.Id, out recovered).Any(item => item.Name == "Registered from Windows UI" && !item.Enabled),
                "registration form persists real disabled registration with no network access");
        });
    }

    private static void UseDialog(Control entry, string name, Action<Form> check, bool allowSelfClose = false, Action trigger = null)
    {
        Exception failure = null;
        bool opened = false;
        using (var timer = new System.Windows.Forms.Timer { Interval = 60 })
        {
            timer.Tick += delegate
            {
                var panel = Application.OpenForms.Cast<Form>().FirstOrDefault(form => form.Name == name && form.Visible);
                if (panel == null) return;
                timer.Stop();
                opened = true;
                try { Pump(); check(panel); }
                catch (Exception error) { failure = error; }
                finally { if ((!allowSelfClose || failure != null) && !panel.IsDisposed && panel.Visible) panel.Close(); }
            };
            timer.Start();
            var standardButton = entry as Button;
            if (trigger != null)
            {
                trigger();
                WaitFor(() => opened, "keyboard shortcut opens " + name, true);
            }
            else if (standardButton == null) Press(entry, Keys.Enter);
            else standardButton.PerformClick();
        }
        if (failure != null) throw failure;
        Check(opened, "dialog opened from " + entry.Name);
    }

    private static Control Find(Control rootControl, string name) { return rootControl.Controls.Find(name, true).Single(); }

    private static IEnumerable<Control> Descendants(Control rootControl)
    {
        return rootControl.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Descendants(child)));
    }

    private static object Field(object item, string name)
    {
        return item.GetType().GetField(name, Private).GetValue(item);
    }

    private static void Press(Control control, Keys key)
    {
        SendMessage(control.Handle, 0x0100, (IntPtr)key, IntPtr.Zero);
        SendMessage(control.Handle, 0x0101, (IntPtr)key, IntPtr.Zero);
    }

    private static void CaptureWindow(Form window, string path)
    {
        // PrintWindow can return success before a newly shown child control has painted.
        // Retry only an empty frame, on the original live window, without replaying UI actions.
        IntPtr handle = window.Handle;
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            if (window.IsDisposed || !window.Visible || !window.IsHandleCreated || window.Handle != handle)
                throw new InvalidOperationException("Capture window closed or changed: " + Path.GetFileName(path));
            if (attempt > 1) window.Refresh();
            using (var image = new Bitmap(window.Width, window.Height))
            {
                using (var graphics = Graphics.FromImage(image))
                {
                    var dc = graphics.GetHdc();
                    try { if (!PrintWindow(handle, dc, 2)) throw new IOException("Win32 PrintWindow failed."); }
                    finally { graphics.ReleaseHdc(dc); }
                }
                if (HasVisibleContent(image))
                {
                    image.Save(path, ImageFormat.Png);
                    return;
                }
            }
            Console.WriteLine("Empty PrintWindow frame {0}/3: {1}", attempt, Path.GetFileName(path));
            if (attempt < 3) Pump();
        }
        throw new InvalidDataException("Window capture appears blank after repaint: " + Path.GetFileName(path));
    }

    private static bool HasVisibleContent(Bitmap image)
    {
        // The corners and the middle of a mostly empty result list can be the same colour.
        // Look inside the window for repeated local contrast, excluding its border and shadow.
        int dx = Math.Max(2, image.Width / 160), dy = Math.Max(2, image.Height / 120);
        int edges = 0, lines = 0;
        for (int y = dy * 3; y < image.Height - dy * 3; y += dy)
        {
            int before = edges;
            var a = image.GetPixel(dx * 3, y);
            for (int x = dx * 4; x < image.Width - dx * 3; x += dx)
            {
                var b = image.GetPixel(x, y);
                if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) >= 72) edges++;
                a = b;
            }
            if (before != edges) lines++;
            if (lines >= 5 && edges >= 30) return true;
        }
        return false;
    }

    private static void Pump() { Application.DoEvents(); Thread.Sleep(45); Application.DoEvents(); }

    private static void WaitFor(Func<bool> ready, string name, bool ui)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(20);
        while (!ready() && DateTime.UtcNow < end) { if (ui) Pump(); else Thread.Sleep(25); }
        if (!ready()) throw new TimeoutException(name);
    }

    private static void ExpectFailure(Action action, string label)
    {
        try { action(); }
        catch (ArgumentException) { Check(true, label); return; }
        catch (InvalidDataException) { Check(true, label); return; }
        catch (InvalidOperationException) { Check(true, label); return; }
        catch (IOException) { Check(true, label); return; }
        catch (UnauthorizedAccessException) { Check(true, label); return; }
        Check(false, label);
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        passed++;
        Console.WriteLine("PASS " + label);
    }
}
