using System;
using System.Drawing;

namespace SnapLite
{
    [Flags]
    internal enum Edge { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8 }

    // All rectangles are half-open. Only DesktopSpace crosses the screen/image boundary.
    internal sealed class DesktopSpace
    {
        public readonly Rectangle ScreenBounds;
        public readonly Rectangle ImageBounds;
        public readonly Rectangle[] Monitors;

        public DesktopSpace(Rectangle screenBounds, Rectangle[] screenMonitors)
        {
            ScreenBounds = screenBounds;
            ImageBounds = new Rectangle(Point.Empty, screenBounds.Size);
            Monitors = Array.ConvertAll(screenMonitors, ToImage);
        }

        public Rectangle ToImage(Rectangle r)
        {
            r.Offset(-ScreenBounds.X, -ScreenBounds.Y);
            return r;
        }

        public Point ToImage(Point p)
        {
            return new Point(p.X - ScreenBounds.X, p.Y - ScreenBounds.Y);
        }

        public Point ToScreen(Point p)
        {
            return new Point(p.X + ScreenBounds.X, p.Y + ScreenBounds.Y);
        }

        public Rectangle MonitorAt(Point p)
        {
            foreach (Rectangle m in Monitors) if (m.Contains(p)) return m;
            return ImageBounds;
        }

        public Rectangle BestMonitor(Rectangle region)
        {
            long largest = 0;
            Rectangle best = ImageBounds;
            foreach (Rectangle m in Monitors)
            {
                Rectangle part = Rectangle.Intersect(m, region);
                long area = (long)part.Width * part.Height;
                if (area > largest) { largest = area; best = m; }
            }
            return best;
        }
    }

    internal static class Geometry
    {
        public static int Limit(int value, int low, int high)
        {
            return Math.Max(low, Math.Min(high, value));
        }

        public static Point ClampPoint(Point p, Rectangle b)
        {
            return new Point(Limit(p.X, b.Left, b.Right - 1), Limit(p.Y, b.Top, b.Bottom - 1));
        }

        public static Rectangle Between(Point a, Point b)
        {
            return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                                      Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }

        public static Rectangle DragBounds(Point start, Point end, Rectangle bounds)
        {
            // The pointer cannot reach the exclusive desktop edge. Snap in either drag direction.
            Rectangle area = Between(ClampPoint(start, bounds), ClampPoint(end, bounds));
            if (area.Width > 0 && area.Right == bounds.Right - 1) area.Width++;
            if (area.Height > 0 && area.Bottom == bounds.Bottom - 1) area.Height++;
            return area;
        }

        public static Rectangle Move(Rectangle r, int dx, int dy, Rectangle bounds)
        {
            r.X = Limit(r.X + dx, bounds.Left, bounds.Right - r.Width);
            r.Y = Limit(r.Y + dy, bounds.Top, bounds.Bottom - r.Height);
            return r;
        }

        public static Rectangle Resize(Rectangle r, Edge side, Point p, Rectangle b)
        {
            int l = r.Left, t = r.Top, right = r.Right, bottom = r.Bottom;
            if ((side & Edge.Left) != 0) l = Limit(p.X, b.Left, right - 1);
            if ((side & Edge.Right) != 0) right = Limit(p.X, l + 1, b.Right);
            if ((side & Edge.Top) != 0) t = Limit(p.Y, b.Top, bottom - 1);
            if ((side & Edge.Bottom) != 0) bottom = Limit(p.Y, t + 1, b.Bottom);
            return Rectangle.FromLTRB(l, t, right, bottom);
        }

        public static readonly Edge[] Handles = {
            Edge.Top | Edge.Left, Edge.Top, Edge.Top | Edge.Right, Edge.Right,
            Edge.Bottom | Edge.Right, Edge.Bottom, Edge.Bottom | Edge.Left, Edge.Left
        };

        public static Point Handle(Rectangle r, Edge side)
        {
            int x = (side & Edge.Left) != 0 ? r.Left : (side & Edge.Right) != 0 ? r.Right : r.Left + r.Width / 2;
            int y = (side & Edge.Top) != 0 ? r.Top : (side & Edge.Bottom) != 0 ? r.Bottom : r.Top + r.Height / 2;
            return new Point(x, y);
        }

        public static Edge Hit(Rectangle r, Point p, int radius)
        {
            Rectangle box = Rectangle.Inflate(r, radius, radius);
            if (!box.Contains(p)) return Edge.None;
            int l = Math.Abs(p.X - r.Left), right = Math.Abs(p.X - r.Right);
            int t = Math.Abs(p.Y - r.Top), bottom = Math.Abs(p.Y - r.Bottom);
            Edge result = Edge.None;
            if (Math.Min(l, right) <= Math.Min(radius, Math.Max(1, r.Width / 3)))
                result |= l < right ? Edge.Left : Edge.Right;
            if (Math.Min(t, bottom) <= Math.Min(radius, Math.Max(1, r.Height / 3)))
                result |= t < bottom ? Edge.Top : Edge.Bottom;
            return result;
        }
    }
}
