using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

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

    internal interface IDesktopCapture { FrozenFrame Freeze(); }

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

    internal sealed class DesktopCapture : IDesktopCapture
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
            public Rectangle AsRectangle() { return Rectangle.FromLTRB(Left, Top, Right, Bottom); }
        }

        private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, ref Rect bounds, IntPtr data);
        private delegate bool WindowCallback(IntPtr window, IntPtr data);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int length);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(IntPtr target, int x, int y, int w, int h, IntPtr source, int left, int top, uint mode);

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

        private static Rectangle[] SnapshotWindows()
        {
            List<Rectangle> windows = new List<Rectangle>();
            StringBuilder name = new StringBuilder(256);
            EnumWindows(delegate(IntPtr window, IntPtr data) {
                if (!IsWindowVisible(window) || IsIconic(window)) return true;
                int cloaked;
                if (DwmGetWindowAttribute(window, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                GetClassName(window, name, name.Capacity);
                string cls = name.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "tooltips_class32" ||
                    cls == "SysShadow" || cls == "Windows.UI.Core.CoreWindow") return true;
                Rect r;
                // DWMWA_EXTENDED_FRAME_BOUNDS excludes invisible resize margins.
                if (DwmGetWindowAttribute(window, 9, out r, 16) != 0 && !GetWindowRect(window, out r)) return true;
                Rectangle b = r.AsRectangle();
                if (b.Width > 1 && b.Height > 1) windows.Add(b);
                return true;
            }, IntPtr.Zero);
            return windows.ToArray();
        }

        public FrozenFrame Freeze()
        {
            DesktopSpace space = Layout();
            Rectangle bounds = space.ScreenBounds;
            Rectangle[] windows = SnapshotWindows();
            Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
            try
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Black);
                    IntPtr screen = GetDC(IntPtr.Zero);
                    if (screen == IntPtr.Zero) throw new InvalidOperationException("无法读取当前桌面。");
                    try
                    {
                        IntPtr dest = g.GetHdc();
                        try
                        {
                            // SRCCOPY | CAPTUREBLT. A single blit keeps adjoining monitors in one frame.
                            if (!BitBlt(dest, 0, 0, bounds.Width, bounds.Height, screen, bounds.Left, bounds.Top, 0x40CC0020))
                                throw new Win32Exception(Marshal.GetLastWin32Error());
                        }
                        finally { g.ReleaseHdc(dest); }
                    }
                    finally { ReleaseDC(IntPtr.Zero, screen); }
                    using (Region gaps = new Region(space.ImageBounds))
                    {
                        foreach (Rectangle monitor in space.Monitors) gaps.Exclude(monitor);
                        g.FillRegion(Brushes.Black, gaps);
                    }
                }
                return new FrozenFrame(bitmap, space, windows);
            }
            catch { bitmap.Dispose(); throw; }
        }
    }
}
