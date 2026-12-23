// Hallow Photos - what a photo says about itself, read with Windows' own imaging (WIC through WPF - nothing to install): the date it was
// taken (EXIF DateTimeOriginal), its size in pixels and, when the camera saved one, the place (GPS latitude / longitude - shown as
// coordinates only; no map or place-name service is ever asked). HEIC needs Windows' HEIF extension; without it only the phone's date is used.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPhotos
{
    public class PhotoMeta { public DateTime? Taken; public int W, H; public double? Lat, Lon; }

    public static class Meta
    {
        public static readonly string[] ImageExts = { ".jpg", ".jpeg", ".png", ".heic", ".heif", ".webp", ".gif", ".dng", ".avif", ".bmp", ".tif", ".tiff" };
        public static readonly string[] VideoExts = { ".mp4", ".mov", ".3gp", ".mkv", ".webm", ".m4v", ".avi" };
        public static bool IsMedia(string path) { var e = (Path.GetExtension(path) ?? "").ToLowerInvariant(); return ImageExts.Contains(e) || VideoExts.Contains(e); }
        public static bool IsVideo(string path) { return VideoExts.Contains((Path.GetExtension(path) ?? "").ToLowerInvariant()); }

        public static PhotoMeta Read(string path)
        {
            var m = new PhotoMeta();
            if (IsVideo(path)) return m;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    var fr = dec.Frames[0]; m.W = fr.PixelWidth; m.H = fr.PixelHeight;
                    var md = fr.Metadata as BitmapMetadata;
                    if (md != null)
                    {
                        // EXIF orientation 5-8: the picture is turned a quarter, so width and height swap
                        var o = Q(md, "/app1/ifd/{ushort=274}") ?? Q(md, "/ifd/{ushort=274}");
                        if (o != null) { int ov; if (int.TryParse(o.ToString(), out ov) && ov >= 5 && ov <= 8) { var t = m.W; m.W = m.H; m.H = t; } }
                        m.Taken = ExifDate(Q(md, "/app1/ifd/exif/{ushort=36867}") as string ?? Q(md, "/ifd/exif/{ushort=36867}") as string);
                        if (m.Taken == null) try { DateTime d; if (md.DateTaken != null && DateTime.TryParse(md.DateTaken, CultureInfo.CurrentCulture, DateTimeStyles.None, out d)) m.Taken = d; } catch { }
                        var lat = Gps(Q(md, "/app1/ifd/gps/{ushort=2}"), Q(md, "/app1/ifd/gps/{ushort=1}") as string, "S");
                        var lon = Gps(Q(md, "/app1/ifd/gps/{ushort=4}"), Q(md, "/app1/ifd/gps/{ushort=3}") as string, "W");
                        if (lat != null && lon != null && Math.Abs(lat.Value) <= 90 && Math.Abs(lon.Value) <= 180 && !(lat == 0 && lon == 0)) { m.Lat = Math.Round(lat.Value, 6); m.Lon = Math.Round(lon.Value, 6); }
                    }
                }
            }
            catch { }
            return m;
        }
        static object Q(BitmapMetadata md, string q) { try { return md.ContainsQuery(q) ? md.GetQuery(q) : null; } catch { return null; } }
        // "2024:07:03 19:45:12"
        public static DateTime? ExifDate(string s)
        {
            DateTime d; if (s == null) return null; s = s.Trim('\0', ' ');
            if (DateTime.TryParseExact(s, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d.Year > 1900) return d;
            return null;
        }
        // three EXIF rationals (degrees, minutes, seconds), each a ulong of numerator | denominator << 32
        static double? Gps(object v, string reference, string negative)
        {
            var a = v as ulong[]; if (a == null || a.Length < 3) return null;
            Func<ulong, double> r = x => { var num = (double)(x & 0xFFFFFFFF); var den = (double)(x >> 32); return den == 0 ? 0 : num / den; };
            var deg = r(a[0]) + r(a[1]) / 60 + r(a[2]) / 3600;
            return string.Equals((reference ?? "").Trim('\0'), negative, StringComparison.OrdinalIgnoreCase) ? -deg : deg;
        }
        static ulong Rat(double v, uint den) { return (ulong)Math.Round(v * den) | ((ulong)den << 32); }

        // ---- made-up photos for the tests and --snap only: a gradient JPEG with a taken date (and a place, when given)
        public static void WriteSample(string path, int w, int h, Color a, Color b, DateTime? taken, double? lat = null, double? lon = null)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(a, b, 45), null, new System.Windows.Rect(0, 0, w, h));
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(150, 255, 230, 180)), null, new System.Windows.Point(w * 0.72, h * 0.3), w * 0.09, w * 0.09);
                var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new System.Windows.Point(0, h), true, true); c.LineTo(new System.Windows.Point(w * 0.35, h * 0.5), true, false); c.LineTo(new System.Windows.Point(w * 0.7, h), true, false); }
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(120, 20, 16, 28)), null, g);
            }
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); bmp.Render(dv);
            var md = Exif(taken, lat, lon);
            var enc = new JpegBitmapEncoder { QualityLevel = 85 };
            enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bmp, PixelFormats.Bgr24, null, 0), null, md, null));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var f = File.Create(path)) enc.Save(f);
        }
        // JPEG metadata with a date taken and a place (the made-up samples, and 1.2's cropped copies)
        public static BitmapMetadata Exif(DateTime? taken, double? lat, double? lon)
        {
            var md = new BitmapMetadata("jpg");
            if (taken != null) md.SetQuery("/app1/ifd/exif/{ushort=36867}", taken.Value.ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture));
            if (lat != null && lon != null)
            {
                md.SetQuery("/app1/ifd/gps/{ushort=1}", lat < 0 ? "S" : "N");
                md.SetQuery("/app1/ifd/gps/{ushort=2}", Dms(Math.Abs(lat.Value)));
                md.SetQuery("/app1/ifd/gps/{ushort=3}", lon < 0 ? "W" : "E");
                md.SetQuery("/app1/ifd/gps/{ushort=4}", Dms(Math.Abs(lon.Value)));
            }
            return md;
        }
        static ulong[] Dms(double v) { var d = Math.Floor(v); var mn = Math.Floor((v - d) * 60); var s = (v - d - mn / 60) * 3600; return new[] { Rat(d, 1), Rat(mn, 1), Rat(s, 10000) }; }
    }
}
