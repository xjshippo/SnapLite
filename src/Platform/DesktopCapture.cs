using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace SnapLite
{
    internal sealed class FrozenFrame : IDisposable
    {
        public readonly Bitmap Image;
        public readonly DesktopSpace Space;
        private readonly Rectangle[] windows;

        // Window rectangles arrive in physical screen coordinates, front to back.
        public FrozenFrame(Bitmap image, DesktopSpace space, Rectangle[] screenWindows)
        {
            Image = image;
            Space = space;
            windows = Array.ConvertAll(screenWindows, r => Rectangle.Intersect(space.ImageBounds, space.ToImage(r)));
        }

        public Rectangle Pick(Point point)
        {
            foreach (Rectangle r in windows) if (r.Contains(point)) return r;
            return Space.MonitorAt(point);
        }

        public void Dispose() { Image.Dispose(); }
    }


    internal static class Dpi
    {
        [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        public static void Initialize()
        {
            // The embedded manifest establishes process awareness before the CLR starts.
            // Reinforce the UI thread context before any HWND is created.
            try { SetThreadDpiAwarenessContext(new IntPtr(-4)); }
            catch (EntryPointNotFoundException) { /* PerMonitor manifest fallback */ }
        }

        public static float At(Point screen)
        {
            uint x, y;
            return GetDpiForMonitor(MonitorFromPoint(screen, 2), 0, out x, out y) == 0 ? x / 96f : 1f;
        }
    }

    internal static class DesktopCapture
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
            public Rectangle AsRectangle() { return Rectangle.FromLTRB(Left, Top, Right, Bottom); }
        }

        private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, ref Rect bounds, IntPtr data);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);

        public static DesktopSpace Layout()
        {
            List<Rectangle> monitors = new List<Rectangle>();
            MonitorCallback collect = delegate(IntPtr monitor, IntPtr dc, ref Rect rect, IntPtr data) {
                monitors.Add(rect.AsRectangle());
                return true;
            };
            if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, collect, IntPtr.Zero) || monitors.Count == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法获取显示器布局。");
            Rectangle all = monitors[0];
            foreach (Rectangle m in monitors) all = Rectangle.Union(all, m);
            return new DesktopSpace(all, monitors.ToArray());
        }
    }
}
