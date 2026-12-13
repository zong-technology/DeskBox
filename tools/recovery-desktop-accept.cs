using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using DeskBox;
using DeskBox.Core;
using DeskBox.Native;
using DeskBox.UI;
using Microsoft.Win32;

// Uses the real reference Shell and operating system windows on the disposable CI desktop.
public static class RecoveryDesktopAccept
{
    private const string Marker = "DeskBox.DesktopIcons.VisibleBeforeTakeover.7F3A";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr key, IntPtr flags);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr key, IntPtr flags);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr window, string name);

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length != 2 || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
                Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
                throw new InvalidOperationException("Use the isolated hosted Windows desktop recovery workflow.");
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args[0] == "--preferences-write" || args[0] == "--preferences-reopen")
            {
                VerifyPreferences(args[1], args[0] == "--preferences-write");
                return 0;
            }
            var executable = Path.GetFullPath(args[0]);
            var temp = Path.Combine(Path.GetTempPath(), "DeskBox-Recovery-Desktop-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                string preferences = Path.Combine(temp, "preferences");
                Seed(preferences, false);
                string folder = Directory.CreateDirectory(Path.Combine(preferences, "fixture-desktop", "Nested folder")).FullName;
                File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "recovery-launch-fixture.exe"), Path.Combine(folder, "Native desktop fixture.exe"));
                RunPreferences("--preferences-write", preferences);
                RunPreferences("--preferences-reopen", preferences);
                string takeover = Path.Combine(temp, "takeover");
                Seed(takeover, true);
                VerifyTakeover(executable, takeover);
                Console.WriteLine("PASS desktop recovery scenarios completed");
            }
            finally { Directory.Delete(temp, true); }
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine("FAIL desktop recovery: " + error); return 1; }
    }

    private static void Seed(string data, bool takeover)
    {
        Directory.CreateDirectory(data);
        var desktop = Path.Combine(data, "fixture-desktop");
        Directory.CreateDirectory(desktop);
        File.WriteAllText(Path.Combine(desktop, "Read me.txt"), "Synthetic local desktop file");
        // Deliberately omit the new preferences to exercise the pre-R1 persisted format.
        File.WriteAllText(Path.Combine(data, "state.json"), Json.ToJson(new
        {
            Settings = new { ReferenceUi = true, DesktopDir = desktop, TakeoverIcons = takeover,
                Theme = "cyber", View = "grid", EngineeringDesktop = false, ShowSidebar = true, LocalSyncEnabled = false },
            Categories = new object[0]
        }));
    }

    private static void RunPreferences(string mode, string data)
    {
        var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, mode + " \"" + data + "\"") { UseShellExecute = false };
        using (var child = Process.Start(start))
        {
            Check(child.WaitForExit(30000), "desktop preference process exits");
            Check(child.ExitCode == 0, "desktop preference process " + mode);
        }
    }

    private static void VerifyPreferences(string data, bool write)
    {
        Store.DataDir = AppPaths.DataDir = data;
        var store = new Store();
        store.Init();
        using (var form = new MainForm(store))
        {
            form.Show();
            form.Bounds = new Rectangle(0, 0, 1366, 768);
            form.SwitchView("desktop");
            Application.DoEvents();
            var board = (IconBoard)typeof(MainForm).GetField("_board", Private).GetValue(form);
            var sidebar = (Control)typeof(MainForm).GetField("_sidebar", Private).GetValue(form);
            var reference = form.Controls.OfType<ReferenceWorkspace>().Single();
            var details = Find(reference, "desktop-toggle-details");
            var context = (Control)typeof(MainForm).GetField("_referenceRight", Private).GetValue(form);
            if (write)
            {
                Check(store.Settings.ReferenceDesktopDetails == null, "legacy desktop details preference defaults to adaptive layout");
                if (!context.Visible) Press(details);
                Press(details);
            }
            Check(!context.Visible && store.Settings.ReferenceDesktopDetails == false,
                write ? "operator can collapse current work" : "separate process restores the collapsed desktop details preference");
            Control toolbar = Find(reference, "desktop-file-actions");
            Check(toolbar.Controls.Cast<Control>().All(action => action.Width >= TextRenderer.MeasureText(action.Text, action.Font).Width),
                "desktop action widths accommodate measured labels");
            if (write)
            {
                Check(store.Settings.ReferenceDesktopEngineering == null && store.Settings.ReferenceDesktopCategories == null &&
                    board.EngineeringMode && !sidebar.Visible && board.View == BoardView.Grid, "legacy state keeps its previous reference desktop defaults");
                Press(Find(reference, "desktop-mode-native"));
                Press(Find(reference, "desktop-toggle-categories"));
                Press(Find(reference, "desktop-cycle-view"));
                Press(Find(reference, "desktop-cycle-view"));

                var folder = (DeskBox.Shell.FolderSession)typeof(MainForm).GetField("_folderSession", Private).GetValue(form);
                var filter = Find(reference, "desktop-folder-filter");
                filter.Text = "Nested folder";
                board.SelectAllVisible();
                Press(board);
                Check(Path.GetFileName(folder.Current) == "Nested folder", "board Enter opens the real isolated folder");
                filter.Text = "Native desktop fixture";
                board.SelectAllVisible();
                string fixture = Path.Combine(folder.Current, "Native desktop fixture.exe");
                Check(board.SelectedItems.Count == 1 && board.SelectedItems[0].Path == fixture,
                    "desktop filter selects the executable inside the opened folder");
                Press(board);
                var history = new DeskBox.Fs.FileHistory(store).Query(10, "open", fixture);
                Check(history.Any(record => record.Ok && record.Source == fixture && record.Detail == "Windows 已接受打开请求"),
                    "file history records the exact accepted Windows request");
                string started = Path.ChangeExtension(fixture, ".started");
                Wait(() => MatchesLaunchReceipt(started, "Native desktop fixture"),
                    "desktop Enter launched the actual local fixture executable through Windows");
                Check(folder.Back(), "desktop history returns from the opened folder");
            }
            Check(!board.EngineeringMode && sidebar.Visible && board.View == BoardView.Details &&
                store.Settings.ReferenceDesktopEngineering == false && store.Settings.ReferenceDesktopCategories == true && store.Settings.View == "details",
                write ? "reference desktop controls apply and save mode, categories and view" : "new process restores mode, categories and detail view");
            if (!write)
            {
                form.SetReferenceWorkspace(false);
                form.SwitchView("desktop");
                Application.DoEvents();
                Check(!board.EngineeringMode && sidebar.Visible && board.View == BoardView.Details,
                    "classic desktop uses the same explicitly saved preferences");
            }
            form.Close();
        }
    }

    private static void VerifyTakeover(string executable, string data)
    {
        string name = Path.GetFileNameWithoutExtension(executable);
        RequireIdle(name);
        object initialPreference = UserPreference();
        var initialIcon = FindIcons();
        if ((initialPreference != null && !Equals(initialPreference, 0)) || initialIcon == IntPtr.Zero ||
            !Win32.IsWindowVisible(initialIcon) || GetProp(initialIcon, Marker) != IntPtr.Zero)
        {
            Console.WriteLine("BLOCKED D04: hosted desktop does not start with an unmarked visible Explorer icon view.");
            return;
        }
        WithApp(executable, data, app =>
        {
            Wait(() => OwnsHiddenIcons(app), "DeskBox takes over visible Explorer icons");
            Close(app);
            Wait(VisibleUnmarked, "normal exit restores the original visible icon view");
        });
        RequireIdle(name);
        WithApp(executable, data, app =>
        {
            Wait(() => OwnsHiddenIcons(app), "restarted application uses the saved takeover setting");
            app.Kill();
            Check(app.WaitForExit(10000), "DeskBox was force-terminated");
            Wait(VisibleUnmarked, "the independent guardian restores icons without DeskBox restart");
        });
        RequireIdle(name);

        WithApp(executable, data, app =>
        {
            Wait(() => OwnsHiddenIcons(app), "DeskBox holds the icon view before testing user visibility override");
            Win32.ShowWindow(FindIcons(), Win32.SW_SHOWNOACTIVATE);
            Wait(VisibleUnmarked, "manual reveal relinquishes the lease on the original Explorer window");
            Thread.Sleep(850);
            Check(VisibleUnmarked(), "the guardian respects a manual reveal while DeskBox is still running");
            Close(app);
        });
        RequireIdle(name);

        var fixtureIcon = FindIcons();
        Check(fixtureIcon != IntPtr.Zero && Win32.IsWindowVisible(fixtureIcon), "disposable Explorer view is available before testing manually hidden icons");
        try
        {
            Win32.ShowWindow(fixtureIcon, Win32.SW_HIDE);
            Check(!Win32.IsWindowVisible(fixtureIcon), "native pre-hidden Explorer fixture prepared");
            WithApp(executable, data, app =>
            {
                Wait(() => GuardStarted(name, app.Id), "DeskBox guardian was started for the pre-hidden scenario");
                Thread.Sleep(800);
                Check(GetProp(fixtureIcon, Marker) == IntPtr.Zero && !Win32.IsWindowVisible(fixtureIcon),
                    "the guardian leaves a previously hidden icon view unmarked");
                Close(app);
                Check(GetProp(fixtureIcon, Marker) == IntPtr.Zero && !Win32.IsWindowVisible(fixtureIcon),
                    "normal exit leaves a pre-hidden icon view hidden");
            });
        }
        finally
        {
            // Undo only the one test action on the same verified Explorer window.
            if (FindIcons() == fixtureIcon && Equals(UserPreference(), initialPreference)) Win32.ShowWindow(fixtureIcon, Win32.SW_SHOWNOACTIVATE);
        }
        RequireIdle(name);

        WithApp(executable, data, app =>
        {
            Wait(() => OwnsHiddenIcons(app), "DeskBox holds the guarded icon view before Explorer restarts");
            uint originalShell;
            GetWindowThreadProcessId(GetShellWindow(), out originalShell);
            using (var explorer = Process.GetProcessById((int)originalShell))
            {
                string shellPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                Check(explorer.SessionId == app.SessionId && string.Equals(explorer.MainModule.FileName, shellPath, StringComparison.OrdinalIgnoreCase),
                    "Explorer restart targets only the verified disposable shell process");
                try
                {
                    explorer.Kill();
                    Check(explorer.WaitForExit(10000), "the verified Explorer process exited");
                    if (!SpinWait.SpinUntil(() => GetShellWindow() != IntPtr.Zero, 3000)) Process.Start(shellPath).Dispose();
                    string lastObservation = null;
                    var observed = Stopwatch.StartNew();
                    Wait(() =>
                    {
                        uint newShell;
                        GetWindowThreadProcessId(GetShellWindow(), out newShell);
                        bool replacement = newShell != 0 && newShell != originalShell;
                        var view = replacement ? FindIcons() : IntPtr.Zero;
                        string state = !replacement ? "waiting for shell" : view == IntPtr.Zero ? "waiting for view" :
                            Win32.IsWindowVisible(view) ? "visible" :
                            GetProp(view, Marker) == new IntPtr(app.Id) ? "held by DeskBox" : "not visible, no matching lease";
                        if (state != lastObservation)
                        {
                            Console.WriteLine("Explorer replacement +" + observed.ElapsedMilliseconds + " ms: " + state);
                            lastObservation = state;
                        }
                        return replacement && OwnsHiddenIcons(app);
                    }, "only the replacement Explorer icon view is taken over after Explorer restarts");
                }
                finally
                {
                    if (GetShellWindow() == IntPtr.Zero) Process.Start(shellPath).Dispose();
                }
            }
            Close(app);
            Wait(VisibleUnmarked, "the replacement Explorer view is restored on DeskBox exit");
        });
        RequireIdle(name);
        Check(Equals(initialPreference, UserPreference()), "Explorer user visibility registry preference remains identical");
    }

    private static void WithApp(string executable, string data, Action<Process> use)
    {
        var launch = new ProcessStartInfo(executable) { UseShellExecute = false };
        launch.EnvironmentVariables["DESKBOX_HOME"] = data;
        using (var app = Process.Start(launch))
        {
            try
            {
                Wait(() => MainWindow(app) != IntPtr.Zero, "real DeskBox process displays its main window");
                use(app);
            }
            finally
            {
                if (!app.HasExited)
                {
                    var window = MainWindow(app);
                    if (window != IntPtr.Zero) PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero);
                    if (!app.WaitForExit(4500)) { app.Kill(); app.WaitForExit(10000); }
                }
            }
        }
    }

    private static void Close(Process app)
    {
        Check(PostMessage(MainWindow(app), 0x10, IntPtr.Zero, IntPtr.Zero), "send native normal-close request");
        Check(app.WaitForExit(15000) && app.ExitCode == 0, "DeskBox exits normally");
    }

    private static IntPtr MainWindow(Process app)
    {
        IntPtr result = IntPtr.Zero;
        Win32.EnumWindows((window, unused) =>
        {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner == app.Id && Win32.IsWindowVisible(window))
            {
                var text = new System.Text.StringBuilder(64);
                GetWindowText(window, text, text.Capacity);
                if (text.ToString() == "DeskBox") { result = window; return false; }
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int size);

    private static bool GuardStarted(string name, int owner)
    {
        bool found = false;
        foreach (var process in Process.GetProcessesByName(name))
            using (process) if (process.Id != owner) found = true;
        return found;
    }

    private static void RequireIdle(string name)
    {
        Wait(() => !GuardStarted(name, -1), "dedicated test session has no remaining DeskBox process");
    }

    private static bool OwnsHiddenIcons(Process app)
    {
        var icon = FindIcons();
        return !app.HasExited && icon != IntPtr.Zero && !Win32.IsWindowVisible(icon) && GetProp(icon, Marker) == new IntPtr(app.Id);
    }

    private static bool VisibleUnmarked()
    {
        var icon = FindIcons();
        return icon != IntPtr.Zero && Win32.IsWindowVisible(icon) && GetProp(icon, Marker) == IntPtr.Zero;
    }

    private static IntPtr FindIcons()
    {
        IntPtr shell = GetShellWindow();
        uint owner;
        if (shell == IntPtr.Zero || GetWindowThreadProcessId(shell, out owner) == 0) return IntPtr.Zero;
        IntPtr icon = IntPtr.Zero;
        Win32.EnumWindows((window, unused) =>
        {
            uint process;
            if (GetWindowThreadProcessId(window, out process) == 0 || process != owner) return true;
            var view = Win32.FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view != IntPtr.Zero) icon = Win32.FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
            return icon == IntPtr.Zero;
        }, IntPtr.Zero);
        return icon;
    }

    private static object UserPreference()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
            return key == null ? null : key.GetValue("HideIcons", null);
    }

    private static Control Find(Control parent, string name) { return parent.Controls.Find(name, true).Single(); }
    private static void Press(Control control)
    {
        SendMessage(control.Handle, 0x100, (IntPtr)Keys.Enter, IntPtr.Zero);
        SendMessage(control.Handle, 0x101, (IntPtr)Keys.Enter, IntPtr.Zero);
        Application.DoEvents();
    }

    private static void Wait(Func<bool> condition, string label)
    {
        var limit = Stopwatch.StartNew();
        while (limit.ElapsedMilliseconds < 25000 && !condition()) Thread.Sleep(75);
        Check(condition(), label);
    }

    private static bool MatchesLaunchReceipt(string path, string name)
    {
        try { return File.Exists(path) && File.ReadAllText(path) == name; }
        catch (IOException) { return false; }
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }
}
