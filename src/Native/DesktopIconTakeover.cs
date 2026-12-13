using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace DeskBox.Native
{
    internal sealed class DesktopIconTakeover : IDisposable
    {
        internal const string GuardArgument = "--desktop-icons-guard";
        private const string MutexName = @"Local\DeskBox.DesktopIcons.7F3A";
        private const string Marker = "DeskBox.DesktopIcons.VisibleBeforeTakeover.7F3A";
        private const string AdvancedSettings = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        private const int GwlStyle = -16;
        private const int WsVisible = 0x10000000;

        private Process _guard;
        private EventWaitHandle _stop;

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProp(IntPtr window, string name, IntPtr value);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetProp(IntPtr window, string name);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr RemoveProp(IntPtr window, string name);

        internal bool IsRunning { get { return _guard != null && !_guard.HasExited; } }

        internal static bool IsTakenOver
        {
            get
            {
                var list = FindIconWindow();
                return list != IntPtr.Zero && GetProp(list, Marker) != IntPtr.Zero && !HasVisibleStyle(list);
            }
        }

        internal void Start()
        {
            if (IsRunning) return;
            Dispose();
            string token = Guid.NewGuid().ToString("N");
            _stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopEventName(token));
            try
            {
                using (var owner = Process.GetCurrentProcess())
                {
                    string identity = owner.Id.ToString(CultureInfo.InvariantCulture) + " " +
                        owner.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture);
                    _guard = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                        GuardArgument + " " + identity + " " + token) { UseShellExecute = false, CreateNoWindow = true });
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (_stop != null) _stop.Set();
            if (_guard != null)
            {
                _guard.WaitForExit(500);
                _guard.Dispose();
                _guard = null;
            }
            if (_stop != null) { _stop.Dispose(); _stop = null; }
        }

        internal static void QueueOrphanRecovery()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { RunExclusively(() => RestoreMarkedWindow(FindIconWindow()), 0); }
                catch (Exception error) { Core.AppLog.Write("warn", "system", "桌面图标恢复待重试 · " + error.Message); }
            });
        }

        internal static int RunGuard(string[] args)
        {
            int processId;
            long started;
            Guid token;
            if (args.Length != 4 || !int.TryParse(args[1], out processId) || processId <= 0 ||
                !long.TryParse(args[2], out started) || !Guid.TryParseExact(args[3], "N", out token)) return 2;
            try
            {
                using (var owner = Process.GetProcessById(processId))
                using (var current = Process.GetCurrentProcess())
                using (var stop = EventWaitHandle.OpenExisting(StopEventName(token.ToString("N"))))
                {
                    if (owner.SessionId != current.SessionId || owner.StartTime.ToUniversalTime().Ticks != started ||
                        !string.Equals(owner.MainModule.FileName, current.MainModule.FileName, StringComparison.OrdinalIgnoreCase)) return 2;

                    // Keep the verified owner handle open across every PID and Explorer transition.
                    if (owner.Handle == IntPtr.Zero) return 2;
                    return RunExclusively(() => Watch(owner, stop), 5000) ? 0 : 2;
                }
            }
            catch (ArgumentException) { return 2; }
            catch (InvalidOperationException) { return 2; }
            catch (Win32Exception) { return 2; }
            catch (WaitHandleCannotBeOpenedException) { return 2; }
            catch (UnauthorizedAccessException) { return 2; }
        }

        private static string StopEventName(string token) { return @"Local\DeskBox.DesktopIcons.Stop." + token; }

        private static bool RunExclusively(Action action, int milliseconds)
        {
            using (var mutex = new Mutex(false, MutexName))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(milliseconds); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) return false;
                try { action(); return true; }
                finally { mutex.ReleaseMutex(); }
            }
        }

        private static void Watch(Process owner, EventWaitHandle stop)
        {
            var readiness = new ExplorerViewReadiness();
            var clock = Stopwatch.StartNew();
            IntPtr lastWindow = IntPtr.Zero;
            uint lastShell = 0;
            IntPtr owned = IntPtr.Zero;
            try
            {
                while (!owner.HasExited && !stop.WaitOne(0))
                {
                    var window = FindIconWindow();
                    uint shell;
                    GetWindowThreadProcessId(window, out shell);
                    if (window != lastWindow || shell != lastShell)
                    {
                        RestoreMarkedWindow(owned);
                        owned = IntPtr.Zero;
                        lastWindow = window;
                        lastShell = shell;
                        RestoreMarkedWindow(window);
                        readiness.NewView(window == IntPtr.Zero ? 0 : shell, clock.ElapsedMilliseconds);
                    }
                    if (readiness.Pending)
                    {
                        if (readiness.Observe(Win32.IsWindowVisible(window), ReadShowIcons(), clock.ElapsedMilliseconds) &&
                            GetProp(window, Marker) == IntPtr.Zero && !owner.HasExited && !stop.WaitOne(0) &&
                            SetProp(window, Marker, new IntPtr(owner.Id)))
                        {
                            owned = window;
                            if (!Win32.ShowWindow(window, Win32.SW_HIDE))
                            {
                                // Explorer hid the view after our probe but before the actual call.
                                RemoveProp(window, Marker);
                                owned = IntPtr.Zero;
                            }
                            else readiness.Acquired(shell);
                        }
                    }
                    else if (owned != IntPtr.Zero && (HasVisibleStyle(owned) || ReadShowIcons() == false))
                    {
                        // An explicit Explorer visibility change releases the lease for this window.
                        RemoveProp(owned, Marker);
                        owned = IntPtr.Zero;
                        readiness.Released(shell);
                    }
                    if (stop.WaitOne(350)) break;
                }
            }
            finally { RestoreMarkedWindow(owned); }
        }

        private static void RestoreMarkedWindow(IntPtr window)
        {
            if (window == IntPtr.Zero || GetProp(window, Marker) == IntPtr.Zero) return;
            bool? shouldShow = ReadShowIcons();
            if (!shouldShow.HasValue) return;
            if (shouldShow.Value && !HasVisibleStyle(window)) Win32.ShowWindow(window, Win32.SW_SHOWNOACTIVATE);
            if (!shouldShow.Value || HasVisibleStyle(window)) RemoveProp(window, Marker);
        }

        private static bool HasVisibleStyle(IntPtr window) { return (Win32.GetWindowLong(window, GwlStyle) & WsVisible) != 0; }

        private static bool? ReadShowIcons()
        {
            try
            {
                using (var advanced = Registry.CurrentUser.OpenSubKey(AdvancedSettings))
                {
                    object hidden = advanced == null ? null : advanced.GetValue("HideIcons", null);
                    return hidden == null ? true : hidden is int ? (bool?)((int)hidden == 0) : null;
                }
            }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Security.SecurityException) { return null; }
        }

        private static IntPtr FindIconWindow()
        {
            IntPtr shell = GetShellWindow();
            uint pid;
            if (shell == IntPtr.Zero || GetWindowThreadProcessId(shell, out pid) == 0) return IntPtr.Zero;
            var result = FindOwnedIconWindow(shell, pid);
            if (result != IntPtr.Zero) return result;

            // The Windows desktop DefView may be moved to an Explorer WorkerW after Explorer restarts.
            IntPtr worker = IntPtr.Zero;
            while ((worker = Win32.FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
            {
                result = FindOwnedIconWindow(worker, pid);
                if (result != IntPtr.Zero) return result;
            }
            return IntPtr.Zero;
        }

        private static IntPtr FindOwnedIconWindow(IntPtr host, uint pid)
        {
            uint actual;
            if (GetWindowThreadProcessId(host, out actual) == 0 || actual != pid) return IntPtr.Zero;
            var view = Win32.FindWindowEx(host, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view == IntPtr.Zero) return IntPtr.Zero;
            var icons = Win32.FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
            return icons != IntPtr.Zero && GetWindowThreadProcessId(icons, out actual) != 0 && actual == pid
                ? icons : IntPtr.Zero;
        }
    }
}
