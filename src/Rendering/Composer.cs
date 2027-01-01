using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SnapLite
{
    internal static class Composer
    {
        public static Bitmap Crop(Bitmap source, Rectangle area, History history)
        {
            Bitmap result = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
            try
            {
                using (Graphics g = Graphics.FromImage(result))
                {
                    g.TranslateTransform(-area.X, -area.Y);
                    g.DrawImage(source, area, area, GraphicsUnit.Pixel);
                    Paint(g, source, area, history, null);
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }

        public static void Paint(Graphics g, Bitmap source, Rectangle area, History history, Mark draft)
        {
            GraphicsState state = g.Save();
            g.SetClip(area, CombineMode.Intersect);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (Mark mark in history.Marks) Draw(g, source, mark);
            if (draft != null && draft.Visible) Draw(g, source, draft);
            g.Restore(state);
        }

        public static Font TextFont(float pixels)
        {
            return new Font("Microsoft YaHei UI", pixels, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        private static void Draw(Graphics g, Bitmap source, Mark m)
        {
            Rectangle box = Geometry.Between(m.Start, m.End);
            using (Pen pen = new Pen(m.Color, m.Width))
            using (var brush = new SolidBrush(m.Color))
            {
                pen.LineJoin = LineJoin.Round;
                pen.StartCap = pen.EndCap = LineCap.Round;
                switch (m.Kind)
                {
                    case Tool.Box: g.DrawRectangle(pen, box); break;
                    case Tool.Ellipse: g.DrawEllipse(pen, box); break;
                    case Tool.Arrow:
                        float dx = m.End.X - m.Start.X, dy = m.End.Y - m.Start.Y;
                        float length = (float)Math.Sqrt(dx * dx + dy * dy);
                        float head = Math.Min(length * .75f, m.Width * 4 + 5);
                        float ux = dx / length * head, uy = dy / length * head;
                        PointF basePoint = new PointF(m.End.X - ux, m.End.Y - uy);
                        g.DrawLine(pen, m.Start, new PointF(basePoint.X + ux * .24f, basePoint.Y + uy * .24f));
                        g.FillPolygon(brush, new[] {
                            (PointF)m.End, new PointF(basePoint.X - uy * .46f, basePoint.Y + ux * .46f),
                            new PointF(basePoint.X + ux * .18f, basePoint.Y + uy * .18f),
                            new PointF(basePoint.X + uy * .46f, basePoint.Y - ux * .46f) });
                        break;
                    case Tool.Pen:
                        if (m.Points.Count > 1) g.DrawLines(pen, m.Points.ToArray());
                        else g.FillEllipse(brush, m.Start.X - m.Width / 2f, m.Start.Y - m.Width / 2f, m.Width, m.Width);
                        break;
                    case Tool.Text:
                        using (Font font = TextFont(m.TextSize))
                        using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
                            g.DrawString(m.Text, font, brush, m.Start, format);
                        break;
                    case Tool.Mosaic: Mosaic(g, source, m); break;
                }
            }
        }

        // Snap to a grid fixed to the source image. Resample between mouse events to avoid gaps.
        private static void Mosaic(Graphics g, Bitmap source, Mark m)
        {
            int cell = 6 + m.Width * 2;
            var seen = new HashSet<Point>();
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var brush = new SolidBrush(Color.Black))
            {
                Point last = m.Start;
                foreach (Point p in m.Points)
                {
                    int dx = p.X - last.X, dy = p.Y - last.Y;
                    int steps = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)) * 2 / cell + 1);
                    for (int i = 1; i <= steps; i++)
                    {
                        int x = (last.X + dx * i / steps) / cell * cell;
                        int y = (last.Y + dy * i / steps) / cell * cell;
                        for (int a = x - cell; a <= x + cell; a += cell)
                        for (int b = y - cell; b <= y + cell; b += cell)
                        {
                            if (a < 0 || b < 0 || a >= source.Width || b >= source.Height || !seen.Add(new Point(a, b))) continue;
                            brush.Color = source.GetPixel(Math.Min(a + cell / 2, source.Width - 1), Math.Min(b + cell / 2, source.Height - 1));
                            g.FillRectangle(brush, a, b, cell, cell);
                        }
                    }
                    last = p;
                }
            }
            g.SmoothingMode = old;
        }
    }
}
