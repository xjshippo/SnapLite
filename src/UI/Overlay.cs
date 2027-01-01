using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed partial class Overlay : Form
    {
        private enum Drag { Idle, Select, Move, Resize, Draw }
        private readonly FrozenFrame frame;
        private readonly DesktopSpace space;
        private readonly Action<Tool, Bitmap, Point> output;
        private readonly History history = new History();
        private readonly Toolbar bar = new Toolbar();
        private Drag drag;
        private Point pointer, start;
        private Edge edge;
        private Rectangle selected, original, hover;
        private Mark draft;
        private TextBox editor;
        private Font editorFont;
        private bool movingWithSpace;
        private bool finishing;
        private float scale;
        private Rectangle pointerMonitor;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

        public Overlay(FrozenFrame frozen, Action<Tool, Bitmap, Point> onOutput)
        {
            frame = frozen;
            space = frame.Space;
            output = onOutput;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "轻截 · 选取区域";
            Bounds = space.ScreenBounds;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
            SetPointer(space.ToImage(Cursor.Position));
            UpdateCursor();
        }

        internal void ResumePreview(int gesture, Point first, Point last, int action)
        {
            if (action == -1) { Close(); return; }
            if (gesture != 0)
            {
                start = Geometry.ClampPoint(first, space.ImageBounds);
                drag = Drag.Select;
                if (gesture == 1 && (MouseButtons & MouseButtons.Left) != 0)
                {
                    Capture = true;
                    Track(space.ToImage(Cursor.Position));
                    Invalidate();
                    return;
                }
                if (gesture == 1) last = space.ToImage(Cursor.Position);
                OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, last.X, last.Y, 0));
            }
            // First paint precedes handoff. Clear the previous lens even if
            // Windows never sends another mouse move.
            else if (pointer != last) MovePointer(last);
            if (action == 1) Execute(Tool.Copy);
            if (action == 2) Execute(Tool.Save);
        }

        protected override void OnShown(EventArgs e)
        {
            Rectangle b = space.ScreenBounds;
            // Avoid the WinForms maximum tracking size on multi-monitor desktops.
            SetWindowPos(Handle, new IntPtr(-1), b.X, b.Y, b.Width, b.Height, 0x0040);
            SetForegroundWindow(Handle);
            Activate();
            Focus();
            base.OnShown(e);
        }

        protected override void WndProc(ref Message m)
        {
#if SNAP_TEST
            if (m.Msg == 0x8030)
            {
                if (selected == new Rectangle(120,160,360,230))
                {
                    m.Result = new IntPtr(1);
                    BeginInvoke(new Action(delegate { Execute(Tool.Pin); }));
                }
                return;
            }
#endif
            if (m.Msg == 0x02E0) return; // WM_DPICHANGED must not rescale the frozen physical canvas.
            if (m.Msg == 0x007E && Visible) { Close(); return; } // topology changed
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (editorFont != null) { editorFont.Dispose(); editorFont = null; }
                frame.Dispose();
            }
            base.Dispose(disposing);
        }

        private void SetPointer(Point location)
        {
            pointer = Geometry.ClampPoint(location, space.ImageBounds);
            Rectangle monitor = space.MonitorAt(pointer);
            if (pointerMonitor != monitor)
            {
                pointerMonitor = monitor;
                scale = Dpi.At(space.ToScreen(pointer));
            }
            if (selected.IsEmpty && drag == Drag.Idle) hover = frame.Pick(pointer);
        }

        private bool BarVisible { get { return !selected.IsEmpty && drag == Drag.Idle; } }
        private bool OverBar { get { return BarVisible && bar.Bounds.Contains(pointer); } }
        private int Grip { get { return (int)Math.Round(5 * scale); } }

        private void PositionBar()
        {
            if (selected.IsEmpty) return;
            Rectangle monitor = space.BestMonitor(selected);
            bar.Layout(monitor, selected, Dpi.At(space.ToScreen(monitor.Location)));
        }

        private void UpdateCursor()
        {
            if (OverBar) { Cursor = Cursors.Hand; return; }
            Edge side = drag == Drag.Resize ? edge :
                (drag == Drag.Idle && !selected.IsEmpty ? Geometry.Hit(selected, pointer, Grip) : Edge.None);
            switch (side)
            {
                case Edge.Left: case Edge.Right: Cursor = Cursors.SizeWE; return;
                case Edge.Top: case Edge.Bottom: Cursor = Cursors.SizeNS; return;
                case Edge.Left | Edge.Top: case Edge.Right | Edge.Bottom: Cursor = Cursors.SizeNWSE; return;
                case Edge.Right | Edge.Top: case Edge.Left | Edge.Bottom: Cursor = Cursors.SizeNESW; return;
            }
            if (drag == Drag.Move || (selected.Contains(pointer) && (movingWithSpace || bar.Active == Tool.None)))
                Cursor = Cursors.SizeAll;
            else Cursor = bar.Active == Tool.Text && selected.Contains(pointer) ? Cursors.IBeam : Cursors.Cross;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) { Close(); return; }
            if (e.Button != MouseButtons.Left || finishing || drag != Drag.Idle) return;
            SetPointer(e.Location);
            CommitText();
            if (OverBar)
            {
                Tool action = bar.Click(pointer);
                if (action != Tool.None) Execute(action);
                if (!IsDisposed) { PositionBar(); UpdateCursor(); Invalidate(); }
                return;
            }
            if (e.Clicks >= 2 && (selected.IsEmpty || selected.Contains(pointer)))
            {
                Execute(Tool.Copy);
                return;
            }
            original = selected;
            start = pointer;
            edge = selected.IsEmpty ? Edge.None : Geometry.Hit(selected, pointer, Grip);
            if (edge != Edge.None) drag = Drag.Resize;
            else if (selected.Contains(pointer))
            {
                if (movingWithSpace || bar.Active == Tool.None) drag = Drag.Move;
                else if (bar.Active == Tool.Text) { BeginText(); return; }
                else
                {
                    draft = new Mark(bar.Active, bar.Ink, bar.Width, pointer);
                    drag = Drag.Draw;
                }
            }
            else
            {
                drag = Drag.Select;
                hover = frame.Pick(pointer);
                selected = Rectangle.Empty;
            }
            Capture = true;
            UpdateCursor();
            Invalidate();
        }

        private void Track(Point location)
        {
            SetPointer(location);
            int dx = location.X - start.X, dy = location.Y - start.Y;
            switch (drag)
            {
                case Drag.Select:
                    selected = Geometry.DragBounds(start, location, space.ImageBounds);
                    break;
                case Drag.Move: selected = Geometry.Move(original, dx, dy, space.ImageBounds); break;
                case Drag.Resize:
                    Point handle = Geometry.Handle(original, edge);
                    handle.Offset(dx, dy);
                    selected = Geometry.Resize(original, edge, handle, space.ImageBounds);
                    break;
                case Drag.Draw: draft.Extend(Geometry.ClampPoint(pointer, selected)); break;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            MovePointer(e.Location);
        }

        private void MovePointer(Point location)
        {
            Rectangle oldHover = hover;
            Rectangle oldLens = LensBounds();
            bool wasOver = OverBar;
            Track(location);
            UpdateCursor();
            if (drag == Drag.Draw)
            {
                InvalidateArea(selected);
            }
            else if (drag != Drag.Idle || oldHover != hover) Invalidate();
            else
            {
                if (!oldLens.IsEmpty) Invalidate(Style.PanelPaintBounds(oldLens));
                Rectangle newLens = LensBounds();
                if (!newLens.IsEmpty && newLens != oldLens) Invalidate(Style.PanelPaintBounds(newLens));
                if (wasOver || OverBar) InvalidateArea(bar.PaintBounds);
            }
        }

        private void InvalidateArea(Rectangle rect)
        {
            if (!rect.IsEmpty) Invalidate(Rectangle.Inflate(rect, 3, 3));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || drag == Drag.Idle) return;
            Track(e.Location);
            if (drag == Drag.Select)
            {
                if (selected.Width == 0 || selected.Height == 0) selected = frame.Pick(start);
                history.Clear();
                bar.Active = Tool.None;
            }
            if (drag == Drag.Draw) history.Add(draft);
            draft = null;
            drag = Drag.Idle;
            Capture = false;
            PositionBar();
            UpdateCursor();
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture || drag == Drag.Idle) return;
            selected = original;
            draft = null;
            drag = Drag.Idle;
            SetPointer(pointer);
            PositionBar();
            Invalidate();
        }

        private void BeginText()
        {
            float pixels = (12 + bar.Width * 2) * scale;
            editorFont = Composer.TextFont(pixels);
            int pad = 3;
            int x = Math.Min(pointer.X, Math.Max(selected.Left, selected.Right - (int)(80 * scale)));
            int y = Math.Min(pointer.Y, Math.Max(selected.Top, selected.Bottom - editorFont.Height - 2 * pad));
            editor = new TextBox {
                Multiline = true, AcceptsReturn = true, WordWrap = false, BorderStyle = BorderStyle.None,
                Font = editorFont, ForeColor = bar.Ink,
                BackColor = bar.Ink.GetBrightness() < .2f ? Color.WhiteSmoke : Color.FromArgb(32, 40, 54),
                Location = new Point(x, y), Width = Math.Max(1, Math.Min((int)(380 * scale), selected.Right - x)),
                Height = editorFont.Height + 2 * pad, MaxLength = 4096
            };
            editor.TextChanged += delegate {
                int lines = editor.GetLineFromCharIndex(editor.TextLength) + 1;
                editor.Height = Math.Max(editorFont.Height, Math.Min(selected.Bottom - editor.Top, lines * editorFont.Height + 2 * pad));
            };
            Controls.Add(editor);
            editor.Focus();
            Invalidate();
        }

        private void CommitText()
        {
            if (editor == null) return;
            history.Add(new Mark(Tool.Text, bar.Ink, bar.Width, editor.Location) { Text = editor.Text, TextSize = editorFont.Size });
            editor.Dispose();
            editor = null;
            editorFont.Dispose();
            editorFont = null;
            Focus();
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { Close(); return true; }
            if (drag != Drag.Idle) return true;
            if (keys == (Keys.Control | Keys.S)) { Execute(Tool.Save); return true; }
            if (keys == Keys.Enter)
            {
                if (editor != null) CommitText();
                else Execute(Tool.Copy);
                return true;
            }
            if (editor != null) return base.ProcessCmdKey(ref msg, keys);
            if (keys == (Keys.Control | Keys.Z)) { Execute(Tool.Undo); return true; }
            if (keys == (Keys.Control | Keys.Y) || keys == (Keys.Control | Keys.Shift | Keys.Z))
            { Execute(Tool.Redo); return true; }
            if (keys == Keys.Space) { movingWithSpace = true; UpdateCursor(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { movingWithSpace = false; UpdateCursor(); }
            base.OnKeyUp(e);
        }

        private void Execute(Tool tool)
        {
            if (finishing) return;
            if (tool == Tool.Close) { Close(); return; }
            CommitText();
            if (tool == Tool.Undo) { history.Undo(); Invalidate(); return; }
            if (tool == Tool.Redo) { history.Redo(); Invalidate(); return; }
            Rectangle region = selected.IsEmpty ? hover : selected;
            if (region.Width < 1 || region.Height < 1) return;
            finishing = true;
            try
            {
                using (Bitmap image = Composer.Crop(frame.Image, region, history))
                    output(tool, image, space.ToScreen(region.Location));
                Close();
            }
            catch (Exception ex)
            {
                finishing = false;
                MessageBox.Show(this, ex.Message, "轻截 · 操作失败，可重试", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
