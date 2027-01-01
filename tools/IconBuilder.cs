using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class IconBuilder
{
    private static void Main(string[] args)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        using (var file = new BinaryWriter(File.Create(args[0])))
        using (var images = new MemoryStream())
        {
            file.Write((short)0);
            file.Write((short)1);
            file.Write((short)sizes.Length);
            foreach (int size in sizes)
            {
                int offset = (int)images.Length;
                using (var bmp = new Bitmap(size, size))
                using (var g = Graphics.FromImage(bmp))
                using (var path = new GraphicsPath())
                using (var background = new LinearGradientBrush(new Point(8, 0), new Point(56, 64),
                    Color.FromArgb(24, 213, 170), Color.FromArgb(0, 136, 128)))
                using (var pen = new Pen(Color.White, 5.4f))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.ScaleTransform(size / 64f, size / 64f);
                    path.AddArc(2, 2, 28, 28, 180, 90);
                    path.AddArc(34, 2, 28, 28, 270, 90);
                    path.AddArc(34, 34, 28, 28, 0, 90);
                    path.AddArc(2, 34, 28, 28, 90, 90);
                    path.CloseFigure();
                    g.FillPath(background, path);
                    pen.LineJoin = LineJoin.Round;
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    for (int i = 0; i < 4; ++i)
                    {
                        g.ResetTransform();
                        g.ScaleTransform(size / 64f, size / 64f);
                        g.TranslateTransform(32, 32);
                        g.RotateTransform(i * 90);
                        g.DrawLines(pen, new[] { new Point(-16, -7), new Point(-16, -16), new Point(-7, -16) });
                    }
                    g.FillEllipse(Brushes.White, -7, -7, 14, 14);
                    using (var png = new MemoryStream())
                    {
                        bmp.Save(png, ImageFormat.Png);
                        png.WriteTo(images);
                    }
                }
                file.Write((byte)size);
                file.Write((byte)size);
                file.Write((short)0);
                file.Write((short)1);
                file.Write((short)32);
                file.Write((int)images.Length - offset);
                file.Write(6 + sizes.Length * 16 + offset);
            }
            file.Write(images.ToArray());
        }
    }
}
