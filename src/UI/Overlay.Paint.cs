using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed partial class Overlay
    {
        private int S(int value) { return (int)Math.Round(value * scale); }
        private Rectangle RegionShown { get { return selected.IsEmpty && drag != Drag.Select ? hover : selected; } }

        private Rectangle LensBounds()
        {
            if (editor != null || OverBar || drag == Drag.Draw || pointerMonitor.IsEmpty) return Rectangle.Empty;
            if (BarVisible && bar.Active != Tool.None && Geometry.Hit(selected, pointer, Grip) == Edge.None)
                return Rectangle.Empty;
            int w = S(184), h = S(148), gap = S(19);
            Rectangle room = Rectangle.Inflate(pointerMonitor, -S(6), -S(6));
            Rectangle area = RegionShown;
            // Prefer a free corner outside the selection and away from the toolbar.
            if (BarVisible)
            {
                int margin = S(6);
                Point[] corners = {
                    new Point(area.Right + margin, area.Top), new Point(area.Left - w - margin, area.Top),
                    new Point(area.Left - margin, area.Top - h - margin), new Point(area.Left - margin, area.Bottom + margin),
                    new Point(area.Right - w, area.Top - h - margin), new Point(area.Right - w, area.Bottom + margin),
                    new Point(area.Left + gap, area.Top + gap), new Point(area.Right - w - gap, area.Top + gap)
                };
                foreach (Point p in corners)
                {
                    Rectangle candidate = new Rectangle(p, new Size(w, h));
                    if (room.Contains(candidate) && !Rectangle.Inflate(candidate, margin, margin).Contains(pointer)
                        && !Rectangle.Inflate(bar.Bounds, 4, 4).IntersectsWith(candidate)) return candidate;
                }
            }
            int x = pointer.X + gap + w <= room.Right ? pointer.X + gap : pointer.X - gap - w;
            int y = pointer.Y + gap + h <= room.Bottom ? pointer.Y + gap : pointer.Y - gap - h;
            return new Rectangle(Geometry.Limit(x, room.Left, room.Right - w), Geometry.Limit(y, room.Top, room.Bottom - h), w, h);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintCanvas(e.Graphics, Rectangle.Intersect(e.ClipRectangle, space.ImageBounds));
        }

        internal void PaintCanvas(Graphics g, Rectangle clip)
        {
            if (clip.Width < 1 || clip.Height < 1) return;
            g.DrawImage(frame.Image, clip, clip, GraphicsUnit.Pixel);
            Rectangle area = RegionShown;
            using (var shade = new SolidBrush(Color.FromArgb(116, 4, 10, 20)))
            {
                GraphicsState old = g.Save();
                if (area.Width > 0 && area.Height > 0) g.ExcludeClip(area);
                g.FillRectangle(shade, clip);
                g.Restore(old);
            }
            if (area.Width > 0 && area.Height > 0)
            {
                if (!selected.IsEmpty && drag != Drag.Select && (history.CanUndo || draft != null))
                    Composer.Paint(g, frame.Image, area, history, draft);
                int stroke = Math.Max(1, S(1));
                using (var pen = new Pen(Style.Accent, stroke))
                    g.DrawRectangle(pen, area.X, area.Y, area.Width - 1, area.Height - 1);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (!selected.IsEmpty && drag != Drag.Select)
                {
                    int radius = Math.Max(3, S(4));
                    foreach (Edge side in Geometry.Handles)
                    {
                        Point c = Geometry.Handle(area, side);
                        Style.Round(g, new Rectangle(c.X - radius, c.Y - radius, 2 * radius, 2 * radius),
                            S(2), Color.White, Color.FromArgb(15, 153, 135));
                    }
                }
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle lens = LensBounds();
            if (!lens.IsEmpty && Style.PanelPaintBounds(lens).IntersectsWith(clip)) DrawLens(g, lens, area);
            if (BarVisible && bar.PaintBounds.IntersectsWith(clip)) bar.Paint(g, pointer, history);
        }

        private void DrawLens(Graphics g, Rectangle r, Rectangle area)
        {
            Style.PanelBox(g, r, S(10));
            int cell = Math.Max(1, (int)Math.Floor(8 * scale)), cols = 19, rows = 9;
            int w = cols * cell, h = rows * cell;
            Rectangle zoom = new Rectangle(r.Left + (r.Width - w) / 2, r.Top + S(10), w, h);
            Rectangle source = new Rectangle(pointer.X - cols / 2, pointer.Y - rows / 2, cols, rows);
            Rectangle sample = Rectangle.Intersect(source, space.ImageBounds);
            Rectangle destination = new Rectangle(zoom.X + (sample.X - source.X) * cell, zoom.Y + (sample.Y - source.Y) * cell,
                sample.Width * cell, sample.Height * cell);
            GraphicsState state = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(frame.Image, destination, sample, GraphicsUnit.Pixel);
            g.PixelOffsetMode = PixelOffsetMode.Default;
            using (var grid = new Pen(Color.FromArgb(48, 82, 101, 122)))
            {
                for (int x = zoom.Left; x <= zoom.Right; x += cell) g.DrawLine(grid, x, zoom.Top, x, zoom.Bottom);
                for (int y = zoom.Top; y <= zoom.Bottom; y += cell) g.DrawLine(grid, zoom.Left, y, zoom.Right, y);
            }
            Rectangle focus = new Rectangle(zoom.Left + cols / 2 * cell, zoom.Top + rows / 2 * cell, cell, cell);
            g.DrawRectangle(Pens.Black, Rectangle.Inflate(focus, 1, 1));
            using (var green = new Pen(Style.Accent, Math.Max(1, S(1)))) g.DrawRectangle(green, focus);
            g.Restore(state);
            Color pixel = frame.Image.GetPixel(pointer.X, pointer.Y);
            string hex = String.Format("#{0:X2}{1:X2}{2:X2}", pixel.R, pixel.G, pixel.B);
            string rgb = String.Format("RGB  {0}, {1}, {2}", pixel.R, pixel.G, pixel.B);
            Style.Round(g, new Rectangle(r.X + S(13), r.Y + S(90), S(13), S(13)), S(3), pixel, Style.Muted);
            Style.Label(g, hex, new Rectangle(r.X + S(32), r.Y + S(85), S(136), S(22)), scale * 13, Color.White, false);
            Style.Label(g, rgb, new Rectangle(r.X + S(12), r.Y + S(104), S(164), S(19)), scale * 12, Style.Muted, false);
            Style.Label(g, area.Width + " × " + area.Height + " px",
                new Rectangle(r.X + S(12), r.Y + S(123), S(164), S(19)), scale * 12, Style.Accent, false);
        }
    }
}
