// Hallow Photos 1.2 - Trash. A delete moves the photo (and a Live photo's other half) out of the library into a hidden folder on the same
// drive, <library>\.hallow-trash\, and off the index at once - so the timeline, Hallow Remote and your phone stop showing it. It waits
// there for 30 days: Restore puts it back exactly where it was (or "name (2).jpg" if something new took the name), with its turn, heart
// and albums. After 30 days - or when you empty Trash - each file is moved back to where it was and sent to Windows' Recycle Bin from
// there, so the Recycle Bin's Restore still puts it back in its month. Nothing is ever deleted for good: a file the Recycle Bin refuses
// stays in Trash, and a drive without a Recycle Bin (a network share, a USB stick) isn't offered Delete at all.
// trash.json (in the trash folder) lists every entry - written before a file is moved in, so a file is never held without it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowPhotos
{
    public class TrashEntry
    {
        public Item It;            // the item as it was (its path inside the library, date, turn, heart...)
        public string Held;        // the file's name inside the trash folder
        public DateTime Deleted;
        // 1.4: what the phone names it by (never the file's name): made from the held name, which is unique - the photo's own id isn't (two
        // exact copies of one photo can both be in Trash, or one here and one in the library)
        string tid; public string Tid { get { return tid ?? (tid = TidOf(Held)); } }
        public static string TidOf(string held) { using (var h = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(held ?? ""))).Replace("-", "").Substring(0, 16).ToLowerInvariant(); }
        public int DaysLeft(DateTime now) { return Math.Max(0, Trash.Days - (int)Math.Floor((now - Deleted).TotalDays)); }
    }

    public class Trash
    {
        public const string FolderName = ".hallow-trash";
        public const int Days = 30;
        readonly Library lib;
        readonly List<TrashEntry> entries = new List<TrashEntry>();
        readonly object gate = new object();
        // 1.4: one move in or out at a time, and one write of trash.json at a time (the window, the engine and now the phone's requests can
        // all want one) - so the list on disk is always the newest one
        readonly object moving = new object(), saving = new object();
        public Trash(Library l) { lib = l; Load(); }
        public string Dir { get { return Path.Combine(lib.Root, FolderName); } }
        string ListFile { get { return Path.Combine(Dir, "trash.json"); } }
        public string HeldPath(TrashEntry e) { return Path.Combine(Dir, e.Held); }

        public List<TrashEntry> List() { lock (gate) return entries.OrderByDescending(e => e.Deleted).ThenByDescending(e => e.It.Taken).ToList(); }
        public int Count { get { lock (gate) return entries.Count; } }
        public long Bytes { get { lock (gate) return entries.Sum(e => e.It.Size); } }
        public bool HasSha(string sha, long size) { lock (gate) return entries.Any(e => e.It.Sha == sha && e.It.Size == size); }
        // where the files in Trash were (Copy to NAS keeps their NAS copies until Trash is emptied)
        public HashSet<string> Paths() { lock (gate) return new HashSet<string>(entries.Select(e => e.It.P), StringComparer.OrdinalIgnoreCase); }

        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static string T(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture); }
        void Load()
        {
            try
            {
                if (!File.Exists(ListFile)) return;
                var m = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(ListFile));
                foreach (Dictionary<string, object> d in (System.Collections.ArrayList)m["items"])
                {
                    var held = d["held"] as string; var p = d["p"] as string; var sha = d["sha"] as string;
                    if (held == null || p == null || sha == null || held != Path.GetFileName(held) || Path.IsPathRooted(p) || p.Contains("..")) continue;
                    var it = new Item { Id = d["id"] as string, P = p, Sha = sha, Type = (d.ContainsKey("type") ? d["type"] as string : null) ?? "image", Album = Library.AlbumOf(p),
                        Size = Convert.ToInt64(d["size"], CultureInfo.InvariantCulture), Dev = d.ContainsKey("dev") ? d["dev"] as string : null, Pair = d.ContainsKey("pair") ? d["pair"] as string : null,
                        Rot = d.ContainsKey("rot") ? Removals.NormRot(Convert.ToInt32(d["rot"], CultureInfo.InvariantCulture)) : 0, Fav = d.ContainsKey("fav"), Motion = d.ContainsKey("motion"),
                        W = d.ContainsKey("w") ? Convert.ToInt32(d["w"], CultureInfo.InvariantCulture) : 0, H = d.ContainsKey("h") ? Convert.ToInt32(d["h"], CultureInfo.InvariantCulture) : 0 };
                    if (it.Id == null) it.Id = Library.IdOf(sha);
                    DateTime t; DateTime.TryParse(d["t"] as string ?? "", CultureInfo.InvariantCulture, DateTimeStyles.None, out t); it.Taken = t;
                    DateTime.TryParse(d.ContainsKey("added") ? d["added"] as string ?? "" : "", CultureInfo.InvariantCulture, DateTimeStyles.None, out t); it.Added = t;
                    if (d.ContainsKey("lat") && d.ContainsKey("lon")) { it.Lat = Convert.ToDouble(d["lat"], CultureInfo.InvariantCulture); it.Lon = Convert.ToDouble(d["lon"], CultureInfo.InvariantCulture); }
                    DateTime del; if (!DateTime.TryParse(d["deleted"] as string ?? "", CultureInfo.InvariantCulture, DateTimeStyles.None, out del)) del = DateTime.Now;
                    var e = new TrashEntry { It = it, Held = held, Deleted = del };
                    if (File.Exists(HeldPath(e))) entries.Add(e);
                }
            }
            catch { }
        }
        void Save()
        {
            if (PhotosSettings.Frozen && !HallowPhotos.Paths.TestMode && !Snap.On) return;
            lock (saving) SaveNow();
        }
        void SaveNow()
        {
            List<object> list;
            lock (gate) list = entries.Select(e =>
            {
                var i = e.It;
                var d = new Dictionary<string, object> { { "id", i.Id }, { "p", i.P }, { "sha", i.Sha }, { "size", i.Size }, { "t", T(i.Taken) }, { "added", T(i.Added) }, { "type", i.Type }, { "held", e.Held }, { "deleted", T(e.Deleted) } };
                if (i.W > 0) { d["w"] = i.W; d["h"] = i.H; }
                if (i.Dev != null) d["dev"] = i.Dev; if (i.Pair != null) d["pair"] = i.Pair; if (i.Rot != 0) d["rot"] = i.Rot; if (i.Fav) d["fav"] = true; if (i.Motion) d["motion"] = true;
                if (i.Lat.HasValue) { d["lat"] = i.Lat.Value; d["lon"] = i.Lon.Value; }
                return (object)d;
            }).ToList();
            try
            {
                Directory.CreateDirectory(Dir);
                try { var di = new DirectoryInfo(Dir); di.Attributes |= FileAttributes.Hidden; } catch { }
                if (list.Count == 0) { if (File.Exists(ListFile)) File.Delete(ListFile); Tidy(); return; }   // our own list, now empty
                var json = js.Serialize(new Dictionary<string, object> { { "version", 1 }, { "items", list } });
                File.WriteAllText(ListFile + ".tmp", json, new UTF8Encoding(false));
                if (File.Exists(ListFile)) File.Replace(ListFile + ".tmp", ListFile, null); else File.Move(ListFile + ".tmp", ListFile);
            }
            catch { }
        }
        void Tidy() { try { if (Directory.Exists(Dir) && Directory.GetFileSystemEntries(Dir).Length == 0) Directory.Delete(Dir); } catch { } }   // only our own empty folder

        // ---- delete: into Trash (each item with its Live photo half). Returns what went in.
        public List<TrashEntry> Put(IEnumerable<Item> items, DateTime now) { lock (moving) return PutNow(items, now); }
        List<TrashEntry> PutNow(IEnumerable<Item> items, DateTime now)
        {
            var done = new List<TrashEntry>();
            if (!Removals.CanDelete(lib)) return done;
            var all = new List<Item>();
            foreach (var it in items) foreach (var x in Removals.WithPair(lib, it)) if (!all.Contains(x)) all.Add(x);
            var made = new List<TrashEntry>();
            lock (gate)
                foreach (var it in all)
                {
                    if (!File.Exists(lib.Index.Full(it))) continue;
                    var e = new TrashEntry { It = it, Deleted = now, Held = it.Id + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + "-" + Library.SafeName(it.Name, 80) };
                    entries.Add(e); made.Add(e);
                }
            if (made.Count == 0) return done;
            Save();   // written first: a file is never in the trash folder without its entry
            foreach (var e in made)
            {
                try { File.Move(lib.Index.Full(e.It), HeldPath(e)); lib.Index.Remove(e.It); done.Add(e); }
                catch { lock (gate) entries.Remove(e); }   // couldn't move it (in use?): it stays in the library
            }
            if (done.Count != made.Count) Save();
            lib.Index.Save(); if (lib.Changed != null) lib.Changed();
            return done;
        }

        // ---- restore: back where it was (never over a new file - "name (2).jpg"), back in the index as it was
        public int Restore(IEnumerable<TrashEntry> list)
        {
            int n = 0;
            foreach (var e in list.ToList()) lock (moving)
            {
                lock (gate) if (!entries.Contains(e)) continue;
                try
                {
                    var held = HeldPath(e); var it = e.It;
                    if (!File.Exists(held)) { lock (gate) entries.Remove(e); continue; }
                    var dest = lib.Index.Full(it); var dir = Path.GetDirectoryName(dest); Directory.CreateDirectory(dir);
                    if (File.Exists(dest) || Directory.Exists(dest)) { dest = Library.Unique(dir, it.Name); it.P = lib.Rel(dest); }
                    it.Album = Library.AlbumOf(it.P);
                    File.Move(held, dest);
                    lock (gate) entries.Remove(e);
                    if (lib.Index.BySha(it.Sha) == null && lib.Index.ByPath(it.P) == null) lib.Index.Add(it);
                    n++;
                }
                catch { }
            }
            Save(); lib.Index.Save(); if (lib.Changed != null) lib.Changed();
            return n;
        }

        // ---- empty: each file back to where it was, then into the Recycle Bin from there. A file the Recycle Bin refuses stays in Trash.
        public int Empty(IEnumerable<TrashEntry> list)
        {
            int n = 0;
            foreach (var e in list.ToList()) lock (moving)
            {
                lock (gate) if (!entries.Contains(e)) continue;
                var held = HeldPath(e); var was = lib.Index.Full(e.It);
                try
                {
                    if (!File.Exists(held)) { lock (gate) entries.Remove(e); continue; }
                    var from = held;
                    if (!File.Exists(was) && !Directory.Exists(was)) { Directory.CreateDirectory(Path.GetDirectoryName(was)); File.Move(held, was); from = was; }
                    if (Removals.Bin.Recycle(from))
                    {
                        lock (gate) entries.Remove(e); n++;
                        if (lib.Index.ById(e.It.Id) == null) Thumbs.Drop(e.It.Id);   // our own small picture of it
                        continue;
                    }
                    if (from != held) File.Move(from, held);   // refused: back into Trash, never deleted for good
                }
                catch { try { if (!File.Exists(held) && File.Exists(was) && lib.Index.ByPath(e.It.P) == null) File.Move(was, held); } catch { } }
            }
            Save();
            return n;
        }
        public int EmptyAll() { return Empty(List()); }

        // ---- after 30 days: to the Recycle Bin (run at start and every hour)
        public int Expire(DateTime now) { return Empty(List().Where(e => (now - e.Deleted).TotalDays >= Days)); }
    }
}
