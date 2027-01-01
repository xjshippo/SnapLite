using System;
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
}
