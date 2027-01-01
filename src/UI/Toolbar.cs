using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapLite
{
    internal static class Style
    {
        public static readonly Color Accent = Color.FromArgb(45, 222, 184);
        public static readonly Color Panel = Color.FromArgb(26, 32, 44);
        public static readonly Color Muted = Color.FromArgb(166, 179, 199);

        public static void Round(Graphics g, Rectangle r, int radius, Color fill, Color border)
        {
            int d = Math.Min(Math.Min(r.Width, r.Height), Math.Max(2, radius * 2));
            if (d <= 0) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (border.A != 0) using (var pen = new Pen(border)) g.DrawPath(pen, path);
            }
        }

        private static Rectangle ShadowBounds(Rectangle r)
        {
            r.Offset(0, 2);
            return Rectangle.Inflate(r, 2, 2);
        }

        public static Rectangle PanelPaintBounds(Rectangle r)
        {
            if (r.IsEmpty) return Rectangle.Empty;
            // Include the antialiased fringe of both the border and the shadow.
            return Rectangle.Inflate(Rectangle.Union(r, ShadowBounds(r)), 2, 2);
        }

        public static void PanelBox(Graphics g, Rectangle r, int radius)
        {
            Round(g, ShadowBounds(r), radius + 2, Color.FromArgb(60, 0, 0, 0), Color.Transparent);
            Round(g, r, radius, Panel, Color.FromArgb(80, 110, 132));
        }

        public static void Label(Graphics g, string text, Rectangle box, float pixels, Color color, bool center)
        {
            using (var font = new Font("Microsoft YaHei UI", pixels, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                TextRenderer.DrawText(g, text, font, box, color, TextFormatFlags.NoPadding |
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                    (center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
            }
        }
    }

    internal sealed class Toolbar
    {
        private static readonly Tool[] tools = { Tool.Box, Tool.Ellipse, Tool.Arrow, Tool.Pen, Tool.Mosaic, Tool.Text,
                                                  Tool.Undo, Tool.Redo, Tool.Pin, Tool.Save, Tool.Close, Tool.Copy };
        private static readonly string[] labels = { "矩形", "椭圆", "箭头", "画笔", "马赛克", "文字", "撤销  Ctrl+Z", "重做  Ctrl+Y",
                                                    "贴图", "保存  Ctrl+S", "取消  Esc", "复制  Enter" };
        private static readonly Color[] colors = { Color.FromArgb(255, 88, 94), Color.Orange, Color.Gold,
            Style.Accent, Color.FromArgb(71, 159, 255), Color.FromArgb(183, 132, 255), Color.White, Color.FromArgb(15, 16, 21) };
        private static readonly int[] widths = { 2, 4, 7 };
        private readonly List<Rectangle> buttons = new List<Rectangle>();
        private int color, thickness;
        private float scale;
        private Rectangle monitor;
        private int S(float n) { return (int)Math.Round(n * scale); }
        public Rectangle Bounds { get; private set; }
        public Rectangle PaintBounds { get { return Rectangle.Inflate(Bounds, S(12), S(42)); } }
        public Tool Active = Tool.None;
        public Color Ink { get { return colors[color]; } }
        public int Width { get { return widths[thickness]; } }

        public void Layout(Rectangle screen, Rectangle selected, float dpi)
        {
            monitor = screen;
            scale = Math.Min(dpi, Math.Min((screen.Width - 12) / 472f, (screen.Height - 12) / 115f));
            int pad = S(6), step = S(37), gap = S(9);
            int w = step * tools.Length + 2 * gap + pad * 2;
            int h = 2 * pad + step + (Active != Tool.None ? S(36) : 0);
            Rectangle visible = Rectangle.Intersect(screen, selected);
            int x = Geometry.Limit(visible.Right - w, screen.Left + pad, screen.Right - w - pad);
            int y = visible.Bottom + gap;
            if (y + h > screen.Bottom - pad) y = visible.Top - gap - h;
            if (y < screen.Top + pad) y = visible.Bottom - gap - h;
            y = Geometry.Limit(y, screen.Top + pad, screen.Bottom - h - pad);
            Bounds = new Rectangle(x, y, w, h);
            buttons.Clear();
            int left = x + pad;
            for (int i = 0; i < tools.Length; i++)
            {
                if (i == 6 || i == 8) left += gap;
                buttons.Add(new Rectangle(left, y + pad, step, step));
                left += step;
            }
            if (Active == Tool.None) return;
            for (int i = 0; i < colors.Length; i++)
                buttons.Add(new Rectangle(x + pad + S(4 + i * 31), y + pad + step + S(4), S(30), S(32)));
            for (int i = 0; i < widths.Length; i++)
                buttons.Add(new Rectangle(x + w - pad - S(4 + (3 - i) * 42), y + pad + step + S(4), S(42), S(32)));
        }

        public Tool Click(Point point)
        {
            int i = buttons.FindIndex(r => r.Contains(point));
            if (i < 0) return Tool.None;
            if (i < tools.Length)
            {
                if (tools[i] > Tool.Text) return tools[i];
                Active = Active == tools[i] ? Tool.None : tools[i];
            }
            else if (i < tools.Length + colors.Length) color = i - tools.Length;
            else thickness = i - tools.Length - colors.Length;
            return Tool.None;
        }

        public void Paint(Graphics g, Point point, History history)
        {
            Style.PanelBox(g, Bounds, S(12));
            int hover = buttons.FindIndex(r => r.Contains(point));
            for (int i = 0; i < tools.Length; i++)
            {
                Rectangle r = buttons[i];
                if (i == 6 || i == 8)
                    g.DrawLine(Pens.DimGray, r.Left - S(5), r.Top + S(9), r.Left - S(5), r.Bottom - S(9));
                Tool t = tools[i];
                bool active = t == Active;
                bool disabled = (t == Tool.Undo && !history.CanUndo) || (t == Tool.Redo && !history.CanRedo);
                Color ink = disabled ? Color.FromArgb(90, 102, 120) : active ? Style.Accent : Color.WhiteSmoke;
                Color bg = t == Tool.Copy ? Style.Accent : active ? Color.FromArgb(29, 78, 78) : Color.FromArgb(57, 69, 88);
                if (i == hover || active || t == Tool.Copy)
                    Style.Round(g, Rectangle.Inflate(r, -S(2), -S(2)), S(8), bg, Color.Transparent);
                Icon(g, t, r, t == Tool.Copy ? Style.Panel : ink, scale);
            }
            if (Active != Tool.None)
            {
                int split = buttons[0].Bottom + S(2);
                using (var pen = new Pen(Color.FromArgb(57, 69, 88)))
                    g.DrawLine(pen, Bounds.Left + S(12), split, Bounds.Right - S(12), split);
                for (int j = 0; j < colors.Length; j++)
                {
                    int index = tools.Length + j;
                    Rectangle slot = buttons[index];
                    Rectangle spot = Rectangle.Inflate(slot, -S(7), -S(8));
                    using (var b = new SolidBrush(colors[j])) g.FillEllipse(b, spot);
                    if (j == color || hover == index)
                        using (var p = new Pen(j == color ? Color.White : Style.Muted, scale * 1.5f))
                            g.DrawEllipse(p, Rectangle.Inflate(spot, S(3), S(3)));
                }
                for (int j = 0; j < widths.Length; j++)
                {
                    int index = tools.Length + colors.Length + j;
                    Rectangle r = buttons[index];
                    if (j == thickness || hover == index)
                        Style.Round(g, Rectangle.Inflate(r, -S(2), -S(3)), S(6), Color.FromArgb(57, 69, 88), Color.Transparent);
                    using (var pen = new Pen(j == thickness ? Style.Accent : Color.White, widths[j] * scale))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, r.Left + S(12), r.Top + r.Height / 2, r.Right - S(12), r.Top + r.Height / 2);
                    }
                }
            }
            if (hover >= 0 && hover < labels.Length)
            {
                int w = S(labels[hover].Length > 5 ? 110 : 60), h = S(28);
                int x = Geometry.Limit(buttons[hover].Left + (buttons[hover].Width - w) / 2,
                    monitor.Left + 4, monitor.Right - w - 4);
                int y = Bounds.Top - h - S(6);
                if (y < monitor.Top) y = Bounds.Bottom + S(6);
                Rectangle tip = new Rectangle(x, y, w, h);
                Style.PanelBox(g, tip, S(6));
                Style.Label(g, labels[hover], tip, 12 * scale, Color.White, true);
            }
        }

        private static void Icon(Graphics g, Tool t, Rectangle r, Color ink, float scale)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(r.X + r.Width / 2f, r.Y + r.Height / 2f);
            g.ScaleTransform(scale, scale);
            using (var p = new Pen(ink, 1.85f))
            using (var b = new SolidBrush(ink))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                switch (t)
                {
                    case Tool.Box: g.DrawRectangle(p, -9, -7, 18, 14); break;
                    case Tool.Ellipse: g.DrawEllipse(p, -9, -8, 18, 16); break;
                    case Tool.Arrow:
                        g.DrawLine(p, -8, 8, 8, -8); g.DrawLine(p, 8, -8, -2, -6); g.DrawLine(p, 8, -8, 6, 2); break;
                    case Tool.Pen:
                        g.DrawPolygon(p, new[] { new Point(-8,8), new Point(-7,3), new Point(5,-9),
                            new Point(9,-5), new Point(-3,7) });
                        g.DrawLine(p, 2, -6, 6, -2); break;
                    case Tool.Mosaic:
                        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++)
                            if ((i+j)%2 == 0) g.FillRectangle(b, -8 + i * 6, -8 + j * 6, 5, 5);
                        break;
                    case Tool.Text:
                        g.DrawLine(p, -8, -8, 8, -8); g.DrawLine(p, 0, -8, 0, 8); g.DrawLine(p, -4, 8, 4, 8);
                        g.DrawLine(p, -8, -8, -8, -5); g.DrawLine(p, 8, -8, 8, -5); break;
                    case Tool.Undo: case Tool.Redo:
                        if (t == Tool.Redo) g.ScaleTransform(-1, 1);
                        g.DrawLines(p, new[] { new Point(-3,-9), new Point(-9,-3), new Point(-3,3) });
                        g.DrawBezier(p, -9, -3, 2, -3, 9, -4, 8, 7); break;
                    case Tool.Pin:
                        g.RotateTransform(35);
                        g.DrawPolygon(p, new[] { new Point(-6,-8), new Point(6,-8), new Point(4,-6),
                            new Point(4,0), new Point(7,3), new Point(-7,3), new Point(-4,0), new Point(-4,-6) });
                        g.DrawLine(p, 0, 3, 0, 11); break;
                    case Tool.Save:
                        g.DrawLine(p, 0, -9, 0, 4);
                        g.DrawLines(p, new[] { new Point(-5,-1), new Point(0,4), new Point(5,-1) });
                        g.DrawLines(p, new[] { new Point(-8,4), new Point(-8,8), new Point(8,8), new Point(8,4) }); break;
                    case Tool.Close: g.DrawLine(p, -7, -7, 7, 7); g.DrawLine(p, 7, -7, -7, 7); break;
                    case Tool.Copy:
                        p.Width = 2.6f;
                        g.DrawLines(p, new[] { new Point(-8,0), new Point(-2,6), new Point(9,-6) }); break;
                }
            }
            g.Restore(state);
        }
    }
}
