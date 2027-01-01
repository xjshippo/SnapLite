using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class SettingsForm : Form
    {
        [DllImport("user32.dll")] private static extern short GetKeyState(int key);
        private readonly TextBox shortcut;
        private readonly TextBox directory;
        private readonly Label status;
        private readonly float scale;
        private readonly Action<Settings> apply;
        private int S(int value) { return (int)Math.Round(value * scale); }

        public SettingsForm(Settings value, string active, Icon icon, Action<Settings> onApply)
        {
            apply = onApply;
            scale = Dpi.At(Cursor.Position);
            AutoScaleMode = AutoScaleMode.None;
            Font = Composer.TextFont(14 * scale);
            Text = "轻截 · 设置";
            Icon = icon;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(S(458), S(355));
            BackColor = Color.FromArgb(247, 249, 252);
            ForeColor = Style.Panel;

            Label heading = Caption("截图设置", 24, 16, 300, 36);
            heading.Font = new Font(Font.FontFamily, 21 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            Label section = Caption("全局热键", 24, 64, 240, 23);
            section.ForeColor = Color.FromArgb(65, 79, 100);
            shortcut = Field(value.Hotkey.ToString(), 92, 410);
            shortcut.ReadOnly = true;
            shortcut.ShortcutsEnabled = false;
            shortcut.KeyDown += Record;
            Label hint = Caption("点击输入框，按下新的组合键，例如 Ctrl + Shift + S", 24, 124, 410, 23);
            hint.ForeColor = Color.FromArgb(97, 113, 133);
            hint.Font = Composer.TextFont(12 * scale);
            Caption("截图目录", 24, 161, 300, 23).ForeColor = section.ForeColor;
            directory = Field(value.DirectoryPath, 190, 327);
            Button browse = ButtonAt("浏览…", 359, 187, 75, false);
            browse.Click += delegate {
                using (var picker = new FolderBrowserDialog { Description = "选择 PNG 截图存放目录", SelectedPath = directory.Text })
                    if (picker.ShowDialog(this) == DialogResult.OK) directory.Text = picker.SelectedPath;
            };
            status = Caption("", 24, 225, 410, 54);
            status.ForeColor = Color.FromArgb(188, 57, 58);
            status.Font = hint.Font;
            if (active == null) status.Text = "热键尚未注册，请选择其他组合键。仍可通过托盘截图。";
            Button cancel = ButtonAt("取消", 235, 294, 86, false);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            Button save = ButtonAt("保存设置", 331, 294, 103, true);
            save.Click += Save;
            AcceptButton = save;
            Shown += delegate { shortcut.SelectAll(); };
        }

        private Label Caption(string text, int x, int y, int width, int height)
        {
            var label = new Label { Text = text, Bounds = new Rectangle(S(x), S(y), S(width), S(height)),
                                    TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
            Controls.Add(label);
            return label;
        }

        private TextBox Field(string text, int y, int width)
        {
            var field = new TextBox { Text = text, Bounds = new Rectangle(S(24), S(y), S(width), S(32)),
                BackColor = Color.White, ForeColor = Style.Panel, BorderStyle = BorderStyle.FixedSingle,
                Font = Composer.TextFont(16 * scale) };
            Controls.Add(field);
            return field;
        }

        private Button ButtonAt(string text, int x, int y, int width, bool primary)
        {
            var button = new Button { Text = text, FlatStyle = FlatStyle.Flat,
                Bounds = new Rectangle(S(x), S(y), S(width), S(34)), Cursor = Cursors.Hand,
                BackColor = primary ? Color.FromArgb(0, 122, 100) : Color.White,
                ForeColor = primary ? Color.White : Style.Panel };
            button.FlatAppearance.BorderColor = Color.FromArgb(207, 216, 227);
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            Controls.Add(button);
            return button;
        }

        private void Record(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Tab || e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) return;
            e.SuppressKeyPress = true;
            e.Handled = true;
            if (e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.Menu ||
                e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin) return;
            bool win = GetKeyState((int)Keys.LWin) < 0 || GetKeyState((int)Keys.RWin) < 0;
            uint flags = (uint)((e.Alt ? 1 : 0) | (e.Control ? 2 : 0) | (e.Shift ? 4 : 0) | (win ? 8 : 0));
            try
            {
                shortcut.Text = Shortcut.Parse(new Shortcut(flags, e.KeyCode).ToString()).ToString();
                shortcut.SelectAll();
                status.Text = "";
            }
            catch (Exception ex) { status.Text = ex.Message; }
        }

        private void Save(object sender, EventArgs args)
        {
            try { apply(new Settings(shortcut.Text, directory.Text)); Close(); }
            catch (Exception ex) { status.Text = ex.Message; }
        }
    }
}
