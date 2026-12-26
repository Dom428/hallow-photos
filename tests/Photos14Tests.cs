// Hallow Photos 1.4 tests: albums and Trash from the phone (PhoneEdits.cs) - the exact messages in phone-edits-cases.json (the same file is in
// Hallow Remote's and Hallow Photos for Android's tests), then what a made-up phone could get wrong: names, ids, too many, two at once, the
// same request twice, a restart in between, a file in use, a disk that can't be written. Made-up files in the test folder only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Media;

namespace HallowPhotos.Tests
{
    public static partial class Run
    {
        static int reqN = 0x700000;
        static string Req() { return (++reqN).ToString("x32"); }
        static string Q(string what, object o) { return what + " " + Family.Json(o); }
        static Dictionary<string, object> D14(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }
        static Dictionary<string, object> Good(string reply) { return reply != null && reply.StartsWith("ok {") ? js.Deserialize<Dictionary<string, object>>(reply.Substring(3)) : new Dictionary<string, object> { { "refused", reply } }; }
        static bool Has(Dictionary<string, object> r, string k, object v) { object x; return r.TryGetValue(k, out x) && Equals(x, v); }
        static Item Put14(Library lib, string id, int day, string pair, string ext = ".jpg")
        {
            var t = new DateTime(2026, 12, day, 10, 0, 0); var rel = Path.Combine(Library.MonthFolder(t), "P" + id.Substring(12) + ext); var full = Path.Combine(lib.Root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(full)); File.WriteAllText(full, "made-up " + id);
            var it = new Item { Id = id, Sha = id + new string('e', 48), P = rel, Taken = t, Added = t, Size = new FileInfo(full).Length, Mtime = new FileInfo(full).LastWriteTimeUtc.Ticks, Type = ext == ".mov" ? "video" : "image", Pair = pair, Dev = "Made-up Phone" };
            lib.Index.Add(it); return it;
        }
        static string CasesFile()
        {
            var d = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            return Path.Combine(d, "phone-edits-cases.json");
        }

        static void Photos14Tests()
        {
            // ---- the shared cases, in order, from their made-up library
            var all = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(CasesFile())); var st = (Dictionary<string, object>)all["state"];
            var root = Path.Combine(td, "Lib14"); var binDir = Path.Combine(root, Trash.FolderName); Directory.CreateDirectory(binDir);
            var held = ((System.Collections.ArrayList)st["trash"]).Cast<Dictionary<string, object>>().Select(x => { File.WriteAllText(Path.Combine(binDir, (string)x["held"]), "made-up old one"); var y = new Dictionary<string, object>(x); y["sha"] = (string)x["id"] + new string('e', 48); return (object)y; }).ToList();
            File.WriteAllText(Path.Combine(binDir, "trash.json"), js.Serialize(D14("version", 1, "items", held)));
            Directory.CreateDirectory(Paths.Dir); File.WriteAllText(AlbumStore.FilePath, js.Serialize(D14("version", 1, "albums", st["albums"])));   // as 1.3 wrote it (no "made")
            var lib = new Library(root); var albums = AlbumStore.Load(); var ph = new PhoneEdits(); var now = DateTime.Parse((string)all["now"], System.Globalization.CultureInfo.InvariantCulture);
            int day = 1; foreach (Dictionary<string, object> p in (System.Collections.ArrayList)st["photos"]) Put14(lib, (string)p["id"], day++, p.ContainsKey("pair") ? (string)p["pair"] : null, day == 9 ? ".mov" : ".jpg");
            lib.Index.Save(); bool changed;
            var tl = (Dictionary<string, object>)all["trashList"];
            var got = ph.Command(lib, albums, (string)tl["line"], now, out changed);
            Check("1.4 case: what's in Trash, with the days left", got == (string)tl["answer"] && !changed, got);
            int ran = 0;
            foreach (Dictionary<string, object> c in (System.Collections.ArrayList)all["cases"])
            {
                if (c["line"] == null) continue; ran++;
                var line = (string)c["line"]; got = ph.Command(lib, albums, line, now, out changed);
                var want = (string)c["answer"];
                if (want.Contains("\\u003cnew\\u003e")) { var r = Good(got); if (r.ContainsKey("id")) got = got.Replace((string)r["id"], "\\u003cnew\\u003e"); }
                Check("1.4 case: " + c["name"], got == want, got + "  wanted  " + want);
            }
            Check("1.4 cases: all of them ran", ran == 24, ran.ToString());
            Check("1.4 cases: two albums were made, not three; the deleted one's photo is still there", albums.All.Count == 3 && lib.Index.ById("0000000000001005") != null && File.Exists(lib.Index.Full(lib.Index.ById("0000000000001005"))));
            Check("1.4 cases: everything is on disk (albums.json, library.json, trash.json)", AlbumStore.Load().All.Count == 3 && new Library(root).Index.Items.Count == 6 && new Library(root).Trash.Count == 3);

            // ---- a phone's names
            string code;
            Check("1.4 name: trimmed and single-spaced, 80 is fine, emoji are fine", PhoneEdits.Name("  Trip  to the sea ", out code) == "Trip to the sea" && PhoneEdits.Name(new string('x', 80), out code) != null && PhoneEdits.Name("Sea \U0001F30A", out code) == "Sea \U0001F30A");
            Check("1.4 name: tab, NUL, delete, half an emoji", new[] { "a\tb", "a\0b", "a\u007fb", "a\ud83c", "\udf0a b" }.All(n => PhoneEdits.Name(n, out code) == null && code == "name-chars"));
            Check("1.4 name: only invisible characters is no name", PhoneEdits.Name("\u200b\u200b", out code) == null && code == "name-empty" && PhoneEdits.Name(null, out code) == null);

            // ---- junk on the pipe
            Func<string, string> ask = l => { bool ch; var r = ph.Command(lib, albums, l, now, out ch); if (ch && r.StartsWith("error")) throw new Exception("changed but refused"); return r; };
            var before = File.ReadAllText(AlbumStore.FilePath); var p1 = "0000000000001001";
            Check("1.4 junk: not JSON, a list, nothing, no request id, a short one", new[] { "album {", "album []", "album ", "trash null", "album {\"op\":\"new\",\"name\":\"x\"}", "album {\"op\":\"new\",\"req\":\"12\",\"name\":\"x\"}" }.All(l => ask(l).StartsWith("error usage: ")));
            Check("1.4 junk: ids that aren't ids", new object[] { "..\\..\\x", p1 + "\n", p1.ToUpperInvariant().Replace('0', 'A'), 5, null }.All(i => ask(Q("trash", D14("op", "put", "req", Req(), "ids", new[] { i }))).StartsWith("error bad-id: ")));
            Check("1.4 junk: 201 ids", ask(Q("trash", D14("op", "put", "req", Req(), "ids", Enumerable.Repeat(p1, 201).ToArray()))).StartsWith("error too-many: "));
            Check("1.4 junk: ids that aren't a list, or none", ask(Q("trash", D14("op", "put", "req", Req(), "ids", p1))).StartsWith("error usage: ") && ask(Q("trash", D14("op", "put", "req", Req()))).StartsWith("error usage: "));
            Check("1.4: no way to empty Trash or delete for good", new[] { "empty", "delete", "expire", "PUT" }.All(o => ask(Q("trash", D14("op", o, "req", Req(), "ids", new[] { p1 }))).StartsWith("error usage: ")) && lib.Trash.Count == 3);
            Check("1.4 junk: trash-list takes a whole number only", new[] { "-1", "x", "1 2", "99999999999" }.All(a => ask("trash-list " + a).StartsWith("error usage: ")) && ask("trash-list").StartsWith("ok {") && ask("trash-list 50").Contains("\"items\":[]"));
            Check("1.4 junk: nothing changed", File.ReadAllText(AlbumStore.FilePath) == before && lib.Index.ById(p1) != null);
            Check("1.4: no reply names a folder or a path", !ask("trash-list").Contains("\\\\") && !ask("trash-list").Contains("December"));

            // ---- the same request twice
            var req = Req(); var line1 = Q("album", D14("op", "new", "req", req, "name", "Once", "ids", new[] { p1 }));
            var r1 = Good(ask(line1)); var again = Good(ask(line1));
            Check("1.4 twice: the same album again", Equals(r1["id"], again["id"]) && albums.All.Count(a => a.Name == "Once") == 1);
            Check("1.4 twice: a request id used for something else is refused", ask(Q("album", D14("op", "new", "req", req, "name", "Other"))).StartsWith("error usage: ") && albums.All.All(a => a.Name != "Other"));
            var ph2 = new PhoneEdits(); var albums2 = AlbumStore.Load();   // Hallow Photos was restarted before the phone asked again
            var late = Good(ph2.Command(lib, albums2, line1, now, out changed));
            Check("1.4 twice: also after a restart (albums.json remembers the request)", Equals(late.ContainsKey("id") ? late["id"] : null, r1["id"]) && !changed && albums2.All.Count(a => a.Name == "Once") == 1);
            albums2.Delete(albums2.ById((string)r1["id"])); ph2 = new PhoneEdits();
            Check("1.4 twice: an album deleted since isn't made again by a late retry", ph2.Command(lib, albums2, line1, now, out changed).StartsWith("error no-album: "));
            albums = AlbumStore.Load();
            for (int i = 0; i < AlbumStore.MaxMade + 20; i++) albums.Made.Add(new KeyValuePair<string, string>("r" + i, "x"));
            ask(Q("album", D14("op", "new", "req", Req(), "name", "Trim"))); Check("1.4 twice: only the last " + AlbumStore.MaxMade + " are remembered", albums.Made.Count == AlbumStore.MaxMade && AlbumStore.Load().Made.Count == AlbumStore.MaxMade);

            // ---- two phones (and the window) at the same time: nobody's photos get lost, no album twice
            var many = Enumerable.Range(0, 32).Select(i => (0x5000 + i).ToString("x16")).ToList(); foreach (var id in many) lib.Index.Add(new Item { Id = id, Sha = id + new string('d', 48), P = @"2024\01 January\m" + id + ".jpg", Taken = new DateTime(2024, 1, 2), Added = now, Size = 1 });
            var shared = (string)Good(ask(Q("album", D14("op", "new", "req", Req(), "name", "Together"))))["id"]; var bad = 0; var lines = many.Select(id => Q("album", D14("op", "add", "req", Req(), "id", shared, "ids", new[] { id }))).ToList();
            var stop = false; var drawer = new Thread(() => { while (!Volatile.Read(ref stop)) try { foreach (var a in albums.All.OrderByDescending(x => x.Created)) AlbumStore.ItemsOf(a, lib.Index); } catch { Interlocked.Increment(ref bad); } }); drawer.Start();
            var threads = Enumerable.Range(0, 4).Select(k => new Thread(() => { for (int i = k; i < lines.Count; i += 4) { bool ch; if (!ph.Command(lib, albums, lines[i], now, out ch).StartsWith("ok ")) Interlocked.Increment(ref bad); } })).ToList();
            threads.ForEach(t => t.Start()); foreach (var id in many.Take(8)) albums.Add(albums.ById(shared), new[] { id }); threads.ForEach(t => t.Join()); Volatile.Write(ref stop, true); drawer.Join();
            Check("1.4 together: four requests at once and the window - all 32 photos in, none twice, nothing threw while drawing", bad == 0 && albums.ById(shared).Items.Count == 32 && albums.ById(shared).Items.Distinct().Count() == 32 && AlbumStore.Load().ById(shared).Items.Count == 32, bad + " / " + albums.ById(shared).Items.Count);
            var sreq = Q("album", D14("op", "new", "req", Req(), "name", "Race")); var ids14 = new System.Collections.Concurrent.ConcurrentBag<string>();
            threads = Enumerable.Range(0, 6).Select(k => new Thread(() => { bool ch; ids14.Add((string)Good(ph.Command(lib, albums, sreq, now, out ch))["id"]); })).ToList(); threads.ForEach(t => t.Start()); threads.ForEach(t => t.Join());
            Check("1.4 together: the same request six times at once makes one album", ids14.Distinct().Count() == 1 && albums.All.Count(a => a.Name.StartsWith("Race")) == 1);

            // ---- a disk that can't be written: refused, and everything as it was
            var block = AlbumStore.FilePath + ".tmp"; Directory.CreateDirectory(block); var names = string.Join("|", albums.All.Select(a => a.Name + a.Items.Count)); var madeN = albums.Made.Count;
            var saves = new[] { D14("op", "new", "req", Req(), "name", "Lost"), D14("op", "add", "req", Req(), "id", shared, "ids", new[] { p1 }), D14("op", "remove", "req", Req(), "id", shared, "ids", new[] { many[0] }), D14("op", "rename", "req", Req(), "id", shared, "name", "Lost", "was", "Together"), D14("op", "delete", "req", Req(), "id", shared, "was", "Together", "n", 999) };
            Check("1.4 save: can't be saved - said so, nothing half done", saves.All(x => ask(Q("album", x)).StartsWith("error save: ")) && string.Join("|", albums.All.Select(a => a.Name + a.Items.Count)) == names && albums.Made.Count == madeN);
            Directory.Delete(block);
            Check("1.4 save: the very same requests work once it can", saves.Take(3).All(x => ask(Q("album", x)).StartsWith("ok ")) && albums.All.Any(a => a.Name == "Lost") && AlbumStore.Load().ById(shared).Items.Contains(p1));

            // ---- Trash: in use, no Recycle Bin, a photo that is here and in Trash too
            var busy = Put14(lib, "0000000000002001", 20, null); var free = Put14(lib, "0000000000002002", 21, null); lib.Index.Save();
            using (new FileStream(lib.Index.Full(busy), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Check("1.4 trash: a photo that's open stays in the library, and it says so", ask(Q("trash", D14("op", "put", "req", Req(), "ids", new[] { busy.Id }))).StartsWith("error in-use: ") && lib.Index.ById(busy.Id) != null);
                var half = Good(ask(Q("trash", D14("op", "put", "req", Req(), "ids", new[] { busy.Id, free.Id }))));
                Check("1.4 trash: the other one still goes (1 moved, 1 not)", Has(half, "done", 1) && Has(half, "failed", 1) && lib.Index.ById(busy.Id) != null && lib.Index.ById(free.Id) == null && File.Exists(lib.Index.Full(busy)));
            }
            var e2 = lib.Trash.List().First(x => x.It.Id == free.Id); var where = lib.Index.Full(free);
            File.WriteAllText(where, "someone put a new file here"); var back = Good(ask(Q("trash", D14("op", "restore", "req", Req(), "ids", new[] { e2.Tid }))));
            Check("1.4 trash: restore never writes over a new file with that name", Has(back, "done", 1) && File.ReadAllText(where) == "someone put a new file here" && lib.Index.ById(free.Id).P.EndsWith(" (2).jpg"));
            Check("1.4 trash: each entry has its own id, the photo's id doesn't restore it", ask(Q("trash", D14("op", "restore", "req", Req(), "ids", new[] { "0000000000001006" }))).StartsWith("error not-in-trash: ") && lib.Trash.List().Select(x => x.Tid).Distinct().Count() == lib.Trash.Count);
            var lt = lib.Trash.List().Where(x => x.It.Pair == "live1").ToList(); var lr = Good(ask(Q("trash", D14("op", "restore", "req", Req(), "ids", new[] { lt[0].Tid }))));
            Check("1.4 trash: a Live photo comes back with its video", lt.Count == 2 && Has(lr, "done", 1) && ((System.Collections.ArrayList)lr["ids"]).Count == 2 && lib.Index.ById("0000000000001007") != null && lib.Index.ById("0000000000001008") != null);
            var bin = Removals.Bin; Removals.Bin = new TestRecycleBin { NoBin = true };
            Check("1.4 trash: a drive without a Recycle Bin - refused, nothing moved", ask(Q("trash", D14("op", "put", "req", Req(), "ids", new[] { p1 }))).StartsWith("error no-bin: ") && lib.Index.ById(p1) != null); Removals.Bin = bin;

            // ---- through the engine: ping, the events the window listens to, an open viewer
            var e = new Engine(new PhotosSettings { LibraryDir = root }); int events = 0, hearts = 0; e.PhoneEdited += () => events++; e.Hearts += () => hearts++;
            Check("1.4 ping says it takes albums and Trash (Remote checks this), hearts as before", e.Command("ping").Contains("\"edit\":1") && e.Command("ping").Contains("\"fav\":1"));
            var made = Good(e.Command(Q("album", D14("op", "new", "req", Req(), "name", "From the engine"))));
            Check("1.4 engine: a change tells the window; a refusal and a list don't", events == 1 && hearts == 0 && e.Albums.ById((string)made["id"]) != null && e.Command("trash-list").StartsWith("ok ") && e.Command("album x").StartsWith("error ") && events == 1);
            Check("1.4 engine: 'albums' or 'trash' alone is still an unknown command", e.Command("albums") == "error unknown command" && e.Command("trash") == "error unknown command" && e.Command("trash-lists") == "error unknown command");
            var al = e.Albums.ById((string)made["id"]); e.Command(Q("album", D14("op", "delete", "req", Req(), "id", al.Id, "was", al.Name, "n", 0)));
            Check("1.4 engine: adding to an album the phone just deleted does nothing (no ghost album)", e.Albums.Add(al, new[] { p1 }) == 0 && AlbumStore.Load().ById(al.Id) == null);
        }
    }
}
