using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
public static class DeskBoxInstallCapture {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    private delegate bool Enumerate(IntPtr window, IntPtr state);
    [DllImport("user32.dll")] static extern bool EnumWindows(Enumerate callback, IntPtr state);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, Enumerate callback, IntPtr state);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int maximum);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr wparam, IntPtr lparam);
    public static IntPtr FindMainWindow(int processId) {
        IntPtr found=IntPtr.Zero;
        Enumerate visit=delegate(IntPtr window, IntPtr state) {
            uint process; GetWindowThreadProcessId(window,out process);
            if(process==(uint)processId) {
                var title=new StringBuilder(256); GetWindowText(window,title,title.Capacity);
                Rect r; GetWindowRect(window,out r);
                if(title.ToString()=="DeskBox" && r.Right-r.Left>=640 && r.Bottom-r.Top>=480) found=window;
            }
            return true;
        };
        EnumWindows(delegate(IntPtr window,IntPtr state){visit(window,state);EnumChildWindows(window,visit,state);return true;},IntPtr.Zero);
        return found;
    }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    public static bool SizeWorkbench(IntPtr window) {
        Rect bounds;
        return SetWindowPos(window, new IntPtr(-1), 0, 0, 1920, 1080, 0x0040) && GetWindowRect(window, out bounds)
            && bounds.Right - bounds.Left == 1920 && bounds.Bottom - bounds.Top == 1080;
    }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder name,int size);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr window,int index);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window,uint msg,IntPtr size,StringBuilder text);
    private static AutomationElement Find(IntPtr window, string id, string name) {
        var element = AutomationElement.FromHandle(window);
        var matches = element.FindAll(TreeScope.Descendants, new OrCondition(
            new PropertyCondition(AutomationElement.AutomationIdProperty, id),
            new PropertyCondition(AutomationElement.NameProperty, name)));
        foreach (AutomationElement match in matches)
            if (!match.Current.IsOffscreen && !match.Current.BoundingRectangle.IsEmpty) return match;
        throw new InvalidOperationException("Installed window does not expose " + id);
    }
    public static void VerifyDesktopNavigation(IntPtr window) {
        if (!IsWindowVisible(window)) throw new InvalidOperationException("The portable window is hidden.");
        SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, 0x0043);
        SetForegroundWindow(window);
        var button = Find(window, "nav-desktop", "\u667a\u80fd\u684c\u9762");
        if (!button.Current.IsEnabled) throw new InvalidOperationException("Smart desktop navigation is disabled.");
    }
    private static void Click(AutomationElement element) {
        var rect = element.Current.BoundingRectangle;
        Click((int)(rect.Left+rect.Width/2), (int)(rect.Top+rect.Height/2));
    }
    private static void Click(int x, int y) {
        SetCursorPos(x, y);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero);
        mouse_event(4, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(180);
    }
    public static string ExerciseTiaPrompt(IntPtr window) {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        // DeskBox normally sits at the bottom of the desktop. Keep this isolated
        // window above runner windows while delivering real pointer input.
        uint hitProcess = 0, appProcess;
        GetWindowThreadProcessId(window, out appProcess);
        AutomationElement navigation = null;
        for (int attempt = 0; attempt < 8 && hitProcess != appProcess; attempt++) {
            if (!SetWindowPos(window,new IntPtr(-1),0,0,0,0,0x0043)) throw new InvalidOperationException("Could not raise the installed test window.");
            SetForegroundWindow(window);
            Thread.Sleep(240);
            navigation = Find(window, "nav-tia", "PLC Studio");
            var bounds = navigation.Current.BoundingRectangle;
            IntPtr navHit = WindowFromPoint(new Point((int)(bounds.Left + bounds.Width/2), (int)(bounds.Top + bounds.Height/2)));
            GetWindowThreadProcessId(navHit, out hitProcess);
        }
        if (hitProcess != appProcess) throw new InvalidOperationException("The installed navigation point is obscured by another process.");
        Click(navigation);
        Click(Find(window, "tia-focus-requirement", "\u8f93\u5165\u5de5\u7a0b\u9700\u6c42"));
        IntPtr editor = new IntPtr(AutomationElement.FocusedElement.Current.NativeWindowHandle);
        var name = new StringBuilder(128);
        GetClassName(editor, name, name.Capacity);
        Rect edit;
        if (editor == IntPtr.Zero || !IsWindowVisible(editor) || name.ToString().IndexOf("RichEdit", StringComparison.OrdinalIgnoreCase) < 0 ||
            (GetWindowLong(editor,-16) & 0x0800) != 0 || !GetWindowRect(editor, out edit))
            throw new InvalidOperationException("The installed requirement shortcut did not focus an editable Win32 Rich Edit window.");
        Click((edit.Left+edit.Right)/2, (edit.Top+edit.Bottom)/2);
        if (AutomationElement.FocusedElement.Current.NativeWindowHandle != editor.ToInt32())
            throw new InvalidOperationException("The installed requirement editor did not receive mouse focus.");
        SendKeys.SendWait("S71500");
        SendKeys.SendWait("+{ENTER}");
        Clipboard.SetText("\u5de5\u7a0b\u9a8c\u6536");
        SendKeys.SendWait("^v");
        var text = new StringBuilder(1024);
        SendMessage(editor, 0x000D, new IntPtr(text.Capacity), text);
        SendKeys.SendWait("^a");
        Clipboard.SetText("DeskBox clipboard fixture");
        SendKeys.SendWait("^c");
        if (Normalize(Clipboard.GetText()) != Normalize(text.ToString()))
            throw new InvalidOperationException("Ctrl+A and Ctrl+C did not copy the actual requirement.");
        SendKeys.SendWait("{END}");
        return text.ToString();
    }
    private static string Normalize(string value) { return value.Replace("\r\n", "\n").TrimEnd('\r','\n'); }
    private static void SelectTab(IntPtr window, string id, string label) {
        var tab = Find(window, id, label);
        object pattern;
        if (tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern)) {
            var item = (SelectionItemPattern)pattern;
            item.Select();
            Thread.Sleep(160);
            if (!item.Current.IsSelected) throw new InvalidOperationException("Installed tab did not activate: " + id);
        } else Click(tab);
    }
    private static void EnterFileNames(IntPtr dialog, string input) {
        var fileName = AutomationElement.FromHandle(dialog).FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
            new OrCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, "1148"),
                new PropertyCondition(AutomationElement.NameProperty, "File name:"))));
        if (fileName == null) throw new InvalidOperationException("The installed Windows file picker did not expose its file name field.");
        object value;
        if (fileName.TryGetCurrentPattern(ValuePattern.Pattern, out value)) ((ValuePattern)value).SetValue(input);
        else {
            Click(fileName);
            SendKeys.SendWait("^a");
            Clipboard.SetText(input);
            SendKeys.SendWait("^v");
        }
        var openButton = Find(dialog, "file-picker-open-button", "Open");
        object invoke;
        if (openButton.TryGetCurrentPattern(InvokePattern.Pattern, out invoke)) ((InvokePattern)invoke).Invoke();
        else Click(openButton);
    }
    private static void ImportFixtures(IntPtr window, string directory, string destination) {
        string[] files = Directory.GetFiles(directory, "fixture-*");
        if (files.Length != 5) throw new InvalidOperationException("Expected the five labeled TIA export fixtures.");
        Click(Find(window, "tia-open-exports", "\u6253\u5f00\u5bfc\u51fa\u8d44\u6599"));
        uint process;
        GetWindowThreadProcessId(window, out process);
        var end = DateTime.UtcNow.AddSeconds(6);
        IntPtr dialog = IntPtr.Zero;
        do {
            EnumWindows(delegate(IntPtr handle, IntPtr state) {
                uint owner;
                GetWindowThreadProcessId(handle, out owner);
                var className = new StringBuilder(48);
                GetClassName(handle, className, className.Capacity);
                if (owner == process && IsWindowVisible(handle) && className.ToString() == "#32770") dialog = handle;
                return dialog == IntPtr.Zero;
            }, IntPtr.Zero);
            if (dialog == IntPtr.Zero) Thread.Sleep(100);
        } while (dialog == IntPtr.Zero && DateTime.UtcNow < end);
        if (dialog == IntPtr.Zero) throw new InvalidOperationException("The installed file picker did not open.");
        SetWindowPos(dialog, new IntPtr(-1), 0, 0, 0, 0, 0x0043);
        SetForegroundWindow(dialog);
        try {
            EnterFileNames(dialog, directory);
            Thread.Sleep(400);
            var selected = string.Join(" ", Array.ConvertAll(files, path => "\"" + Path.GetFileName(path) + "\""));
            EnterFileNames(dialog, selected);
            end = DateTime.UtcNow.AddSeconds(10);
            const string heading = "\u5de5\u7a0b\u5bfc\u51fa\u8d44\u6599\uff085 \u4e2a\u6587\u4ef6\uff09";
            const string scope = "TIA \u5de5\u7a0b\u5bf9\u8c61";
            do {
                Thread.Sleep(200);
                if (IsWindowVisible(dialog)) continue;
                try {
                    Find(window, "tia-engineering-tree", scope);
                    Find(window, "expected-five-fixtures", heading);
                    SetWindowPos(window,new IntPtr(-1),0,0,0,0,0x0043);
                    SetForegroundWindow(window);
                    return;
                } catch (InvalidOperationException) {  /* tools acceptance script: best-effort cleanup/probe, ignore */ }
            } while (DateTime.UtcNow < end);
            throw new InvalidOperationException("The installed workbench never reported the five imported fixture files. File dialog still visible: " + IsWindowVisible(dialog));
        } catch {
            if (IsWindowVisible(dialog)) Save(dialog, Path.Combine(destination, "installed-tia-import-dialog-failure.png"));
            Save(window, Path.Combine(destination, "installed-tia-import-failure.png"));
            throw;
        }
    }
    private static void BuildDiffPreview(IntPtr window) {
        SelectTab(window, "tia-tab-programming", "\u7a0b\u5e8f\u7f16\u8f91");
        const string template = "\u8f7d\u5165\u7f29\u653e\u6a21\u677f";
        Click(Find(window, "tia-scl-template", template));
        var blockName = Find(window, "tia-scl-name", "\u7f29\u653e\u5757\u540d\u79f0");
        Click(blockName);
        SendKeys.SendWait("^a");
        SendKeys.SendWait("FB_AnalogScaleReviewed");
        Click(Find(window, "tia-scl-template", template));
        Find(window, "tia-scl-diff-lines", "SCL \u53cc\u680f\u884c\u5dee\u5f02");
    }
    private static IntPtr OwnedWindow(IntPtr window, string caption) {
        uint process;
        GetWindowThreadProcessId(window, out process);
        IntPtr result = IntPtr.Zero;
        var deadline = DateTime.UtcNow.AddSeconds(6);
        do {
            EnumWindows(delegate(IntPtr handle, IntPtr state) {
                uint owner;
                GetWindowThreadProcessId(handle, out owner);
                if (owner != process || !IsWindowVisible(handle)) return true;
                var title = new StringBuilder(160);
                GetWindowText(handle, title, title.Capacity);
                if (title.ToString() == caption) result = handle;
                return result == IntPtr.Zero;
            }, IntPtr.Zero);
            if (result == IntPtr.Zero) Thread.Sleep(100);
        } while (result == IntPtr.Zero && DateTime.UtcNow < deadline);
        if (result == IntPtr.Zero) throw new InvalidOperationException("The installed app did not open " + caption);
        return result;
    }
    public static int CaptureTiaPages(IntPtr window, string destination, string fixtureDirectory) {
        var shots = new List<string>();
        Action<IntPtr, string> capture = delegate(IntPtr handle, string name) {
            if (!Save(handle, Path.Combine(destination, name + ".png"))) throw new InvalidOperationException("Could not capture " + name);
            shots.Add(name);
        };
        SendKeys.SendWait("^a");
        capture(window, "installed-tia-input-selection");
        bool hasFixtures = !string.IsNullOrEmpty(fixtureDirectory);
        if (hasFixtures) {
            ImportFixtures(window, fixtureDirectory, destination);
            Click(Find(window, "tia-bind-project", "\u7ed1\u5b9a\u5de5\u7a0b"));
            var binding = OwnedWindow(window, "\u7ed1\u5b9a\u5de5\u7a0b \u00b7 PLC\u3001\u5bf9\u8c61\u4e0e\u80fd\u529b");
            Click(Find(binding, "mark-binding-test-source", "\u6807\u8bb0\u4e3a\u6d4b\u8bd5\u8d44\u6599"));
            if (!Save(binding, Path.Combine(destination, "installed-v43-binding.png"))) throw new InvalidOperationException("Could not capture the installed binding wizard");
            Click(Find(binding, "confirm-installed-tia-binding", "\u786e\u8ba4\u7ed1\u5b9a"));
            if (IsWindowVisible(binding)) throw new InvalidOperationException("The target binding was not confirmed");
            SetWindowPos(window,new IntPtr(-1),0,0,0,0,0x0043);
            SetForegroundWindow(window);
            if (!Save(window, Path.Combine(destination, "installed-v43-target.png"))) throw new InvalidOperationException("Could not capture the installed bound workbench");
        }
        string[] labels = { "\u7a0b\u5e8f\u5206\u6790", "\u786c\u4ef6\u7ec4\u6001", "\u7f51\u7edc\u62d3\u6251", "\u53d8\u91cf\u7ba1\u7406", "\u5de5\u7a0b\u5bf9\u6bd4", "\u6d4b\u8bd5\u9a8c\u8bc1" };
        string[] names = { "analysis", "hardware", "topology", "variables", "diff", "validation" };
        for (int i = 0; i < labels.Length; i++) {
            if (hasFixtures && names[i] == "diff") BuildDiffPreview(window);
            else SelectTab(window, "tia-tab-" + names[i], labels[i]);
            if (hasFixtures && names[i] == "validation") {
                SelectTab(window, "tia-tab-programming", "\u7a0b\u5e8f\u7f16\u8f91");
                Click(Find(window, "tia-scl-check", "\u9759\u6001\u68c0\u67e5\u8349\u7a3f"));
            }
            capture(window, "installed-tia-" + names[i]);
        }
        Click(Find(window, "tia-inspect", "\u67e5\u770b\u80fd\u529b\u4e0e\u73af\u5883"));
        Thread.Sleep(300);
        capture(window, "installed-tia-environment");
        Click(Find(window, "tia-toggle-assistant", "\u6536\u8d77\u52a9\u624b"));
        capture(window, "installed-tia-assistant-collapsed");
        Click(Find(window, "tia-reset-layout", "\u6062\u590d\u9ed8\u8ba4\u5e03\u5c40"));
        if (hasFixtures) SelectTab(window, "tia-tab-programming", "\u7a0b\u5e8f\u7f16\u8f91");
        capture(window, "installed-tia-layout-default");
        Click(Find(window, "tia-voice", "\u5de5\u7a0b\u8bed\u97f3"));
        IntPtr voice = OwnedWindow(window, "\u535a\u56fe\u5b9e\u65f6\u8bed\u97f3");
        try { capture(voice, "installed-tia-voice"); }
        finally { PostMessage(voice, 0x0010, IntPtr.Zero, IntPtr.Zero); }
        File.WriteAllLines(Path.Combine(destination, "installed-tia-screenshots.txt"), shots.ToArray());
        return shots.Count + 1;
    }
    public static bool Save(IntPtr window, string path) {
        Rect rect; if (!GetWindowRect(window, out rect)) return false;
        using (var image = new Bitmap(rect.Right-rect.Left, rect.Bottom-rect.Top))
        using (var g = Graphics.FromImage(image)) {
            IntPtr dc = g.GetHdc(); bool copied;
            try { copied=PrintWindow(window, dc, 2); } finally { g.ReleaseHdc(dc); }
            if (copied) image.Save(path, ImageFormat.Png);
            return copied;
        }
    }
}
