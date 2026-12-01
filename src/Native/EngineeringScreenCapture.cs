using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using DeskBox.AppServices;

namespace DeskBox.Native
{
    internal static class EngineeringScreenCapture
    {
        private const int ExtendedFrameBounds = 9;

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
            internal Rectangle Bounds { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }

        private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, ref Rect bounds, IntPtr data);

        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool GetPhysicalCursorPos(out Point point);
        [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr awareness);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect bounds);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height,
            IntPtr source, int sourceX, int sourceY, uint operation);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect bounds, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();

        internal static Point CursorPixel()
        {
            Point point;
            if (!GetPhysicalCursorPos(out point)) throw new InvalidOperationException("无法识别鼠标所在屏幕。");
            return point;
        }

        internal static Bitmap Read(ScreenEvidenceMode mode, IntPtr window, Point point, CancellationToken token, out Rectangle bounds)
        {
            var previous = EnablePhysicalCoordinates();
            try
            {
                token.ThrowIfCancellationRequested();
                var monitors = new List<Rectangle>();
                if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr h, IntPtr dc, ref Rect rect, IntPtr data)
                {
                    if (rect.Right > rect.Left && rect.Bottom > rect.Top) monitors.Add(rect.Bounds);
                    return true;
                }, IntPtr.Zero) || monitors.Count == 0)
                    throw new InvalidOperationException("没有可截图的交互显示器。");

                Rectangle requested;
                switch (mode)
                {
                    case ScreenEvidenceMode.Window:
                        requested = ForegroundBounds(window);
                        break;
                    case ScreenEvidenceMode.Display:
                        requested = monitors.FirstOrDefault(monitor => monitor.Contains(point));
                        if (requested.IsEmpty) throw new InvalidOperationException("鼠标所在屏幕已变化，请重新截图。");
                        break;
                    case ScreenEvidenceMode.Desktop:
                        requested = monitors.Aggregate(Rectangle.Union);
                        break;
                    default:
                        throw new ArgumentException("请选择窗口、当前屏幕或所有屏幕。");
                }

                var parts = monitors.Select(monitor => Rectangle.Intersect(monitor, requested))
                    .Where(part => part.Width > 0 && part.Height > 0).ToArray();
                if (parts.Length == 0) throw new InvalidOperationException("目标窗口没有显示在可截图的屏幕上。");
                bounds = parts.Aggregate(Rectangle.Union);
                if (bounds.Width > 16384 || bounds.Height > 16384 || (long)bounds.Width * bounds.Height > 32000000)
                    throw new InvalidOperationException("截图超过 3200 万像素，请选择单个屏幕或窗口。");

                // Wait for the desktop to finish compositing after the invoking menu has closed.
                DwmFlush();
                var image = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
                try
                {
                    CopyPixels(image, bounds.Location, parts, mode == ScreenEvidenceMode.Window ? window : IntPtr.Zero, token);
                    return image;
                }
                catch { image.Dispose(); throw; }
            }
            finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
        }

        private static void CopyPixels(Bitmap image, Point origin, Rectangle[] parts, IntPtr window, CancellationToken token)
        {
            var desktop = GetDC(IntPtr.Zero);
            if (desktop == IntPtr.Zero) throw new InvalidOperationException("无法读取当前 Windows 桌面。");
            try
            {
                using (var graphics = Graphics.FromImage(image))
                {
                    graphics.Clear(Color.Black);
                    var destination = graphics.GetHdc();
                    try
                    {
                        foreach (var part in parts)
                        {
                            token.ThrowIfCancellationRequested();
                            RequireForeground(window);
                            if (!BitBlt(destination, part.X - origin.X, part.Y - origin.Y, part.Width, part.Height,
                                desktop, part.X, part.Y, (uint)(CopyPixelOperation.SourceCopy | CopyPixelOperation.CaptureBlt)))
                                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows 无法读取目标区域的像素。");
                        }
                    }
                    finally { graphics.ReleaseHdc(destination); }
                }
                token.ThrowIfCancellationRequested();
                RequireForeground(window);
            }
            finally { ReleaseDC(IntPtr.Zero, desktop); }
        }

        private static void RequireForeground(IntPtr window)
        {
            if (window != IntPtr.Zero && window != Win32.GetForegroundWindow())
                throw new InvalidOperationException("前台窗口已改变，请聚焦目标窗口后重新截图。");
        }

        private static Rectangle ForegroundBounds(IntPtr window)
        {
            if (window == IntPtr.Zero || window != Win32.GetForegroundWindow() || !Win32.IsWindowVisible(window) || IsIconic(window))
                throw new InvalidOperationException("请聚焦要取证的可见窗口，再使用截图快捷键。");
            Rect rect;
            if (DwmGetWindowAttribute(window, ExtendedFrameBounds, out rect, Marshal.SizeOf(typeof(Rect))) != 0 &&
                !GetWindowRect(window, out rect))
                throw new InvalidOperationException("无法读取前台窗口的屏幕范围。");
            return rect.Bounds;
        }

        private static IntPtr EnablePhysicalCoordinates()
        {
            try
            {
                var previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
                return previous != IntPtr.Zero ? previous : SetThreadDpiAwarenessContext(new IntPtr(-3));
            }
            catch (EntryPointNotFoundException) { return IntPtr.Zero; }
        }
    }
}
