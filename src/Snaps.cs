// Hallow Photos - developer pictures: "HallowPhotos.exe --snap <folder>" draws every page into <folder>\dark and <folder>\light (normal
// and narrow) from a MADE-UP library: gradient "photos" with made-up dates and places, made in a fresh temp folder that is deleted
// afterwards. Your real Pictures, settings, NAS and phones are never read; nothing is shown on screen, no tray, no pipe.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace HallowPhotos
{
    public static class Snaps
    {
        public static void All(Application app, string outDir)
        {
            var temp = Path.Combine(Path.GetTempPath(), "hallow-photos-snap-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Environment.SetEnvironmentVariable("HALLOW_PHOTOS_TESTDIR", temp);   // everything below lives in the temp folder
            Thumbs.ShellOff = true;
            try
            {
                var s = new PhotosSettings();
                MakeLibrary(s.Library);
                foreach (var light in new[] { false, true })
                {
                    var dir = Path.Combine(outDir, light ? "light" : "dark"); Directory.CreateDirectory(dir);
                    Program.LoadTheme(app, s, light);
                    Thumbs.Forget();
                    // the empty library (first start)
                    var emptyS = new PhotosSettings { LibraryDir = Path.Combine(temp, "Empty") };
                    var we = new MainWindow(new Engine(emptyS), true); we.PrepareSnap(1000);
                    Snap.Save(we, Path.Combine(dir, "library-empty.png"), 1000, 700);
                    var e = new Engine(s);
                    e.Now = new Progress { Device = "Pixel 8", Done = 11, Total = 340, At = DateTime.Now };
                    foreach (var w in new[] { 1000.0, MainWindow.MinW })
                    {
                        var tag = w < 900 ? "-narrow" : ""; var h = w < 900 ? 640 : 700;
                        var win = new MainWindow(e, true) { SnapNas = new NasResult { State = "ok", Copied = 37, When = MainWindow.SnapNow.AddMinutes(-20) } };
                        win.PrepareSnap(w); win.Refresh();
                        Snap.Save(win, Path.Combine(dir, "library" + tag + ".png"), w, h);
                        // 1.2: the timeline scrolled, with the scrubber's month bubble; by month; a selection; favourites
                        win.SnapScroll(0.45); win.SnapScrub(0.62); Snap.Save(win, Path.Combine(dir, "library-scrubber" + tag + ".png"), w, h);
                        e.S.Group = "month"; win.SnapView("photos", null); win.SnapScroll(0.2); Snap.Save(win, Path.Combine(dir, "library-by-month" + tag + ".png"), w, h); e.S.Group = "day";
                        win.SnapView("photos", null); win.SnapScroll(0.12); win.SnapSelect(3); Snap.Save(win, Path.Combine(dir, "select" + tag + ".png"), w, h);
                        win.SnapNewAlbum(); Snap.Save(win, Path.Combine(dir, "album-new" + tag + ".png"), w, h); win.SnapCloseAsk(); win.SnapSelect(0);
                        win.SnapView("favourites", null); Snap.Save(win, Path.Combine(dir, "favourites" + tag + ".png"), w, h);
                        win.SnapView("albums", null); Snap.Save(win, Path.Combine(dir, "albums" + tag + ".png"), w, h);
                        win.SnapView("albums", "Holiday in Cornwall"); Snap.Save(win, Path.Combine(dir, "album-open" + tag + ".png"), w, h);
                        win.SnapView("albums", "Best of the year"); win.SnapSelect(1); Snap.Save(win, Path.Combine(dir, "album-own" + tag + ".png"), w, h); win.SnapSelect(0);
                        win.SnapView("map", null); Snap.Save(win, Path.Combine(dir, "map" + tag + ".png"), w, h);
                        win.SnapMapPick(); Snap.Save(win, Path.Combine(dir, "map-pin" + tag + ".png"), w, h);
                        win.SnapView("duplicates", null); Snap.Save(win, Path.Combine(dir, "duplicates" + tag + ".png"), w, h);
                        e.S.Similar = "looser"; e.S.SimilarHours = 168; win.SnapView("duplicates", null); Snap.Save(win, Path.Combine(dir, "duplicates-looser" + tag + ".png"), w, h); e.S.Similar = "close"; e.S.SimilarHours = 2;   // 1.3
                        win.SnapView("trash", null); Snap.Save(win, Path.Combine(dir, "trash" + tag + ".png"), w, h);
                        win.SnapSelect(2); Snap.Save(win, Path.Combine(dir, "trash-select" + tag + ".png"), w, h); win.SnapSelect(0);
                        if (w > 900) { var mc = new Window { Background = Brushes.Transparent, Foreground = (Brush)app.Resources["Text"], FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5, Content = win.SnapMenu() }; Snap.Save(mc, Path.Combine(dir, "more-menu.png"), 220, 0); }
                        win.SnapView("photos", null); win.SnapSearch("july 2024"); Snap.Save(win, Path.Combine(dir, "search" + tag + ".png"), w, h);
                        win.SnapSearch(""); win.ShowPage("phones"); Snap.Save(win, Path.Combine(dir, "phones" + tag + ".png"), w, h);
                        win.ShowPage("nas"); Snap.Save(win, Path.Combine(dir, "nas" + tag + ".png"), w, h);
                        win.SnapNas = new NasResult { State = "offline", When = MainWindow.SnapNow.AddMinutes(-3) }; win.ShowPage("nas"); win.Refresh(); Snap.Save(win, Path.Combine(dir, "nas-offline" + tag + ".png"), w, h);
                        win.ShowPage("settings"); Snap.Save(win, Path.Combine(dir, "settings" + tag + ".png"), w, h);
                        if (w == MainWindow.MinW)   // 1.5: the smallest window without its borders, and with an update out
                        {
                            win.PrepareSnap(w - 16); win.ShowPage("library"); win.SnapView("photos", null); Snap.Save(win, Path.Combine(dir, "look15-smallest.png"), w - 16, MainWindow.MinH - 39);
                            win.SnapSelect(3); Snap.Save(win, Path.Combine(dir, "look15-smallest-select.png"), w - 16, MainWindow.MinH - 39); win.SnapSelect(0);
                            win.SnapUpdate("Update to v9.9"); Snap.Save(win, Path.Combine(dir, "look15-smallest-update.png"), w - 16, MainWindow.MinH - 39); win.SnapUpdate(null);
                            win.PrepareSnap(w); win.ShowPage("settings");
                        }
                        var all = e.Lib.Index.Snapshot().OrderByDescending(i => i.Taken).ToList();
                        var at = all.FindIndex(i => i.Lat.HasValue);
                        var v = new Viewer(e, all, Math.Max(0, at)); Snap.Save(v, Path.Combine(dir, "viewer" + tag + ".png"), w < 900 ? 560 : 1000, w < 900 ? 520 : 700);
                        // 1.1: a turned photo, the delete confirm and the Undo bar (all in the made-up library; turned and put back after)
                        double vw = w < 900 ? 560 : 1000, vh = w < 900 ? 520 : 700;
                        v.SnapTurn(90); Snap.Save(v, Path.Combine(dir, "viewer-rotated" + tag + ".png"), vw, vh); v.SnapTurn(-90);
                        v.SnapConfirm(); Snap.Save(v, Path.Combine(dir, "viewer-delete" + tag + ".png"), vw, vh);
                        v.SnapDelete(); Snap.Save(v, Path.Combine(dir, "viewer-undo" + tag + ".png"), vw, vh); v.SnapUndo();
                        // 1.2: the heart, the album name, the crop (free and square)
                        v.ToggleFav(); Snap.Save(v, Path.Combine(dir, "viewer-favourite" + tag + ".png"), vw, vh); v.ToggleFav();
                        v.SnapAlbumName("Cornwall walks"); Snap.Save(v, Path.Combine(dir, "viewer-album" + tag + ".png"), vw, vh); v.SnapHide();
                        v.SnapCrop(0); Snap.Save(v, Path.Combine(dir, "viewer-crop" + tag + ".png"), vw, vh); v.EndCrop();
                        v.SnapCrop(1); Snap.Save(v, Path.Combine(dir, "viewer-crop-square" + tag + ".png"), vw, vh); v.EndCrop();
                        // 1.1.1: Hallow Photos' own dialog (no more Windows message boxes) as it shows over the window - it really waits;
                        // the picture is taken from inside, then it answers its safe choice
                        win.ShowPage("nas");
                        Ask(win, Path.Combine(dir, "dialog-mirror" + tag + ".png"), w, h, () => HallowDialog.Confirm(win, "Turn on Mirror removals?", "When a photo or video leaves the library on this PC (Trash emptied, or removed in File Explorer), its copy on the NAS is moved into the \"" + Nas.RemovedFolder + "\" folder on the NAS (nothing is deleted there - empty that folder yourself when you're sure).\n\nOnly copies Hallow Photos made itself are ever moved.", "Turn on", "Keep it off", true));
                        win.ShowPage("library");
                        Ask(win, Path.Combine(dir, "dialog-update" + tag + ".png"), w, h, () => HallowDialog.Confirm(win, "Update Hallow Photos to v1.3?", "Albums you can share with the family, and faster thumbnails.\n\nYour library and settings stay as they are.", "Install update", "Not now", false));
                        Ask(win, Path.Combine(dir, "dialog-crash" + tag + ".png"), w, h, () => HallowDialog.Confirm(win, "Hallow Photos closed unexpectedly last time", "A report was saved on this PC (nothing was sent anywhere). Open the folder with the report?", "Open folder", "Close", false));
                        Ask(win, Path.Combine(dir, "dialog-uptodate" + tag + ".png"), w, h, () => HallowDialog.Info(win, "You're up to date", "You have the newest Hallow Photos (" + Program.Version + ")."));
                    }
                    // 1.2: a made-up library of 50,000 items (index only - no files, so the tiles are placeholders) - the timeline and its scrubber
                    var big = new Engine(new PhotosSettings { LibraryDir = Path.Combine(temp, "Big") }); big.Lib = BigLibrary(Path.Combine(temp, "Big"), 50000);
                    foreach (var w in new[] { 1000.0, MainWindow.MinW })
                    {
                        var tag = w < 900 ? "-narrow" : ""; var h = w < 900 ? 640 : 700;
                        var bw = new MainWindow(big, true); var t0 = DateTime.UtcNow; bw.PrepareSnap(w); bw.SnapView("photos", null);
                        bw.SnapScroll(0.5); bw.SnapScrub(0.5); Snap.Save(bw, Path.Combine(dir, "timeline-50k" + tag + ".png"), w, h);
                        File.WriteAllText(Path.Combine(dir, "timeline-50k" + tag + ".txt"), "50,000 items: grid built in " + (int)(DateTime.UtcNow - t0).TotalMilliseconds + " ms, " + bw.TimelineView.Rows.Count + " rows, " + bw.TimelineView.LiveCount + " drawn");
                        bw.SnapView("map", null); Snap.Save(bw, Path.Combine(dir, "map-50k" + tag + ".png"), w, h);
                    }
                    // the same dialog on its own (when the window is hidden in the tray, e.g. the crash note at a tray start)
                    var pw = new Window { Background = Brushes.Transparent, Foreground = (Brush)app.Resources["Text"], FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5 };
                    var card = (System.Windows.Controls.Border)HallowDialog.Preview(null, "Hallow Photos closed unexpectedly last time", "A report was saved on this PC (nothing was sent anywhere). Open the folder with the report?", false, "Open folder", "Close");
                    card.Margin = new Thickness(0); card.BorderBrush = (Brush)app.Resources["Line"]; card.BorderThickness = new Thickness(1); pw.Content = card;
                    Snap.Save(pw, Path.Combine(dir, "dialog-window.png"), 440, 0);
                }
            }
            finally { try { Directory.Delete(temp, true); } catch { } }
        }
        static void Ask(MainWindow win, string file, double w, double h, Action ask)
        {
            var keep = HallowDialog.Offscreen; HallowDialog.Offscreen = true;
            HallowDialog.Shown = d => { Snap.Save(win, file, w, h); d.Cancel(); };
            try { ask(); } finally { HallowDialog.Shown = null; HallowDialog.Offscreen = keep; }
        }

        // ~90 made-up photos over a few months, two albums, a few "videos" (made-up bytes with a made-up thumbnail), some from a phone
        static void MakeLibrary(string root)
        {
            var rnd = new Random(42);
            var palette = new[] { "#F07820", "#5AB4F0", "#6ED28C", "#A98BE0", "#F0BE5A", "#E05A64", "#2E8B8B", "#C06090", "#7090D0", "#D0A070" };
            Func<int, Color> col = i => (Color)ColorConverter.ConvertFromString(palette[i % palette.Length]);
            var months = new[] { new DateTime(2026, 11, 1), new DateTime(2026, 10, 1), new DateTime(2026, 8, 1), new DateTime(2025, 12, 1), new DateTime(2024, 7, 1) };
            var counts = new[] { 23, 14, 19, 9, 12 }; int n = 0;
            for (int m = 0; m < months.Length; m++)
                for (int k = 0; k < counts[m]; k++)
                {
                    var t = months[m].AddDays(rnd.Next(0, 27)).AddHours(8 + rnd.Next(0, 13)).AddMinutes(rnd.Next(0, 60));
                    var f = Path.Combine(root, Library.MonthFolder(t), "PXL_" + t.ToString("yyyyMMdd_HHmmss") + n + ".jpg");
                    bool place = n % 4 == 0;
                    Meta.WriteSample(f, k % 5 == 0 ? 360 : 480, k % 5 == 0 ? 480 : 360, col(n), col(n + 3), t, place ? 50.1 + rnd.NextDouble() : (double?)null, place ? -5.5 + rnd.NextDouble() : (double?)null);
                    n++;
                }
            foreach (var a in new[] { "Holiday in Cornwall", "Cats" })
                for (int k = 0; k < (a == "Cats" ? 5 : 8); k++)
                {
                    var t = new DateTime(2025, 6, 10).AddDays(k).AddHours(11);
                    Meta.WriteSample(Path.Combine(root, a, "IMG_" + (2000 + n) + ".jpg"), 480, 360, col(n + 1), col(n + 6), t, 50.2, -5.1); n++;
                }
            var lib = new Library(root); lib.Scan();
            // a few videos: made-up bytes, with a made-up thumbnail drawn straight into the cache
            for (int k = 0; k < 4; k++)
            {
                var t = new DateTime(2026, 11, 20 + k, 17, 5, 0); var f = Path.Combine(root, Library.MonthFolder(t), "PXL_" + t.ToString("yyyyMMdd_HHmmss") + ".mp4");
                var b = new byte[40000 + k]; rnd.NextBytes(b); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, b); File.SetLastWriteTime(f, t);
            }
            lib.Scan();
            foreach (var it in lib.Index.Snapshot())
            {
                if (it.Type == "video") Meta.WriteSample(Thumbs.PathOf(it.Id), 320, 240, col(it.Size.GetHashCode()), col(7), null);
                else Thumbs.Make(lib.Index.Full(it), it.Id, false, it.Rot);
                if (it.Taken >= new DateTime(2026, 10, 1)) { it.Dev = "Pixel 8"; it.Added = MainWindow.SnapNow.AddMinutes(-(int)(MainWindow.SnapNow - it.Taken).TotalMinutes % 50); }
                else if (it.Taken.Year == 2026) { it.Dev = "Galaxy Tab S9"; it.Added = new DateTime(2026, 11, 2, 9, 12, 0); }
            }
            // 1.2: places elsewhere in the world, "On this day" (28 November) in earlier years, an exact copy and a burst of look-alikes
            var places = new[] { new[] { 48.86, 2.35 }, new[] { 40.71, -74.0 }, new[] { 35.68, 139.69 }, new[] { -33.87, 151.21 }, new[] { 41.39, 2.17 }, new[] { 64.14, -21.94 } };
            for (int k = 0; k < 18; k++)
            {
                var t = new DateTime(2023, 4, 2).AddDays(k * 9).AddHours(10 + k % 6); var pl = places[k % places.Length];
                Meta.WriteSample(Path.Combine(root, Library.MonthFolder(t), "IMG_" + (4000 + k) + ".jpg"), 480, 360, col(k + 2), col(k + 5), t, pl[0] + rnd.NextDouble() * 0.2, pl[1] + rnd.NextDouble() * 0.2);
            }
            foreach (var y in new[] { 2025, 2023, 2021 })
                for (int k = 0; k < (y == 2025 ? 4 : 3); k++)
                {
                    var t = new DateTime(y, 11, 28, 9 + k * 2, 15, 0);
                    Meta.WriteSample(Path.Combine(root, Library.MonthFolder(t), "PXL_" + t.ToString("yyyyMMdd_HHmmss") + ".jpg"), 480, 360, col(y + k), col(y + k + 4), t, 50.3, -4.9);
                }
            var burst = new DateTime(2026, 8, 14, 18, 2, 0);
            for (int k = 0; k < 3; k++) Meta.WriteSample(Path.Combine(root, Library.MonthFolder(burst), "PXL_burst_" + k + ".jpg"), 480 - k * 40, 360 - k * 30, col(3), col(8), burst.AddSeconds(k * 2), 50.15, -5.07);
            var firstAug = Directory.GetFiles(Path.Combine(root, Library.MonthFolder(new DateTime(2026, 8, 1))), "PXL_2026*.jpg").OrderBy(f => f).First();
            Directory.CreateDirectory(Path.Combine(root, "Old phone backup")); File.Copy(firstAug, Path.Combine(root, "Old phone backup", "IMG_0001.jpg"));
            lib.Scan();
            foreach (var it in lib.Index.Snapshot()) if (!File.Exists(Thumbs.PathOf(it.Id))) Thumbs.Make(lib.Index.Full(it), it.Id, false, it.Rot);
            var sorted = lib.Index.Snapshot().OrderByDescending(i => i.Taken).ToList();
            for (int k = 0; k < sorted.Count; k += 7) sorted[k].Fav = true;
            lib.Index.Save();
            // albums made in the app (a cover picked for one), and a few things in Trash (deleted 3, 12 and 26 days ago)
            var albums = AlbumStore.Load();
            var best = albums.Create("Best of the year", sorted.Where(i => i.Taken.Year == 2026 && i.Type != "video").Take(9).Select(i => i.Id), MainWindow.SnapNow.AddDays(-2));
            albums.SetCover(best, best.Items[3]);
            albums.Create("Trips", sorted.Where(i => i.Lat.HasValue && i.Lat.Value > 30 && i.Lat.Value < 50).Select(i => i.Id), MainWindow.SnapNow.AddDays(-20));
            var bin = sorted.Where(i => i.Taken.Year == 2025 && i.Taken.Month == 12).Take(3).ToList();
            for (int k = 0; k < bin.Count; k++) lib.Trash.Put(new[] { bin[k] }, MainWindow.SnapNow.AddDays(-new[] { 3, 12, 26 }[k]));
        }
        // 50,000 made-up items over 12 years (index only), some with a place
        static Library BigLibrary(string root, int n)
        {
            Directory.CreateDirectory(root);
            var lib = new Library(root); var rnd = new Random(7); var t = new DateTime(2026, 11, 27, 18, 0, 0);
            for (int i = 0; i < n; i++)
            {
                t = t.AddMinutes(-rnd.Next(10, 230));
                var sha = i.ToString("x8") + new string('b', 56);
                var it = new Item { Id = sha.Substring(0, 16), Sha = sha, P = Library.MonthFolder(t) + "\\PXL_" + i + ".jpg", Size = 2000000 + rnd.Next(3000000), Taken = t, Added = t, W = 4000, H = 3000, Type = i % 23 == 0 ? "video" : "image" };
                if (i % 3 == 0) { var c = new[] { new[] { 51.5, -0.1 }, new[] { 48.9, 2.3 }, new[] { 40.7, -74 }, new[] { 35.7, 139.7 }, new[] { -33.9, 151.2 }, new[] { -23.5, -46.6 }, new[] { 55.8, 37.6 }, new[] { 19.4, -99.1 } }[rnd.Next(8)]; it.Lat = c[0] + rnd.NextDouble() * 2 - 1; it.Lon = c[1] + rnd.NextDouble() * 2 - 1; }
                lib.Index.Add(it);
            }
            return lib;
        }
    }
}
