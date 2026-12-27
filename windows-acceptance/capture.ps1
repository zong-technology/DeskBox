# Run in a bounded worker so a stuck window or UIA provider cannot block cleanup.
param(
    [int]$AppId,
    [ValidateSet('WaitForWindow','PrintWindow','CopyFromScreen','UIA')][string]$Mode,
    [string]$Run = (Get-Location).Path
)
$ErrorActionPreference = 'Stop'
try {
    # ShowInTaskbar=false can give a visible WinForms window a hidden owner.
    # Process.MainWindowHandle skips owned windows. Inspect only this launch.
    Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class CaptureNative {
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    private delegate bool EnumProc(IntPtr hwnd, IntPtr arg);
    [DllImport("user32.dll", SetLastError=true)] static extern bool EnumWindows(EnumProc callback, IntPtr arg);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int length);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr w, IntPtr l);

    public static IntPtr Find(int appId, out string details) {
        var log = new StringBuilder();
        IntPtr main = IntPtr.Zero;
        int matches = 0;
        if (!EnumWindows(delegate(IntPtr hwnd, IntPtr arg) {
            int pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid != appId) return true;
            var title = new StringBuilder(256);
            var kind = new StringBuilder(256);
            GetWindowText(hwnd, title, title.Capacity);
            GetClassName(hwnd, kind, kind.Capacity);
            bool visible = IsWindowVisible(hwnd);
            log.AppendFormat(" [hwnd={0} owner={1} visible={2} class={3} title={4}]",
                hwnd, GetWindow(hwnd, 4 /* GW_OWNER */), visible, kind, title.ToString().Replace('\r',' ').Replace('\n',' '));
            if (visible && title.ToString() == "DeskBox" && kind.ToString().StartsWith("WindowsForms", StringComparison.Ordinal)) {
                main = hwnd;
                matches++;
            }
            return true;
        }, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        details = "matches=" + matches + (log.Length == 0 ? " windows=none" : log.ToString());
        return matches == 1 ? main : IntPtr.Zero;
    }

    public static bool Close(int appId) {
        string details;
        IntPtr hwnd = Find(appId, out details);
        return hwnd != IntPtr.Zero && PostMessage(hwnd, 0x10 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
    }
}
'@
    $app = Get-Process -Id $AppId
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $previous = $null
    $details = ''
    do {
        $app.Refresh()
        if ($app.HasExited) { throw "DeskBox pid=$AppId exited during $Mode" }
        $window = [CaptureNative]::Find($AppId, [ref]$details)
        if ($details -cne $previous) {
            Add-Content -LiteralPath "$Run\windows.log" -Encoding UTF8 -Value "$(Get-Date -Format o) $Mode pid=$AppId alive=True $details"
            $previous = $details
        }
        if ($Mode -ne 'WaitForWindow' -or $window -ne [IntPtr]::Zero) { break }
        if ($watch.Elapsed.TotalSeconds -ge 45) { throw "No main window after 45s, pid=$AppId alive=True $details" }
        Start-Sleep -Milliseconds 250
    } while ($true)
    if ($Mode -eq 'WaitForWindow') { return $window }
    if ($window -eq [IntPtr]::Zero) { throw "Main window unavailable, pid=$AppId $details" }
    if ($Mode -eq 'UIA') {
        Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
        $root = [Windows.Automation.AutomationElement]::FromHandle($window)
        $walker = [Windows.Automation.TreeWalker]::ControlViewWalker
        function Write-Tree($node, [int]$depth) {
            $info = $node.Current
            ('  ' * $depth) + $info.ControlType.ProgrammaticName + ' ' + $info.Name
            $child = $walker.GetFirstChild($node)
            while ($null -ne $child) {
                Write-Tree $child ($depth + 1)
                $child = $walker.GetNextSibling($child)
            }
        }
        Write-Tree $root 0 | Set-Content -LiteralPath "$run\controls.txt" -Encoding UTF8
        $result = 'controls.txt'
    } else {
        Add-Type -AssemblyName System.Drawing, System.Windows.Forms
        if ($Mode -eq 'PrintWindow') {
            $rect = New-Object CaptureNative+Rect
            if (![CaptureNative]::GetWindowRect($window, [ref]$rect)) { throw 'GetWindowRect returned false' }
            $width = $rect.Right - $rect.Left
            $height = $rect.Bottom - $rect.Top
        } else {
            $screen = [Windows.Forms.SystemInformation]::VirtualScreen
            $width = $screen.Width
            $height = $screen.Height
        }
        $bitmap = [Drawing.Bitmap]::new($width, $height, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
        try {
            $graphics = [Drawing.Graphics]::FromImage($bitmap)
            try {
                if ($Mode -eq 'PrintWindow') {
                    $dc = $graphics.GetHdc()
                    try {
                        if (![CaptureNative]::PrintWindow($window, $dc, 2)) { throw 'PrintWindow returned false' }
                    } finally { $graphics.ReleaseHdc($dc) }
                } else {
                    $graphics.CopyFromScreen($screen.Location, [Drawing.Point]::Empty, $screen.Size)
                }
            } finally { $graphics.Dispose() }
            # A disconnected desktop can return success with a solid bitmap.
            $first = $bitmap.GetPixel(0,0).ToArgb()
            $blank = $true
            :rows for ($y = 0; $y -lt $height; $y += 16) {
                for ($x = 0; $x -lt $width; $x += 16) {
                    if ($bitmap.GetPixel($x,$y).ToArgb() -ne $first) { $blank = $false; break rows }
                }
            }
            if ($blank) { throw 'Uniform pixel sample' }
            $path = "$run\DeskBox.png"
            $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png)
            $result = "DeskBox.png ${width}x${height} bytes=$((Get-Item -LiteralPath $path).Length)"
        } finally { $bitmap.Dispose() }
    }
    "OK $Mode $result" | Set-Content "$Mode.log" -Encoding UTF8
} catch {
    if ($Mode -eq 'WaitForWindow') { throw }
    "ERROR $Mode $_ $($_.ScriptStackTrace)" | Set-Content "$Mode.log" -Encoding UTF8
    exit 1
}
