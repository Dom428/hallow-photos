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
                        win.SnapView("albums", null); Snap.Save(win, Path.Combine(dir, "albums" + tag + ".png"), w, h);
                        win.SnapView("albums", "Holiday in Cornwall"); Snap.Save(win, Path.Combine(dir, "album-open" + tag + ".png"), w, h);
                        win.SnapView("timeline", null); win.SnapSearch("july 2024"); Snap.Save(win, Path.Combine(dir, "search" + tag + ".png"), w, h);
                        win.SnapSearch(""); win.ShowPage("phones"); Snap.Save(win, Path.Combine(dir, "phones" + tag + ".png"), w, h);
                        win.ShowPage("nas"); Snap.Save(win, Path.Combine(dir, "nas" + tag + ".png"), w, h);
                        win.SnapNas = new NasResult { State = "offline", When = MainWindow.SnapNow.AddMinutes(-3) }; win.ShowPage("nas"); win.Refresh(); Snap.Save(win, Path.Combine(dir, "nas-offline" + tag + ".png"), w, h);
                        win.ShowPage("settings"); Snap.Save(win, Path.Combine(dir, "settings" + tag + ".png"), w, h);
                        var all = e.Lib.Index.Snapshot().OrderByDescending(i => i.Taken).ToList();
                        var at = all.FindIndex(i => i.Lat.HasValue);
                        var v = new Viewer(e, all, Math.Max(0, at)); Snap.Save(v, Path.Combine(dir, "viewer" + tag + ".png"), w < 900 ? 560 : 1000, w < 900 ? 520 : 700);
                        // 1.1: a turned photo, the delete confirm and the Undo bar (all in the made-up library; turned and put back after)
                        double vw = w < 900 ? 560 : 1000, vh = w < 900 ? 520 : 700;
                        v.SnapTurn(90); Snap.Save(v, Path.Combine(dir, "viewer-rotated" + tag + ".png"), vw, vh); v.SnapTurn(-90);
                        v.SnapConfirm(); Snap.Save(v, Path.Combine(dir, "viewer-delete" + tag + ".png"), vw, vh);
                        v.SnapDelete(); Snap.Save(v, Path.Combine(dir, "viewer-undo" + tag + ".png"), vw, vh); v.SnapUndo();
                        // 1.1.1: Hallow Photos' own dialog (no more Windows message boxes) as it shows over the window - it really waits;
                        // the picture is taken from inside, then it answers its safe choice
                        win.ShowPage("nas");
                        Ask(win, Path.Combine(dir, "dialog-mirror" + tag + ".png"), w, h, () => HallowDialog.Confirm(win, "Turn on Mirror removals?", "When you delete a photo or video from the library on this PC, its copy on the NAS is moved into the \"" + Nas.RemovedFolder + "\" folder on the NAS (nothing is deleted there - empty that folder yourself when you're sure).\n\nOnly copies Hallow Photos made itself are ever moved.", "Turn on", "Keep it off", true));
                        win.ShowPage("library");
                        Ask(win, Path.Combine(dir, "dialog-update" + tag + ".png"), w, h, () => HallowDialog.Confirm(win, "Update Hallow Photos to v1.2?", "Albums you can share with the family, and faster thumbnails.\n\nYour library and settings stay as they are.", "Install update", "Not now", false));
                        Ask(win, Path.Combine(dir, "dialog-crash" + tag + ".png"), w, h, () => HallowDialog.Confirm(win, "Hallow Photos closed unexpectedly last time", "A report was saved on this PC (nothing was sent anywhere). Open the folder with the report?", "Open folder", "Close", false));
                        Ask(win, Path.Combine(dir, "dialog-uptodate" + tag + ".png"), w, h, () => HallowDialog.Info(win, "You're up to date", "You have the newest Hallow Photos (" + Program.Version + ")."));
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
            lib.Index.Save();
        }
    }
}
