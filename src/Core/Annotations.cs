using System;
using System.Collections.Generic;
using System.Drawing;

namespace SnapLite
{
    internal enum Tool
    {
        None, Box, Ellipse, Arrow, Pen, Mosaic, Text, Undo, Redo, Pin, Save, Copy, Close
    }

    internal sealed class Mark
    {
        public readonly Tool Kind;
        public readonly Color Color;
        public readonly int Width;
        public readonly List<Point> Points = new List<Point>();
        public string Text;
        public float TextSize;
        public Point Start { get { return Points[0]; } }
        public Point End { get { return Points[Points.Count - 1]; } }

        public Mark(Tool kind, Color color, int width, Point start)
        {
            Kind = kind;
            Color = color;
            Width = width;
            Points.Add(start);
        }

        public void Extend(Point p)
        {
            if (p == End) return;
            if (Points.Count == 1 || Kind == Tool.Pen || Kind == Tool.Mosaic) Points.Add(p);
            else Points[1] = p;
        }

        public bool Visible
        {
            get
            {
                if (Kind == Tool.Text) return !String.IsNullOrWhiteSpace(Text);
                if (Kind == Tool.Pen || Kind == Tool.Mosaic) return true;
                if (Kind == Tool.Arrow) return Start != End;
                return Start.X != End.X && Start.Y != End.Y;
            }
        }
    }

    internal sealed class History
    {
        private readonly List<Mark> items = new List<Mark>();
        private int count;
        public bool CanUndo { get { return count > 0; } }
        public bool CanRedo { get { return count < items.Count; } }
        public IEnumerable<Mark> Marks
        {
            get { for (int i = 0; i < count; i++) yield return items[i]; }
        }
        public void Add(Mark mark)
        {
            if (!mark.Visible) return;
            items.RemoveRange(count, items.Count - count);
            items.Add(mark);
            count++;
        }
        public void Undo() { if (CanUndo) count--; }
        public void Redo() { if (CanRedo) count++; }
        public void Clear() { items.Clear(); count = 0; }
    }
}
