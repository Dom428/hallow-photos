// Hallow Photos 1.3 tests: "fav <id> on|off" on the family pipe (what Hallow Remote 1.43 sends for a heart from the phone) and the
// look-alike choices (Close / Looser, within 2 hours / a day / a week). Made-up photos in the test folder; the pipe is the ".test" one.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;

namespace HallowPhotos.Tests
{
    public static partial class Run
    {
        static void Photos13Tests()
        {
            Check("version 1.5.1", Program.Version == "1.5.1");
            var root = Path.Combine(td, "Lib13");
            var pa = Path.Combine(root, @"2026\12 December\h1.jpg"); var pb = Path.Combine(root, @"2026\12 December\h2.jpg"); var pc = Path.Combine(root, @"2026\11 November\h3.jpg");
            Meta.WriteSample(pa, 120, 90, Colors.Orange, Colors.Purple, new DateTime(2026, 12, 3, 9, 0, 0));
            Meta.WriteSample(pb, 120, 90, Colors.Teal, Colors.Gold, new DateTime(2026, 12, 4, 9, 0, 0));
            Meta.WriteSample(pc, 120, 90, Colors.Red, Colors.Blue, new DateTime(2026, 11, 4, 9, 0, 0));
            var e = new Engine(new PhotosSettings { LibraryDir = root }); e.Lib.Scan();
            var a = e.Lib.Index.ByPath(@"2026\12 December\h1.jpg"); var b = e.Lib.Index.ByPath(@"2026\12 December\h2.jpg"); var c = e.Lib.Index.ByPath(@"2026\11 November\h3.jpg");
            int hearts = 0; e.Hearts += () => hearts++;

            // ---- the command, straight to the engine
            var r = e.Command("fav " + a.Id + " on");
            Check("fav on: ok with the id, fav and how many favourites", r == "ok {\"id\":\"" + a.Id + "\",\"fav\":true,\"favourites\":1}", r);
            Check("fav on: the heart is on in memory and saved in library.json (like the heart in the app)", a.Fav && new Library(root).Index.ById(a.Id).Fav && hearts == 1);
            r = e.Command("fav " + a.Id + " on");
            Check("fav on again: ok, nothing changes (the page isn't drawn again)", r.StartsWith("ok ") && r.Contains("\"fav\":true") && hearts == 1, r);
            e.Command("fav " + b.Id + " on"); r = e.Command("fav " + a.Id + " off");
            Check("fav off: off and saved, the other heart stays", r == "ok {\"id\":\"" + a.Id + "\",\"fav\":false,\"favourites\":1}" && !a.Fav && b.Fav && !new Library(root).Index.ById(a.Id).Fav && new Library(root).Index.ById(b.Id).Fav && hearts == 3, r);
            Check("fav: a status.json-style count follows", e.Lib.GetStats().Favourites == 1);
            // refused: bad ids, bad words, things that aren't in the library
            Check("fav: an id must be 16 lower-case hex", e.Command("fav " + a.Id.ToUpperInvariant() + " on") == "error not a photo id" && e.Command("fav ../../windows on") == "error not a photo id" && e.Command("fav " + a.Id.Substring(1) + " on") == "error not a photo id" && e.Command("fav " + a.Id + "0 on") == "error not a photo id");
            Check("fav: on or off only, two words", e.Command("fav " + a.Id + " yes").StartsWith("error usage") && e.Command("fav " + a.Id).StartsWith("error usage") && e.Command("fav " + a.Id + " on extra").StartsWith("error usage") && e.Command("fav  ").StartsWith("error usage"));
            Check("fav: an id that isn't in the library", e.Command("fav 0123456789abcdef on") == "error that photo isn't in the library on your PC");
            var tr = e.Lib.Trash.Put(new[] { c }, new DateTime(2026, 12, 20, 12, 0, 0));
            Check("fav: a photo in Trash is refused (and stays as it was)", tr.Count == 1 && e.Command("fav " + c.Id + " on") == "error that photo is in Trash on your PC" && !e.Lib.Trash.List()[0].It.Fav);
            e.Lib.Trash.Restore(tr);
            Check("fav: back from Trash, it can be hearted", e.Command("fav " + c.Id + " on").StartsWith("ok ") && e.Lib.Index.ById(c.Id).Fav);
            Check("fav: nothing else in library.json changed", new Library(root).Index.Snapshot().Count == 3 && File.Exists(pa) && File.Exists(pb) && File.Exists(pc));
            var ping = e.Command("ping");
            Check("ping says it takes fav (Remote checks this before offering the heart on the phone)", ping.Contains("\"fav\":1") && ping.Contains("\"version\":\"1.5.1\""), ping);

            // ---- through the real (test) pipe, as Hallow Remote sends it
            Check("the pipe in tests is the .test one", Family.PipeName("Photos").EndsWith(".test"));
            Family.Serve("Photos", e.Command); Thread.Sleep(300);
            r = Family.Send("Photos", "fav " + a.Id + " on", 3000);
            Check("pipe: fav on answers ok and the heart is on", r != null && r.StartsWith("ok {") && a.Fav, r ?? "no answer");
            r = Family.Send("Photos", "fav nope on", 3000);
            Check("pipe: a bad id answers an error", r == "error not a photo id", r ?? "no answer");

            // ---- look-alikes: how alike, how far apart
            Check("similar: Close = 4 bits, Looser = 8, anything else Close", Dupes.DistanceFor("close") == 4 && Dupes.DistanceFor("looser") == 8 && Dupes.DistanceFor(null) == 4 && Dupes.DistanceFor("x") == 4);
            Check("within: 2 hours, a day, a week - anything else 2 hours", Dupes.WindowFor(2).TotalHours == 2 && Dupes.WindowFor(24).TotalHours == 24 && Dupes.WindowFor(168).TotalHours == 168 && Dupes.WindowFor(5).TotalHours == 2 && Dupes.WindowFor(0).TotalHours == 2);
            var d0 = new DateTime(2026, 6, 1, 10, 0, 0);
            var g1 = Fake(910001, d0); g1.Ph = 0x0F0F0F0F0F0F0F0FUL; g1.HasPh = true;
            var g2 = Fake(910002, d0.AddMinutes(5)); g2.Ph = g1.Ph ^ 0x3FUL; g2.HasPh = true;          // 6 bits apart
            var g3 = Fake(910003, d0.AddHours(9)); g3.Ph = g1.Ph ^ 0x1UL; g3.HasPh = true;             // 1 bit, 9 hours later
            var g4 = Fake(910004, d0.AddDays(4)); g4.Ph = g1.Ph ^ 0x3UL; g4.HasPh = true;              // 2 bits, 4 days later
            var g5 = Fake(910005, d0.AddDays(20)); g5.Ph = g1.Ph; g5.HasPh = true;                    // the same, 20 days later: never
            var all = new List<Item> { g1, g2, g3, g4, g5 };
            Func<List<DupeGroup>, int> n = gs => gs.Where(g => !g.Exact).Sum(g => g.Items.Count);
            Check("look-alikes: Close within 2 hours (as 1.2) - 6 bits apart isn't one", Dupes.Find(all, null, null).Count == 0 && Dupes.Find(all, null, null, 4, Dupes.WindowFor(2)).Count == 0);
            var lo = Dupes.Find(all, null, null, 8, Dupes.WindowFor(2));
            Check("look-alikes: Looser - 6 bits apart, 5 minutes apart is one", lo.Count == 1 && lo[0].Items.Count == 2 && lo[0].Items.Contains(g1) && lo[0].Items.Contains(g2));
            var day = Dupes.Find(all, null, null, 4, Dupes.WindowFor(24));
            Check("look-alikes: within a day - the one 9 hours later joins", day.Count == 1 && day[0].Items.Contains(g1) && day[0].Items.Contains(g3) && !day[0].Items.Contains(g4));
            var week = Dupes.Find(all, null, null, 8, Dupes.WindowFor(168));
            Check("look-alikes: Looser within a week - four together, 20 days later never", week.Count == 1 && n(week) == 4 && !week[0].Items.Contains(g5));
            var c1 = Fake(930001, d0); c1.Ph = 7; c1.HasPh = true; var c2 = Fake(930002, d0.AddDays(5)); c2.Ph = 7; c2.HasPh = true; var c3 = Fake(930003, d0.AddDays(10)); c3.Ph = 7; c3.HasPh = true;
            var ch = Dupes.Find(new List<Item> { c1, c2, c3 }, null, null, 4, Dupes.WindowFor(168));
            Check("look-alikes: no chains - a set never spans more than its window (0, 5 and 10 days: two, not three)", ch.Count == 1 && ch[0].Items.Count == 2 && ch[0].Items.Contains(c1) && ch[0].Items.Contains(c2));
            // a wider search over 20,000 made-up photos stays quick
            var many = new List<Item>(); var rnd = new Random(7);
            for (int i = 0; i < 20000; i++) { var it = Fake(920000 + i, d0.AddMinutes(i * 3)); it.Ph = ((ulong)rnd.Next() << 32) | (uint)rnd.Next(); it.HasPh = true; many.Add(it); }
            var t0 = DateTime.UtcNow; Dupes.Find(many, null, null, 8, Dupes.WindowFor(168)); var ms = (DateTime.UtcNow - t0).TotalMilliseconds;
            Check("look-alikes: a week's window over 20,000 photos in under 3 s", ms < 3000, ms.ToString("0") + " ms");
            // the choices are remembered; an older settings file gets Close / 2 hours
            var s = new PhotosSettings { Similar = "looser", SimilarHours = 168 }; s.Save();
            var back = PhotosSettings.Load();
            Check("settings: Looser / a week remembered", back.Similar == "looser" && back.SimilarHours == 168);
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"Receive\":true,\"Group\":\"month\"}");
            back = PhotosSettings.Load();
            Check("settings: a 1.2 settings file -> Close, 2 hours", back.Similar == "close" && back.SimilarHours == 2 && back.Group == "month");
            File.Delete(Path.Combine(Paths.Dir, "settings.json"));
        }
    }
}
