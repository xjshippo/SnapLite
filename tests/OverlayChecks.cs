using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SnapLite
{
    // Compiled only into the test executable. No real mouse/keyboard events or clipboard writes.
    internal sealed partial class Overlay
    {
        private void Gesture(int x, int y, int x2, int y2)
        {
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, x2, y2, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x2, y2, 0));
        }

        private void Press(Keys key)
        {
            Message msg = new Message();
            ProcessCmdKey(ref msg, key);
        }

        private void Preview(string path)
        {
            using (var bmp = new Bitmap(space.ImageBounds.Width, space.ImageBounds.Height))
            using (var g = Graphics.FromImage(bmp))
            {
                PaintCanvas(g, space.ImageBounds);
                bmp.Save(path);
            }
        }

        internal void CheckLensTrail()
        {
            // Replay only the regions invalidated by a move, as WinForms would.
            IntPtr window = Handle;
            foreach (float dpi in new[] { 1f, 1.25f, 1.5f, 2f })
            using (var bmp = new Bitmap(space.ImageBounds.Width, space.ImageBounds.Height))
            using (var g = Graphics.FromImage(bmp))
            {
                SetPointer(new Point(270, 180));
                scale = dpi;
                Rectangle lens = LensBounds();
                PaintCanvas(g, space.ImageBounds);
                InvalidateEventHandler repaint = delegate(object sender, InvalidateEventArgs e)
                {
                    var state = g.Save();
                    g.SetClip(e.InvalidRect);
                    PaintCanvas(g, Rectangle.Intersect(e.InvalidRect, space.ImageBounds));
                    g.Restore(state);
                };
                Invalidated += repaint;
                try { OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, 640, 150, 0)); }
                finally { Invalidated -= repaint; }
                int x = lens.Left + lens.Width / 2;
                for (int y = lens.Bottom; y < lens.Bottom + 7; ++y)
                    Tests.Assert(bmp.GetPixel(x,y).ToArgb() == frame.Image.GetPixel(x,y).ToArgb(),
                        "lens shadow cleared at scale " + dpi + ", row " + (y - lens.Bottom));

                // The first editor frame has already painted when the native
                // preview hands off a slightly different pointer position.
                SetPointer(new Point(270, 180));
                g.ResetClip();
                PaintCanvas(g, space.ImageBounds);
                int midY = lens.Top + lens.Height / 2;
                Invalidated += repaint;
                try
                {
                    ResumePreview(0, Point.Empty, new Point(261, 170), 0);
                    Tests.Assert(bmp.GetPixel(lens.Right - 2, midY) == frame.Image.GetPixel(lens.Right - 2, midY)
                        && bmp.GetPixel(x, lens.Bottom - 2) == frame.Image.GetPixel(x, lens.Bottom - 2),
                        "handoff clears edges without another mouse move at scale " + dpi);
                    OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, 640, 150, 0));
                }
                finally { Invalidated -= repaint; }
                Tests.Assert(bmp.GetPixel(lens.Right - 2, midY) == frame.Image.GetPixel(lens.Right - 2, midY),
                    "handoff clears right edge at scale " + dpi);
                Tests.Assert(bmp.GetPixel(x, lens.Bottom - 2) == frame.Image.GetPixel(x, lens.Bottom - 2),
                    "handoff clears bottom edge at scale " + dpi);
            }
        }

        internal void CheckInteractions()
        {
            ResumePreview(2, new Point(900,555), new Point(100,90), 0);
            Tests.Assert(selected == new Rectangle(100,90,800,465), "preview reverse drag");
            ResumePreview(2, new Point(170,170), new Point(170,170), 0);
            Tests.Assert(selected == new Rectangle(152,94,830,465), "preview window click");
            Gesture(170, 170, 170, 170);
            Tests.Assert(selected == new Rectangle(152,94,830,465), "click window");
            Gesture(100, 90, 900, 555);
            Tests.Assert(selected == new Rectangle(100,90,800,465), "drag select");
            Gesture(250, 190, 302, 194);
            Tests.Assert(selected.Location == new Point(152,94), "move");
            Gesture(952, 280, 972, 280);
            Tests.Assert(selected.Size == new Size(820,465), "resize");
            SetPointer(new Point(540, 390));
            Preview(@"obj\selection.png");
            int step = (int)Math.Round(37 * Math.Min(scale, (1160 - 12) / 472f));
            int cx = bar.Bounds.Left + step * 2 / 3;
            int cy = bar.Bounds.Top + step * 2 / 3;
            Gesture(cx, cy, cx, cy);
            Tests.Assert(bar.Active == Tool.Box, "rectangle icon");
            Gesture(201, 292, 339, 478);
            Tests.Assert(history.Marks.Count() == 1, "draw");
            Press(Keys.Control | Keys.Z);
            Tests.Assert(!history.CanUndo, "keyboard undo");
            Press(Keys.Control | Keys.Y);
            Tests.Assert(history.CanUndo, "keyboard redo");
            bar.Active = Tool.Arrow;
            Gesture(414, 270, 335, 312);
            bar.Active = Tool.Text;
            Gesture(470, 268, 470, 268);
            Tests.Assert(editor != null, "inline editor");
            editor.Text = "示例";
            Press(Keys.Enter);
            Tests.Assert(history.Marks.Count() == 3 && editor == null, "commit text");
            SetPointer(new Point(bar.Bounds.Left + step * 2 / 3 + 5 * step, bar.Bounds.Top + step * 2 / 3));
            Preview(@"obj\annotations.png");
            Press(Keys.Control | Keys.S);
        }

        internal void CheckDouble()
        {
            Gesture(250,190,250,190);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 2, 250, 190, 0));
        }
        internal void CheckEnter() { SetPointer(new Point(250,190)); Press(Keys.Enter); }
        internal void CheckCancel() { Press(Keys.Escape); }
        internal void CheckNativeDrag()
        {
            const int Down = 0x201, MoveMessage = 0x200, Up = 0x202;
            IntPtr from = new IntPtr(120 | (160 << 16)), to = new IntPtr(480 | (390 << 16));
            Tests.SendPointer(Handle, Down, from);
            Tests.SendPointer(Handle, MoveMessage, to);
            Tests.SendPointer(Handle, Up, to);
            Tests.Assert(drag == Drag.Idle && selected == new Rectangle(120, 160, 360, 230), "native mouse drag");
        }
    }
}
