// Hallow Photos 1.4 - albums and Trash from the phone. Hallow Remote (1.47+) passes a phone's request on over the family pipe; everything is
// checked here, by the app that owns the library. The phone only ever names things by id - an album's 12 hex, a photo's 16 hex, a Trash
// entry's own 16 hex - never by a path, and nothing here can delete for good: there is no command to empty Trash or to delete from it.
//   album {"op":"new","req","name","ids"}           an album with exactly this name (one you already have is refused), with these photos
//   album {"op":"add"|"remove","req","id","ids"}    photos into / out of an album - only the change is sent, so two phones never undo each other
//   album {"op":"rename","req","id","name","was"}   was = the name the phone showed; another name by now is refused, not written over
//   album {"op":"delete","req","id","was","n"}      the album only, never a photo; refused when it was renamed or has more than n photos by now
//   trash {"op":"put","req","ids"}                  library photos into Trash (a Live photo's other half with it), as Delete in the app does
//   trash {"op":"restore","req","ids"}              Trash entries (their "tid") back where they were
//   trash-list [skip]                               what's in Trash, newest first, 500 at a time, with the days left
// Replies: "ok {...}" or "error <code>: <words>" - Hallow Remote knows the codes and uses words of its own. "req" is the phone's request id
// (16-40 hex): the same request again (its answer got lost) gets the same answer and does nothing twice; for a new album that holds across
// a restart too (albums.json keeps it).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HallowPhotos
{
    public class PhoneEdits
    {
        public const int MaxIds = 200, MaxName = 80, MaxAlbums = 500, PageSize = 500, MaxLine = 65536, MaxReplies = 300;
        static readonly Regex PhotoId = new Regex(@"^[0-9a-f]{16}\z"), AlbumId = new Regex(@"^[0-9a-f]{12}\z"), ReqId = new Regex(@"^[0-9a-f]{16,40}\z");

        class Refuse : Exception { public Refuse(string code, string words) : base(code + ": " + words) { } }

        // one request at a time (two phones, or a phone asking again while the first is still being done)
        readonly object one = new object();
        readonly Dictionary<string, KeyValuePair<string, string>> replies = new Dictionary<string, KeyValuePair<string, string>>();   // req -> (the line, our ok answer)
        readonly Queue<string> order = new Queue<string>();

        public static bool Takes(string line) { return line.StartsWith("album ") || line.StartsWith("trash ") || line == "trash-list" || line.StartsWith("trash-list "); }

        public string Command(Library lib, AlbumStore albums, string line, DateTime now, out bool changed)
        {
            changed = false;
            try
            {
                if (line.StartsWith("trash-list")) return List(lib, line.Substring(10).Trim(), now);
                if (line.Length > MaxLine) throw new Refuse("usage", "too long");
                var what = line.Substring(0, 5); Dictionary<string, object> m = null;
                try { m = new JavaScriptSerializer { MaxJsonLength = MaxLine, RecursionLimit = 4 }.Deserialize<Dictionary<string, object>>(line.Substring(6)); } catch { }
                if (m == null) throw new Refuse("usage", "not a request");
                var req = Text(m, "req"); if (req == null || !ReqId.IsMatch(req)) throw new Refuse("usage", "a request id is needed");
                lock (one)
                {
                    KeyValuePair<string, string> had;
                    if (replies.TryGetValue(req, out had)) { if (had.Key == line) return had.Value; throw new Refuse("usage", "that request id was used for something else"); }
                    var r = "ok " + Family.Json(what == "album" ? AlbumOp(lib, albums, m, req, now, ref changed) : TrashOp(lib, m, now, ref changed));
                    replies[req] = new KeyValuePair<string, string>(line, r); order.Enqueue(req); while (order.Count > MaxReplies) replies.Remove(order.Dequeue());
                    return r;
                }
            }
            catch (Refuse e) { return "error " + e.Message; }
        }

        // ---- what a request may hold
        static string Text(Dictionary<string, object> m, string k) { object v; return m.TryGetValue(k, out v) ? v as string : null; }
        static List<string> Ids(Dictionary<string, object> m, bool needed)
        {
            object v; if (!m.TryGetValue("ids", out v) || v == null) { if (needed) throw new Refuse("usage", "ids are needed"); return new List<string>(); }
            var a = v as System.Collections.ArrayList; if (a == null) throw new Refuse("usage", "ids must be a list");
            if (a.Count > MaxIds) throw new Refuse("too-many", "at most " + MaxIds + " at a time");
            var list = new List<string>(); var set = new HashSet<string>();
            foreach (var o in a) { var s = o as string; if (s == null || !PhotoId.IsMatch(s)) throw new Refuse("bad-id", "not a photo id"); if (set.Add(s)) list.Add(s); }
            if (needed && list.Count == 0) throw new Refuse("usage", "ids are needed");
            return list;
        }
        // a name from the phone: said no to, never quietly changed (only spaces at the ends and doubled ones go, as in the app)
        public static string Name(string raw, out string code)
        {
            code = null;
            if (string.IsNullOrWhiteSpace(raw)) { code = "name-empty"; return null; }
            var s = raw.Trim();
            if (s.Length > MaxName) { code = "name-long"; return null; }
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsControl(s[i])) { code = "name-chars"; return null; }
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { i++; continue; }
                if (char.IsSurrogate(s[i])) { code = "name-chars"; return null; }   // half a character
            }
            s = AlbumStore.CleanName(s); if (s == null) code = "name-empty";
            return s;
        }
        static string NeedName(Dictionary<string, object> m)
        {
            string code; var n = Name(Text(m, "name"), out code); if (n != null) return n;
            throw new Refuse(code, code == "name-long" ? "at most " + MaxName + " characters" : code == "name-chars" ? "characters a name can't have" : "a name is needed");
        }
        static Album NeedAlbum(AlbumStore albums, Dictionary<string, object> m)
        {
            var id = Text(m, "id"); if (id == null || !AlbumId.IsMatch(id)) throw new Refuse("bad-id", "not an album id");
            var a = albums.ById(id); if (a == null) throw new Refuse("no-album", "that album isn't here any more");
            return a;
        }
        static void NotUsed(AlbumStore albums, string name, Album except)
        {
            if (albums.All.Any(a => a != except && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))) throw new Refuse("name-used", "there is an album with that name");
        }
        static void Saved(bool ok) { if (!ok) throw new Refuse("save", "couldn't save it"); }
        static Dictionary<string, object> Reply(string op, Album a, Library lib, int done, int already, int missing)
        {
            return new Dictionary<string, object> { { "op", op }, { "id", a.Id }, { "name", a.Name }, { "n", AlbumStore.ItemsOf(a, lib.Index).Count }, { "done", done }, { "already", already }, { "missing", missing } };
        }

        // ---- albums
        Dictionary<string, object> AlbumOp(Library lib, AlbumStore albums, Dictionary<string, object> m, string req, DateTime now, ref bool changed)
        {
            var op = Text(m, "op");
            lock (albums.Gate)   // looked at and changed in one go (the window can't change it in between)
            {
                if (op == "new")
                {
                    var name = NeedName(m); var ids = Ids(m, false);
                    var made = albums.Made.Where(k => k.Key == req).Select(k => k.Value).FirstOrDefault();
                    if (made != null)   // asked again after a restart: the album it made then
                    {
                        var was = albums.ById(made); if (was == null) throw new Refuse("no-album", "that album isn't here any more");
                        return Reply(op, was, lib, 0, ids.Count(was.Items.Contains), ids.Count(i => !was.Items.Contains(i)));
                    }
                    NotUsed(albums, name, null);
                    if (albums.All.Count >= MaxAlbums) throw new Refuse("max-albums", "at most " + MaxAlbums + " albums");
                    var here = ids.Where(i => lib.Index.ById(i) != null).ToList();
                    if (ids.Count > 0 && here.Count == 0) throw new Refuse("no-photos", "none of those are in the library");   // (nothing made: the phone's list is old)
                    Album a = null; Saved(albums.Change(() => a = albums.MakeFor(req, name, here, now))); changed = true;
                    return Reply(op, a, lib, here.Count, 0, ids.Count - here.Count);
                }
                if (op == "add")
                {
                    var a = NeedAlbum(albums, m); var ids = Ids(m, true); var have = new HashSet<string>(a.Items);
                    int already = ids.Count(have.Contains); var here = ids.Where(i => !have.Contains(i) && lib.Index.ById(i) != null).ToList();
                    if (already + here.Count == 0) throw new Refuse("no-photos", "none of those are in the library");
                    if (here.Count > 0) { Saved(albums.Change(() => a.Items = a.Items.Concat(here).ToList())); changed = true; }
                    return Reply(op, a, lib, here.Count, already, ids.Count - already - here.Count);
                }
                if (op == "remove")
                {
                    var a = NeedAlbum(albums, m); var ids = Ids(m, true); var set = new HashSet<string>(ids); var n = a.Items.Count(set.Contains);
                    if (n > 0) { Saved(albums.Change(() => { a.Items = a.Items.Where(x => !set.Contains(x)).ToList(); if (a.Cover != null && set.Contains(a.Cover)) a.Cover = null; })); changed = true; }
                    return Reply(op, a, lib, n, ids.Count - n, 0);
                }
                if (op == "rename")
                {
                    var a = NeedAlbum(albums, m); var name = NeedName(m);
                    if (a.Name == name) return Reply(op, a, lib, 0, 1, 0);
                    Same(a, m); NotUsed(albums, name, a);
                    Saved(albums.Change(() => a.Name = name)); changed = true;
                    return Reply(op, a, lib, 1, 0, 0);
                }
                if (op == "delete")
                {
                    var id = Text(m, "id"); if (id == null || !AlbumId.IsMatch(id)) throw new Refuse("bad-id", "not an album id");
                    var a = albums.ById(id);
                    if (a == null) return new Dictionary<string, object> { { "op", op }, { "id", id }, { "name", null }, { "n", 0 }, { "done", 0 }, { "already", 1 }, { "missing", 0 } };   // gone already: that's what was asked
                    Same(a, m);
                    object seen; if (!m.TryGetValue("n", out seen) || !(seen is int) || (int)seen < 0) throw new Refuse("usage", "n is needed");
                    var r = Reply(op, a, lib, 1, 0, 0);
                    if ((int)r["n"] > (int)seen) throw new Refuse("changed", "photos were added to that album");
                    var left = albums.All.Where(x => x != a).ToList(); Saved(albums.Change(() => albums.Put(left))); changed = true;
                    return r;
                }
            }
            throw new Refuse("usage", "unknown op");
        }
        // the album still has the name the phone showed when it was asked
        static void Same(Album a, Dictionary<string, object> m)
        {
            var was = Text(m, "was"); if (was == null) throw new Refuse("usage", "was is needed");
            if (AlbumStore.CleanName(was) != a.Name) throw new Refuse("changed", "that album was renamed");
        }

        // ---- Trash
        static Dictionary<string, object> TrashOp(Library lib, Dictionary<string, object> m, DateTime now, ref bool changed)
        {
            var op = Text(m, "op"); if (op != "put" && op != "restore") throw new Refuse("usage", "unknown op");
            var ids = Ids(m, true);
            int done = 0, already = 0, missing = 0, failed = 0; List<string> moved;
            if (op == "put")
            {
                if (!Removals.CanDelete(lib)) throw new Refuse("no-bin", "this drive has no Recycle Bin");
                var items = ids.Select(i => lib.Index.ById(i)).Where(i => i != null).ToList();
                var trashed = new HashSet<string>(lib.Trash.List().Select(e => e.It.Id)); var here = new HashSet<string>(items.Select(i => i.Id));
                already = ids.Count(i => !here.Contains(i) && trashed.Contains(i)); missing = ids.Count - items.Count - already;
                if (items.Count + already == 0) throw new Refuse("no-photos", "none of those are in the library");
                var put = items.Count == 0 ? new List<TrashEntry>() : lib.Trash.Put(items, now);
                moved = put.Select(e => e.It.Id).Distinct().ToList();
                foreach (var i in items) if (moved.Contains(i.Id)) done++; else failed++;
                if (done + already == 0) throw new Refuse("in-use", "couldn't move them");
            }
            else
            {
                var all = lib.Trash.List(); var pick = all.Where(e => ids.Contains(e.Tid)).ToList();
                missing = ids.Count - pick.Count; if (pick.Count == 0) throw new Refuse("not-in-trash", "those aren't in Trash any more");
                // a Live photo comes back whole, as it went in: its other half, moved to Trash at the same moment
                var with = all.Where(e => !pick.Contains(e) && e.It.Pair != null && pick.Any(p => p.It.Pair == e.It.Pair && p.It.Dev == e.It.Dev && p.Deleted == e.Deleted)).ToList();
                lib.Trash.Restore(pick.Concat(with));
                var still = new HashSet<string>(lib.Trash.List().Select(e => e.Tid));
                failed = pick.Count(e => still.Contains(e.Tid)); done = pick.Count - failed;
                if (done == 0) throw new Refuse("in-use", "couldn't move them");
                moved = pick.Concat(with).Where(e => !still.Contains(e.Tid)).Select(e => e.It.Id).Distinct().ToList();
            }
            changed = moved.Count > 0;
            return new Dictionary<string, object> { { "op", op }, { "done", done }, { "already", already }, { "missing", missing }, { "failed", failed }, { "ids", moved }, { "trash", lib.Trash.Count } };
        }
        static string List(Library lib, string arg, DateTime now)
        {
            int skip = 0; if (arg.Length > 0 && (!int.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out skip) || skip > 1000000)) throw new Refuse("usage", "trash-list [skip]");
            var all = lib.Trash.List();
            var items = all.Skip(skip).Take(PageSize).Select(e =>
            {
                var i = e.It; var d = new Dictionary<string, object> { { "tid", e.Tid }, { "id", i.Id }, { "t", Family.Time(i.Taken) }, { "type", i.Type }, { "size", i.Size }, { "name", i.Name }, { "deleted", Family.Time(e.Deleted) }, { "daysLeft", e.DaysLeft(now) } };
                if (i.W > 0) { d["w"] = i.W; d["h"] = i.H; }
                return (object)d;
            }).ToList();
            return "ok " + Family.Json(new Dictionary<string, object> { { "total", all.Count }, { "bytes", all.Sum(e => e.It.Size) }, { "days", Trash.Days }, { "skip", skip }, { "items", items } });
        }
    }
}
