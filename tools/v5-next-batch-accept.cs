using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using DeskBox;
using DeskBox.Ai;
using DeskBox.AppServices;
using DeskBox.Automation;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.Fs;
using DeskBox.Shell;
using DeskBox.UI.Views;

internal static class NextBatchAccept
{
    private static int passed;
    private static string root;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
        passed++;
    }

    private static bool WriteFails(Action action)
    {
        try { action(); return false; }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    private static string Folder(string name)
    {
        return Directory.CreateDirectory(Path.Combine(root, name)).FullName;
    }

    public static int Main()
    {
        root = Path.Combine(Path.GetTempPath(), "deskbox-next-" + Guid.NewGuid().ToString("N"));
        try
        {
            AppPaths.DataDir = Store.DataDir = Folder("profile");
            AiEnvironment.Select("network");
            Persistence();
            Index();
            Projects();
            Records();
            Console.WriteLine("P0-D2 next: PASS " + passed + " / FAIL 0");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { Directory.Delete(root, true); }
    }

    private static void Persistence()
    {
        string path = AppPaths.File("state-test.json");
        Json.Save(path, "first");
        Json.SaveAtomic(path, "second", true);
        Check(Json.Load(path, "") == "second" && Json.Load(path + ".bak", "") == "first", "atomic replacement keeps previous JSON");
        bool failed = WriteFails(() => Json.WriteAtomic(path, stream => { stream.WriteByte(1); throw new IOException("fixture"); }));
        Check(failed && Json.Load(path, "") == "second", "mid-write exception preserves old destination");
        Check(WriteFails(() => Json.SaveAtomic(path, "third", createOnly: true)) && Json.Load(path, "") == "second",
            "create-only publication never overwrites");
        Check(WriteFails(() => Json.Save(Folder("blocked"), "value")), "Json.Save propagates a blocked publication");
        Check(!Directory.GetFiles(root, ".deskbox-*.tmp", SearchOption.AllDirectories).Any(), "failed writes clean sibling stages");
        Json.SaveTextAtomic(path, "中文", new UTF8Encoding(true));
        Check(File.ReadAllBytes(path).Take(3).SequenceEqual(Encoding.UTF8.GetPreamble()) && File.ReadAllText(path) == "中文",
            "CSV encoding keeps the UTF-8 BOM");
        string legacy = AppPaths.File("ai.json");
        Json.Save(legacy, new { endpoint = "http://127.0.0.1:1", model = "fixture", enabled = "1" });
        Directory.CreateDirectory(ProviderStore.DataFile);
        var providers = new ProviderStore();
        Check(File.Exists(legacy) && providers.Providers.Count == 0, "blocked provider migration retains source and rolls back memory");
        Check(WriteFails(() => providers.Add(new AiProvider { Name = "blocked" })) && providers.DefaultProvider == null,
            "failed provider add publishes no default");
        Directory.Delete(ProviderStore.DataFile);
        providers.Load();
        Check(!File.Exists(legacy) && new ProviderStore().DefaultProvider.Model == "fixture", "successful retry removes legacy source only after publication");
        File.WriteAllText(ProviderStore.DataFile + ".tmp", "untouched");
        var update = providers.DefaultProvider.Clone();
        update.Model = "new-model";
        providers.Update(update);
        Check(File.ReadAllText(ProviderStore.DataFile + ".tmp") == "untouched" && new ProviderStore().DefaultProvider.Model == "new-model",
            "provider replacement does not reuse fixed stages");
        File.Move(ProviderStore.DataFile, ProviderStore.DataFile + ".original");
        Directory.CreateDirectory(ProviderStore.DataFile);
        update.Model = "failed-update";
        Check(WriteFails(() => providers.Update(update)) && providers.DefaultProvider.Model == "new-model", "provider update rolls back on failure");
        Directory.Delete(ProviderStore.DataFile);
        File.Move(ProviderStore.DataFile + ".original", ProviderStore.DataFile);
        var city = new CityStore();
        Directory.CreateDirectory(city.FilePath);
        Check(WriteFails(() => city.SetCurrent(new CityInfo { Name = "fixture" })) && city.Current == null && city.Favorites.Count == 0,
            "failed city selection keeps previous state");
        var voice = new RealtimeVoiceSettingsStore();
        voice.Save(new RealtimeVoiceSettings { AssistantName = "Fixture" });
        Check(voice.Load().AssistantName == "Fixture", "voice configuration round-trips through atomic writer");
        var chat = new ChatService(new Store(), null);
        var original = chat.Current;
        var history = AppPaths.File("chats.json");
        File.Move(history, history + ".original");
        Directory.CreateDirectory(history);
        AiEnvironment.Select("local");
        Check(WriteFails(chat.ChangeEnvironment) && chat.Current == original && chat.Status.Contains("保存失败") &&
            !chat.Send("blocked", AgentIntent.Chat), "failed environment change keeps history and blocks mixed-context sends");
        AiEnvironment.Select("network");
        Directory.Delete(history);
        File.Move(history + ".original", history);
    }

    private static void Index()
    {
        string folder = Folder("A"), other = Folder("A-other"), excluded = Folder("A/excluded");
        var valid = Path.Combine(folder, "included.txt");
        File.WriteAllText(valid, "fixture");
        File.WriteAllText(Path.Combine(excluded, "ignored.txt"), "excluded");
        var roots = new List<string> { folder };
        var excludes = new List<string> { excluded };
        var config = AppPaths.File("search-roots.json");
        var disk = AppPaths.File("index.json");
        Json.Save(config, new SearchRootsConfig { Roots = roots, Excludes = excludes });
        Json.Save(disk, new SearchIndexFile { Roots = roots, Excludes = excludes, Entries = new List<SearchIndexRow> {
            new SearchIndexRow { P = valid, R = 0 }, new SearchIndexRow { P = Path.Combine(other, "foreign.txt"), R = 0 },
            new SearchIndexRow { P = Path.Combine(excluded, "ignored.txt"), R = 0 } } });
        var index = (FileIndex)Activator.CreateInstance(typeof(FileIndex), true);
        Check(index.Count == 1 && index.Search(new SearchQuery { Roots = roots }).Hits.Single().Entry.Path == valid,
            "cache rejects forged root numbers, sibling prefixes and excluded entries");
        File.Move(config, config + ".original");
        Directory.CreateDirectory(config);
        Check(WriteFails(() => index.Configure(new List<string> { other }, excludes)) && index.Roots.Single() == folder && index.Count == 1,
            "failed index configuration preserves the working snapshot");
        Directory.Delete(config);
        File.Move(config + ".original", config);
        File.WriteAllText(disk + ".tmp", "untouched");
        index.Rebuild();
        Check(SpinWait.SpinUntil(() => !index.IsIndexing, 10000) && File.ReadAllText(disk + ".tmp") == "untouched" &&
            Json.Load<SearchIndexFile>(disk, null).Entries.All(e => !e.P.Contains("ignored")), "index replacement keeps unrelated temporary files");
        File.Move(disk, disk + ".original");
        Directory.CreateDirectory(disk);
        index.Rebuild();
        Check(SpinWait.SpinUntil(() => !index.IsIndexing, 10000) && index.Count > 0 && index.Message.Contains("保存失败"),
            "background index reports failed publication and retains in-memory results");
        Directory.Delete(disk);
        File.Move(disk + ".original", disk);
    }

    private static void Projects()
    {
        var projects = new WorkspaceStore();
        var a = projects.Add("A", Folder("A"), "PLC");
        var file = Path.Combine(a.Root, "included.txt");
        var context = new ToolContext { Projects = projects, AllowedRoots = new List<string> { root } };
        string error;
        Check(!ToolRegistry.IsAllowed(context, file, out error) && error.Contains("先绑定项目"), "global trusted parent never authorizes unbound tool access");
        var result = MobileAiRunner.Execute("fs.search", Json.ToJson(new { root = a.Root, keyword = "included" }), context);
        Check(!result.Ok && !result.Output.Contains("included.txt"), "unbound mobile tool envelope cannot list files");
        context.Project = projects.Context;
        Check(ToolRegistry.IsAllowed(context, file, out error) && !context.Project.AllowExternalAi &&
            !context.Project.PermitsModel(new AiProvider { BaseUrl = "https://example.invalid" }), "bound access and external model default");
        var b = projects.Add("B", Folder("A/B"), "PLC");
        var nested = Path.Combine(b.Root, "nested.txt");
        File.WriteAllText(nested, "B");
        Check(!ToolRegistry.IsAllowed(context, nested, out error), "new nested project invalidates previous authorization snapshot");
        projects.SetCurrent(a.Id);
        context.Project = projects.Context;
        Check(!ToolRegistry.IsAllowed(context, nested, out error) && ToolRegistry.IsAllowed(context, file, out error),
            "trusted ancestor cannot cross project boundary");
        context.AllowedRoots.Clear();
        context.AllowedFiles.Add(file);
        Check(ToolRegistry.IsAllowed(context, file, out error) &&
            ToolRegistry.IsAllowed(context, Path.Combine(a.Root, "INCLUDED.txt"), out error) == (Path.DirectorySeparatorChar == '\\'),
            "exact grants respect platform path comparison");
        context.AllowedFiles.Add(a.Root);
        Check(!ToolRegistry.IsAllowed(context, a.Root, out error), "file-only grant cannot become directory access");
        var store = new Store();
        context.Store = store;
        var created = ToolRegistry.Instance.Invoke("task.create", new Dictionary<string, string> { { "title", "PRIVATE_TITLE" } }, context);
        Check(created.Ok && store.Tasks.Single().Title == "PRIVATE_TITLE" && !File.ReadAllText(AppPaths.File("logs.jsonl")).Contains("PRIVATE_TITLE"),
            "task retains title while log records ID");
        Json.Save(AppPaths.File("chats.json"), new[] { new { Id = "old", Messages = new[] { new { Content = "OLD" } } } });
        var old = AppPaths.File("chats-projects.json");
        Json.Save(old, new object[] { new { Id = "orphan", Messages = new[] { new { Content = "PRIVATE" } }, Extra = 42 },
            new ChatSession { Id = "owned", ProjectId = a.Id } });
        var chat = new ChatService(new Store(), null);
        Check(chat.Current.Id == "old" && chat.Current.ContainsValidationData && AgentRuntime.ModelRestriction(
            new AiProvider { BaseUrl = "https://example.invalid" }, "model", null, chat.Current.ContainsValidationData, "network").Length > 0,
            "legacy chat without project provenance is local-only");
        Check(chat.Sessions.All(s => s.Id != "orphan") && chat.Current.Messages.Single().Content == "OLD", "unassigned project history never enters global chat");
        chat.SetProjectContext(context.Project);
        chat.Save();
        Check(chat.Current.Id == "owned" && chat.Sessions.Count == 1 && File.ReadAllText(old).Contains("PRIVATE") &&
            File.ReadAllText(old).Contains("Extra") && !File.ReadAllText(AppPaths.File("chats.json")).Contains("PRIVATE"),
            "orphan and extension data survive saves only in scoped file");
        chat.SetProjectContext(null);
        chat.PermissionRoots = () => new List<string> { root };
        chat.Send("查找：included");
        Check(SpinWait.SpinUntil(() => !chat.Busy, 10000) && chat.Current.Messages.Last().Error.Contains("先绑定项目"),
            "unbound local search does not return indexed file names");
        var drafts = new TiaRequirementDrafts();
        drafts.Save(context.Project, false, "A-only");
        Check(drafts.Read(projects.ContextFor(b.Id), false) == "" && drafts.Read(context.Project, true) == "" &&
            drafts.Read(context.Project, false) == "A-only", "PLC drafts remain isolated by ID and AI mode");
    }

    private static void Records()
    {
        string parent = Folder("work");
        var shell = new ShellFileOperationService();
        Check(!shell.CreateFolder(parent, "../escape").Ok && !shell.CreateTextFile(parent, "..\\escape.txt").Ok &&
            !shell.CreateTextFile(parent, Path.Combine(root, "escape.txt")).Ok && !Directory.Exists(Path.Combine(root, "escape")) &&
            !File.Exists(Path.Combine(root, "escape.txt")), "shell rejects traversal and rooted names");
        Check(shell.CreateTextFile(parent, "note").Ok && shell.CreateTextFile(parent, "note").Ok &&
            File.Exists(Path.Combine(parent, "note (2).txt")), "ordinary create and conflict resolution still work");
        var store = new Store();
        var engine = new WorkflowEngine(store);
        var legacy = engine.Add("rename", "manual", 0);
        legacy.Actions.Add(new WorkflowStep { Type = "rename", Params = new Dictionary<string, string> {
            { "root", parent }, { "pattern", "note.txt" }, { "find", "note" }, { "replace", "../escape" } } });
        var run = engine.Run(legacy.Id, false);
        Check(!run.Ok && run.Affected == 0 && File.Exists(Path.Combine(parent, "note.txt")) && !File.Exists(Path.Combine(root, "escape.txt")),
            "workflow rejects traversal with a failed result");
        legacy.Actions[0].Type = "backup";
        File.WriteAllText(Path.Combine(parent, "note.txt"), "one");
        var first = engine.Run(legacy.Id, false);
        File.WriteAllText(Path.Combine(parent, "note.txt"), "two");
        var second = engine.Run(legacy.Id, false);
        Check(first.Ok && second.Ok && Directory.GetFiles(AppPaths.BackupDir, "note.txt", SearchOption.AllDirectories)
            .Select(File.ReadAllText).OrderBy(s => s).SequenceEqual(new[] { "one", "two" }), "same-name workflow backups preserve both versions");

        string secret = "Cookie: session=MUST_HIDE; more=MUST_HIDE\r\nhttps://user:MUST_HIDE@example.invalid/?key=MUST_HIDE&sig=MUST_HIDE";
        string basic = "Authorization: Basic MUST_HIDE+/==";
        Check(!AiClient.Sanitize(basic).Contains("MUST_HIDE") && !AiClient.Sanitize(basic).Contains("+/") &&
            !DeskBox.AppLog.Redact(secret).Contains("MUST_HIDE"), "HTTP and AI diagnostics remove full credentials");
        var csv = RecordsView.ExportCsv(new[] { new LogEntry { Action = basic, Message = secret }, new LogEntry { Message = "=2+3" } });
        Check(!csv.Contains("MUST_HIDE") && csv.Contains("***") && csv.Contains("'=2+3"), "legacy CSV masks cells and preserves formula escaping");
        var notices = new NotificationStore(store);
        string received = "";
        engine.Notify = (title, text) => { received = text; notices.Publish(title, text, "automation", "fixture"); };
        var wf = engine.Add("notify", "manual", 0);
        wf.UseNodes = true;
        wf.Nodes.Add(new WorkflowNode { Kind = "notify", Params = new Dictionary<string, string> { { "text", "PRIVATE_BODY" } } });
        run = engine.RunV2(wf.Id, false);
        Check(run.Ok && received == "PRIVATE_BODY" && notices.Items.Single().Message == received, "notification receives original business content");
        string receipts = AppPaths.File("workflow-runs.jsonl");
        Check(!Json.ToJson(run).Contains("PRIVATE_BODY") && !File.ReadAllText(receipts).Contains("PRIVATE_BODY") &&
            !File.ReadAllText(AppPaths.File("logs.jsonl")).Contains("PRIVATE_BODY"), "receipt and operational log omit notification body");
        File.Move(receipts, receipts + ".original");
        Directory.CreateDirectory(receipts);
        run = engine.RunV2(wf.Id, true);
        Check(run.ReceiptState == "failed" && run.Message.Contains("未能保存"), "failed receipt append is visible independently of execution");
    }
}
