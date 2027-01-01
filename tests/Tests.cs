using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class FakeKeys : IHotkeyBackend
    {
        public readonly HashSet<int> Registered = new HashSet<int>();
        public bool Conflict;
        public void Register(int id, Shortcut key)
        {
            if (Conflict || !Registered.Add(id)) throw new InvalidOperationException();
        }
        public void Unregister(int id) { Registered.Remove(id); }
    }

    internal static class Tests
    {
        private static int checks;
        internal static void Assert(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            checks++;
        }
        private static void Throws<T>(Action code, string label) where T : Exception
        {
            try { code(); }
            catch (T) { checks++; return; }
            throw new Exception("Expected exception: " + label);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                Dpi.Initialize();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                GeometryChecks();
                SettingsChecks();
                ImageChecks();
                UiChecks();
                if (args.Contains("--smoke")) Smoke();
                Console.WriteLine("PASS: {0} checks", checks);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }

        private static void GeometryChecks()
        {
            Rectangle left = new Rectangle(-2560, -360, 2560, 1440);
            Rectangle right = new Rectangle(0, 0, 1920, 1080);
            DesktopSpace s = new DesktopSpace(Rectangle.Union(left, right), new[] { left, right });
            Assert(s.ImageBounds == new Rectangle(0, 0, 4480, 1440), "union");
            Assert(Geometry.DragBounds(new Point(4479, 1439), Point.Empty, s.ImageBounds) == s.ImageBounds,
                "reverse selection includes last pixel");
            Assert(s.ToImage(Point.Empty) == new Point(2560, 360), "physical origin");
            Assert(s.ToScreen(s.ToImage(new Point(-1412, -123))) == new Point(-1412, -123), "round trip");
            Assert(s.BestMonitor(new Rectangle(2510, 600, 340, 200)) == s.Monitors[1], "dominant monitor");
            Rectangle r = Geometry.Between(new Point(154, 239), new Point(34, 49));
            Assert(r == new Rectangle(34, 49, 120, 190), "reverse drag");
            Assert(Geometry.Move(r, -100, 2000, s.ImageBounds) == new Rectangle(0, 1250, 120, 190), "clamped move");
            foreach (Edge e in Geometry.Handles)
            {
                Point p = Geometry.Handle(r, e);
                Assert(Geometry.Hit(r, p, 5) == e, "edge hit " + e);
                p.Offset(8, 9);
                Rectangle resized = Geometry.Resize(r, e, p, s.ImageBounds);
                Assert(resized.Width > 0 && resized.Height > 0 && resized != r && s.ImageBounds.Contains(resized), "resize " + e);
            }
            Assert(Geometry.Resize(r, Edge.Left | Edge.Top, new Point(900, 900), s.ImageBounds).Size == new Size(1, 1), "no inversion");
            using (var frame = new FrozenFrame(new Bitmap(1, 1), s, new[] {
                new Rectangle(-10,-40, 90, 100), new Rectangle(-20,-60, 190, 120) }))
            {
                Assert(frame.Pick(s.ToImage(new Point(-1,0))) == new Rectangle(2550, 320, 90, 100), "front window");
                Assert(frame.Pick(s.ToImage(new Point(110,4))).Width == 190, "next window");
                Assert(frame.Pick(s.ToImage(new Point(-1600,-100))) == s.Monitors[0], "desktop fallback");
            }
            var bar = new Toolbar();
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f, 3f })
            foreach (Rectangle screen in s.Monitors)
            {
                bar.Active = Tool.Text;
                bar.Layout(screen, screen, scale);
                Assert(screen.Contains(bar.Bounds), "in-screen toolbar at " + scale);
                bar.Layout(screen, new Rectangle(screen.Right - 8, screen.Top, 8, 9), scale);
                Assert(screen.Contains(bar.Bounds), "small crop toolbar at " + scale);
            }
            Console.WriteLine("OK  coordinates, z-order, all resize handles and DPI layouts");
        }

        private static void SettingsChecks()
        {
            Assert(Settings.Defaults().Hotkey.ToString() == "Alt+A", "default");
            Assert(Shortcut.Parse(" shift + ctrl + 7 ").ToString() == "Ctrl+Shift+7", "shortcut normalize");
            Assert(Shortcut.Parse("PrintScreen").ToString() == "PrintScreen", "print screen");
            foreach (string key in new[] { "Alt", "A", "Ctrl++", "Bad+G", "Alt+Alt+B", "F12", "Win+123", "Shift+F25" })
                Throws<FormatException>(() => Shortcut.Parse(key), key);
            var fake = new FakeKeys();
            using (var keys = new HotkeyBinding(fake))
            {
                keys.Change(Shortcut.Parse("Alt+A"), null);
                fake.Conflict = true;
                Throws<InvalidOperationException>(() => keys.Change(Shortcut.Parse("Ctrl+B"), null), "conflict");
                Assert(keys.Active == "Alt+A" && keys.Matches(1), "preserve old after conflict");
                fake.Conflict = false;
                Throws<IOException>(() => keys.Change(Shortcut.Parse("Ctrl+B"), () => { throw new IOException(); }), "disk failure");
                Assert(fake.Registered.SetEquals(new[] { 1 }), "rollback after write failure");
                keys.Change(Shortcut.Parse("Ctrl+B"), null);
                Assert(keys.Active == "Ctrl+B" && keys.Matches(2) && fake.Registered.Count == 1, "replace");
            }
            Assert(fake.Registered.Count == 0, "release");
            string file = Path.GetFullPath(@"obj\config.test.json");
            var store = new SettingsStore(file);
            store.Save(Settings.Defaults());
            string path = Path.GetFullPath(@"obj\图片 01");
            store.Save(new Settings("Shift+F8", path));
            Settings next = store.Load();
            Assert(next.DirectoryPath == path && next.Hotkey.ToString() == "Shift+F8", "round-trip");
            File.WriteAllText(file, "{\"hotkey\":123}");
            Throws<FormatException>(() => store.Load(), "invalid JSON value");
            File.WriteAllText(file, "{\"hotkey\":\"Alt+Q\"}");
            Assert(store.Load().DirectoryPath == Settings.Defaults().DirectoryPath, "minimal JSON");
            using (var watcher = new SettingsWatcher(file, () => { next = store.Load(); }))
            {
                store.Save(new Settings("Ctrl+Shift+S", path));
                PumpUntil(() => next.Hotkey.ToString() == "Ctrl+Shift+S");
                Assert(next.Hotkey.ToString() == "Ctrl+Shift+S", "watch atomic replace");
                File.WriteAllText(file, "{\"hotkey\":\"Alt+K\"}");
                PumpUntil(() => next.Hotkey.ToString() == "Alt+K");
                Assert(next.Hotkey.ToString() == "Alt+K", "watch edit");
            }
            File.Delete(file);
            Console.WriteLine("OK  hotkey rollback, UTF-8 config and live reloading");
        }

        private static void PumpUntil(Func<bool> complete)
        {
            DateTime until = DateTime.UtcNow.AddSeconds(3);
            while (!complete() && DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(15); }
        }

        private static void ImageChecks()
        {
            using (Bitmap source = new Bitmap(240, 170, PixelFormat.Format32bppRgb))
            {
                for (int y = 0; y < source.Height; y++)
                for (int x = 0; x < source.Width; x++)
                    source.SetPixel(x, y, Color.FromArgb(x, y, 31));
                var area = new Rectangle(10, 30, 210, 120);
                var history = new History();
                using (Bitmap crop = Composer.Crop(source, area, history))
                {
                    Assert(crop.Size == area.Size, "crop size");
                    Assert(crop.GetPixel(0, 0) == source.GetPixel(10,30), "first pixel");
                    Assert(crop.GetPixel(209, 119) == source.GetPixel(219,149), "last pixel");
                }
                foreach (Tool tool in new [] { Tool.Box, Tool.Ellipse, Tool.Pen, Tool.Arrow, Tool.Mosaic, Tool.Text })
                {
                    var m = new Mark(tool, Color.Aqua, 4, new Point(40, 47)) { TextSize = 22, Text = "文字 Test" };
                    m.Extend(new Point(149, 121));
                    history.Add(m);
                    using (Bitmap bmp = Composer.Crop(source, area, history))
                    {
                        int changed = 0;
                        for (int y = 0; y < bmp.Height; y += 2)
                        for (int x = 0; x < bmp.Width; x += 2)
                            if (bmp.GetPixel(x,y) != source.GetPixel(x+10,y+30)) changed++;
                        Assert(changed > 25, "render " + tool);
                        if (tool == Tool.Mosaic)
                            Assert(bmp.GetPixel(35, 20) == bmp.GetPixel(36, 21), "mosaic tile");
                    }
                    history.Undo();
                    Assert(history.CanRedo && !history.CanUndo, "undo " + tool);
                    history.Redo();
                    Assert(!history.CanRedo && history.CanUndo, "redo " + tool);
                    history.Undo();
                }
                Assert(source.GetPixel(40, 47).R == 40, "immutable source");
                history.Redo();
                using (Bitmap bmp = Composer.Crop(source, area, history))
                {
                    DataObject payload = Output.ClipboardImage(bmp);
                    Assert(payload.ContainsImage() && payload.GetImage().Size == area.Size, "clipboard image payload");
                    string file = Output.Save(bmp, "obj");
                    using (var saved = new Bitmap(file)) Assert(saved.Size == area.Size, "PNG");
                    File.Delete(file);
                }
            }
            Console.WriteLine("OK  crop pixels, six annotation types, undo/redo and PNG");
        }

        private static FrozenFrame Sample()
        {
            Rectangle screen = new Rectangle(0, 0, 1160, 760);
            var bitmap = new Bitmap(screen.Width, screen.Height);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (var backdrop = new System.Drawing.Drawing2D.LinearGradientBrush(screen,
                Color.FromArgb(117, 166, 195), Color.FromArgb(232, 215, 180), 40f))
            {
                g.FillRectangle(backdrop, screen);
                g.FillRectangle(Brushes.WhiteSmoke, 152, 94, 830, 465);
                g.FillRectangle(Brushes.Gainsboro, 152, 94, 830, 40);
                Style.Label(g, "演示窗口", new Rectangle(183, 94, 200, 40), 14, Style.Panel, false);
                Style.Label(g, "拾取屏幕上的每个像素", new Rectangle(212, 190, 650, 65), 35, Style.Panel, false);
                for (int i = 0; i < 4; i++)
                    using (var fill = new SolidBrush(Color.FromArgb(40 + 30 * i, 160 + 12 * i, 146 + 10 * i)))
                        g.FillRectangle(fill, 215 + i * 130, 305, 115, 160);
            }
            return new FrozenFrame(bitmap, new DesktopSpace(screen, new[] { screen }), new[] { new Rectangle(152,94,830,465) });
        }

        private static void UiChecks()
        {
            Tool result = Tool.None;
            Size size = Size.Empty;
            Action<Tool, Bitmap, Point> done = (tool, bmp, point) => { result = tool; size = bmp.Size; };
            using (var form = new Overlay(Sample(), done))
            {
                form.CheckInteractions();
                Assert(result == Tool.Save && size == new Size(820,465), "Ctrl+S dispatch");
            }
            using (var form = new Overlay(Sample(), done)) form.CheckEnter();
            Assert(result == Tool.Copy && size == new Size(830,465), "Enter dispatch");
            result = Tool.None;
            using (var form = new Overlay(Sample(), done)) form.CheckCancel();
            Assert(result == Tool.None, "cancel");
            using (var form = new Overlay(Sample(), done)) form.CheckDouble();
            Assert(result == Tool.Copy, "double click");
            Console.WriteLine("OK  synthetic overlay, editor, toolbar and completion keys");
        }

        [DllImport("user32.dll")] private static extern IntPtr GetThreadDpiAwarenessContext();
        [DllImport("user32.dll")] private static extern bool AreDpiAwarenessContextsEqual(IntPtr first, IntPtr second);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        internal static void SendPointer(IntPtr handle, uint message, IntPtr position)
        {
            SendMessage(handle, message, message == 0x202 ? IntPtr.Zero : new IntPtr(1), position);
        }
        private static void ShowOffscreen(Form form)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.ShowInTaskbar = false;
            form.Location = new Point(-30000, -30000);
            form.Opacity = 0;
            form.Show();
        }

        private static void FormChecks()
        {
            Settings applied = null;
            using (var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            using (var form = new SettingsForm(new Settings("Alt+A", @"D:\Captures\SnapLite"), "Alt+A", icon, value => applied = value))
            {
                ShowOffscreen(form);
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
                    bmp.Save(@"obj\settings.png");
                }
                var box = form.Controls.OfType<TextBox>().First(t => t.ReadOnly);
                SendMessage(box.Handle, 0x100, (IntPtr)Keys.F8, IntPtr.Zero);
                SendMessage(box.Handle, 0x101, (IntPtr)Keys.F8, IntPtr.Zero);
                form.Controls.OfType<Button>().First(b => b.Text == "保存设置").PerformClick();
                Assert(applied != null && applied.Hotkey.ToString() == "F8", "settings recorder and apply");
            }
            bool saved = false;
            using (var sample = new Bitmap(240, 110))
            using (var pin = new PinForm(sample, Point.Empty, image => saved = image.Size == sample.Size))
            {
                ShowOffscreen(pin);
                Assert(pin.TopMost && pin.ClientSize == sample.Size, "pin original size");
                pin.ContextMenuStrip.Items[1].PerformClick();
                Assert(saved, "pin save dispatch");
                pin.ContextMenuStrip.Items[4].PerformClick();
                Assert(pin.IsDisposed, "pin closed");
            }
            using (var form = new Overlay(Sample(), (tool, image, p) => { }))
            {
                form.CheckNativeDrag();
            }
            Console.WriteLine("OK  settings, pin and Win32 mouse messages");
        }

        private static void Smoke()
        {
            Assert(AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), new IntPtr(-4)), "PerMonitorV2");
            using (var window = new HotkeyWindow())
            using (var binding = new HotkeyBinding(window))
            {
                binding.Change(Shortcut.Parse("Ctrl+Shift+Alt+F23"), null);
                binding.Change(Shortcut.Parse("Ctrl+Shift+Alt+F22"), null);
                Assert(binding.Active == "Ctrl+Alt+Shift+F22", "Win32 hotkey registration");
                bool triggered = false;
                window.Pressed += id => triggered = binding.Matches(id);
                SendMessage(window.Handle, 0x0312, new IntPtr(2), IntPtr.Zero);
                Assert(triggered, "WM_HOTKEY dispatch");
            }
            var store = new SettingsStore(@"obj\tray.test.json");
            store.Save(new Settings("Ctrl+Alt+Shift+F22", Path.GetFullPath("obj")));
            using (var tray = new TrayApp(new DesktopCapture(), store))
            {
                Assert(tray.ActiveHotkey == "Ctrl+Alt+Shift+F22", "app startup");
                store.Save(new Settings("Ctrl+Alt+Shift+F23", Path.GetFullPath("obj")));
                PumpUntil(() => tray.ActiveHotkey == "Ctrl+Alt+Shift+F23");
                Assert(tray.ActiveHotkey == "Ctrl+Alt+Shift+F23", "app live rebind");
            }
            File.Delete(store.FilePath);
            using (FrozenFrame frame = new DesktopCapture().Freeze())
            {
                Assert(frame.Image.Size == frame.Space.ScreenBounds.Size, "real desktop bounds");
                Console.WriteLine("OK  Win32 PMv2, RegisterHotKey and in-memory capture: {0} monitor(s), {1}",
                    frame.Space.Monitors.Length, frame.Image.Size);
            }
            FormChecks();
        }
    }
}
