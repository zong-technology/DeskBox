using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeskBox.Ai;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Data;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Sync;

internal static class V5RuntimeAccept
{
    private static readonly CancellationToken None = CancellationToken.None;
    private const string FixtureToken = "fixture-http-bearer";
    private const string PrivateValue = "fixture-arguments-not-for-receipts";
    private const string Calc = "{\"name\":\"eng.scale_4_20\",\"args\":{\"mA\":12,\"low\":0,\"high\":100}}";
    private static int checks;

    public static int Main(string[] args)
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "deskbox-v5-runtime-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);
        try
        {
            AppPaths.DataDir = DeskBox.Store.DataDir = sandbox;
            AiEnvironment.Select("network");
            using (var fixture = new Fixture())
            {
                TestAgent(sandbox, fixture);
                TestMcp(sandbox, fixture, args);
                TestEngineeringAgent(Path.Combine(sandbox, "agent-alpha3"), fixture);
                Environment.SetEnvironmentVariable("DESKBOX_DOCUMENT_PYTHON", args[0]);
                TestRecoveryAgent(Path.Combine(sandbox, "agent-recovery"), fixture);
                fixture.AssertHealthy();
            }
            Console.WriteLine("PASS " + checks + " checks with loopback HTTP/SSE and a separate stdio fixture.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { Directory.Delete(sandbox, true); }
    }

    private static void TestAgent(string root, Fixture fixture)
    {
        var store = new AgentTaskStore(root);
        var agent = new AgentRuntime(store);
        var projectStore = new WorkspaceStore();
        var folder = Directory.CreateDirectory(Path.Combine(root, "project")).FullName;
        var project = projectStore.Add("A", folder, "PLC");
        projectStore.SetCurrent(project.Id);
        var scope = projectStore.Context;
        var model = new AiProvider { Id = "fixture", Model = "multi", BaseUrl = fixture.Base + "/v1", TimeoutMs = 2000, MaxRetries = 0 };
        var recorded = new List<AiMessage> { new AiMessage { Content = "fixture-model-input" } };
        var reports = new List<ToolResult>();
        var request = new AgentRunRequest
        {
            Project = scope, SessionId = "fixture-session", Text = "fixture question", Provider = model,
            BuildPrompt = () => new AiChatRequest { Messages = recorded.ToList() },
            CreateToolContext = token => new ToolContext { Project = scope, Cancellation = token }
        };
        var phases = new List<AgentRunPhase>();
        var run = agent.Run(request, None, progress: task => phases.Add(AgentRunStatus.Phase(task)), toolResult: (name, result) =>
        {
            reports.Add(result);
            recorded.Add(new AiMessage { Content = result.Output });
        });
        Check(run.State == "succeeded" && run.Steps.Select(step => step.Kind).SequenceEqual(new[] { "model.stream", "tool.call", "model.stream" }),
            "model → real local tool → model phases are journaled");
        Check(phases.Where(phase => phase != AgentRunPhase.Running).SequenceEqual(new[] { AgentRunPhase.ModelRequest,
            AgentRunPhase.ToolRequest, AgentRunPhase.ModelRequest, AgentRunPhase.Completed }),
            "the shared run view reports only recorded steps, without inferred planning or analysis");
        Check(reports.Count == 1 && reports[0].Ok && reports[0].Output.Contains("工程值=50") && fixture.AgentSawTool,
            "registered calculator output reached the second real HTTP request");
        Check(run.Steps[2].HttpStatus == 200 && run.Steps[2].InputTokens == 11 &&
            run.Steps[2].OutputTokens == 3 && run.Steps[2].StreamedText && run.Steps[2].TerminalFrame, "verified stream and provider-reported usage");
        Check(store.List(scope.Id, "network").Single().SessionId == "fixture-session" &&
            store.List("other-project", "network").Count == 0 && store.List(scope.Id, "local").Count == 0,
            "agent history is scoped by stable project and environment");
        Check(AgentRuntime.ProbeModel(model, None).Ok, "probe verifies text deltas and completion over HTTP");

        request.BuildPrompt = null;
        model.Model = "incomplete";
        reports.Clear();
        run = agent.Run(request, None, toolResult: (name, result) => reports.Add(result));
        Check(run.State == "failed" && run.ErrorKind == "protocol" && reports.Count == 0 && run.Steps[0].OutputCharacters > 0,
            "unterminated model stream keeps the text and never executes its tool request");

        model.Model = "denied";
        string target = Path.Combine(folder, "no-write.txt");
        fixture.WriteTarget = target;
        bool observedApproval = false;
        request.ConfirmTool = (name, text) =>
        {
            var awaiting = store.List(scope.Id, "network").First();
            observedApproval = awaiting.State == "awaiting_approval" && awaiting.Steps.Last().State == "awaiting_approval" &&
                AgentRunStatus.Phase(awaiting) == AgentRunPhase.AwaitingApproval &&
                AgentRunStatus.Phase(awaiting, true) == AgentRunPhase.CancellationRequested;
            return false;
        };
        request.BuildPrompt = () => new AiChatRequest { Messages = recorded.ToList() };
        recorded.Clear();
        recorded.Add(new AiMessage { Content = "request" });
        run = agent.Run(request, None, toolResult: (name, result) => recorded.Add(new AiMessage { Content = "denied-result" }));
        Check(run.State == "partial" && run.Steps.Any(step => step.ErrorKind == "permission") && !File.Exists(target),
            "a denied tool stays denied even if the model writes a final answer");
        Check(observedApproval && AgentRunStatus.Phase(store.Find(run.Id, scope.Id, "network"), true) == AgentRunPhase.Partial,
            "approval is persisted live and the final exact-ID receipt remains partial after denial");
        request.BuildPrompt = null;

        model.Model = "retry";
        model.MaxRetries = 1;
        run = agent.Run(request, None);
        Check(run.State == "succeeded" && run.Steps[0].Attempts == 2 && fixture.RetryRequests == 2, "finite retry counts the actual model requests");

        var responses = model.Clone();
        responses.Protocol = "openai-responses";
        responses.Model = "responses";
        request.Provider = responses;
        run = agent.Run(request, None);
        Check(run.State == "succeeded" && run.Steps[0].InputTokens == 8 && run.Steps[0].OutputTokens == 2,
            "Responses protocol uses its native endpoint, text event and usage fields");
        request.Provider = model;

        model.MaxRetries = 0;
        model.Model = "large";
        run = agent.Run(request, None);
        Check(run.ErrorKind == "response_limit" && run.Steps[0].OutputCharacters > 0, "large model response is bounded and classified");

        model.Model = "silent";
        model.TimeoutMs = 1000;
        using (var cancellation = new CancellationTokenSource())
        {
            fixture.ModelWaiting.Reset();
            var pending = Task.Run(() => agent.Run(request, cancellation.Token));
            Check(fixture.ModelWaiting.Wait(3500), "active model network request reached the loopback endpoint");
            Check(store.List(scope.Id, "network").First().State == "running", "active lease is visible during the network operation");
            cancellation.Cancel();
            Check(pending.Wait(5000) && pending.Result.State == "cancelled", "cancellation aborts the live HTTP stream");
        }
        fixture.ModelWaiting.Reset();
        run = agent.Run(request, None);
        Check(run.State == "failed" && run.ErrorKind == "timeout", "configured idle timeout is reported on a live HTTP request");

        request.Text = "工具 " + Calc;
        run = agent.Run(request, None);
        Check(run.State == "succeeded" && run.Mode == "local" && run.Steps[0].Kind == "local.tool",
            "explicit deterministic tool lowers to the local path with a model configured");
        string currentId = run.Id;
        string path = Directory.GetFiles(Path.Combine(root, "agent-tasks"), currentId + ".json", SearchOption.AllDirectories).Single();
        File.WriteAllText(path, "broken");
        Check(new AgentTaskStore(root).List(scope.Id, "network").Any(item => item.Id == currentId && item.State == "interrupted"),
            "corrupt running receipt is projected as interrupted from its atomic previous snapshot");
        File.Delete(path);
        Check(new AgentTaskStore(root).List(scope.Id, "network").Any(item => item.Id == currentId), "missing main record is recovered from the backup");
        Check(!Directory.GetFiles(Path.Combine(root, "agent-tasks"), "*.json*", SearchOption.AllDirectories)
            .Any(file => File.ReadAllText(file).Contains("fixture-model-input")), "agent receipts omit prompts and tool bodies");
        Check(new AgentTaskStore(root).List(scope.Id, "network", 2).Count == 2, "history query respects its result bound");

        request.Provider = null;
        request.Text = "工具 {\"name\":\"fs.write\",\"args\":{}}";
        run = agent.Run(request, None);
        Check(run.State == "failed" && run.Mode == "local", "no-provider mode rejects an unapproved tool command");
        request.Project = null;
        request.CreateToolContext = null;
        request.Text = "find a file";
        run = agent.Run(request, None);
        Check(run.State == "failed" && run.Mode == "local", "no-provider mode refuses unbound file search without roots");
        Throws<ArgumentException>(() => agent.Run(new AgentRunRequest(), None), "blank agent request rejected");
    }

    private static void TestRecoveryAgent(string root, Fixture fixture)
    {
        AppPaths.DataDir = DeskBox.Store.DataDir = root;
        var workspace = new WorkspaceStore();
        var first = workspace.Add("Recovery A", Directory.CreateDirectory(Path.Combine(root, "A")).FullName, "Local");
        var second = workspace.Add("Recovery B", Directory.CreateDirectory(Path.Combine(first.Root, "B")).FullName, "Local");
        workspace.SetCurrent(first.Id);
        var project = workspace.Context;
        var store = new AgentTaskStore(root);
        var runtime = new AgentRuntime(store);
        var model = new AiProvider { Id = "recovery-fixture", Model = "plain-recovery", BaseUrl = fixture.Base + "/v1", TimeoutMs = 2600, MaxRetries = 0 };
        var request = new AgentRunRequest { Project = project, SessionId = "recovery-session", Text = "fixture task", Provider = model,
            Intent = AgentIntent.Task, CreateToolContext = token => new ToolContext { Project = project, Cancellation = token } };
        var task = runtime.Run(request, None);
        Check(task.State == "failed" && task.ErrorKind == "no_tool" && task.Steps.Single().Kind == "model.stream",
            "task mode does not count a model-only reply as an executed task");
        model.Model = "denied";
        request.Intent = AgentIntent.Chat;
        request.ConfirmTool = (name, details) => { throw new InvalidOperationException("Chat must never request model tool permission."); };
        task = runtime.Run(request, None);
        Check(task.State == "failed" && task.ErrorKind == "permission" && task.Steps.Single().Kind == "model.stream" && !File.Exists(fixture.WriteTarget),
            "day-to-day chat refuses a model-requested tool without presenting confirmation");
        request.Intent = AgentIntent.Analysis;
        request.BuildPrompt = () => new AiChatRequest { Messages = new List<AiMessage> { new AiMessage { Content = "denied-result" } } };
        var modelCalls = new List<ToolResult>();
        request.BuildPrompt = () => new AiChatRequest { Messages = new List<AiMessage> { new AiMessage { Content = modelCalls.Count == 0 ? "plan" : "denied-result" } } };
        task = runtime.Run(request, None, toolResult: (name, result) => modelCalls.Add(result));
        Check(task.State == "partial" && modelCalls.Single().ErrorKind == "" && task.Steps.Any(step => step.ErrorKind == "permission") && !File.Exists(fixture.WriteTarget),
            "analysis mode rejects a write path even if the model streams a follow-up reply");

        string path = Path.Combine(first.Root, "readme.txt"), foreign = Path.Combine(second.Root, "readme.txt");
        File.WriteAllText(path, "RECOVERY-ATTACHMENT-001\nsource line two", new UTF8Encoding(false));
        File.WriteAllText(foreign, "foreign body marker", new UTF8Encoding(false));
        request.Attachments = new[] { path, foreign };
        request.BuildPrompt = null;
        request.Provider = null;
        request.CreateToolContext = token => new ToolContext { Project = project, Cancellation = token,
            AllowedFiles = new List<string> { path, foreign }, FileAccessEnabled = () => true };
        var attachments = new List<ToolResult>();
        task = runtime.Run(request, None, toolResult: (name, result) => attachments.Add(result));
        Check(task.State == "partial" && task.ErrorKind == "permission" && attachments[0].Ok &&
            attachments[0].Output.Contains("[行 1] RECOVERY-ATTACHMENT-001") && attachments[0].Output.Contains("SHA256=") &&
            !attachments[1].Ok && !attachments[1].Error.Contains("foreign body marker"),
            "offline attachment loads the exact authorized bytes, cites the source, and rejects a nested project");
        Check(store.Find(task.Id, first.Id, "network").Steps.All(step => step.Kind == "attachment.read") &&
            store.Find(task.Id, second.Id, "network") == null && store.Find(task.Id, first.Id, "local") == null,
            "attachment receipt is scope-bound and distinguishable from filename search and model analysis");

        request.Attachments = new[] { foreign, path };
        var readStatus = new List<string>();
        var phases = new List<AgentRunPhase>();
        task = runtime.Run(request, None, status: readStatus.Add, progress: snapshot => phases.Add(AgentRunStatus.Phase(snapshot)));
        Check(task.State == "partial" && readStatus[0].EndsWith("1/2") && readStatus[1].EndsWith("2/2") &&
            phases.Count(phase => phase == AgentRunPhase.Retrieving) == 2 && phases.Last() == AgentRunPhase.Partial,
            "a denied first file advances the real input position without counting it as a successful read");

        request.Attachments = new[] { path };
        request.Provider = new AiProvider { Id = "unapproved", BaseUrl = "https://denied.invalid/v1", Model = "unapproved" };
        request.AnalyzeAttachments = true;
        task = runtime.Run(request, None);
        Check(task.State == "succeeded" && task.Mode == "local" && task.Steps.Count == 1,
            "an external provider does not receive an explicitly attached document");
        request.Provider = model;
        model.Model = "r1-local-analysis";
        task = runtime.Run(request, None);
        Check(task.State == "succeeded" && task.Model == model.Model && fixture.SawAttachment &&
            task.Steps.Select(step => step.Kind).SequenceEqual(new[] { "attachment.read", "model.stream" }),
            "opt-in loopback model analysis follows a real attachment read with source citation");

        var chats = new ChatService(new DeskBox.Store(), null) { FileAccessEnabled = () => true };
        chats.SetProjectContext(project);
        string session = chats.Current.Id;
        Check(chats.AttachPath(path) && chats.Send("read excerpt", AgentIntent.Analysis) && SpinWait.SpinUntil(() => !chats.Busy, 10000),
            "chat connects an attachment send to a real local Agent run");
        string taskId = chats.Current.Messages.Single(message => message.Role == "user").AgentTaskId;
        var recovered = new ChatService(new DeskBox.Store(), null);
        recovered.SetProjectContext(project);
        Check(recovered.Current.Id == session && recovered.Current.Messages.First().AgentTaskId == taskId &&
            recovered.ReadAgentTask(taskId, session, first.Id, "network").State == "succeeded" &&
            recovered.ReadAgentTask(taskId, "foreign-session", first.Id, "network") == null,
            "restart restores the exact task ID for the owning conversation");
        workspace.SetCurrent(second.Id);
        recovered.SetProjectContext(workspace.Context);
        Check(recovered.ReadAgentTask(taskId, session, first.Id, "network") == null &&
            recovered.ListAgentTasks(first.Id, "network").Count == 0 && recovered.LatestProjectTask == null,
            "the task history service refuses stale project arguments after a scope change");
        TestCancellationRequest(chats, taskId);
    }

    private static void TestCancellationRequest(ChatService chat, string priorId)
    {
        using (var started = new ManualResetEventSlim(false))
        using (var resume = new ManualResetEventSlim(false))
        {
            var previous = chat.ActiveTask;
            Action observe = delegate
            {
                if (AgentRunStatus.Phase(chat.ActiveTask, chat.CancellationPending) != AgentRunPhase.Executing) return;
                started.Set();
                resume.Wait(10000);
            };
            chat.AgentTaskChanged += observe;
            string id;
            try
            {
                Check(chat.Send("工具 " + Calc, AgentIntent.Task) && started.Wait(5000), "live local step is published after persistence");
                var current = chat.ActiveTask;
                id = current.Id;
                var wrongSession = Json.FromJson<AgentTask>(Json.ToJson(current));
                wrongSession.SessionId = "foreign";
                Check(previous.Id == priorId && id != priorId && !chat.TryCancelAgentTask(previous) &&
                    !chat.TryCancelAgentTask(wrongSession) && !chat.CancellationPending && chat.CanCancelAgentTask(current),
                    "stale and wrong-session receipts cannot cancel another run");
                Check(chat.TryCancelAgentTask(current) && !chat.TryCancelAgentTask(current) && chat.CancellationPending &&
                    chat.Status == "正在请求取消" && AgentRunStatus.Phase(chat.ActiveTask, true) == AgentRunPhase.CancellationRequested &&
                    chat.ReadAgentTask(id, current.SessionId, current.ProjectId, current.Environment).State == "running",
                    "requesting cancellation cannot manufacture a cancelled journal entry or trigger a duplicate request");
            }
            finally
            {
                chat.AgentTaskChanged -= observe;
                resume.Set();
            }
            Check(SpinWait.SpinUntil(() => !chat.Busy, 5000) && chat.Status == "已取消" && !chat.CancellationPending &&
                chat.ActiveTask.Id == id && AgentRunStatus.Phase(chat.ActiveTask) == AgentRunPhase.Cancelled &&
                chat.ActiveTask.Steps.Single().State == "cancelled" && !chat.CanCancelAgentTask(chat.ActiveTask),
                "the cancellation receipt is terminal only after the worker exits its real step");
        }
    }

    private static void TestMcp(string root, Fixture fixture, string[] args)
    {
        var gateway = new McpGateway(root);
        bool recovered;
        Check(gateway.Servers("A", out recovered).Count == 0 && !recovered, "first-run MCP registry is empty");
        var server = gateway.SaveServer("A", new McpServer
        {
            Name = "HTTP fixture", Address = fixture.Base + "/mcp", TimeoutMs = 1500, Enabled = true
        });
        Check(!server.Enabled && gateway.Discover("A", server.Id, "", None).Receipt.State == "denied" && fixture.Initializes == 0,
            "new registry is disabled and the deny occurs before network");
        Throws<ArgumentException>(() => gateway.SaveServer("A", new McpServer { Name = "invalid", Address = "http://example.invalid/mcp" }),
            "cleartext non-loopback MCP registration is rejected");
        Throws<ArgumentException>(() => gateway.SaveServer("A", new McpServer { Name = "invalid", Address = fixture.Base + "/mcp?token=x" }),
            "credential query is rejected");
        server.Enabled = true;
        var stale = server;
        server = gateway.SaveServer("A", server);
        Throws<InvalidOperationException>(() => gateway.SaveServer("A", stale), "stale registration update is rejected");
        Throws<UnauthorizedAccessException>(() => gateway.Discover("B", server.Id, FixtureToken, None), "cross-project discovery denied");
        Check(gateway.Servers("B", out recovered).Count == 0 && gateway.Servers("", out recovered).Count == 0,
            "cross-project registry is empty");
        Check(gateway.Discover("A", server.Id, "invalid", None).Receipt.ErrorKind == "auth", "HTTP 401 classified");
        var result = gateway.Discover("A", server.Id, FixtureToken, None);
        var catalog = result.Catalog;
        Check(result.Receipt.State == "succeeded" && catalog.ProtocolVersion == "2025-06-18" && catalog.Tools.Count == 2 &&
            catalog.Tools.Any(tool => tool.Name == "echo" && tool.InputSchema.Contains("properties")) && fixture.SawSession, "real paginated schema discovery over JSON and SSE");
        Check(fixture.Deletes > 0, "HTTP session close reached the loopback server");

        result = gateway.Invoke("A", server.Id, "echo", "{}", true, FixtureToken, None);
        Check(result.Receipt.State == "denied" && !result.Receipt.Dispatched && fixture.Calls == 0,
            "discovered tool remains blocked until explicit grant");
        Throws<UnauthorizedAccessException>(() => gateway.SetToolGrant("A", catalog, "write", true), "explicit mutating tool hints block grants");
        Throws<UnauthorizedAccessException>(() => gateway.SetToolGrant("B", catalog, "echo", true), "other project cannot grant tools");
        gateway.SetToolGrant("A", catalog, "echo", true);
        result = gateway.Invoke("A", server.Id, "echo", "{}", false, FixtureToken, None);
        Check(result.Receipt.State == "denied" && fixture.Calls == 0, "stored grant alone cannot dispatch a call");
        result = gateway.Invoke("A", server.Id, "echo", "[]", true, FixtureToken, None);
        Check(result.Receipt.ErrorKind == "arguments" && fixture.Calls == 0, "non-object JSON rejected before dispatch");

        fixture.ReorderSchema = true;
        string arguments = Json.ToJson(new { text = PrivateValue });
        result = gateway.Invoke("A", server.Id, "echo", arguments, true, FixtureToken, None);
        Check(result.Receipt.State == "succeeded" && result.Receipt.Dispatched && fixture.Calls == 1 &&
            result.Output.Contains(PrivateValue) && result.Receipt.HttpStatus == 200, "verified result and receipt for one actual call");
        Check(!Directory.GetFiles(Path.Combine(root, "mcp-gateway"), "*", SearchOption.AllDirectories)
            .Any(path => File.ReadAllText(path).Contains(PrivateValue) || File.ReadAllText(path).Contains(FixtureToken)),
            "MCP persistence excludes arguments, raw result and bearer token");

        fixture.SchemaDrift = true;
        result = gateway.Invoke("A", server.Id, "echo", "{}", true, FixtureToken, None);
        Check(result.Receipt.State == "denied" && fixture.Calls == 1 && !result.Receipt.Dispatched,
            "fresh discovered schema drift invalidates old authorization");
        gateway.SetToolGrant("A", result.Catalog, "echo", true);
        fixture.CallMode = "tool-error";
        result = gateway.Invoke("A", server.Id, "echo", arguments, true, FixtureToken, None);
        Check(result.Receipt.ErrorKind == "tool_error" && !result.Receipt.OutcomeUnknown() && result.Output.Contains(PrivateValue), "tool error flag does not yield a success receipt");
        fixture.CallMode = "rpc-error";
        result = gateway.Invoke("A", server.Id, "echo", arguments, true, FixtureToken, None);
        Check(result.Receipt.ErrorKind == "rpc" && !result.Receipt.OutcomeUnknown() && result.Receipt.RpcCode == -32602, "real JSON-RPC error has numeric receipt code");

        using (var cancel = new CancellationTokenSource())
        {
            fixture.CallWaiting.Reset();
            fixture.CallMode = "stall";
            var pending = Task.Run(() => gateway.Invoke("A", server.Id, "echo", arguments, true, FixtureToken, cancel.Token));
            Check(fixture.CallWaiting.Wait(4000), "call dispatch reached the HTTP fixture before cancellation");
            Throws<InvalidOperationException>(() => gateway.Discover("A", server.Id, FixtureToken, None), "per-server active operation rejects concurrent handshake");
            cancel.Cancel();
            Check(pending.Wait(4000) && pending.Result.Receipt.State == "cancelled" && pending.Result.Receipt.Dispatched &&
                pending.Result.Receipt.OutcomeUnknown(),
                "active MCP call cancellation records uncertain dispatch");
        }
        int calls = fixture.Calls;
        result = gateway.Invoke("A", server.Id, "echo", arguments, true, FixtureToken, None);
        Check(result.Receipt.ErrorKind == "timeout" && fixture.Calls == calls + 1, "MCP deadline interrupts without replay");
        fixture.CallMode = "disconnect";
        calls = fixture.Calls;
        result = gateway.Invoke("A", server.Id, "echo", arguments, true, FixtureToken, None);
        Check(result.Receipt.State == "failed" && result.Receipt.Dispatched && fixture.Calls == calls + 1, "disconnect is a failure with no automatic repeat");
        fixture.CallMode = "";

        var remote = gateway.SaveServer("A", new McpServer { Name = "external guard", Address = "https://fixture.invalid/mcp" });
        remote.Enabled = true;
        gateway.SaveServer("A", remote);
        AiEnvironment.Select("local");
        Check(gateway.Discover("A", remote.Id, FixtureToken, None).Receipt.State == "denied", "local environment blocks external MCP before network");
        Check(gateway.Discover("A", server.Id, FixtureToken, None).Receipt.State == "succeeded", "loopback HTTP works in local environment");
        AiEnvironment.Select("network");
        var restored = new McpGateway(root);
        Check(restored.Receipts("A", server.Id).Any(item => item.State == "cancelled") &&
            restored.Servers("A", out recovered).Any(item => item.Id == server.Id && item.Grants.Count == 1), "grants and actual failure records survive reload");

        if (args.Length != 2) throw new ArgumentException("Supply absolute Python executable and stdio fixture paths.");
        string diagnosticPath = Path.Combine(root, "stdio-fixture-diagnostic.txt");
        var stdio = gateway.SaveServer("A", new McpServer { Name = "stdio fixture", Transport = "stdio", Address = args[0],
            Arguments = "\"" + args[1] + "\" \"" + diagnosticPath + "\""});
        stdio.Enabled = true;
        gateway.SaveServer("A", stdio);
        result = gateway.Discover("A", stdio.Id, "", None);
        if (result.Receipt.State != "succeeded")
        {
            Console.Error.WriteLine("stdio fixture: " + result.Receipt.ErrorKind + " / " + result.Error);
            if (File.Exists(diagnosticPath)) Console.Error.WriteLine(File.ReadAllText(diagnosticPath));
        }
        Check(result.Receipt.State == "succeeded" && result.Catalog.Tools.Single().Name == "echo" &&
            result.Catalog.ProtocolVersion == "2024-11-05", "separate native stdio subprocess handshake and real discovery");
        gateway.SetToolGrant("A", result.Catalog, "echo", true);
        result = gateway.Invoke("A", stdio.Id, "echo", Json.ToJson(new { text = "stdio 中文" }), true, "", None);
        Check(result.Receipt.State == "succeeded" && result.Output.Contains("stdio") && result.Output.Contains("中文"),
            "stdio UTF-8 call returns actual fixture result");
        AiEnvironment.Select("local");
        Check(gateway.Discover("A", stdio.Id, "", None).Receipt.State == "denied", "local environment does not spawn third-party executables");
        AiEnvironment.Select("network");

        stdio = gateway.Servers("A", out recovered).Single(item => item.Id == stdio.Id);
        stdio.Enabled = false;
        stdio = gateway.SaveServer("A", stdio);
        stdio = gateway.RevokeTool("A", stdio.Id, "echo");
        Check(stdio.Grants.Count == 0, "grants can be revoked on an inactive and disconnected service");
        stdio.Enabled = true;
        gateway.SaveServer("A", stdio);
        Check(gateway.Invoke("A", stdio.Id, "echo", "{}", true, "", None).Receipt.State == "denied", "revoked permission is enforced");
        var config = Path.Combine(root, "mcp-gateway", "servers.json");
        File.WriteAllText(config, "corrupted");
        Check(gateway.Servers("A", out recovered).All(item => !item.Enabled && item.Grants.Count == 0) && recovered,
            "corrupt configuration loads the backup in safe disabled state");
        Check(gateway.Discover("A", server.Id, FixtureToken, None).Receipt.State == "denied", "recovery does not resurrect obsolete authorization");
        File.WriteAllText(config, "{\"Version\":42,\"Servers\":[]}");
        Throws<InvalidDataException>(() => gateway.Servers("A", out recovered), "unsupported future store version is protected");
    }

    private static void TestEngineeringAgent(string root, Fixture fixture)
    {
        AppPaths.DataDir = DeskBox.Store.DataDir = root;
        var workspace = new WorkspaceStore();
        var first = workspace.Add("Alpha3 A", Directory.CreateDirectory(Path.Combine(root, "project-A")).FullName, "PLC");
        var second = workspace.Add("Alpha3 B", Directory.CreateDirectory(Path.Combine(root, "project-B")).FullName, "DCS");
        workspace.SetCurrent(first.Id);
        var project = workspace.Context;
        string before = Path.Combine(project.Root, "original.csv"), after = Path.Combine(project.Root, "after.csv");
        File.WriteAllText(before, "Tag,system,datatype,unit\nP101,PLC,REAL,kPa");
        File.WriteAllText(after, "Tag,system,datatype,unit\nP101,PLC,REAL,bar");
        var gateway = new McpGateway(root);
        var server = gateway.SaveServer(project.Id, new McpServer { Name = "Read-only loopback fixture", Address = fixture.Base + "/mcp-agent" });
        server.Enabled = true;
        gateway.SaveServer(project.Id, server);
        var catalog = gateway.Discover(project.Id, server.Id, "", None).Catalog;
        Check(catalog != null && catalog.Tools.Any(tool => tool.AgentReadOnly && tool.Name == "echo"), "actual service advertises a closed read-only capability");
        gateway.SetToolGrant(project.Id, catalog, "echo", true);
        Check(gateway.AgentTools(project.Id).Count == 0, "manual grant does not enable Agent discovery");
        Throws<UnauthorizedAccessException>(() => gateway.SetToolGrant(project.Id, catalog, "write", true, true), "mutating tool cannot opt into Agent use");
        gateway.SetToolGrant(project.Id, catalog, "echo", true, true);
        var choice = gateway.AgentTools(project.Id).Single();
        Check(gateway.AgentTools(second.Id).Count == 0 && choice.InputSchema.Contains("required"), "Agent lists real approved Schema in the owning project only");
        var count = fixture.Calls;
        var miss = gateway.InvokeForAgent(project.Id, choice, "{\"text\":42}", true, None);
        Check(miss.Receipt.ErrorKind == "arguments" && fixture.Calls == count, "JSON Schema validation prevents transport dispatch");

        fixture.AgentServerId = server.Id;
        var model = new AiProvider { Id = "test", Model = "a3-compare", BaseUrl = fixture.Base + "/v1", MaxRetries = 0 };
        var store = new AgentTaskStore(root);
        var runtime = new AgentRuntime(store);
        ToolResult evidence = null;
        var request = new AgentRunRequest { Provider = model, Project = project, Text = "Compare engineering data", SessionId = "alpha3",
            CreateToolContext = token => new ToolContext { Project = project, Cancellation = token, AllowedRoots = new List<string> { project.Root } },
            BuildPrompt = () => new AiChatRequest { Messages = new List<AiMessage> { new AiMessage
                { Content = evidence == null ? "fixture alpha3 request" : "fixture result:\n" + (evidence.Ok ? evidence.Output : evidence.Error) } } },
            ConfirmTool = (name, detail) => true };
        var run = runtime.Run(request, None, toolResult: (name, result) => evidence = result);
        Check(run.State == "succeeded" && fixture.SawComparison && evidence != null && evidence.Ok && evidence.Output.Contains("L2"),
            "model selects engineering compare and receives deterministic source positions and hashes");

        var tags = new TagCenter();
        var source = tags.Commit(project, tags.Preview(project, before, "source", "", None), false, None);
        var linked = tags.Save(project, new EngineeringTag { TagName = "P101", SystemId = "DCS", DataType = "REAL", EngineeringUnit = "bar" }, 0, None);
        for (int i = 0; i < 10; i++)
            tags.Save(project, new EngineeringTag { TagName = "P" + i, SystemId = "PLC", DataType = "BOOL" }, 0, None);
        model.Model = "tag-pair";
        evidence = null;
        run = runtime.Run(request, None, toolResult: (name, result) => evidence = result);
        Check(run.State == "succeeded" && evidence != null && evidence.Ok && fixture.SawTagPair &&
            evidence.Output.Contains(linked.TagId) && evidence.Output.Contains(source.Source.Sha256) &&
            run.Steps.Single(step => step.Kind == "tool.call").Name == "engineering.compare_tags",
            "the loopback model receives differences with real Tag IDs, stamped source and both values");
        var localPair = new AgentRunRequest { Project = project, SessionId = "local-comparison",
            Text = "工具 " + Json.ToJson(new { name = "engineering.compare_tags", args = new { left = "PLC", right = "DCS" } }),
            Provider = new AiProvider { Id = "remote", BaseUrl = "https://example.invalid/v1", Model = "unused" },
            BuildPrompt = () => { throw new Exception("no model for an explicit Tag command"); } };
        string pairText = "";
        run = runtime.Run(localPair, None, reply: (answer, error, kind) => pairText = answer);
        Check(run.Mode == "local" && run.State == "succeeded" && run.Steps.Single().Name == "engineering.compare_tags" &&
            pairText.Contains("位号 11") && pairText.Contains("仅列出前 10 项") && pairText.Contains(linked.TagId),
            "local Tag comparison reports whole-ledger counts and discloses its bounded result");
        localPair.Text = "工具 " + Json.ToJson(new { name = "engineering.compare_tags", args = new { left = "PLC", right = "DCS", tag = "P9" } });
        run = runtime.Run(localPair, None, reply: (answer, error, kind) => pairText = answer);
        Check(run.State == "succeeded" && pairText.Contains("P9 · 仅 A") && !pairText.Contains(linked.TagId),
            "exact Tag selection returns a row beyond the summary limit without unrelated records");
        localPair.Text = "工具 " + Json.ToJson(new { name = "engineering.compare_tags", args = new { left = "PLC", right = "DCS", update = true } });
        run = runtime.Run(localPair, None);
        Check(run.State == "failed" && tags.History(project, linked.TagId, None).Count == 1,
            "Tag comparison rejects unknown arguments without adding revisions");
        var stamp = tags.CompareSystems(project, "PLC", "DCS", None).LedgerStamp;
        localPair.Text = "工具 " + Json.ToJson(new { name = "engineering.compare_tags",
            args = new { left = "PLC", right = "DCS", tag = "P101", snapshot = stamp } });
        run = runtime.Run(localPair, None, reply: (answer, error, kind) => pairText = answer);
        Check(run.State == "succeeded" && pairText.Contains("工程单位 (EngineeringUnit)    A  kPa    B  bar") &&
            pairText.Contains("版本 1") && pairText.Contains("SHA-256 " + source.Source.Sha256) &&
            pairText.IndexOf("工程单位", StringComparison.Ordinal) < pairText.IndexOf("两系统全表", StringComparison.Ordinal) &&
            !pairText.Contains("参考地址") && !pairText.Contains("P9 ·"),
            "selected Tag returns the changed A and B values and their real source without unrelated fields");
        linked.EngineeringUnit = "MPa";
        tags.Save(project, linked, linked.Revision, None);
        string stale = "";
        run = runtime.Run(localPair, None, reply: (answer, error, kind) => stale = error);
        Check(run.State == "failed" && stale.Contains("台账已变化") && !stale.Contains("MPa"),
            "an out-of-date Tag draft cannot silently read a different revision");

        var validation = new ValidationService(root);
        var requirement = (ValidationRequirement)validation.Save(project, new ValidationRequirement
            { Number = "AI-URS-01", Title = "Document pressure", Stage = "URS", Description = "Actual fixture requirement" }, 0, None);
        fixture.AgentRequirementId = requirement.Id;
        model.Model = "a4-validation";
        evidence = null;
        run = runtime.Run(request, None, toolResult: (name, result) => evidence = result);
        Check(run.State == "succeeded" && evidence != null && evidence.Ok && fixture.SawValidation && evidence.Output.Contains(requirement.Id),
            "loopback model receives real scoped validation IDs through a read-only tool");
        model.Model = "a4-mutate";
        evidence = null;
        run = runtime.Run(request, None, toolResult: (name, result) => evidence = result);
        Check(run.State == "partial" && evidence != null && !evidence.Ok && !validation.Read(project, None).All<ReviewRecord>().Any(),
            "forged model validation approval cannot create a review");

        using (var local = new LocalSyncCoordinator(new DeskBox.Store()))
            local.SaveIncident(new IncidentDto { Id = "agent-fault-case", ProjectId = project.Id, Description = "Synthetic case feedback",
                Status = "closed", Cause = "Recorded synthetic connector fault", Solution = "Inspect the connector" }, 0);
        model.Model = "a58-case";
        evidence = null;
        run = runtime.Run(request, None, toolResult: (name, result) => evidence = result);
        Check(run.State == "succeeded" && evidence != null && evidence.Ok && fixture.SawFaultCase &&
            run.Steps.Any(step => step.Name == "incident.cases" && step.State == "succeeded"), "loopback model receives actual project case ID, revision and unreviewed label");
        model.Model = "a58-review";
        evidence = null;
        run = runtime.Run(request, None, toolResult: (name, result) => evidence = result);
        Check(run.State == "partial" && evidence != null && !evidence.Ok &&
            new FaultCaseService().Read(project, "agent-fault-case", None).Case.ReviewStatus == "unreviewed",
            "model request with a review flag is denied and no review is stored");

        var protectedRequest = new AgentRunRequest { Project = project, SessionId = "local-case", LocalDataOnly = true,
            Text = "工具 {\"name\":\"incident.cases\",\"args\":{\"id\":\"agent-fault-case\"}}",
            Provider = new AiProvider { Id = "remote", BaseUrl = "https://example.invalid/v1", Model = "unused" },
            BuildPrompt = () => { throw new InvalidOperationException("local-only result must not build a remote prompt"); } };
        string localAnswer = "";
        run = runtime.Run(protectedRequest, None, reply: (answer, error, kind) => localAnswer = answer);
        Check(run.Mode == "local" && run.State == "succeeded" && run.Steps.Single().Name == "incident.cases" &&
            localAnswer.Contains("agent-fault-case") && localAnswer.Contains(project.Id), "explicit case lookup works without dispatching a model");
        protectedRequest.Text = "Continue the restricted conversation";
        run = runtime.Run(protectedRequest, None);
        Check(run.Mode == "local" && run.Steps.All(step => step.Kind != "model.stream"), "case-bearing conversation is gated from a remote provider");

        model.Model = "a3-mcp";
        evidence = null;
        request.ConfirmTool = (name, detail) => false;
        run = runtime.Run(request, None, toolResult: (name, result) => evidence = result);
        Check(run.State == "partial" && run.Steps.Any(step => step.ErrorKind == "policy") && fixture.Calls == count, "human denial prevents an Agent tool dispatch");

        evidence = null;
        request.ConfirmTool = (name, detail) => detail.Contains("alpha3-safe-text");
        run = runtime.Run(request, None, toolResult: (name, result) => evidence = result);
        Check(run.State == "succeeded" && fixture.Calls == count + 1 && fixture.SawAgentMcp && evidence.Ok && evidence.Output.Contains("alpha3-safe-text") &&
            run.Steps.Single(step => step.Name == "mcp.read").ReceiptId == gateway.Receipts(project.Id, server.Id).First().Id, "actual Agent MCP dispatch has durable run and gateway receipt linkage");

        Check(run.Steps.Single(step => step.Name == "mcp.read").McpOutcomeUnknown == false,
            "a successful linked MCP receipt has a known outcome");
        evidence = null;
        using (var cancellation = new CancellationTokenSource())
        {
            int outputs = 0;
            fixture.CallMode = "stall";
            fixture.CallWaiting.Reset();
            try
            {
                var pending = Task.Run(() => runtime.Run(request, cancellation.Token,
                    toolResult: (name, result) => { evidence = result; outputs++; }));
                Check(fixture.CallWaiting.Wait(5000), "approved Agent MCP call reaches the loopback service");
                cancellation.Cancel();
                Check(pending.Wait(5000) && pending.Result.State == "cancelled" && outputs == 1 && evidence.McpOutcomeUnknown == true,
                    "cancelled Agent call retains one result with remote uncertainty");
                var step = store.Find(pending.Result.Id, project.Id, "network").Steps.Last();
                Check(step.State == "cancelled" && step.McpOutcomeUnknown == true &&
                    gateway.Receipts(project.Id, server.Id).Single(item => item.Id == step.ReceiptId).OutcomeUnknown(),
                    "persisted step and matching gateway receipt both preserve uncertain dispatch");
            }
            finally { fixture.CallMode = ""; }
        }
        count = fixture.Calls;
        evidence = null;
        model.Model = "a3-incomplete";
        run = runtime.Run(request, None, toolResult: (name, result) => evidence = result);
        Check(run.State == "failed" && run.ErrorKind == "protocol" && fixture.Calls == count && evidence == null,
            "no tool dispatch when a terminal model response contains an incomplete request");

        fixture.SchemaDrift = !fixture.SchemaDrift;
        var drift = gateway.InvokeForAgent(project.Id, choice, "{\"text\":\"stale\"}", true, None);
        Check(drift.Receipt.State == "denied" && !drift.Receipt.Dispatched && fixture.Calls == count, "live schema drift invalidates the agent grant");
        gateway.RevokeTool(project.Id, server.Id, "echo");
        var revoked = gateway.InvokeForAgent(project.Id, choice, "{\"text\":\"stale\"}", true, None);
        Check(revoked.Receipt.State == "denied" && fixture.Calls == count && gateway.AgentTools(project.Id).Count == 0, "revoked tool cannot be reused from a previous model catalogue");
        Throws<UnauthorizedAccessException>(() => gateway.InvokeForAgent(second.Id, choice, "{}", true, None), "other project cannot dispatch the same third-party tool");
    }

    private static void Check(bool value, string label)
    {
        if (!value) throw new InvalidOperationException(label);
        checks++;
        Console.WriteLine("PASS " + label);
    }

    private static void Throws<T>(Action action, string label) where T : Exception
    {
        try { action(); } catch (T) { Check(true, label); return; }
        Check(false, label);
    }

    private sealed class Fixture : IDisposable
    {
        internal volatile bool SawAttachment;
        private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        private readonly Task server;
        private readonly ManualResetEventSlim shutdown = new ManualResetEventSlim();
        private volatile Exception error;
        internal readonly ManualResetEventSlim CallWaiting = new ManualResetEventSlim(), ModelWaiting = new ManualResetEventSlim();
        internal volatile bool AgentSawTool, SawSession, SchemaDrift, ReorderSchema;
        internal volatile string CallMode = "", WriteTarget = "", AgentServerId = "";
        internal volatile bool SawComparison, SawTagPair, SawAgentMcp, SawValidation, SawFaultCase;
        internal volatile string AgentRequirementId = "";
        internal int Calls, Initializes, Deletes, RetryRequests;
        internal readonly string Base;

        internal Fixture()
        {
            listener.Start();
            Base = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
            server = Task.Run(delegate
            {
                while (!shutdown.IsSet)
                {
                    try
                    {
                        var next = listener.AcceptTcpClient();
                        Task.Run(() => Serve(next));
                    }
                    catch (SocketException) { if (!shutdown.IsSet) throw; }
                    catch (ObjectDisposedException) { if (!shutdown.IsSet) throw; }
                }
            });
        }

        private void Serve(TcpClient client)
        {
            using (client)
            using (var stream = client.GetStream())
            {
                try
                {
                    stream.ReadTimeout = stream.WriteTimeout = 5000;
                    string first = ReadHeader(stream);
                    if (first.Length == 0) return;
                    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    string line;
                    while ((line = ReadHeader(stream)).Length > 0)
                    {
                        int colon = line.IndexOf(':');
                        headers[line.Substring(0, colon)] = line.Substring(colon + 1).Trim();
                    }
                    string length, expect;
                    headers.TryGetValue("Content-Length", out length);
                    if (headers.TryGetValue("Expect", out expect) && expect == "100-continue") Write(stream, "HTTP/1.1 100 Continue\r\n\r\n");
                    var bytes = new byte[int.Parse(length ?? "0")];
                    int offset = 0;
                    while (offset < bytes.Length)
                    {
                        int n = stream.Read(bytes, offset, bytes.Length - offset);
                        if (n == 0) throw new IOException("EOF before request body.");
                        offset += n;
                    }
                    string text = Encoding.UTF8.GetString(bytes);
                    if (first.Contains(" /mcp ") || first.Contains(" /mcp-agent ")) Mcp(stream, first, headers, text);
                    else Model(stream, first, text);
                }
                catch (IOException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ } // Expected when the client aborts big or stalled responses.
                catch (SocketException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ }
                catch (Exception failure) { error = failure; }
            }
        }

        private void Model(Stream stream, string first, string text)
        {
            var request = Json.FromJson<Dictionary<string, object>>(text);
            var mode = (string)request["model"];
            switch (mode)
            {
                case "r1-local-analysis":
                    SawAttachment = text.Contains("RECOVERY-ATTACHMENT-001") && text.Contains("SHA256=");
                    break;
                case "retry":
                    if (Interlocked.Increment(ref RetryRequests) == 1) { Respond(stream, "503 Service Unavailable", "application/json", "{\"error\":\"busy\"}"); return; }
                    break;
                case "silent":
                    Write(stream, "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n");
                    ModelWaiting.Set();
                    shutdown.Wait(4200);
                    return;
                case "large":
                    Write(stream, "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n");
                    for (int i = 0; i < 5; i++) Write(stream, Delta(new string('x', 300000)));
                    return;
                case "incomplete":
                    Respond(stream, "200 OK", "text/event-stream", Delta(Tool(Calc)));
                    return;
                case "multi":
                    bool hadTool = text.Contains("工程值=50");
                    AgentSawTool |= hadTool;
                    if (!hadTool && text.Contains("fixture-model-input"))
                    {
                        Respond(stream, "200 OK", "text/event-stream", Delta(Tool(Calc)) + "data: [DONE]\n\n");
                        return;
                    }
                    break;
                case "denied":
                    if (!text.Contains("denied-result"))
                    {
                        var input = Json.ToJson(new { name = "fs.write", args = new { path = WriteTarget, content = "fixture" } });
                        Respond(stream, "200 OK", "text/event-stream", Delta(Tool(input)) + "data: [DONE]\n\n");
                        return;
                    }
                    break;
                case "a3-compare":
                    if (text.Contains("fixture result:"))
                    {
                        SawComparison = text.Contains("original.csv") && text.Contains("after.csv") && text.Contains("L2") &&
                            text.Contains("kPa") && text.Contains("bar");
                        break;
                    }
                    if (!text.Contains("engineering.compare")) throw new Exception("Comparison tool was not advertised.");
                    Respond(stream, "200 OK", "text/event-stream", Delta(Tool(Json.ToJson(new
                    {
                        name = "engineering.compare", args = new { before = "original.csv", after = "after.csv" }
                    }))) + "data: [DONE]\n\n");
                    return;
                case "tag-pair":
                    if (text.Contains("fixture result:"))
                    {
                        SawTagPair = text.Contains("P101") && text.Contains("EngineeringUnit") &&
                            text.Contains("kPa") && text.Contains("bar") && text.Contains("original.csv");
                        break;
                    }
                    if (!text.Contains("engineering.compare_tags")) throw new Exception("Tag comparison unavailable to local model.");
                    Respond(stream, "200 OK", "text/event-stream", Delta(Tool(Json.ToJson(new
                    {
                        name = "engineering.compare_tags", args = new { left = "PLC", right = "DCS", tag = "P101" }
                    }))) + "data: [DONE]\n\n");
                    return;
                case "a4-validation": case "a4-mutate":
                    if (text.Contains("fixture result:"))
                    {
                        SawValidation = text.Contains(AgentRequirementId) && text.Contains("AI-URS-01");
                        break;
                    }
                    if (!text.Contains("validation.query")) throw new Exception("Validation tool was not advertised.");
                    Respond(stream, "200 OK", "text/event-stream", Delta(Tool(Json.ToJson(new { name = "validation.query",
                        args = new { view = mode == "a4-validation" ? "requirements" : "approve", query = "AI-URS-01" } }))) + "data: [DONE]\n\n");
                    return;
                case "a58-case": case "a58-review":
                    if (text.Contains("fixture result:"))
                    {
                        if (mode == "a58-case") SawFaultCase = text.Contains("agent-fault-case") &&
                            text.Contains("unreviewed") && text.Contains("Recorded synthetic connector fault") && text.Contains("Version");
                        break;
                    }
                    if (!text.Contains("incident.cases")) throw new Exception("Read-only fault case tool was not advertised.");
                    var args = mode == "a58-case" ? (object)new { id = "agent-fault-case" } : new { id = "agent-fault-case", review = true };
                    Respond(stream, "200 OK", "text/event-stream", Delta(Tool(Json.ToJson(new { name = "incident.cases", args = args }))) + "data: [DONE]\n\n");
                    return;
                case "a3-mcp": case "a3-incomplete":
                    if (text.Contains("fixture result:"))
                    {
                        if (text.Contains("alpha3-safe-text")) SawAgentMcp = true;
                        break;
                    }
                    if (!text.Contains("mcp.read") || !text.Contains(AgentServerId)) throw new Exception("Approved real tool was not advertised.");
                    var call = Tool(Json.ToJson(new { name = "mcp.read",
                        args = new { server = AgentServerId, tool = "echo", arguments = new { text = "alpha3-safe-text" } } }));
                    if (mode == "a3-incomplete") call += "\n```tool\n{";
                    Respond(stream, "200 OK", "text/event-stream", Delta(call) + "data: [DONE]\n\n");
                    return;
                case "responses":
                    if (!first.Contains(" /v1/responses ") || !request.ContainsKey("input")) throw new Exception("Incorrect Responses endpoint/body.");
                    Respond(stream, "200 OK", "text/event-stream",
                        "data: {\"type\":\"response.output_text.delta\",\"delta\":\"OK\"}\n\n" +
                        "data: {\"type\":\"response.completed\",\"response\":{\"usage\":{\"input_tokens\":8,\"output_tokens\":2}}}\n\n");
                    return;
            }
            Respond(stream, "200 OK", "text/event-stream", Delta("OK") +
                "data: {\"choices\":[{\"finish_reason\":\"stop\"}]}\n\n" +
                "data: {\"choices\":[],\"usage\":{\"prompt_tokens\":11,\"completion_tokens\":3}}\n\n" +
                "data: [DONE]\n\n");
        }

        private void Mcp(Stream stream, string first, Dictionary<string, string> headers, string text)
        {
            string bearer;
            bool agent = first.Contains(" /mcp-agent ");
            if (!agent && (!headers.TryGetValue("Authorization", out bearer) || bearer != "Bearer " + FixtureToken))
            {
                Respond(stream, "401 Unauthorized", "application/json", "");
                return;
            }
            if (first.StartsWith("DELETE ", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref Deletes);
                Respond(stream, "204 No Content", "", "");
                return;
            }
            var request = Json.FromJson<Dictionary<string, object>>(text);
            var method = (string)request["method"];
            object id;
            request.TryGetValue("id", out id);
            if (method == "initialize")
            {
                Interlocked.Increment(ref Initializes);
                Respond(stream, "200 OK", "application/json", Envelope(id, new
                {
                    protocolVersion = "2025-06-18", serverInfo = new { name = "HTTP fixture", version = "1" },
                    capabilities = new { tools = new { } }
                }), "Mcp-Session-Id: fixture-session\r\n");
                return;
            }
            if (headers["Mcp-Session-Id"] != "fixture-session" || headers["MCP-Protocol-Version"] != "2025-06-18")
                throw new Exception("Missing negotiated MCP wire headers.");
            SawSession = true;
            if (method == "notifications/initialized") { Respond(stream, "202 Accepted", "", ""); return; }
            var args = (Dictionary<string, object>)request["params"];
            if (method == "tools/list")
            {
                if (args.ContainsKey("cursor"))
                {
                    var definitions = new[] { new { name = "write", inputSchema = new { type = "object" },
                        annotations = new { readOnlyHint = false, destructiveHint = true } } };
                    Respond(stream, "200 OK", "text/event-stream", "data: " + Envelope(id, new { tools = definitions }) + "\n\n");
                }
                else
                {
                    var props = new { text = new { type = SchemaDrift ? "integer" : "string" } };
                    object schema = ReorderSchema ? (object)new { properties = props, type = "object" } : new { type = "object", properties = props };
                    if (agent)
                    {
                        schema = new { type = "object", properties = new { text = new { type = "string", minLength = SchemaDrift ? 1 : 2 } },
                            required = new[] { "text" }, additionalProperties = false };
                    }
                    var definitions = new[] { new { name = "echo", description = "Test echo", inputSchema = schema,
                        annotations = new { readOnlyHint = true, openWorldHint = false, destructiveHint = false } } };
                    Respond(stream, "200 OK", "application/json", Envelope(id, new { tools = definitions, nextCursor = "fixture-next" }));
                }
                return;
            }
            if (method != "tools/call" || (string)args["name"] != "echo") throw new Exception("Unexpected fixture method " + method);
            Interlocked.Increment(ref Calls);
            var mode = CallMode;
            if (mode == "stall")
            {
                Write(stream, "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n");
                CallWaiting.Set();
                shutdown.Wait(4200);
                return;
            }
            if (mode == "disconnect") return;
            if (mode == "rpc-error")
            {
                Respond(stream, "200 OK", "application/json", Json.ToJson(new { jsonrpc = "2.0", id = id, error = new { code = -32602, message = "fixture" } }));
                return;
            }
            var input = (Dictionary<string, object>)args["arguments"];
            Respond(stream, "200 OK", "application/json", Envelope(id, new { content = new[] { new { type = "text", text = (string)input["text"] } },
                isError = mode == "tool-error" }));
        }

        private static string Tool(string args) { return "```tool\n" + args + "\n```"; }
        private static string Delta(string value) { return "data: " + Json.ToJson(new { choices = new[] { new { delta = new { content = value } } } }) + "\n\n"; }
        private static string Envelope(object id, object reply) { return Json.ToJson(new { jsonrpc = "2.0", id = id, result = reply }); }

        private static void Respond(Stream stream, string status, string mime, string body, string headers = "")
        {
            Write(stream, "HTTP/1.1 " + status + "\r\nContent-Type: " + mime + "\r\nContent-Length: " + Encoding.UTF8.GetByteCount(body) +
                "\r\nConnection: close\r\n" + headers + "\r\n" + body);
        }

        private static void Write(Stream stream, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
        }

        private static string ReadHeader(Stream stream)
        {
            var value = new StringBuilder();
            int next;
            while ((next = stream.ReadByte()) >= 0 && next != '\n') value.Append((char)next);
            return value.ToString().TrimEnd('\r');
        }

        internal void AssertHealthy() { if (error != null) throw new InvalidOperationException("Fixture failed", error); }

        public void Dispose()
        {
            shutdown.Set();
            listener.Stop();
            server.Wait(5000);
        }
    }
}
