// Hallow Photos 1.2 - crop. Cropping never changes the original: the cropped part is saved as a NEW photo next to it
// ("IMG_1 (cropped).jpg", never over a file), upright (the photo's EXIF orientation and your turn applied), with the original's date
// taken and place written into it so it sorts next to the original. It joins the original's albums. Rotating stays what 1.1 made it:
// a turn kept in the index - lossless, the file is never rewritten.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPhotos
{
    public static class Edits
    {
        // a crop given as fractions of the picture as it's shown (0..1) -> whole pixels inside a w x h picture, at least 8 x 8
        public static Int32Rect CropPixels(Rect norm, int w, int h)
        {
            double x0 = Math.Max(0, Math.Min(1, norm.X)), y0 = Math.Max(0, Math.Min(1, norm.Y));
            double x1 = Math.Max(x0, Math.Min(1, norm.X + norm.Width)), y1 = Math.Max(y0, Math.Min(1, norm.Y + norm.Height));
            int px = (int)Math.Round(x0 * w), py = (int)Math.Round(y0 * h);
            int pw = (int)Math.Round(x1 * w) - px, ph = (int)Math.Round(y1 * h) - py;
            pw = Math.Max(Math.Min(8, w), pw); ph = Math.Max(Math.Min(8, h), ph);
            if (px + pw > w) px = Math.Max(0, w - pw); if (py + ph > h) py = Math.Max(0, h - ph);
            return new Int32Rect(px, py, Math.Min(pw, w), Math.Min(ph, h));
        }
        // the crop box for an aspect (width / height; 0 = free) as large as fits, centred on the picture
        public static Rect Fit(double aspect, double picW, double picH)
        {
            if (aspect <= 0 || picW <= 0 || picH <= 0) return new Rect(0, 0, 1, 1);
            double w = 1, h = picW / aspect / picH;
            if (h > 1) { h = 1; w = picH * aspect / picW; }
            return new Rect((1 - w) / 2, (1 - h) / 2, w, h);
        }
        public static bool CanCrop(Item it) { return it != null && it.Type != "video"; }
        public static string CroppedName(string name)
        {
            var stem = Path.GetFileNameWithoutExtension(name); var ext = Path.GetExtension(name).ToLowerInvariant();
            return stem + " (cropped)" + (ext == ".png" ? ".png" : ".jpg");
        }

        // saves the copy; returns the new item (in the index), or null with why in err
        public static Item SaveCrop(Library lib, AlbumStore albums, Item it, Rect norm, out string err)
        {
            err = null;
            if (!CanCrop(it)) { err = "Only photos can be cropped."; return null; }
            var file = lib.Index.Full(it);
            var src = Thumbs.Turn(Thumbs.Decode(file, 0), it.Rot);
            if (src == null) { err = "Windows can't open this photo to crop it."; return null; }
            var r = CropPixels(norm, src.PixelWidth, src.PixelHeight);
            BitmapSource cut;
            try { cut = new CroppedBitmap(src, r); cut.Freeze(); } catch { err = "That part of the photo couldn't be cut out."; return null; }
            var dir = Path.GetDirectoryName(file);
            var dest = Library.Unique(dir, CroppedName(it.Name));
            try
            {
                var png = dest.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
                BitmapEncoder enc; BitmapMetadata md = null;
                if (png) enc = new PngBitmapEncoder();
                else { enc = new JpegBitmapEncoder { QualityLevel = 92 }; md = Meta.Exif(it.Taken, it.Lat, it.Lon); }
                enc.Frames.Add(BitmapFrame.Create(png ? (BitmapSource)cut : new FormatConvertedBitmap(cut, PixelFormats.Bgr24, null, 0), null, md, null));
                var tmp = dest + ".hallow-tmp";
                using (var f = File.Create(tmp)) enc.Save(f);
                if (File.Exists(dest)) dest = Library.Unique(dir, CroppedName(it.Name));
                File.Move(tmp, dest);
                try { File.SetLastWriteTime(dest, DateTime.Now); } catch { }
            }
            catch (Exception e) { err = "The cropped copy couldn't be saved (" + e.Message + ")."; return null; }
            var made = lib.AddLocal(dest, it.Taken, it.Lat, it.Lon);
            if (made != null && albums != null) foreach (var a in albums.Containing(it.Id)) albums.Add(a, new[] { made.Id });
            if (made != null) { Thumbs.Make(dest, made.Id, false, 0); if (Thumbs.Made != null) Thumbs.Made(made.Id); }
            return made;
        }
    }
}
