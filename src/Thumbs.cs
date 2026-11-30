// Hallow Photos - small pictures for the grid (and for the phone, through Hallow Remote): Windows' own thumbnails (the shell's
// IShellItemImageFactory - photos, HEIC with Windows' HEIF extension, and videos with the codecs Windows has), saved as 320 px JPEGs in
// %APPDATA%\HallowPhotos\thumbs\<id>.jpg. When the shell has none, a photo is decoded with WPF instead. Nothing is downloaded.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPhotos
{
    public static class Thumbs
    {
        public const int Size = 320;
        public static bool ShellOff;   // tests: WPF only (the shell's cache is the user's own)
        public static string PathOf(string id) { return Path.Combine(Paths.ThumbDir, id + ".jpg"); }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm); }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; public SIZE(int x, int y) { cx = x; cy = y; } }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr bc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

        // makes the thumbnail file if it isn't there; true when there is one. rot (1.1): the turn you gave it in the viewer
        public static bool Make(string file, string id, bool video, int rot = 0)
        {
            var dest = PathOf(id);
            if (File.Exists(dest)) return true;
            BitmapSource src = null;
            if (!ShellOff) src = Shell(file);
            if (src == null && !video) src = Decode(file, Size);
            if (src == null) return false;
            src = Turn(src, rot);
            try
            {
                Directory.CreateDirectory(Paths.ThumbDir);
                var scaled = Fit(src, Size);
                var enc = new JpegBitmapEncoder { QualityLevel = 82 }; enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(scaled, PixelFormats.Bgr24, null, 0)));
                var tmp = dest + ".tmp"; using (var f = File.Create(tmp)) enc.Save(f);
                if (File.Exists(dest)) File.Delete(tmp); else File.Move(tmp, dest);
                return true;
            }
            catch { return false; }
        }
        static BitmapSource Shell(string file)
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                IShellItemImageFactory f; SHCreateItemFromParsingName(file, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out f);
                // SIIGBF_BIGGERSIZEOK (1) | SIIGBF_THUMBNAILONLY (8): a real thumbnail, never the file type's icon
                if (f.GetImage(new SIZE(Size, Size), 0x1 | 0x8, out h) != 0 || h == IntPtr.Zero) return null;
                var s = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze();
                Marshal.ReleaseComObject(f);
                return s;
            }
            catch { return null; }
            finally { if (h != IntPtr.Zero) DeleteObject(h); }
        }
        public static BitmapSource Decode(string file, int width)
        {
            try
            {
                var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; bi.DecodePixelWidth = width;
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { bi.StreamSource = fs; bi.EndInit(); }
                bi.Freeze(); return Rotate(bi, file);
            }
            catch { return null; }
        }
        // EXIF orientation, so a phone photo taken upright shows upright
        static BitmapSource Rotate(BitmapSource b, string file)
        {
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var md = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].Metadata as BitmapMetadata;
                    object o = md != null && md.ContainsQuery("/app1/ifd/{ushort=274}") ? md.GetQuery("/app1/ifd/{ushort=274}") : null; int v;
                    if (o == null || !int.TryParse(o.ToString(), out v)) return b;
                    double angle = v == 6 ? 90 : v == 3 ? 180 : v == 8 ? 270 : 0; if (angle == 0) return b;
                    var t = new TransformedBitmap(b, new RotateTransform(angle)); t.Freeze(); return t;
                }
            }
            catch { return b; }
        }
        // 1.1: a turn kept in the index (the file is never re-encoded) - lossless, and the photo's SHA-256 stays the phone's
        public static BitmapSource Turn(BitmapSource b, int rot)
        {
            rot = Removals.NormRot(rot); if (b == null || rot == 0) return b;
            var t = new TransformedBitmap(b, new RotateTransform(rot)); t.Freeze(); return t;
        }
        // 1.1: the item was turned - its thumbnail is made again (the grid's copy and the file the phone gets through Hallow Remote)
        public static void Drop(string id)
        {
            lock (cache) cache.Remove(id);
            lock (qLock) { var n = queue.First; while (n != null) { var nx = n.Next; if (n.Value.Item2 == id) queue.Remove(n); n = nx; } }   // a queued one would be the old turn
            try { var f = PathOf(id); if (File.Exists(f)) File.Delete(f); } catch { }   // our own cache file
        }
        static BitmapSource Fit(BitmapSource s, int max)
        {
            var k = Math.Min(1.0, (double)max / Math.Max(s.PixelWidth, s.PixelHeight)); if (k >= 0.999) return s;
            var t = new TransformedBitmap(s, new ScaleTransform(k, k)); t.Freeze(); return t;
        }

        // ---- for the grid: the saved JPEG, decoded small, cached in memory (the newest 600)
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(); static readonly Queue<string> order = new Queue<string>();
        public static ImageSource Cached(string id) { lock (cache) { ImageSource s; return cache.TryGetValue(id, out s) ? s : null; } }
        public static ImageSource Load(string id)
        {
            var c = Cached(id); if (c != null) return c;
            var f = PathOf(id); if (!File.Exists(f)) return null;
            try
            {
                var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 240;
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { bi.StreamSource = fs; bi.EndInit(); }
                bi.Freeze();
                lock (cache) { cache[id] = bi; order.Enqueue(id); while (order.Count > 600) cache.Remove(order.Dequeue()); }
                return bi;
            }
            catch { return null; }
        }
        public static void Forget() { lock (cache) { cache.Clear(); order.Clear(); } }
        public static long CacheBytes() { try { long n = 0; if (Directory.Exists(Paths.ThumbDir)) foreach (var f in new DirectoryInfo(Paths.ThumbDir).GetFiles("*.jpg")) n += f.Length; return n; } catch { return 0; } }

        // ---- the worker: one STA thread (the shell wants one) making the missing thumbnails, newest first
        static readonly object qLock = new object(); static readonly LinkedList<Tuple<string, string, bool, int>> queue = new LinkedList<Tuple<string, string, bool, int>>(); static Thread worker;
        public static Action<string> Made;   // the grid shows it (id)
        public static void Want(string file, string id, bool video, bool urgent = false, int rot = 0)
        {
            if (File.Exists(PathOf(id))) return;
            lock (qLock)
            {
                var t = Tuple.Create(file, id, video, rot);
                if (urgent) queue.AddFirst(t); else queue.AddLast(t);
                if (worker == null)
                {
                    worker = new Thread(Work) { IsBackground = true, Name = "thumbnails", Priority = ThreadPriority.BelowNormal };
                    worker.SetApartmentState(ApartmentState.STA); worker.Start();
                }
                Monitor.Pulse(qLock);
            }
        }
        static void Work()
        {
            var done = new HashSet<string>();
            while (true)
            {
                Tuple<string, string, bool, int> t;
                lock (qLock) { while (queue.Count == 0) Monitor.Wait(qLock); t = queue.First.Value; queue.RemoveFirst(); }
                if (!done.Add(t.Item2) && File.Exists(PathOf(t.Item2))) continue;
                try { if (Make(t.Item1, t.Item2, t.Item3, t.Item4) && Made != null) Made(t.Item2); } catch { }
            }
        }
    }
}
