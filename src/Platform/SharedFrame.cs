using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLite
{
    // Anonymous section inherited from the launcher. Never stores desktop pixels on disk.
    internal sealed class SharedFrame : IDisposable
    {
        private const int PixelOffset = 65536;
        private IntPtr view;
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr MapViewOfFile(IntPtr file, uint access, uint high, uint low, UIntPtr bytes);
        [DllImport("kernel32.dll")] internal static extern bool UnmapViewOfFile(IntPtr address);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

        internal static IntPtr Map(IntPtr handle, int bytes)
        {
            IntPtr result = MapViewOfFile(handle, 2, 0, 0, new UIntPtr((uint)bytes));
            int code = Marshal.GetLastWin32Error();
            CloseHandle(handle);
            if (result == IntPtr.Zero) throw new Win32Exception(code);
            return result;
        }

        private readonly DesktopSpace space;
        public SharedFrame(IntPtr handle)
        {
            space = DesktopCapture.Layout();
            Rectangle b = space.ScreenBounds;
            view = Map(handle, checked(PixelOffset + b.Width * b.Height * 4));
        }

        private int Field(int offset) { return Marshal.ReadInt32(view, offset); }
        public bool Cancelled { get { return Field(40) == -1; } }
        public FrozenFrame Read()
        {
            Rectangle b = space.ScreenBounds;
            int count = Field(16);
            if (new Rectangle(Field(0), Field(4), Field(8), Field(12)) != b || count < 0 || count > 4090)
                throw new InvalidOperationException("屏幕布局已改变。");
            Rectangle[] windows = new Rectangle[count];
            for (int i = 0, n = 44; i < count; i++, n += 16)
                windows[i] = Rectangle.FromLTRB(Field(n), Field(n+4), Field(n+8), Field(n+12));
            var image = new Bitmap(b.Width, b.Height, b.Width * 4, PixelFormat.Format32bppRgb,
                                   IntPtr.Add(view, PixelOffset));
            try
            {
                if (space.Monitors.Length > 1)
                using (var gaps = new Region(space.ImageBounds))
                using (var graphics = Graphics.FromImage(image))
                {
                    foreach (Rectangle monitor in space.Monitors) gaps.Exclude(monitor);
                    graphics.FillRegion(Brushes.Black, gaps);
                }
                return new FrozenFrame(image, space, windows);
            }
            catch { image.Dispose(); throw; }
        }

        // Draw an already completed selection on the first paint. Actions wait
        // for the final handoff so an early save or copy is executed only once.
        public void SeedSelection(Overlay overlay)
        {
            if (Field(20) == 2)
                overlay.ResumePreview(2, new Point(Field(24), Field(28)), new Point(Field(32), Field(36)), 0);
        }

        // The native preview has stopped writing before this call.
        public void Resume(Overlay overlay)
        {
            int gesture = Field(20), action = Field(40);
            // Mouse moves may already have reached the editor. Replay stored
            // coordinates only for gestures and actions taken in the preview.
            Point last = gesture == 0 && action == 0
                ? space.ToImage(Cursor.Position) : new Point(Field(32), Field(36));
            overlay.ResumePreview(gesture, new Point(Field(24), Field(28)), last, action);
        }

        public void Dispose()
        {
            if (view != IntPtr.Zero) UnmapViewOfFile(view);
            view = IntPtr.Zero;
        }
    }
}
