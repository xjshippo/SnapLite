using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLite
{
    internal struct Shortcut
    {
        public readonly uint Modifiers;
        public readonly Keys Key;

        public Shortcut(uint modifiers, Keys key) { Modifiers = modifiers; Key = key; }

        public static bool Supported(Keys key)
        {
            return (key >= Keys.A && key <= Keys.Z) || (key >= Keys.D0 && key <= Keys.D9)
                || (key >= Keys.F1 && key <= Keys.F24 && key != Keys.F12)
                || key == Keys.PrintScreen || key == Keys.Space || key == Keys.Insert;
        }

        public static Shortcut Parse(string text)
        {
            uint flags = 0;
            string[] parts = (text ?? "").Split('+');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                uint flag;
                switch (parts[i].Trim().ToLowerInvariant())
                {
                    case "alt": flag = 1; break;
                    case "ctrl": case "control": flag = 2; break;
                    case "shift": flag = 4; break;
                    case "win": flag = 8; break;
                    default: throw new FormatException("无法识别热键修饰键。");
                }
                if ((flag & flags) != 0) throw new FormatException("热键中包含重复的修饰键。");
                flags |= flag;
            }
            string last = parts[parts.Length - 1].Trim();
            if (last.Length == 1 && last[0] >= '0' && last[0] <= '9') last = "D" + last;
            Keys key;
            if (last.Length == 0 || Char.IsDigit(last[0]) || last.Contains(",") ||
                !Enum.TryParse(last, true, out key) || !Supported(key))
                throw new FormatException("请使用字母、数字、功能键（F12 除外）、Space、Insert 或 PrintScreen。");
            if (flags == 0 && key != Keys.PrintScreen && (key < Keys.F1 || key > Keys.F24))
                throw new FormatException("请加上 Ctrl、Alt、Shift 或 Win，避免影响正常输入。");
            return new Shortcut(flags, key);
        }

        public override string ToString()
        {
            string name = Key == Keys.PrintScreen ? "PrintScreen" : Key.ToString();
            if (Key >= Keys.D0 && Key <= Keys.D9) name = name.Substring(1);
            return ((Modifiers & 2) != 0 ? "Ctrl+" : "") + ((Modifiers & 1) != 0 ? "Alt+" : "") +
                   ((Modifiers & 4) != 0 ? "Shift+" : "") + ((Modifiers & 8) != 0 ? "Win+" : "") + name;
        }
    }

    internal interface IHotkeyBackend
    {
        void Register(int id, Shortcut shortcut);
        void Unregister(int id);
    }

    internal sealed class HotkeyBinding : IDisposable
    {
        private readonly IHotkeyBackend backend;
        private int current;
        public string Active { get; private set; }
        public bool Matches(int id) { return current != 0 && current == id; }
        public HotkeyBinding(IHotkeyBackend backend) { this.backend = backend; }

        // Keep the old binding alive until both registration and persistence succeed.
        public void Change(Shortcut shortcut, Action persist)
        {
            if (Active == shortcut.ToString()) { if (persist != null) persist(); return; }
            int next = current == 1 ? 2 : 1;
            backend.Register(next, shortcut);
            try { if (persist != null) persist(); }
            catch { backend.Unregister(next); throw; }
            if (current != 0) backend.Unregister(current);
            current = next;
            Active = shortcut.ToString();
        }

        public void Dispose()
        {
            if (current != 0) backend.Unregister(current);
            current = 0;
            Active = null;
        }
    }

    internal sealed class HotkeyWindow : NativeWindow, IHotkeyBackend, IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);

        public event Action<int> Pressed;
        public HotkeyWindow()
        {
            CreateHandle(new CreateParams { Parent = new IntPtr(-3), Caption = "SnapLite.Hotkey" });
        }
        public void Register(int id, Shortcut shortcut)
        {
            if (!RegisterHotKey(Handle, id, shortcut.Modifiers | 0x4000, (uint)shortcut.Key))
            {
                int code = Marshal.GetLastWin32Error();
                throw new Win32Exception(code, shortcut + " 注册失败，可能已被占用。请在设置中更换热键。(" + code + ")");
            }
        }
        public void Unregister(int id) { UnregisterHotKey(Handle, id); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && Pressed != null) Pressed(m.WParam.ToInt32());
            else base.WndProc(ref m);
        }
        public void Dispose() { DestroyHandle(); }
    }
}
