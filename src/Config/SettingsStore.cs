using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class Settings
    {
        public readonly Shortcut Hotkey;
        public readonly string DirectoryPath;

        public Settings(string hotkey, string directory)
        {
            Hotkey = Shortcut.Parse(hotkey);
            if (String.IsNullOrWhiteSpace(directory)) throw new FormatException("截图目录不能为空。");
            string path = Environment.ExpandEnvironmentVariables(directory.Trim());
            if (!Path.IsPathRooted(path) || (path.Length > 1 && path[1] == ':' &&
                (path.Length < 3 || (path[2] != '\\' && path[2] != '/'))) ||
                (path.StartsWith("\\") && !path.StartsWith("\\\\")) || path.StartsWith("/"))
                throw new FormatException("请填写完整的截图目录路径。");
            DirectoryPath = Path.GetFullPath(path);
        }

        public static Settings Defaults()
        {
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (pictures.Length == 0) pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
            return new Settings("Alt+A", Path.Combine(pictures, "SnapLite"));
        }
    }

    internal sealed class SettingsStore
    {
        public readonly string FilePath;
        public SettingsStore(string filePath) { FilePath = Path.GetFullPath(filePath); }

        private static string Field(Dictionary<string, object> data, string key, string fallback)
        {
            object item;
            if (!data.TryGetValue(key, out item)) return fallback;
            if (!(item is string)) throw new FormatException(key + " 必须是字符串。");
            return (string)item;
        }

        public Settings Load()
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 8 };
            var data = serializer.DeserializeObject(File.ReadAllText(FilePath, Encoding.UTF8)) as Dictionary<string, object>;
            if (data == null) throw new FormatException("config.json 应为 JSON 对象。");
            Settings defaults = Settings.Defaults();
            return new Settings(Field(data, "hotkey", defaults.Hotkey.ToString()),
                                Field(data, "saveDirectory", defaults.DirectoryPath));
        }

        public void Save(Settings value)
        {
            var serializer = new JavaScriptSerializer();
            string json = "{\r\n  \"hotkey\": " + serializer.Serialize(value.Hotkey.ToString())
                  + ",\r\n  \"saveDirectory\": " + serializer.Serialize(value.DirectoryPath) + "\r\n}\r\n";
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string tmp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }

    // File editors often replace rather than update config.json. Coalesce their notifications on the UI thread.
    internal sealed class SettingsWatcher : IDisposable
    {
        private readonly FileSystemWatcher watcher;
        private readonly Timer debounce = new Timer { Interval = 300 };
        private readonly Control dispatcher = new Control();

        public SettingsWatcher(string file, Action reload)
        {
            dispatcher.CreateControl();
            watcher = new FileSystemWatcher(Path.GetDirectoryName(file), Path.GetFileName(file));
            watcher.SynchronizingObject = dispatcher;
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size;
            watcher.Changed += Schedule;
            watcher.Created += Schedule;
            watcher.Renamed += Schedule;
            debounce.Tick += delegate { debounce.Stop(); reload(); };
            watcher.EnableRaisingEvents = true;
        }
        private void Schedule(object sender, FileSystemEventArgs args)
        {
            if (dispatcher.IsDisposed) return;
            debounce.Stop();
            debounce.Start();
        }
        public void Dispose() { watcher.Dispose(); debounce.Dispose(); dispatcher.Dispose(); }
    }
}
