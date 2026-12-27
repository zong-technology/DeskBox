# Run in a bounded worker so a stuck window or UIA provider cannot block cleanup.
param([int]$AppId, [ValidateSet('PrintWindow','CopyFromScreen','UIA')][string]$Mode)
$ErrorActionPreference = 'Stop'
$run = (Get-Location).Path
try {
    $app = Get-Process -Id $AppId
    $window = $app.MainWindowHandle
    if (!$window.ToInt64() -or $app.MainWindowTitle -cne 'DeskBox') { throw 'Main window unavailable' }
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
        Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class CaptureNative {
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
}
'@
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
    "ERROR $Mode $_ $($_.ScriptStackTrace)" | Set-Content "$Mode.log" -Encoding UTF8
    exit 1
}
