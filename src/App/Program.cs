using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("轻截 SnapLite 编辑器")]
[assembly: System.Reflection.AssemblyProduct("SnapLite")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]

namespace SnapLite
{
    internal static class Program
    {
        // Values correspond to the private WM_APP messages in Native/Tray.cpp.
        private enum Command { Reserve = 0x8001, Finish, Ready, Done, Saved, Error, SettingsWindow }
        private static IntPtr host, current;
        private static readonly IntPtr pid = new IntPtr(Process.GetCurrentProcess().Id);
        private static SettingsStore store;
        private static PinForm pin;

        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        private static bool Send(Command cmd, int value = 0)
        {
            return SendMessage(host, (int)cmd, pid, new IntPtr(value)) != IntPtr.Zero;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length != 5) return;
            try
            {
                host = new IntPtr(long.Parse(args[1]));
                if (args[0] == "capture")
                {
                    InitUI();
                    IntPtr ready = new IntPtr(long.Parse(args[4]));
                    try { if (WaitForSingleObject(ready, 10000) != 0) return; }
                    finally { CloseHandle(ready); }
                    using (var frame = new SharedFrame(new IntPtr(long.Parse(args[3]))))
                    using (var overlay = new Overlay(frame.Read(), Export))
                    {
                        if (frame.Cancelled) return;
                        overlay.Load += delegate { frame.SeedSelection(overlay); };
                        overlay.Shown += delegate {
                            overlay.Update();
                            if (!Send(Command.Ready)) { overlay.Close(); return; }
                            frame.Resume(overlay);
                        };
                        current = SharedFrame.Map(new IntPtr(long.Parse(args[2])), 131072);
                        if (!frame.Cancelled) Application.Run(overlay);
                    }
                    Send(Command.Done);
                    if (pin != null) using (pin) Application.Run(pin);
                    return;
                }
                current = SharedFrame.Map(new IntPtr(long.Parse(args[2])), 131072);
#if SNAP_TEST
                string path = Path.GetFullPath("config.json");
#else
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                           "SnapLite", "config.json");
#endif
                store = new SettingsStore(path);
                switch (args[0])
                {
                    case "sync": Reload(); break;
                    case "settings":
                        InitUI();
                        Settings value = Current();
                        bool active = Send(Command.SettingsWindow);
                        using (Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                        using (var form = new SettingsForm(value, active ? value.Hotkey.ToString() : null, icon,
                            next => Apply(next, true)))
                        {
                            SendMessage(host, (int)Command.SettingsWindow, pid, form.Handle);
                            Application.Run(form);
                        }
                        break;
                    case "folder":
                        string folder = Current().DirectoryPath;
                        Directory.CreateDirectory(folder);
                        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
                        break;
                }
            }
            catch (Exception ex)
            {
                if (args[0] == "capture") Send(Command.Error, 3);
                else if (args[0] == "sync") Send(Command.Error, 1);
                else MessageBox.Show(ex.Message, "轻截", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { if (current != IntPtr.Zero) SharedFrame.UnmapViewOfFile(current); }
        }

        private static void InitUI()
        {
            Dpi.Initialize();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
        }

        // A session-local mapping holds the last accepted hotkey and directory.
        // No JSON parsing or settings lock is needed on the capture path.
        private static void Locked(Action work)
        {
            using (var gate = new Mutex(false, @"Local\SnapLite.Config." + host))
            {
                try { gate.WaitOne(); } catch (AbandonedMutexException) { }
                try { work(); } finally { gate.ReleaseMutex(); }
            }
        }

        private static Settings Current()
        {
            string text = null;
            Locked(delegate { text = Marshal.PtrToStringUni(current); });
            if (String.IsNullOrEmpty(text)) return Settings.Defaults();
            int at = text.IndexOf('\n');
            return new Settings(text.Substring(0, at), text.Substring(at + 1));
        }

        private static void Reload()
        {
            Locked(delegate {
                Settings next;
                try
                {
                    if (!File.Exists(store.FilePath)) store.Save(Settings.Defaults());
                    next = store.Load();
                }
                catch
                {
                    Send(Command.Error, 1);
                    if (Marshal.ReadInt16(current) != 0) return;
                    next = Settings.Defaults();
                }
                try { Apply(next, false); }
                catch (InvalidOperationException) { Send(Command.Error, 2); }
            });
        }

        private static void Apply(Settings next, bool persist)
        {
            Locked(delegate {
                char[] data = (next.Hotkey.ToString() + "\n" + next.DirectoryPath + "\0").ToCharArray();
                if (data.Length > 65536) throw new IOException("截图目录过长。");
                int chord = ((int)next.Hotkey.Modifiers << 16) | (int)next.Hotkey.Key;
                if (!Send(Command.Reserve, chord))
                {
                    if (!persist && Marshal.ReadInt16(current) == 0) Marshal.Copy(data, 0, current, data.Length);
                    throw new InvalidOperationException("热键注册失败，可能已被占用，请尝试其他组合键。");
                }
                bool ok = false;
                try
                {
                    if (persist) store.Save(next);
                    Marshal.Copy(data, 0, current, data.Length);
                    ok = true;
                }
                finally { Send(Command.Finish, ok ? 1 : 0); }
            });
        }

        private static void Save(Bitmap image)
        {
            Output.Save(image, Current().DirectoryPath);
            Send(Command.Saved);
        }

        private static void Export(Tool tool, Bitmap image, Point location)
        {
            if (tool == Tool.Save) Save(image);
            else if (tool == Tool.Pin) pin = new PinForm(image, location, Save);
            else Output.Copy(image);
        }
    }
}
