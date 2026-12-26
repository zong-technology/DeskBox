using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using DeskBox;
using DeskBox.Ai;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;

internal static class CandidateBAccept
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static int passed;

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
        Console.WriteLine("PASS " + name);
        passed++;
    }

    private static void Profile(string path)
    {
        AppPaths.DataDir = Store.DataDir = Directory.CreateDirectory(path).FullName;
    }

    public static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--writer")
        {
            Profile(args[1]);
            var store = new WorkspaceStore();
            string name = args[2];
            File.WriteAllText(AppPaths.File(name + ".ready"), store.Items.Count.ToString());
            if (!SpinWait.SpinUntil(() => File.Exists(AppPaths.File(name + ".go")), 20000)) return 2;
            int count = name == "A" || name == "B" ? 1 : 8;
            for (int i = 0; i < count; i++)
            {
                var folder = Directory.CreateDirectory(AppPaths.File(name + i));
                store.Add(folder.Name, folder.FullName, "PLC");
            }
            return 0;
        }

        var root = Path.Combine(Path.GetTempPath(), "deskbox-candidate-b-" + Guid.NewGuid().ToString("N"));
        try
        {
            Profile(Path.Combine(root, "processes"));
            Writers("A", "B", true);
            Writers("C", "D", false);
            CheckWrites();
            Profile(Path.Combine(root, "legacy"));
            CheckCompatibility();
            foreach (bool mixed in new[] { false, true })
            {
                Profile(Path.Combine(root, mixed ? "mixed" : "scoped"));
                CheckChat(mixed);
            }
            Profile(Path.Combine(root, "logs"));
            CheckLogs();
            Console.WriteLine("Candidate B: PASS " + passed + " / FAIL 0");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { Directory.Delete(root, true); }
    }

    private static Process Writer(string id)
    {
        var exe = Assembly.GetExecutingAssembly().Location;
        var args = "--writer \"" + AppPaths.DataDir + "\" " + id;
        if (Type.GetType("Mono.Runtime") != null)
        {
            args = "\"" + exe + "\" " + args;
            exe = Environment.GetEnvironmentVariable("MONO_EXECUTABLE") ?? "mono";
        }
        return Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
    }

    private static void Writers(string a, string b, bool ordered)
    {
        using (var first = Writer(a))
        using (var second = Writer(b))
        {
            Check(SpinWait.SpinUntil(() => File.Exists(AppPaths.File(a + ".ready")) &&
                File.Exists(AppPaths.File(b + ".ready")), 10000), "two writers loaded before release");
            File.WriteAllText(AppPaths.File(a + ".go"), "");
            if (ordered && !first.WaitForExit(15000)) throw new TimeoutException();
            File.WriteAllText(AppPaths.File(b + ".go"), "");
            Check(first.WaitForExit(15000) && second.WaitForExit(15000) && first.ExitCode == 0 && second.ExitCode == 0,
                "both processes completed");
        }
        var store = new WorkspaceStore();
        Check(store.Items.Select(p => p.Id).Distinct().Count() == (ordered ? 2 : 18) &&
            (ordered ? store.Current.Name == "B0" : store.Current.Name == "C7" || store.Current.Name == "D7"),
            ordered ? "stale writer retains both projects and selects B" : "overlapping batches retain all projects and last selection");
    }

    private static void CheckWrites()
    {
        var first = new WorkspaceStore();
        var second = new WorkspaceStore();
        string a = first.Items.Single(x => x.Name == "A0").Id;
        string b = first.Items.Single(x => x.Name == "B0").Id;
        first.SetCurrent(a);
        second.SetCurrent(b);
        first.SetCurrent(a);
        Check(new WorkspaceStore().Current.Id == a, "cached selection cannot suppress a switch after another writer");
        first.Update(a, "renamed", "PLC", "", "", "note");
        second.SetStageProgress(a, "PLC", 64);
        first.Touch(a);
        var read = new WorkspaceStore().Current;
        Check(read.Name == "renamed" && read.Notes == "note" && read.StageProgress["PLC"] == 64 && read.LastOpenedAt > 0,
            "independent changes on the same ID merge");
        first.Remove(b);
        second.Touch(b);
        Check(new WorkspaceStore().Items.All(x => x.Id != b), "stale touch cannot restore a deletion");
        File.Move(AppPaths.File("engineering-current.json"), AppPaths.File("selection.saved"));
        Directory.CreateDirectory(AppPaths.File("engineering-current.json"));
        bool partial = false;
        try { first.Add("partial", Directory.CreateDirectory(AppPaths.File("partial")).FullName, "PLC"); }
        catch (InvalidOperationException ex) { partial = ex.Message.Contains("项目已保存"); }
        Check(partial && new WorkspaceStore().Items.Count(x => x.Name == "partial") == 1,
            "selection failure reports an already published project");
    }

    private static void CheckCompatibility()
    {
        var folder = Directory.CreateDirectory(AppPaths.File("project")).FullName;
        string path = AppPaths.File("engineering-workspaces.json");
        File.WriteAllText(path, Json.ToJson(new object[] {
            new { Root = "", Hidden = "keep" },
            new { ProjectId = "historic", Root = folder + Path.DirectorySeparatorChar, Extra = new { Marker = "keep" } }
        }));
        File.WriteAllText(AppPaths.File("engineering-current.json"), Json.ToJson(new { CurrentId = "historic" }));
        var store = new WorkspaceStore();
        var same = store.Add("duplicate", folder, "PLC");
        Check(same.Id == "historic" && store.Items.Count == 1 && store.Context.CanAccessPath(folder),
            "legacy trailing separator cannot create a duplicate or exclude the project root");
        string volume = Path.GetPathRoot(folder);
        Check(ProjectContext.NormalizePath(volume) == volume && ProjectContext.Under(folder, volume), "volume root remains absolute");
        store.Touch(same.Id);
        store.Update(same.Id, "new", "PLC", "", "", "");
        store.SaveContext(same.Id, "FAT", folder, "", "", "1", "", false);
        store.SetArchived(same.Id, true);
        var rows = Json.Load<List<Dictionary<string, object>>>(path, null);
        Check(rows.Count == 2 && (string)rows[0]["Hidden"] == "keep" && (string)rows[1]["ProjectId"] == "historic" &&
            (string)((Dictionary<string, object>)rows[1]["Extra"])["Marker"] == "keep" && new WorkspaceStore().Current.Archived,
            "ordinary saves preserve extension data, hidden rows and ProjectId");
        var duplicate = Json.ToJson(new[] { new { Id = "A", Root = "one" }, new { Id = "a", Root = "two" } });
        File.WriteAllText(path, duplicate);
        bool failed = false;
        try { new WorkspaceStore(); } catch (InvalidDataException) { failed = true; }
        Check(failed && File.ReadAllText(path) == duplicate, "ambiguous existing IDs stop loading without rewriting");
        failed = false;
        try { store.Touch(same.Id); } catch (InvalidDataException) { failed = true; }
        Check(failed && File.ReadAllText(path) == duplicate, "write rechecks uniqueness after the initial load");
    }

    private static void CheckChat(bool mixed)
    {
        var projects = new WorkspaceStore();
        string root = Directory.CreateDirectory(AppPaths.File("A")).FullName;
        var a = projects.Add("A", root, "PLC");
        projects.SetCurrent("");
        var foreign = new ChatSession { Id = "private", ProjectId = a.Id, UpdatedAt = 100 };
        foreign.Messages.Add(new ChatMessage { Content = "PROJECT_ONLY" });
        Json.SaveAtomic(AppPaths.File("chats-projects.json"), new[] { foreign });
        if (mixed) Json.SaveAtomic(AppPaths.File("chats.json"), new[] { new ChatSession { Id = "global", UpdatedAt = 10 } });
        var chat = new ChatService(new Store(), null) { FileAccessEnabled = () => true,
            PermissionRoots = () => new List<string> { AppPaths.DataDir } };
        Check(chat.Sessions.Contains(chat.Current) && string.IsNullOrEmpty(chat.Current.ProjectId) &&
            (!mixed || chat.Current.Id == "global"), "cold start selects an unbound session, mixed history = " + mixed);
        chat.SetProjectContext(new WorkspaceStore().Context);
        var build = typeof(ChatService).GetMethod("BuildContext", Private);
        var prompt = (List<AiMessage>)build.Invoke(chat, new object[] { chat.Current, chat.Project, AgentIntent.Analysis });
        Check(prompt.All(m => !m.Content.Contains("PROJECT_ONLY") && !m.Content.Contains(root)) &&
            prompt[0].Content.Contains("先绑定项目"), "unbound prompt excludes private history and trusted parent");
        var history = (List<ChatSession>)typeof(ChatService).GetField("_sessions", Private).GetValue(chat);
        foreign = history.Single(x => x.Id == "private");
        typeof(ChatService).GetField("_current", Private).SetValue(chat, foreign);
        Check(!chat.Send("must not run", AgentIntent.Chat) && foreign.Messages.Count == 1, "send rejects stale foreign session");
        chat.SetProjectContext(null);
        Check(chat.Sessions.Contains(chat.Current), "same-context call repairs an invalid selection");
        string file = Path.Combine(root, "document.txt");
        File.WriteAllText(file, "LOCAL");
        Check(!chat.AttachPath(file) && !chat.AttachPath(root) && chat.Status.Contains("先绑定项目") &&
            chat.PendingFiles.Length == 0 && chat.AllowedRoots.Count == 0 && chat.AllowedFiles.Count == 0,
            "unbound picker grants neither files nor directories");
        var tools = (ToolContext)typeof(ChatService).GetMethod("CreateToolContext", Private)
            .Invoke(chat, new object[] { null, CancellationToken.None });
        string reason;
        Check(!ToolRegistry.IsAllowed(tools, file, out reason) && reason.Contains("先绑定项目") &&
            tools.AllowedRoots.Count == 0, "unbound tool denial explains the missing project");
        chat.AllowedFiles.Add(file);
        ((List<string>)typeof(ChatService).GetField("pendingFiles", Private).GetValue(chat)).Add(file);
        Check(!chat.Send("read", AgentIntent.Analysis) && chat.Status.Contains("先绑定项目") &&
            chat.Current.Messages.Count == 0 && chat.PendingFiles.Length == 1 && !chat.Busy, "stale attachment rejected before send");
        projects.SetCurrent(a.Id);
        chat.SetProjectContext(projects.Context);
        Check(chat.Current.Id == "private" && chat.PendingFiles.Length == 0 && chat.AttachPath(file),
            "binding restores only project history and allows fresh attachments");
    }

    private static void CheckLogs()
    {
        string[] samples = { "Bearer TEST_SAMPLE", "api_key=TEST_SAMPLE", "sk-TEST_SAMPLE", "{\"token\":\"TEST_SAMPLE\"}",
            "password=\"TEST_SAMPLE\"", "Authorization: Basic TEST_SAMPLE", "Bearer ABC+/TEST_SAMPLE==",
            "password='space TEST_SAMPLE, value'", "{\"access_token\":\"escaped\\\"TEST_SAMPLE\"}",
            "Authorization: bEaReR TEST_SAMPLE+/==", "Basic TEST_SAMPLE+/==" };
        var store = new Store();
        foreach (var sample in samples)
        {
            string safe = DeskBox.Core.AppLog.Redact(sample);
            Check(safe.Contains("***") && !safe.Contains("TEST_SAMPLE") && !safe.Contains("+/") &&
                safe == DeskBox.AppLog.Redact(sample), "common mask " + Array.IndexOf(samples, sample));
            DeskBox.Core.AppLog.Write("info", "sample", sample);
            DeskBox.AppLog.Write("info", "sample", sample);
            store.Log("info", "sample", sample);
            AiLog.Write("info", sample);
        }
        foreach (var file in new[] { "deskbox.log", "logs.jsonl" })
        {
            var lines = File.ReadAllLines(AppPaths.File(file));
            Check(lines.Length == samples.Length * 2 && lines.All(line => line.Contains("***") && !line.Contains("TEST_SAMPLE")),
                file + " masks every persisted sample through both writers");
        }
    }
}
