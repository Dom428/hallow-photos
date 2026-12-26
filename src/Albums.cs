// Hallow Photos 1.2 - albums you make in the app, favourites and "On this day".
// Albums: a name, a cover and a list of item ids (the first 16 hex of each photo's SHA-256, so an album survives a move, a rescan or a
// trip through Trash) in %APPDATA%\HallowPhotos\albums.json. Making, renaming or deleting an album never moves, copies or deletes a
// photo - and the library's own folder albums (a folder next to the year folders) work as before; Hallow Remote and the phone still see
// those through library.json. Favourites are "fav": true on the item in library.json.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowPhotos
{
    public class Album
    {
        public string Id, Name, Cover;   // Cover: an item id, or null (then the newest photo in it)
        public List<string> Items = new List<string>();
        public DateTime Created;
    }

    // 1.4: the phone can change albums too (PhoneEdits.cs, on the family pipe's own threads) while the window is drawing them. So every change
    // happens under one lock and puts a NEW list in place (All, and an album's Items) - whoever is going through the old one just finishes it.

    public class AlbumStore
    {
        volatile List<Album> all = new List<Album>();
        public List<Album> All { get { return all; } }
        public readonly object Gate = new object();
        // 1.4: albums made from the phone by request id (newest last, the last 200) - so asking again after a lost answer, even after a
        // restart, gives the same album and never a second one ("made" in albums.json; an older Hallow Photos ignores it)
        public readonly List<KeyValuePair<string, string>> Made = new List<KeyValuePair<string, string>>();
        public const int MaxMade = 200;
        public static string FilePath { get { return Path.Combine(Paths.Dir, "albums.json"); } }
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static string T(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture); }

        public static AlbumStore Load()
        {
            var s = new AlbumStore();
            try
            {
                if (!File.Exists(FilePath)) return s;
                var m = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(FilePath));
                foreach (Dictionary<string, object> d in (System.Collections.ArrayList)m["albums"])
                {
                    var a = new Album { Id = d["id"] as string, Name = CleanName(d["name"] as string), Cover = d.ContainsKey("cover") ? d["cover"] as string : null };
                    DateTime t; DateTime.TryParse(d.ContainsKey("created") ? d["created"] as string ?? "" : "", CultureInfo.InvariantCulture, DateTimeStyles.None, out t); a.Created = t;
                    if (d.ContainsKey("items")) foreach (var o in (System.Collections.ArrayList)d["items"]) { var id = o as string; if (id != null && !a.Items.Contains(id)) a.Items.Add(id); }
                    if (a.Id != null && a.Name != null && s.ById(a.Id) == null) s.All.Add(a);
                }
                var made = m.ContainsKey("made") ? m["made"] as System.Collections.ArrayList : null;
                if (made != null) foreach (var o in made) { var d = o as Dictionary<string, object>; if (d != null && d.ContainsKey("req") && d["req"] is string && d.ContainsKey("id") && d["id"] is string) s.Made.Add(new KeyValuePair<string, string>((string)d["req"], (string)d["id"])); }
            }
            catch { }
            return s;
        }
        // false: it couldn't be written (1.4: a change from the phone is then taken back and refused, not lost later)
        public bool Save()
        {
            if (PhotosSettings.Frozen && !Paths.TestMode) return true;
            lock (Gate) try
            {
                var list = All.Select(a => (object)new Dictionary<string, object> { { "id", a.Id }, { "name", a.Name }, { "cover", a.Cover }, { "created", T(a.Created) }, { "items", a.Items.ToList() } }).ToList();
                Directory.CreateDirectory(Paths.Dir); var f = FilePath;
                var o = new Dictionary<string, object> { { "version", 1 }, { "albums", list } };
                if (Made.Count > 0) o["made"] = Made.Select(k => (object)new Dictionary<string, object> { { "req", k.Key }, { "id", k.Value } }).ToList();
                File.WriteAllText(f + ".tmp", js.Serialize(o), new UTF8Encoding(false));
                if (File.Exists(f)) File.Replace(f + ".tmp", f, null); else File.Move(f + ".tmp", f);
                return true;
            }
            catch { return false; }
        }

        public Album ById(string id) { return All.FirstOrDefault(a => a.Id == id); }
        // a name: one line, no control characters, at most 80 characters; null when nothing is left
        public static string CleanName(string raw)
        {
            if (raw == null) return null;
            var sb = new StringBuilder(); foreach (var ch in raw) sb.Append(char.IsControl(ch) || char.GetUnicodeCategory(ch) == UnicodeCategory.Format ? ' ' : ch);
            var s = string.Join(" ", sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            if (s.Length > 80) s = s.Substring(0, 80).TrimEnd();
            return s.Length == 0 ? null : s;
        }
        // "Trip", or "Trip (2)" when you already have a Trip
        public string UniqueName(string name, Album except = null)
        {
            name = CleanName(name) ?? "New album"; var n = name;
            for (int i = 2; All.Any(a => a != except && string.Equals(a.Name, n, StringComparison.OrdinalIgnoreCase)); i++) n = name + " (" + i + ")";
            return n;
        }
        public Album Create(string name, IEnumerable<string> ids, DateTime now)
        {
            lock (Gate)
            {
                var a = new Album { Id = Guid.NewGuid().ToString("N").Substring(0, 12), Name = UniqueName(name), Created = now };
                a.Items = Union(a.Items, ids);
                all = new List<Album>(all) { a }; Save(); return a;
            }
        }
        // the list with these at the end (no doubles) - always a new list
        static List<string> Union(List<string> have, IEnumerable<string> ids)
        {
            var list = new List<string>(have); var set = new HashSet<string>(have);
            if (ids != null) foreach (var id in ids) if (id != null && set.Add(id)) list.Add(id);
            return list;
        }
        public bool Rename(Album a, string name) { var c = CleanName(name); if (a == null || c == null) return false; lock (Gate) { a.Name = UniqueName(c, a); Save(); } return true; }
        public void Delete(Album a) { lock (Gate) if (a != null && all.Contains(a)) { all = all.Where(x => x != a).ToList(); Save(); } }   // the album only - never a photo
        public int Add(Album a, IEnumerable<string> ids) { if (a == null) return 0; lock (Gate) { if (!all.Contains(a)) return 0; var was = a.Items.Count; a.Items = Union(a.Items, ids); var n = a.Items.Count - was; if (n > 0) Save(); return n; } }   // (1.4: 0 also when it was deleted from the phone meanwhile)
        public int Remove(Album a, IEnumerable<string> ids)
        {
            if (a == null) return 0; var set = new HashSet<string>(ids);
            lock (Gate)
            {
                var left = a.Items.Where(x => !set.Contains(x)).ToList(); int n = a.Items.Count - left.Count; a.Items = left;
                if (a.Cover != null && set.Contains(a.Cover)) a.Cover = null;
                if (n > 0) Save(); return n;
            }
        }
        public void SetCover(Album a, string id) { if (a == null || id == null || !a.Items.Contains(id)) return; lock (Gate) { a.Cover = id; Save(); } }
        // 1.4: a change that is only kept when it could be saved (the phone is told the truth); otherwise everything is as it was
        public bool Change(Action act)
        {
            lock (Gate)
            {
                var was = all; var each = was.Select(a => Tuple.Create(a, a.Name, a.Cover, a.Items)).ToList(); var made = Made.ToList();
                act();
                if (Save()) return true;
                all = was; foreach (var t in each) { t.Item1.Name = t.Item2; t.Item1.Cover = t.Item3; t.Item1.Items = t.Item4; }
                Made.Clear(); Made.AddRange(made); return false;
            }
        }
        public void Put(List<Album> list) { all = list; }   // (inside Change)
        // (inside Change) an album with exactly this name; its request id remembered
        public Album MakeFor(string req, string name, IEnumerable<string> ids, DateTime now)
        {
            var a = new Album { Id = Guid.NewGuid().ToString("N").Substring(0, 12), Name = name, Created = now }; a.Items = Union(a.Items, ids);
            all = new List<Album>(all) { a }; Made.Add(new KeyValuePair<string, string>(req, a.Id)); while (Made.Count > MaxMade) Made.RemoveAt(0);
            return a;
        }
        // the album's items that are in the library now (newest first); ones in Trash or gone show again if they come back
        public static List<Item> ItemsOf(Album a, Index idx)
        {
            var list = new List<Item>(); if (a == null) return list;
            foreach (var id in a.Items) { var it = idx.ById(id); if (it != null) list.Add(it); }
            return list.OrderByDescending(i => i.Taken).ToList();
        }
        public static Item CoverOf(Album a, Index idx, List<Item> items)
        {
            var c = a.Cover == null ? null : idx.ById(a.Cover);
            return c ?? (items.Count > 0 ? items[0] : null);
        }
        public List<Album> Containing(string id) { return All.Where(a => a.Items.Contains(id)).ToList(); }
    }

    public class Memory { public int YearsAgo; public DateTime Day; public List<Item> Items; }

    public static class Moments
    {
        // ---- favourites (the heart): on for all of them, unless all are on already - then off
        public static bool ToggleFav(Library lib, List<Item> items)
        {
            if (items == null || items.Count == 0) return false;
            var on = !items.All(i => i.Fav);
            lock (lib.Index.Lock) foreach (var i in items) i.Fav = on;
            lib.Index.Save(); if (lib.Changed != null) lib.Changed();
            return on;
        }

        // ---- 1.3: "fav <id> on|off" from the family pipe (Hallow Remote 1.43, for Hallow Photos for Android): the same heart as in the
        // app - kept in memory and saved to library.json at once. The id is the item's own (16 hex); one in Trash, or one that isn't in the
        // library, is refused. Replies "ok {"id","fav","favourites"}" or "error <why>" (the words Remote shows on the phone).
        static readonly System.Text.RegularExpressions.Regex IdForm = new System.Text.RegularExpressions.Regex("^[0-9a-f]{16}$");
        public static string FavCommand(Library lib, string args, out bool changed)
        {
            changed = false;
            var p = (args ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 2 || (p[1] != "on" && p[1] != "off")) return "error usage: fav <id> on|off";
            if (!IdForm.IsMatch(p[0])) return "error not a photo id";
            var on = p[1] == "on"; Item it;
            lock (lib.Index.Lock)
            {
                it = lib.Index.ById(p[0]);
                if (it != null && it.Fav != on) { it.Fav = on; changed = true; }
            }
            if (it == null) return lib.Trash.List().Any(e => e.It.Id == p[0]) ? "error that photo is in Trash on your PC" : "error that photo isn't in the library on your PC";
            if (changed) { lib.Index.Save(); if (lib.Changed != null) lib.Changed(); }
            int count; lock (lib.Index.Lock) count = lib.Index.Items.Count(i => i.Fav);
            return "ok " + Family.Json(new Dictionary<string, object> { { "id", it.Id }, { "fav", on }, { "favourites", count } });
        }

        // ---- "On this day": photos taken on today's day and month in earlier years, the most recent year first
        public static List<Memory> OnThisDay(IEnumerable<Item> items, DateTime today)
        {
            return items.Where(i => !i.NoDate && i.Taken.Year < today.Year && i.Taken.Year > 1900 && i.Taken.Month == today.Month && i.Taken.Day == today.Day)
                .GroupBy(i => i.Taken.Year).OrderByDescending(g => g.Key)
                .Select(g => new Memory { YearsAgo = today.Year - g.Key, Day = g.First().Taken.Date, Items = g.OrderBy(i => i.Taken).ToList() }).ToList();
        }
        public static string Ago(int years) { return years == 1 ? "1 year ago" : years + " years ago"; }
    }
}
