using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using DeskBox;
using DeskBox.Ai;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.Fs;
using DeskBox.Shell;
using DeskBox.UI;
using DeskBox.UI.Views;

// Native measurement with synthetic fixtures. Durations are observations, not CI time budgets.
public static class RecoveryPerformance
{
    private const int DirectoryFiles = 5000;
    private const int ConversationMessages = 400;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private delegate bool EnumWindow(IntPtr window, IntPtr argument);
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindow callback, IntPtr argument);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder caption, int capacity);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr window, uint message,
        IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out UIntPtr result);

    [STAThread]
    public static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "deskbox-recovery-perf-" + Guid.NewGuid().ToString("N"));
        try
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string executable = typeof(MainForm).Assembly.Location;
            string desktop = Directory.CreateDirectory(Path.Combine(root, "desktop")).FullName;
            string project = Directory.CreateDirectory(Path.Combine(root, "project")).FullName;
            File.WriteAllText(Path.Combine(desktop, "local-note.txt"), "Synthetic DeskBox performance fixture.");
            var version = FileVersionInfo.GetVersionInfo(executable);
            Console.WriteLine("Environment: " + Environment.OSVersion + ", " + Environment.ProcessorCount + " logical CPUs, " +
                Screen.PrimaryScreen.Bounds.Size + ", " + version.ProductVersion);
            Console.WriteLine("metric\tsample\tvalue\tunit");
            MeasureStartup(root, executable, desktop);
            string largeDirectory = Directory.CreateDirectory(Path.Combine(project, "large")).FullName;
            for (int file = 0; file < DirectoryFiles; file++)
                File.WriteAllText(Path.Combine(largeDirectory, "Review-fixture-" + file.ToString("D4") + ".txt"), "Synthetic engineering fixture.");
            MeasureWorkspace(root, desktop, project, largeDirectory);
            Console.WriteLine("Recovery performance scenarios completed");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        finally
        {
            if (Directory.Exists(root))
            {
                try { Directory.Delete(root, true); }
                catch (IOException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ }
                catch (UnauthorizedAccessException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ }
            }
        }
    }

    private static Store ConfigureStore(string data, string desktop)
    {
        Store.DataDir = AppPaths.DataDir = data;
        var store = new Store();
        store.Init();
        store.Settings.ReferenceUi = true;
        store.Settings.TakeoverIcons = false;
        store.Settings.LocalSyncEnabled = false;
        store.Settings.DesktopDir = desktop;
        store.SaveSettingsOnly();
        return store;
    }

    private static void MeasureStartup(string root, string executable, string desktop)
    {
        if (Process.GetProcessesByName("DeskBox").Length != 0)
            throw new InvalidOperationException("Measure DeskBox on a dedicated test desktop with no other instance.");

        string startupExe = Path.Combine(root, "DeskBox.exe");
        File.Copy(executable, startupExe);
        for (int sample = 1; sample <= 3; sample++)
        {
            string data = Path.Combine(root, "startup-" + sample);
            ConfigureStore(data, desktop);
            var start = new ProcessStartInfo(startupExe) { UseShellExecute = false, WorkingDirectory = root };
            start.EnvironmentVariables["DESKBOX_HOME"] = data;
            var clock = Stopwatch.StartNew();
            using (var process = Process.Start(start))
            {
                IntPtr window = IntPtr.Zero;
                try
                {
                    while (clock.Elapsed.TotalSeconds < 30 && !process.HasExited)
                    {
                        window = FindMainWindow(process.Id);
                        UIntPtr response;
                        if (window != IntPtr.Zero && SendMessageTimeout(window, 0, IntPtr.Zero, IntPtr.Zero, 2, 150, out response) != IntPtr.Zero)
                            break;
                        window = IntPtr.Zero;
                        Thread.Sleep(15);
                    }
                    Require(window != IntPtr.Zero, "The startup process did not present a responsive DeskBox window.");
                    Sample("process-start-to-responsive-window", sample, clock.Elapsed.TotalMilliseconds, "ms");
                    process.Refresh();
                    Sample("startup-working-set", sample, process.WorkingSet64 / 1048576.0, "MiB");
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        if (window != IntPtr.Zero) PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
                        if (!process.WaitForExit(4000))
                        {
                            process.Kill();
                            process.WaitForExit();
                        }
                    }
                }
            }
        }
    }

    private static IntPtr FindMainWindow(int processId)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr window, IntPtr argument)
        {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != processId || !IsWindowVisible(window)) return true;
            var caption = new StringBuilder(64);
            GetWindowText(window, caption, caption.Capacity);
            if (caption.ToString() != "DeskBox") return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static void MeasureWorkspace(string root, string desktop, string project, string largeDirectory)
    {
        var store = ConfigureStore(Path.Combine(root, "workspace"), desktop);
        var projects = new WorkspaceStore();
        var current = projects.Add("Synthetic Recovery performance project", project, "PLC");
        projects.SetCurrent(current.Id);
        var index = FileIndex.Instance;
        index.Configure(new List<string> { project }, new List<string>());
        using (var published = new ManualResetEventSlim())
        {
            Action ready = published.Set;
            index.Changed += ready;
            try
            {
                index.Rebuild();
                Require(published.Wait(30000), "Could not seed the isolated index.");
            }
            finally { index.Changed -= ready; }
        }
        using (var form = new MainForm(store))
        using (var process = Process.GetCurrentProcess())
        {
            form.Show();
            form.Bounds = new Rectangle(0, 0, 1366, 768);
            Paint(form);
            Sample("window-dpi", 1, GetDpiForWindow(form.Handle), "DPI");

            var background = Stopwatch.StartNew();
            long indexElapsed = -1;
            Action complete = () => Interlocked.CompareExchange(ref indexElapsed, background.ElapsedMilliseconds, -1);
            index.Changed += complete;
            double indexTicks;
            try
            {
                indexTicks = MeasureHeartbeat(index.Rebuild,
                    () => Interlocked.Read(ref indexElapsed) < 0 || background.ElapsedMilliseconds < 750);
            }
            finally { index.Changed -= complete; }
            Require(indexElapsed >= 0 && !index.IsIndexing, "The index did not finish publishing its reports.");
            Sample("index-rebuild-and-publish", 1, indexElapsed, "ms");
            Sample("index-ui-tick-max-gap", 1, indexTicks, "ms");
            Require(index.Count >= DirectoryFiles, "The synthetic large directory was not fully indexed.");
            Sample("index-entry-count", 1, index.Count, "entries");

            foreach (var route in new[] { "desktop", "search", "ai", "tia", "tasks" })
                for (int sample = 1; sample <= 3; sample++)
                {
                    form.SwitchView("home");
                    Paint(form);
                    Measure("page-" + route, sample, delegate { form.SwitchView(route); Paint(form); });
                    var shell = (ReferenceWorkspace)Field(form, "_reference");
                    Require(shell != null && shell.CurrentPage == route, "Could not open " + route);
                }

            form.SwitchView("search");
            var search = (SearchView)Field(form, "_searchView");
            for (int sample = 1; sample <= 3; sample++)
                Measure("project-file-search", sample, delegate
                {
                    search.SearchText("Review-fixture-4999");
                    Paint(form);
                    var results = (List<FileEntry>)Field(search, "_current");
                    Require(results.Count == 1 && results[0].Name == "Review-fixture-4999.txt",
                        "Search did not render the expected entry.");
                });

            form.SwitchView("desktop");
            var folders = (FolderSession)Field(form, "_folderSession");
            for (int sample = 1; sample <= 3; sample++)
            {
                folders.Home();
                Paint(form);
                Measure("open-folder-5000", sample, delegate
                {
                    Require(folders.Navigate(largeDirectory), "Could not open the synthetic directory.");
                    Paint(form);
                    Require(((List<DesktopItem>)Field(form, "_items")).Count == DirectoryFiles, "Directory display is incomplete.");
                });
            }
            folders.Home();

            form.SwitchView("ai");
            var chat = (ChatService)Field(form, "_chat");
            var view = (ChatView)Field(form, "_chatView");
            var emptySession = chat.Current;
            var history = chat.NewSession();
            for (int i = 0; i < ConversationMessages; i++)
                history.Messages.Add(new ChatMessage
                {
                    Id = "recovery-perf-message-" + i,
                    Role = i % 2 == 0 ? "user" : "assistant",
                    Content = i + " " + string.Join("\r\n", Enumerable.Repeat("Review the synthetic PLC export and locate the instrument tag.", 8))
                });
            for (int sample = 1; sample <= 3; sample++)
            {
                chat.SwitchSession(emptySession.Id);
                Paint(form);
                Measure("open-conversation-400", sample, delegate
                {
                    chat.SwitchSession(history.Id);
                    view.Update();
                    Paint(form);
                    var board = (Control)Field(view, "_board");
                    var messages = (List<ChatMessage>)Field(board, "_messages");
                    Require(chat.Current == history && board.Visible && messages.Count == ConversationMessages,
                        "Long conversation did not open.");
                });
            }

            var idle = Stopwatch.StartNew();
            var cpuStart = process.TotalProcessorTime;
            var idleTicks = MeasureHeartbeat(null, () => idle.ElapsedMilliseconds < 2000);
            process.Refresh();
            double cpu = (process.TotalProcessorTime - cpuStart).TotalMilliseconds / idle.Elapsed.TotalMilliseconds;
            Sample("idle-cpu-machine-capacity", 1, cpu / Environment.ProcessorCount * 100, "percent");
            Sample("idle-with-chat-working-set", 1, process.WorkingSet64 / 1048576.0, "MiB");
            Sample("idle-ui-tick-max-gap", 1, idleTicks, "ms");
            form.Close();
        }
    }

    private static double MeasureHeartbeat(Action start, Func<bool> sampling)
    {
        var clock = Stopwatch.StartNew();
        double last = 0, longest = 0;
        int ticks = 0;
        using (var timer = new System.Windows.Forms.Timer { Interval = 25 })
        {
            timer.Tick += delegate
            {
                double elapsed = clock.Elapsed.TotalMilliseconds;
                longest = Math.Max(longest, elapsed - last);
                last = elapsed;
                ticks++;
            };
            timer.Start();
            if (start != null) start();
            while (sampling() && clock.Elapsed.TotalSeconds < 30)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            timer.Stop();
        }
        Require(ticks > 0, "The native UI timer did not tick.");
        return Math.Max(longest, clock.Elapsed.TotalMilliseconds - last);
    }

    private static object Field(object owner, string name)
    {
        return owner.GetType().GetField(name, Private).GetValue(owner);
    }

    private static void Paint(Form form)
    {
        Application.DoEvents();
        form.Update();
        Application.DoEvents();
    }

    private static void Measure(string label, int sample, Action action)
    {
        var clock = Stopwatch.StartNew();
        action();
        Sample(label, sample, clock.Elapsed.TotalMilliseconds, "ms");
    }

    private static void Sample(string name, int sample, double value, string unit)
    {
        Console.WriteLine(name + "\t" + sample + "\t" + value.ToString("0.00", CultureInfo.InvariantCulture) + "\t" + unit);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
