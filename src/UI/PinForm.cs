using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class PinForm : Form
    {
        private readonly Bitmap image;
        private Point anchor;
        private bool dragging;
        private float zoom = 1;
        private readonly Action<Bitmap> save;

        public PinForm(Bitmap source, Point location, Action<Bitmap> onSave)
        {
            image = (Bitmap)source.Clone();
            save = onSave;
            Text = "轻截 · 贴图";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Bounds = new Rectangle(location, image.Size);
            Cursor = Cursors.SizeAll;
            ContextMenuStrip = new ContextMenuStrip();
            ContextMenuStrip.Items.Add("复制    Ctrl+C", null, delegate { Export(false); });
            ContextMenuStrip.Items.Add("保存    Ctrl+S", null, delegate { Export(true); });
            ContextMenuStrip.Items.Add("恢复原始大小", null, delegate { ResizeImage(1); });
            ContextMenuStrip.Items.Add(new ToolStripSeparator());
            ContextMenuStrip.Items.Add("关闭    Esc", null, delegate { Close(); });
            MouseDoubleClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Close(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.InterpolationMode = zoom >= 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(image, ClientRectangle, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
            using (var p = new Pen(Style.Accent)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        private void Export(bool toFile)
        {
            try { if (toFile) save(image); else Output.Copy(image); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "轻截 · 操作失败"); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { Close(); return true; }
            if (keys == (Keys.Control | Keys.C)) { Export(false); return true; }
            if (keys == (Keys.Control | Keys.S)) { Export(true); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { dragging = true; anchor = e.Location; Capture = true; }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging && Capture) Location = new Point(Cursor.Position.X - anchor.X, Cursor.Position.Y - anchor.Y);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            dragging = false;
            Capture = false;
            base.OnMouseUp(e);
        }
        private void ResizeImage(float value)
        {
            zoom = Math.Max(.1f, Math.Min(4f, value));
            Size = new Size(Math.Max(1, (int)(image.Width * zoom)), Math.Max(1, (int)(image.Height * zoom)));
            Invalidate();
        }
        protected override void OnMouseWheel(MouseEventArgs e) { ResizeImage(zoom * (e.Delta > 0 ? 1.1f : 1 / 1.1f)); }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (ContextMenuStrip != null) ContextMenuStrip.Dispose();
                image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
