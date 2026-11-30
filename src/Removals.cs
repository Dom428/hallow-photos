// Hallow Photos 1.1 - rotate and delete from the viewer.
// Rotate: the turn is kept in the index ("rot": 90 / 180 / 270 clockwise, on top of the photo's own EXIF orientation). The file itself is
// never re-encoded or rewritten, so turning is always lossless and the photo's SHA-256 stays the one the phone has - duplicates, the
// phone's "Free up space" and Copy to NAS keep matching it. The thumbnail is made again turned, so the grid shows it the new way, and so
// does the phone (Hallow Remote serves Hallow Photos' own thumbnails).
// Delete: only after you confirm. The photo (and a Live photo's video with it) leaves the library at once into a hidden holding folder on
// the same drive (<library>\.hallow-removed\<token>\, with removed.json naming where each file was), so Undo can put it back exactly.
// A few seconds later - or when the viewer closes - each file is moved back to where it was and sent to Windows' Recycle Bin from there,
// so the Recycle Bin's Restore puts it back in its month. Anything still held when Hallow Photos closed early goes to the Recycle Bin the
// next time it starts. Nothing is ever deleted permanently: a drive without a Recycle Bin (a network share, a USB stick) isn't offered
// Delete at all, and if the Recycle Bin refuses a file, the file stays in the library.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace HallowPhotos
{
    // where removed files end up - Windows' Recycle Bin, or (tests, --snap, --organise) a stand-in folder inside the test folder
    public interface IRecycleBin
    {
        bool CanRecycle(string path);   // false: this drive has no Recycle Bin (deleting there would be permanent)
        bool Recycle(string path);      // true when the file is in the Recycle Bin (and gone from where it was)
    }

    public class WindowsRecycleBin : IRecycleBin
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT { public IntPtr hwnd; public uint wFunc; public string pFrom, pTo; public ushort fFlags; public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
        const uint FO_DELETE = 3;
        // FOF_SILENT | FOF_NOCONFIRMATION (we asked already) | FOF_ALLOWUNDO (the Recycle Bin) | FOF_NOERRORUI | FOF_WANTNUKEWARNING (Windows
        // warns instead of quietly deleting for good, should a file ever not fit the Recycle Bin)
        const ushort Flags = 0x0004 | 0x0010 | 0x0040 | 0x0400 | 0x4000;

        // only a local fixed drive has a Recycle Bin; on a share or a USB stick "delete" would be permanent, so it isn't offered
        public static bool LocalFixed(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || path.StartsWith(@"\\") || !Path.IsPathRooted(path)) return false;
                return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).DriveType == DriveType.Fixed;
            }
            catch { return false; }
        }
        public bool CanRecycle(string path) { return LocalFixed(path); }
        public bool Recycle(string path)
        {
            if (Paths.TestMode || Snap.On) return false;   // never the real Recycle Bin from tests or developer pictures
            if (!LocalFixed(path) || !File.Exists(path)) return false;
            var op = new SHFILEOPSTRUCT { wFunc = FO_DELETE, pFrom = Path.GetFullPath(path) + "\0\0", fFlags = Flags };
            try { return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted && !File.Exists(path); } catch { return false; }
        }
    }

    // the stand-in (test mode): "recycled" files are moved into <test folder>\RecycleBin (never Windows' own) and listed
    public class TestRecycleBin : IRecycleBin
    {
        public readonly List<string> Recycled = new List<string>();   // where each file was
        public bool Refuse, NoBin;
        public string Dir { get { return Path.Combine(Paths.TestDir ?? Path.GetTempPath(), "RecycleBin"); } }
        public bool CanRecycle(string path) { return !NoBin; }
        public bool Recycle(string path)
        {
            if (Refuse || NoBin || !File.Exists(path)) return false;
            Directory.CreateDirectory(Dir);
            File.Move(path, Library.Unique(Dir, Path.GetFileName(path))); Recycled.Add(path); return true;
        }
    }

    // one delete, while it can still be undone
    public class Removal
    {
        public string Dir; public List<Item> Items = new List<Item>(); public List<string> Held = new List<string>();
        public bool Finished;
    }

    public static class Removals
    {
        public const string HoldName = ".hallow-removed";
        static IRecycleBin bin;
        public static IRecycleBin Bin
        {
            get { return bin ?? (bin = Paths.TestMode || Snap.On ? (IRecycleBin)new TestRecycleBin() : new WindowsRecycleBin()); }
            set { bin = value; }
        }
        public static int NormRot(int r) { r = ((r % 360) + 360) % 360; return r == 90 || r == 180 || r == 270 ? r : 0; }

        // ---- rotate: +90 (right) or -90 (left). Photos only (videos play as Windows' player has them).
        public static bool Rotate(Library lib, Item it, int delta)
        {
            if (it == null || it.Type == "video") return false;
            lock (lib.Index.Lock) it.Rot = NormRot(it.Rot + delta);
            lib.Index.Save();
            Thumbs.Drop(it.Id);
            if (Thumbs.Make(lib.Index.Full(it), it.Id, false, it.Rot) && Thumbs.Made != null) Thumbs.Made(it.Id);   // made now (a queued one could be the old turn)
            if (lib.Changed != null) lib.Changed();
            return true;
        }

        // the files a delete takes: the item, and a Live photo's other half (the same pair key from the same phone)
        public static List<Item> WithPair(Library lib, Item it)
        {
            var list = new List<Item> { it };
            if (it.Pair != null) list.AddRange(lib.Index.Snapshot().Where(i => i != it && i.Pair == it.Pair && i.Dev == it.Dev));
            return list;
        }
        public static bool CanDelete(Library lib) { return Bin.CanRecycle(lib.Root); }

        static readonly JavaScriptSerializer js = new JavaScriptSerializer();
        static string HoldRoot(Library lib) { return Path.Combine(lib.Root, HoldName); }

        // ---- delete (after the confirm): out of the library and the index at once, into the holding folder until Commit or Undo
        public static Removal Remove(Library lib, Item it)
        {
            if (it == null || !CanDelete(lib)) return null;
            var r = new Removal { Items = WithPair(lib, it) };
            var root = HoldRoot(lib); Directory.CreateDirectory(root);
            try { var di = new DirectoryInfo(root); di.Attributes |= FileAttributes.Hidden; } catch { }
            r.Dir = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(r.Dir);
            for (int k = 0; k < r.Items.Count; k++) r.Held.Add(Path.Combine(r.Dir, k + "-" + r.Items[k].Name));
            // where each file was - written first, so a file is never held without it
            File.WriteAllText(Path.Combine(r.Dir, "removed.json"), js.Serialize(r.Items.Select((x, k) => (object)new Dictionary<string, object> { { "p", x.P }, { "held", Path.GetFileName(r.Held[k]) } }).ToList()));
            for (int k = 0; k < r.Items.Count; k++)
            {
                var src = lib.Index.Full(r.Items[k]);
                try { if (File.Exists(src)) File.Move(src, r.Held[k]); } catch { }
                lib.Index.Remove(r.Items[k]);
            }
            lib.Index.Save(); if (lib.Changed != null) lib.Changed();
            return r;
        }

        // ---- Undo: each file back where it was (or "name (2).jpg" if something new took its place), back in the index as it was
        public static bool Undo(Library lib, Removal r)
        {
            if (r == null || r.Finished) return false;
            r.Finished = true; bool any = false;
            for (int k = 0; k < r.Items.Count; k++)
            {
                var it = r.Items[k]; var held = r.Held[k];
                try
                {
                    if (File.Exists(held))
                    {
                        var dest = lib.Index.Full(it); var dir = Path.GetDirectoryName(dest); Directory.CreateDirectory(dir);
                        if (File.Exists(dest) || Directory.Exists(dest)) { dest = Library.Unique(dir, it.Name); it.P = lib.Rel(dest); it.Album = Library.AlbumOf(it.P); }
                        File.Move(held, dest);
                    }
                    else if (!File.Exists(lib.Index.Full(it))) continue;
                    if (lib.Index.BySha(it.Sha) == null && lib.Index.ByPath(it.P) == null) lib.Index.Add(it);
                    any = true;
                }
                catch { }
            }
            Tidy(r.Dir);
            lib.Index.Save(); if (lib.Changed != null) lib.Changed();
            return any;
        }

        // ---- Commit: each held file back to where it was, then into the Recycle Bin from there. If the Recycle Bin refuses, the file stays
        // in the library (the next look through the library adds it back) - never deleted for good. Returns how many went to the Recycle Bin.
        public static int Commit(Library lib, Removal r)
        {
            if (r == null || r.Finished) return 0;
            r.Finished = true;
            var places = new List<KeyValuePair<string, string>>();
            for (int k = 0; k < r.Items.Count; k++) places.Add(new KeyValuePair<string, string>(r.Held[k], lib.Index.Full(r.Items[k])));
            var n = Send(lib, places);
            foreach (var it in r.Items) if (lib.Index.ById(it.Id) == null) Thumbs.Drop(it.Id);   // our own small picture of it
            Tidy(r.Dir);
            return n;
        }
        static int Send(Library lib, List<KeyValuePair<string, string>> places)
        {
            int n = 0; bool back = false;
            foreach (var pl in places)
            {
                var held = pl.Key; var was = pl.Value;
                if (!File.Exists(held)) continue;
                try
                {
                    var from = held;
                    if (!File.Exists(was) && !Directory.Exists(was)) { Directory.CreateDirectory(Path.GetDirectoryName(was)); File.Move(held, was); from = was; }
                    if (Bin.Recycle(from)) { n++; continue; }
                    if (from == held) { File.Move(held, Library.Unique(Path.GetDirectoryName(was), Path.GetFileName(was))); }   // kept in the library
                    back = true;
                }
                catch { }
            }
            if (back) lib.Scan();   // what the Recycle Bin didn't take is in the library again
            return n;
        }
        static void Tidy(string dir)
        {
            try
            {
                if (dir == null || !Directory.Exists(dir)) return;
                var mf = Path.Combine(dir, "removed.json");
                if (Directory.GetFiles(dir).All(f => string.Equals(f, mf, StringComparison.OrdinalIgnoreCase))) { if (File.Exists(mf)) File.Delete(mf); Directory.Delete(dir); }   // only our own, now empty, folder
                var root = Path.GetDirectoryName(dir);
                if (Directory.Exists(root) && Directory.GetFileSystemEntries(root).Length == 0) Directory.Delete(root);
            }
            catch { }
        }

        // ---- at start: anything still held (Hallow Photos closed before it was sent) goes to the Recycle Bin from where it was
        public static int Flush(Library lib)
        {
            var root = HoldRoot(lib); int n = 0;
            if (!Directory.Exists(root)) return 0;
            foreach (var dir in Directory.GetDirectories(root))
            {
                try
                {
                    var mf = Path.Combine(dir, "removed.json"); if (!File.Exists(mf)) continue;   // not ours: left alone
                    var places = new List<KeyValuePair<string, string>>();
                    foreach (var d in js.Deserialize<List<Dictionary<string, object>>>(File.ReadAllText(mf)) ?? new List<Dictionary<string, object>>())
                    {
                        object po, ho; d.TryGetValue("p", out po); d.TryGetValue("held", out ho); var p = po as string; var held = ho as string;
                        if (p == null || held == null || Path.IsPathRooted(p) || p.Contains("..") || held != Path.GetFileName(held)) continue;
                        places.Add(new KeyValuePair<string, string>(Path.Combine(dir, held), Path.Combine(lib.Root, p)));
                    }
                    n += Send(lib, places);
                    Tidy(dir);
                }
                catch { }
            }
            return n;
        }
    }
}
