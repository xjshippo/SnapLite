using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("轻截 SnapLite")]
[assembly: System.Reflection.AssemblyProduct("SnapLite")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace SnapLite
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Dpi.Initialize();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool created;
            using (var instance = new Mutex(true, @"Local\SnapLite.Tray.83B7BC2A", out created))
            {
                if (!created)
                {
                    MessageBox.Show("轻截已在运行，可以从系统托盘打开设置。", "轻截");
                    return;
                }
                try
                {
                    string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "SnapLite", "config.json");
                    using (var app = new TrayApp(new DesktopCapture(), new SettingsStore(config))) Application.Run(app);
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "轻截 · 启动失败", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        private readonly IDesktopCapture capture;
        private readonly HotkeyWindow window = new HotkeyWindow();
        private readonly HotkeyBinding binding;
        private readonly SettingsStore store;
        private readonly SettingsWatcher watcher;
        private Settings current = Settings.Defaults();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        private readonly ToolStripMenuItem captureItem = new ToolStripMenuItem("立即截图");
        private readonly ToolStripMenuItem startup = new ToolStripMenuItem("开机自启");
        private readonly System.Windows.Forms.Timer delay = new System.Windows.Forms.Timer { Interval = 160 };
        private readonly List<PinForm> pins = new List<PinForm>();
        private SettingsForm settings;
        private Overlay overlay;
        private bool busy;
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public TrayApp(IDesktopCapture desktop, SettingsStore config)
        {
            capture = desktop;
            store = config;
            binding = new HotkeyBinding(window);
            window.Pressed += delegate(int id) {
                if (binding.Matches(id) && (settings == null || !settings.ContainsFocus)) StartCapture();
            };
            captureItem.Click += delegate { delay.Start(); };
            menu.Items.Add(captureItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("设置…", null, delegate { OpenSettings(); });
            menu.Items.Add("打开截图目录", null, delegate { OpenDirectory(); });
            menu.Items.Add(startup);
            startup.Click += delegate { ToggleStartup(); };
            menu.Opening += delegate { RefreshStartup(); };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { ExitThread(); });
            tray.Icon = icon;
            tray.Text = "轻截 SnapLite";
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) delay.Start(); };
            delay.Tick += delegate { delay.Stop(); StartCapture(); };
            tray.Visible = true;
            try
            {
                if (!File.Exists(store.FilePath)) store.Save(current);
                current = store.Load();
            }
            catch (Exception ex) { Notify("配置读取失败，暂用默认值", ex.Message, true); }
            try { Apply(current, false); }
            catch (Exception ex) { Notify("热键不可用", ex.Message, true); }
            try { watcher = new SettingsWatcher(store.FilePath, Reload); }
            catch (Exception ex) { Notify("无法监视配置文件", ex.Message, true); }
        }

        private void Apply(Settings next, bool persist)
        {
            Action save = null;
            if (persist) save = delegate { store.Save(next); };
            binding.Change(next.Hotkey, save);
            current = next;
            captureItem.ShortcutKeyDisplayString = binding.Active;
            tray.Text = "轻截 SnapLite  ·  " + binding.Active;
        }

        internal string ActiveHotkey { get { return binding.Active; } }

        private void Reload()
        {
            try
            {
                Settings next = store.Load();
                if (next.Hotkey.ToString() == binding.Active && next.DirectoryPath == current.DirectoryPath) return;
                Apply(next, false);
            }
            catch (Exception ex) { Notify("配置未生效，保留原设置", ex.Message, true); }
        }

        private void Notify(string title, string message, bool warning)
        {
            tray.ShowBalloonTip(2600, title, message, warning ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }

        private void StartCapture()
        {
            if (overlay != null || busy) return;
            busy = true;
            delay.Stop();
            FrozenFrame frame = null;
            try
            {
                frame = capture.Freeze();
                overlay = new Overlay(frame, Export);
                overlay.FormClosed += delegate { overlay = null; };
                overlay.Show();
            }
            catch (Exception ex)
            {
                if (overlay != null) { overlay.Dispose(); overlay = null; }
                else if (frame != null) frame.Dispose();
                Notify("截图失败", ex.Message, true);
            }
            finally { busy = false; }
        }

        private void Save(Bitmap image)
        {
            string file = Output.Save(image, current.DirectoryPath);
            Notify("截图已保存", file, false);
        }

        private void Export(Tool tool, Bitmap image, Point location)
        {
            if (tool == Tool.Save) Save(image);
            else if (tool == Tool.Pin)
            {
                var pin = new PinForm(image, location, Save);
                pins.Add(pin);
                pin.FormClosed += delegate { pins.Remove(pin); };
                pin.Show();
            }
            else Output.Copy(image);
        }

        private void OpenSettings()
        {
            if (settings != null) { settings.Activate(); return; }
            settings = new SettingsForm(current, binding.Active, icon, value => Apply(value, true));
            settings.FormClosed += delegate { settings = null; };
            settings.Show();
        }

        private void OpenDirectory()
        {
            try
            {
                Directory.CreateDirectory(current.DirectoryPath);
                Process.Start(new ProcessStartInfo(current.DirectoryPath) { UseShellExecute = true, Verb = "open" });
            }
            catch (Exception ex) { Notify("无法打开截图目录", ex.Message, true); }
        }

        private void RefreshStartup()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                    startup.Checked = key != null && (key.GetValue("SnapLite") as string) == "\"" + Application.ExecutablePath + "\"";
                startup.Enabled = true;
            }
            catch { startup.Enabled = false; }
        }

        private void ToggleStartup()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (startup.Checked) key.DeleteValue("SnapLite", false);
                    else key.SetValue("SnapLite", "\"" + Application.ExecutablePath + "\"");
                }
                RefreshStartup();
            }
            catch (Exception ex) { Notify("无法修改开机自启", ex.Message, true); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tray.Visible = false;
                if (watcher != null) watcher.Dispose();
                delay.Dispose();
                binding.Dispose();
                window.Dispose();
                if (overlay != null) overlay.Close();
                if (settings != null) settings.Close();
                foreach (PinForm pin in pins.ToArray()) pin.Close();
                tray.Dispose();
                menu.Dispose();
                icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
