// Hallow Photos - the library: one folder (Pictures\Hallow Photos by default) organised as <year>\<MM Month>\ by the date each photo
// was taken; any other folder you make in it is an album. Hallow Remote (1.24+) puts each verified upload into the staging folder
// (<library>\.hallow-incoming: <sha256>.<ext> plus <sha256>.json, the phone's date / album / place); the Organiser moves it to its month,
// never over another file (a different file with the same name gets "name (2).jpg"; the same content is a duplicate and isn't kept
// twice). The index (library.json: id, path inside the library, SHA-256, size, date, place) is what the phone browses through Remote -
// by id, never by path.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowPhotos
{
    public class Item
    {
        public string Id, P, Sha, Type = "image", Album, Dev, Pair; public long Size, Mtime; public DateTime Taken, Added; public int W, H; public double? Lat, Lon; public bool Motion, NoDate;
        public int Rot;   // 1.1: a turn you gave it in the viewer (0 / 90 / 180 / 270 clockwise, on top of the photo's own EXIF orientation) - the file itself is never changed
        public bool Fav;  // 1.2: a favourite (the heart; "fav": true in library.json - Hallow Remote reads only the fields it knows)
        public ulong Ph; public bool HasPh;   // 1.2: a small picture fingerprint (64-bit difference hash) for look-alikes ("ph" in library.json)
        public string Name { get { return Path.GetFileName(P); } }
        public string Month { get { return Taken.ToString("yyyy-MM", CultureInfo.InvariantCulture); } }
    }

    public class Index
    {
        public string Root; public List<Item> Items = new List<Item>();
        readonly Dictionary<string, Item> bySha = new Dictionary<string, Item>(), byPath = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase), byId = new Dictionary<string, Item>();
        public readonly object Lock = new object();
        public Item BySha(string sha) { Item i; lock (Lock) return sha != null && bySha.TryGetValue(sha, out i) ? i : null; }
        public Item ByPath(string rel) { Item i; lock (Lock) return byPath.TryGetValue(rel, out i) ? i : null; }
        public Item ById(string id) { Item i; lock (Lock) return id != null && byId.TryGetValue(id, out i) ? i : null; }   // 1.2: a dictionary (50,000 items)
        public void Add(Item it) { lock (Lock) { Items.Add(it); bySha[it.Sha] = it; byPath[it.P] = it; if (it.Id != null && !byId.ContainsKey(it.Id)) byId[it.Id] = it; } }
        public void Remove(Item it) { lock (Lock) { Items.Remove(it); if (bySha.ContainsKey(it.Sha) && bySha[it.Sha] == it) bySha.Remove(it.Sha); byPath.Remove(it.P); Item x; if (it.Id != null && byId.TryGetValue(it.Id, out x) && x == it) byId.Remove(it.Id); } }
        public List<Item> Snapshot() { lock (Lock) return Items.ToList(); }
        public string Full(Item it) { return Path.Combine(Root, it.P); }

        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static string T(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture); }
        public static Index Load(string root)
        {
            var idx = new Index { Root = root };
            try
            {
                if (!File.Exists(Paths.IndexFile)) return idx;
                var m = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(Paths.IndexFile));
                if (!string.Equals(m["root"] as string, root, StringComparison.OrdinalIgnoreCase)) return idx;   // a different library folder: scanned again
                foreach (Dictionary<string, object> d in (System.Collections.ArrayList)m["items"])
                {
                    var it = new Item { Id = S(d, "id"), P = S(d, "p"), Sha = S(d, "sha"), Type = S(d, "type") ?? "image", Album = S(d, "album"), Dev = S(d, "dev"), Pair = S(d, "pair"),
                        Size = (long)N(d, "size"), Mtime = (long)N(d, "mtime"), W = (int)N(d, "w"), H = (int)N(d, "h"), Motion = d.ContainsKey("motion"), NoDate = d.ContainsKey("nodate"), Rot = Removals.NormRot((int)N(d, "rot")), Fav = d.ContainsKey("fav") && d["fav"] is bool && (bool)d["fav"] };
                    ulong ph; if (ulong.TryParse(S(d, "ph") ?? "", NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ph)) { it.Ph = ph; it.HasPh = true; }
                    DateTime t; DateTime.TryParse(S(d, "t") ?? "", CultureInfo.InvariantCulture, DateTimeStyles.None, out t); it.Taken = t;
                    DateTime.TryParse(S(d, "added") ?? "", CultureInfo.InvariantCulture, DateTimeStyles.None, out t); it.Added = t;
                    if (d.ContainsKey("lat") && d.ContainsKey("lon")) { it.Lat = N(d, "lat"); it.Lon = N(d, "lon"); }
                    if (it.Id != null && it.P != null && it.Sha != null && idx.ByPath(it.P) == null) idx.Add(it);
                }
            }
            catch { }
            return idx;
        }
        static string S(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v as string : null; }
        static double N(Dictionary<string, object> d, string k) { object v; try { return d.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : 0; } catch { return 0; } }
        public void Save()
        {
            if (PhotosSettings.Frozen && !Paths.TestMode) return;
            lock (saveLock) SaveNow();   // 1.4: the list is taken inside the lock, so a slower save never writes an older list over a newer one
        }
        void SaveNow()
        {
            List<Item> list; lock (Lock) list = Items.OrderByDescending(i => i.Taken).ToList();
            var items = list.Select(i =>
            {
                var d = new Dictionary<string, object> { { "id", i.Id }, { "p", i.P }, { "sha", i.Sha }, { "size", i.Size }, { "mtime", i.Mtime }, { "t", T(i.Taken) }, { "type", i.Type }, { "added", T(i.Added) } };
                if (i.W > 0) { d["w"] = i.W; d["h"] = i.H; }
                if (i.Album != null) d["album"] = i.Album; if (i.Dev != null) d["dev"] = i.Dev; if (i.Pair != null) d["pair"] = i.Pair;
                if (i.Lat.HasValue) { d["lat"] = i.Lat.Value; d["lon"] = i.Lon.Value; }
                if (i.Motion) d["motion"] = true; if (i.NoDate) d["nodate"] = true; if (i.Rot != 0) d["rot"] = i.Rot;
                if (i.Fav) d["fav"] = true; if (i.HasPh) d["ph"] = i.Ph.ToString("x16", CultureInfo.InvariantCulture);
                return (object)d;
            }).ToList();
            var json = js.Serialize(new Dictionary<string, object> { { "version", 1 }, { "root", Root }, { "updated", T(DateTime.Now) }, { "items", items } });
            try
            {
                Directory.CreateDirectory(Paths.Dir); var f = Paths.IndexFile;
                File.WriteAllText(f + ".tmp", json, new UTF8Encoding(false));
                if (File.Exists(f)) File.Replace(f + ".tmp", f, null); else File.Move(f + ".tmp", f);
            }
            catch { }
        }
        static readonly object saveLock = new object();
    }

    public class Stats { public int Photos, Videos, Albums, Months, Waiting, Duplicates, Favourites, Trash; public long Bytes; public DateTime? LastBackup; public List<PhoneStat> Phones = new List<PhoneStat>(); }
    public class PhoneStat { public string Name; public int Count; public long Bytes; public DateTime Last; }

    public class Library
    {
        public readonly Index Index; public readonly string Root, Incoming;
        public int Duplicates;   // this run: uploads that were already in the library
        public Action Changed;
        public readonly Trash Trash;   // 1.2: deletes wait here 30 days (<library>\.hallow-trash), then go to the Recycle Bin
        // 1.2: files with exactly the same content as one already in the library (a copy you made, in another folder) - not in the index
        // (the same photo is never listed twice), but shown in Duplicates so you can keep just one. Found again by every scan.
        readonly List<Item> extras = new List<Item>();
        public List<Item> Extras() { lock (Index.Lock) return extras.Where(x => File.Exists(Index.Full(x))).ToList(); }
        public Library(string root) { Root = Path.GetFullPath(root).TrimEnd('\\'); Incoming = Path.Combine(Root, Paths.IncomingName); Index = Index.Load(Root); Trash = new Trash(this); }

        public static string Hash(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20)) using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }
        public static string IdOf(string sha) { return sha.Substring(0, 16); }
        static readonly string[] Months = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames;
        public static string MonthFolder(DateTime t) { return Path.Combine(t.Year.ToString("0000"), t.Month.ToString("00") + " " + Months[t.Month - 1]); }
        static bool IsYear(string seg) { int y; return seg.Length == 4 && int.TryParse(seg, out y) && y >= 1800 && y <= 2200; }
        public static string AlbumOf(string rel) { var seg = rel.Split('\\'); return seg.Length < 2 || IsYear(seg[0]) || seg[0].StartsWith(".") ? null : seg[0]; }

        static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        // a name from a phone -> a plain file name: no folders, no characters Windows refuses or hides, no device names, not too long
        public static string SafeName(string raw, int max = 120)
        {
            var s = raw ?? "";
            int cut = Math.Max(s.LastIndexOf('/'), s.LastIndexOf('\\')); if (cut >= 0) s = s.Substring(cut + 1);
            var bad = Path.GetInvalidFileNameChars(); var sb = new StringBuilder();
            foreach (var ch in s) { var cat = char.GetUnicodeCategory(ch); sb.Append(char.IsControl(ch) || bad.Contains(ch) || cat == UnicodeCategory.Format ? '_' : ch); }
            s = sb.ToString().Trim().TrimEnd('.', ' ');
            if (s.Trim('.').Length == 0) s = "photo";
            if (s.StartsWith(".")) s = "_" + s.TrimStart('.');
            var stem = s.Split('.')[0].TrimEnd(' ');
            if (Reserved.Contains(stem)) s = "_" + s;
            if (s.Length > max) { var ext = Path.GetExtension(s); if (ext.Length > 10) ext = ""; s = s.Substring(0, max - ext.Length).TrimEnd('.', ' ') + ext; }
            return s;
        }
        // "name.ext", or "name (2).ext"... - never an existing file
        public static string Unique(string dir, string name)
        {
            var p = Path.Combine(dir, name); if (!File.Exists(p) && !Directory.Exists(p)) return p;
            var ext = Path.GetExtension(name); var stem = name.Substring(0, name.Length - ext.Length);
            for (int i = 2; ; i++) { p = Path.Combine(dir, stem + " (" + i + ")" + ext); if (!File.Exists(p) && !Directory.Exists(p)) return p; }
        }
        public string Rel(string full) { return full.Substring(Root.Length).TrimStart('\\'); }

        // ---- the staging folder: each upload Hallow Remote finished (its sidecar is written last). Returns how many were organised.
        static readonly JavaScriptSerializer js = new JavaScriptSerializer();
        public int Waiting() { try { return Directory.Exists(Incoming) ? Directory.GetFiles(Incoming, "*.json").Length : 0; } catch { return 0; } }
        public int ProcessIncoming(Func<bool> stop = null)
        {
            if (!Directory.Exists(Incoming)) return 0;
            int done = 0;
            string[] sides; try { sides = Directory.GetFiles(Incoming, "*.json"); } catch { return 0; }
            foreach (var side in sides)
            {
                if (stop != null && stop()) break;
                try { if (Organise(side)) done++; } catch { }
            }
            if (done > 0) { Index.Save(); if (Changed != null) Changed(); }
            return done;
        }
        bool Organise(string side)
        {
            var sha = Path.GetFileNameWithoutExtension(side).ToLowerInvariant();
            if (sha.Length != 64 || sha.Any(c => !Uri.IsHexDigit(c))) return false;
            var m = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(side));
            var media = Directory.GetFiles(Incoming, sha + ".*").FirstOrDefault(f => !f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && Meta.IsMedia(f));
            if (media == null) return false;
            long size = Convert.ToInt64(m.ContainsKey("size") ? m["size"] : 0);
            var fi = new FileInfo(media); if (fi.Length != size) return false;   // not what Remote checked: left alone
            var existing = Index.BySha(sha);
            if ((existing != null && existing.Size == size && File.Exists(Index.Full(existing))) || Trash.HasSha(sha, size))
            {   // 1.2: also when it's in Trash (you deleted it here; restore it from Trash)
                File.Delete(media); File.Delete(side); Duplicates++; return true;   // already in the library: the staging copy goes (our own)
            }
            // the date: the phone's (from the photo's EXIF / Android's media store), else the photo's own EXIF, else when it was last changed
            var meta = Meta.Read(media);
            DateTime taken; bool noDate = false;
            object v;
            if (m.TryGetValue("takenMs", out v) && v != null) taken = FromMs(Convert.ToInt64(v));
            else if (meta.Taken != null) taken = meta.Taken.Value;
            else if (m.TryGetValue("modifiedMs", out v) && v != null) { taken = FromMs(Convert.ToInt64(v)); }
            else { taken = fi.LastWriteTime; noDate = true; }
            var name = SafeName(m.ContainsKey("name") ? m["name"] as string : null);
            if (!Meta.IsMedia(name)) name = Path.GetFileNameWithoutExtension(name) + Path.GetExtension(media);
            var pair = m.TryGetValue("pair", out v) ? v as string : null;
            var dir = Path.Combine(Root, MonthFolder(taken));
            // a Live photo's video goes next to its photo, with the same name (IMG_1.HEIC + IMG_1.MOV)
            if (pair != null)
            {
                var mate = Index.Snapshot().FirstOrDefault(i => i.Pair == pair && i.Dev == (m.ContainsKey("device") ? m["device"] as string : null));
                if (mate != null) { dir = Path.GetDirectoryName(Index.Full(mate)); name = Path.GetFileNameWithoutExtension(mate.P) + Path.GetExtension(name); }
            }
            Directory.CreateDirectory(dir);
            var dest = Path.Combine(dir, name);
            if (File.Exists(dest))
            {
                var same = new FileInfo(dest).Length == size && Hash(dest) == sha;
                if (same) { File.Delete(media); File.Delete(side); Duplicates++; if (Index.ByPath(Rel(dest)) == null) AddFile(dest, sha, meta, taken, m); return true; }
                dest = Unique(dir, name);   // a different file with this name stays as it is
            }
            File.Move(media, dest);
            try { if (m.TryGetValue("modifiedMs", out v) && v != null) File.SetLastWriteTime(dest, FromMs(Convert.ToInt64(v))); } catch { }
            AddFile(dest, sha, meta, taken, m, noDate);
            File.Delete(side);
            return true;
        }
        static DateTime FromMs(long ms) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime(); }
        void AddFile(string full, string sha, PhotoMeta meta, DateTime taken, Dictionary<string, object> side, bool noDate = false)
        {
            var fi = new FileInfo(full); var rel = Rel(full);
            var it = new Item { Id = IdOf(sha), P = rel, Sha = sha, Size = fi.Length, Mtime = fi.LastWriteTimeUtc.Ticks, Taken = taken, Added = DateTime.Now, Type = Meta.IsVideo(full) ? "video" : "image",
                W = meta.W, H = meta.H, Lat = meta.Lat, Lon = meta.Lon, Album = AlbumOf(rel), NoDate = noDate };
            object v;
            if (side != null)
            {
                if (side.TryGetValue("device", out v)) it.Dev = v as string;
                if (side.TryGetValue("pair", out v)) it.Pair = v as string;
                if (side.TryGetValue("motion", out v) && v is bool && (bool)v) it.Motion = true;
                if (it.Lat == null && side.TryGetValue("lat", out v) && side.ContainsKey("lon")) { it.Lat = Convert.ToDouble(v, CultureInfo.InvariantCulture); it.Lon = Convert.ToDouble(side["lon"], CultureInfo.InvariantCulture); }
            }
            var old = Index.ByPath(rel); if (old != null) Index.Remove(old);
            if (Index.BySha(sha) != null && old == null) { Duplicates++; lock (Index.Lock) { extras.RemoveAll(x => string.Equals(x.P, it.P, StringComparison.OrdinalIgnoreCase)); extras.Add(it); } return; }   // the same content somewhere else in the library already (1.2: kept as an extra for Duplicates)
            Index.Add(it);
        }

        // ---- the whole folder: new or changed files (put there by you) are added, missing ones taken off the index
        public int Scan(Action<int, int> progress = null, Func<bool> stop = null)
        {
            if (!Directory.Exists(Root)) return 0;
            var files = new List<string>(); var stack = new Stack<string>(); stack.Push(Root);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                try
                {
                    foreach (var sub in Directory.GetDirectories(d)) { var n = Path.GetFileName(sub); if (n.StartsWith(".") || (new DirectoryInfo(sub).Attributes & FileAttributes.Hidden) != 0) continue; stack.Push(sub); }
                    files.AddRange(Directory.GetFiles(d).Where(Meta.IsMedia));
                }
                catch { }
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int changed = 0, i = 0;
            lock (Index.Lock) extras.Clear();   // found again below
            foreach (var f in files)
            {
                if (stop != null && stop()) return changed;
                i++; if (progress != null && i % 25 == 0) progress(i, files.Count);
                var rel = Rel(f); seen.Add(rel);
                try
                {
                    var fi = new FileInfo(f); var it = Index.ByPath(rel);
                    if (it != null && it.Size == fi.Length && it.Mtime == fi.LastWriteTimeUtc.Ticks) { var al = AlbumOf(rel); if (it.Album != al) { it.Album = al; changed++; } continue; }
                    var sha = Hash(f); var meta = Meta.Read(f);
                    var taken = meta.Taken ?? (it != null ? it.Taken : fi.LastWriteTime);
                    if (it != null) Index.Remove(it);
                    AddFile(f, sha, meta, taken, it == null ? null : new Dictionary<string, object> { { "device", it.Dev }, { "pair", it.Pair } }, meta.Taken == null && it == null);
                    if (it != null && it.Sha == sha) { var again = Index.ByPath(rel); if (again != null) { again.Rot = it.Rot; again.Fav = it.Fav; again.Ph = it.Ph; again.HasPh = it.HasPh; } }   // the same picture (only its time changed): its turn, heart and fingerprint stay
                    changed++;
                }
                catch { }
            }
            foreach (var gone in Index.Snapshot().Where(x => !seen.Contains(x.P))) { if (File.Exists(Index.Full(gone))) continue; Index.Remove(gone); changed++; }   // 1.2: unless it came back meanwhile (a restore from Trash)
            if (changed > 0) { Index.Save(); if (Changed != null) Changed(); }
            return changed;
        }

        // 1.2: a file Hallow Photos made in the library itself (a cropped copy) - in the index now, with the date and place given
        public Item AddLocal(string full, DateTime taken, double? lat, double? lon)
        {
            try
            {
                var sha = Hash(full); var meta = Meta.Read(full);
                AddFile(full, sha, meta, taken, null);
                var it = Index.ByPath(Rel(full));
                if (it != null && it.Lat == null && lat != null) { it.Lat = lat; it.Lon = lon; }
                Index.Save(); if (Changed != null) Changed();
                return it;
            }
            catch { return null; }
        }

        public Stats GetStats()
        {
            var list = Index.Snapshot(); var s = new Stats();
            s.Photos = list.Count(i => i.Type != "video"); s.Videos = list.Count - s.Photos; s.Bytes = list.Sum(i => i.Size);
            s.Albums = list.Where(i => i.Album != null).Select(i => i.Album.ToLowerInvariant()).Distinct().Count();
            s.Months = list.Select(i => i.Month).Distinct().Count(); s.Waiting = Waiting(); s.Duplicates = Duplicates;
            var fromPhones = list.Where(i => i.Dev != null).ToList();
            if (fromPhones.Count > 0) s.LastBackup = fromPhones.Max(i => i.Added);
            s.Favourites = list.Count(i => i.Fav); s.Trash = Trash.Count;
            s.Phones = fromPhones.GroupBy(i => i.Dev).Select(g => new PhoneStat { Name = g.Key, Count = g.Count(), Bytes = g.Sum(i => i.Size), Last = g.Max(i => i.Added) }).OrderByDescending(p => p.Last).ToList();
            return s;
        }
    }
}
