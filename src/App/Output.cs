using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace SnapLite
{
    internal static class Output
    {
        public static void Copy(Bitmap image)
        {
            Clipboard.SetDataObject(ClipboardImage(image), true, 8, 45);
        }

        internal static DataObject ClipboardImage(Bitmap image)
        {
            DataObject data = new DataObject();
            data.SetImage(image);
            return data;
        }

        public static string Save(Bitmap image, string directory)
        {
            Directory.CreateDirectory(directory);
            string name = "SnapLite_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
            for (int i = 0; ; i++)
            {
                string file = Path.Combine(directory, name + (i == 0 ? "" : "_" + i) + ".png");
                if (File.Exists(file)) continue;
                using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    image.Save(stream, ImageFormat.Png);
                return file;
            }
        }
    }
}
