// Hallow Photos tests: .\build.ps1 -Tests, then tests\PhotosTests.exe. Every file is made up, in a fresh temp folder
// (HALLOW_PHOTOS_TESTDIR is set to it before anything else runs) - never your Pictures, settings, NAS, phones or Recycle Bin.
// The "NAS" is a plain temp folder; "offline" is that folder's parent going away.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowPhotos.Tests
{
    public static class Run
    {
        static int pass, fail; static string td;
        static void Check(string name, bool ok, string info = "") { if (ok) { pass++; Console.WriteLine("PASS " + name); } else { fail++; Console.WriteLine("FAIL " + name + "  " + info); } }
        static string Sha(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }
        static readonly JavaScriptSerializer js = new JavaScriptSerializer();
        static long Ms(DateTime local) { return (long)(local.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
        // what Hallow Remote leaves in the staging folder: <sha>.<ext> + <sha>.json (the sidecar last)
        static string Stage(Library lib, byte[] data, string ext, Dictionary<string, object> side)
        {
            Directory.CreateDirectory(lib.Incoming); var sha = Sha(data);
            File.WriteAllBytes(Path.Combine(lib.Incoming, sha + ext), data);
            side["sha256"] = sha; side["size"] = data.Length;
            if (side != null) File.WriteAllText(Path.Combine(lib.Incoming, sha + ".json"), js.Serialize(side));
            return sha;
        }
        static byte[] Jpeg(DateTime? taken, int seed, double? lat = null, double? lon = null)
        {
            var f = Path.Combine(td, "gen-" + Guid.NewGuid().ToString("N") + ".jpg");
            Meta.WriteSample(f, 64 + seed % 7, 48, Color.FromRgb((byte)(seed * 40), 120, 200), Color.FromRgb(20, (byte)(seed * 17), 60), taken, lat, lon);
            var b = File.ReadAllBytes(f); File.Delete(f); return b;
        }

        [STAThread]
        public static int Main()
        {
            td = Path.Combine(Path.GetTempPath(), "hallow-photos-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Environment.SetEnvironmentVariable("HALLOW_PHOTOS_TESTDIR", td); Directory.CreateDirectory(td);
            Thumbs.ShellOff = true;
            try
            {
                Check("test mode: everything inside the temp folder", Paths.Dir.StartsWith(td) && Paths.DefaultLibrary.StartsWith(td) && Accent.FilePath.StartsWith(td));
                SettingsTests(); NameTests(); MetaTests(); OrganiserTests(); ScanTests(); NasTests(); StatusTests(); EditTests(); DialogTests();
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL crashed: " + e); }
            finally { try { Directory.Delete(td, true); } catch { } }
            Console.WriteLine(fail == 0 ? "ALL PASSED (" + pass + ")" : fail + " FAILED, " + pass + " passed");
            return fail == 0 ? 0 : 1;
        }

        static void SettingsTests()
        {
            Directory.CreateDirectory(Paths.Dir);
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"TrayOnClose\":false}");
            var s = PhotosSettings.Load();
            Check("an older / partial settings file loads with safe defaults", !s.TrayOnClose && s.Receive && s.MaxMB == 16384 && s.NasDir == "" && !s.NasMirrorDeletes && s.NasAuto && s.Library == Paths.DefaultLibrary);
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{ broken");
            Check("a broken settings file -> defaults", PhotosSettings.Load().TrayOnClose);
            s = new PhotosSettings(); s.WriteReceive();
            var r = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(Paths.Dir, "receive.json")));
            Check("receive.json for Hallow Remote: on, the staging folder inside the library, the size cap", (bool)r["on"] && (string)r["incoming"] == Path.Combine(s.Library, ".hallow-incoming") && (int)r["maxMB"] == 16384);
            s.MaxMB = 10; Check("the size cap has a floor (50 MB)", s.MaxBytes == 50L * 1048576);
        }

        static void NameTests()
        {
            Check("safe name: folders dropped", Library.SafeName(@"..\..\Windows\evil.jpg") == "evil.jpg" && Library.SafeName("../../etc/x.png") == "x.png");
            Check("safe name: device names", Library.SafeName("CON.jpg") == "_CON.jpg" && Library.SafeName("nul") == "_nul");
            Check("safe name: hidden / empty", Library.SafeName(".hidden.jpg") == "_hidden.jpg" && Library.SafeName("") == "photo" && Library.SafeName("...") == "photo");
            Check("safe name: right-to-left tricks and control characters", !Library.SafeName("abc‮gpj.exe").Contains("‮") && !Library.SafeName("a\u0001b.jpg").Contains("\u0001"));
            Check("month folder: 2024\\07 July", Library.MonthFolder(new DateTime(2024, 7, 3)) == @"2024\07 July");
            Check("albums: a folder that isn't a year", Library.AlbumOf(@"Holiday\a.jpg") == "Holiday" && Library.AlbumOf(@"2024\07 July\a.jpg") == null && Library.AlbumOf("a.jpg") == null);
        }

        static void MetaTests()
        {
            var f = Path.Combine(td, "meta.jpg");
            Meta.WriteSample(f, 120, 80, Colors.Orange, Colors.Purple, new DateTime(2023, 12, 24, 10, 30, 5), 51.50072, -0.12462);
            var m = Meta.Read(f);
            Check("EXIF: the date taken", m.Taken == new DateTime(2023, 12, 24, 10, 30, 5), "" + m.Taken);
            Check("EXIF: GPS (S/W are negative)", m.Lat != null && Math.Abs(m.Lat.Value - 51.50072) < 0.0001 && Math.Abs(m.Lon.Value + 0.12462) < 0.0001, m.Lat + "," + m.Lon);
            Check("pixels", m.W == 120 && m.H == 80);
            Meta.WriteSample(f, 50, 50, Colors.Red, Colors.Blue, null);
            m = Meta.Read(f); Check("no EXIF: no date, no place", m.Taken == null && m.Lat == null);
            File.WriteAllBytes(f, Encoding.ASCII.GetBytes("not a jpeg at all")); m = Meta.Read(f); Check("a broken file doesn't throw", m.Taken == null && m.W == 0);
            Check("EXIF date text", Meta.ExifDate("2024:07:03 19:45:12\0") == new DateTime(2024, 7, 3, 19, 45, 12) && Meta.ExifDate("0000:00:00 00:00:00") == null);
        }

        static void OrganiserTests()
        {
            var root = Path.Combine(td, "Lib1"); var lib = new Library(root);
            // 1. the phone's date wins, into <year>\<MM Month>
            var a = Jpeg(new DateTime(2020, 1, 1), 1);
            var shaA = Stage(lib, a, ".jpg", new Dictionary<string, object> { { "name", "PXL_1.jpg" }, { "takenMs", Ms(new DateTime(2024, 7, 3, 19, 45, 0)) }, { "device", "Test Phone" }, { "album", "Camera" }, { "lat", 1.5 }, { "lon", 2.5 } });
            Check("organise: one done", lib.ProcessIncoming() == 1);
            var pa = Path.Combine(root, @"2024\07 July\PXL_1.jpg");
            Check("organise: into 2024\\07 July by the phone's date, same bytes", File.Exists(pa) && Sha(File.ReadAllBytes(pa)) == shaA);
            Check("organise: staging folder emptied", Directory.GetFiles(lib.Incoming).Length == 0);
            var it = lib.Index.BySha(shaA);
            Check("index: id, path, device, place from the phone, no album for the timeline", it != null && it.Id == shaA.Substring(0, 16) && it.P == @"2024\07 July\PXL_1.jpg" && it.Dev == "Test Phone" && it.Lat == 1.5 && it.Album == null);
            Check("index saved (library.json, read by Hallow Remote)", File.Exists(Paths.IndexFile) && File.ReadAllText(Paths.IndexFile).Contains(shaA));
            // 2. the same content again: a duplicate, not kept twice
            Stage(lib, a, ".jpg", new Dictionary<string, object> { { "name", "copy of it.jpg" }, { "takenMs", Ms(new DateTime(2025, 1, 1)) } });
            lib.ProcessIncoming();
            Check("duplicate by SHA-256: not kept twice, staging cleared", lib.Index.Snapshot().Count == 1 && !Directory.EnumerateFiles(root, "copy of it.jpg", SearchOption.AllDirectories).Any() && Directory.GetFiles(lib.Incoming).Length == 0 && lib.Duplicates == 1);
            // 3. a different file with the same name: never written over
            var b = Jpeg(null, 2); var shaB = Stage(lib, b, ".jpg", new Dictionary<string, object> { { "name", "PXL_1.jpg" }, { "takenMs", Ms(new DateTime(2024, 7, 9, 8, 0, 0)) } });
            lib.ProcessIncoming();
            Check("same name, different file: 'PXL_1 (2).jpg', the first untouched", File.Exists(Path.Combine(root, @"2024\07 July\PXL_1 (2).jpg")) && Sha(File.ReadAllBytes(pa)) == shaA);
            // 4. no date from the phone: the photo's EXIF
            var c = Jpeg(new DateTime(2019, 3, 15, 12, 0, 0), 3, 48.85, 2.35); var shaC = Stage(lib, c, ".jpg", new Dictionary<string, object> { { "name", "exif.jpg" } });
            lib.ProcessIncoming();
            var ic = lib.Index.BySha(shaC);
            Check("no phone date: EXIF DateTimeOriginal -> 2019\\03 March, with its GPS", ic != null && ic.P == @"2019\03 March\exif.jpg" && ic.Lat != null && Math.Abs(ic.Lat.Value - 48.85) < 0.001, ic == null ? "" : ic.P);
            // 5. path traversal in the phone's name
            var d = Jpeg(null, 4); var shaD = Stage(lib, d, ".jpg", new Dictionary<string, object> { { "name", @"..\..\..\evil.jpg" }, { "takenMs", Ms(new DateTime(2022, 2, 2)) } });
            lib.ProcessIncoming();
            Check("traversal: stays in its month folder as evil.jpg", File.Exists(Path.Combine(root, @"2022\02 February\evil.jpg")) && !File.Exists(Path.Combine(td, "evil.jpg")) && !File.Exists(Path.Combine(root, "evil.jpg")));
            // 6. not finished (no sidecar) / a sidecar that doesn't match: left alone
            Directory.CreateDirectory(lib.Incoming);
            var half = Jpeg(null, 5); File.WriteAllBytes(Path.Combine(lib.Incoming, Sha(half) + ".jpg"), half);
            var odd = Jpeg(null, 6); var shaO = Sha(odd); File.WriteAllBytes(Path.Combine(lib.Incoming, shaO + ".jpg"), odd); File.WriteAllText(Path.Combine(lib.Incoming, shaO + ".json"), js.Serialize(new Dictionary<string, object> { { "size", odd.Length + 5 }, { "name", "odd.jpg" } }));
            var before = lib.Index.Snapshot().Count; lib.ProcessIncoming();
            Check("no sidecar yet / wrong size: left in staging, not organised", lib.Index.Snapshot().Count == before && File.Exists(Path.Combine(lib.Incoming, Sha(half) + ".jpg")) && File.Exists(Path.Combine(lib.Incoming, shaO + ".jpg")));
            File.Delete(Path.Combine(lib.Incoming, Sha(half) + ".jpg")); File.Delete(Path.Combine(lib.Incoming, shaO + ".jpg")); File.Delete(Path.Combine(lib.Incoming, shaO + ".json"));
            // 7. a Live photo: photo + video with the same pair key land side by side with the same name
            var lp = Jpeg(null, 7); Stage(lib, lp, ".heic", new Dictionary<string, object> { { "name", "IMG_7.HEIC" }, { "takenMs", Ms(new DateTime(2021, 5, 31, 23, 59, 0)) }, { "pair", "IMG_7" }, { "device", "P" } });
            lib.ProcessIncoming();
            var lv = Encoding.ASCII.GetBytes("made-up video bytes for a live photo"); Stage(lib, lv, ".mov", new Dictionary<string, object> { { "name", "IMG_7 video.MOV" }, { "takenMs", Ms(new DateTime(2021, 6, 1, 0, 0, 1)) }, { "pair", "IMG_7" }, { "device", "P" } });
            lib.ProcessIncoming();
            Check("Live photo: the video next to its photo, same name (IMG_7.MOV in 2021\\05 May)", File.Exists(Path.Combine(root, @"2021\05 May\IMG_7.HEIC")) && File.Exists(Path.Combine(root, @"2021\05 May\IMG_7.MOV")));
            Check("video type in the index", lib.Index.Snapshot().Any(x => x.P.EndsWith("IMG_7.MOV") && x.Type == "video"));
            // 8. a new Library on the same folder reads the saved index back
            var again = new Library(root);
            Check("index reloads (same items)", again.Index.Snapshot().Count == lib.Index.Snapshot().Count && again.Index.BySha(shaC).Lat != null);
            // 9. thumbnails (WPF here; the shell in the app)
            var ti = lib.Index.BySha(shaA); Check("thumbnail made for a photo", Thumbs.Make(lib.Index.Full(ti), ti.Id, false) && File.Exists(Thumbs.PathOf(ti.Id)));
            Check("no thumbnail for a made-up video without the shell (placeholder)", !Thumbs.Make(Path.Combine(root, @"2021\05 May\IMG_7.MOV"), "ffffffffffffffff", true));
            var st = lib.GetStats();
            Check("stats: photos, videos, a phone with its count", st.Videos == 1 && st.Photos == lib.Index.Snapshot().Count - 1 && st.Phones.Any(p => p.Name == "Test Phone" && p.Count == 1));
        }

        static void ScanTests()
        {
            var root = Path.Combine(td, "Lib2"); var lib = new Library(root);
            Meta.WriteSample(Path.Combine(root, "Holiday", "beach.jpg"), 60, 40, Colors.Gold, Colors.Teal, new DateTime(2018, 8, 8, 8, 8, 8));
            Meta.WriteSample(Path.Combine(root, @"2018\08 August\b.jpg"), 60, 40, Colors.Gold, Colors.Pink, new DateTime(2018, 8, 9));
            File.WriteAllText(Path.Combine(root, "notes.txt"), "not media");
            Directory.CreateDirectory(Path.Combine(root, ".hallow-incoming")); File.WriteAllBytes(Path.Combine(root, ".hallow-incoming", "x.jpg"), new byte[] { 1, 2 });
            Check("scan: two found", lib.Scan() == 2 && lib.Index.Snapshot().Count == 2);
            var h = lib.Index.Snapshot().FirstOrDefault(i => i.Name == "beach.jpg");
            Check("scan: album from the folder, date from EXIF", h != null && h.Album == "Holiday" && h.Taken == new DateTime(2018, 8, 8, 8, 8, 8));
            Check("scan: staging folder and non-media skipped", !lib.Index.Snapshot().Any(i => i.P.StartsWith(".") || i.P.EndsWith(".txt")));
            Check("scan again: nothing changed", lib.Scan() == 0);
            File.Copy(Path.Combine(root, "Holiday", "beach.jpg"), Path.Combine(root, "Holiday", "beach copy.jpg"));
            lib.Scan(); Check("a copy of the same photo isn't indexed twice", lib.Index.Snapshot().Count == 2);
            File.Delete(Path.Combine(root, @"2018\08 August\b.jpg"));
            lib.Scan(); Check("a removed file leaves the index", lib.Index.Snapshot().Count == 1);
        }

        static void NasTests()
        {
            var root = Path.Combine(td, "Lib3"); var lib = new Library(root);
            for (int i = 0; i < 5; i++) Meta.WriteSample(Path.Combine(root, @"2025\01 January\p" + i + ".jpg"), 40 + i, 30, Colors.Red, Colors.Blue, new DateTime(2025, 1, 1 + i));
            lib.Scan();
            var share = Path.Combine(td, "fakenas"); var nas = Path.Combine(share, "photos");
            Check("NAS off: nothing done", Nas.Run(lib, "", false).State == "off");
            Check("NAS offline (the share isn't there): offline, all pending, nothing written", Nas.Run(lib, nas, false).State == "offline" && Nas.PendingCount(lib, nas) == 5 && !Directory.Exists(share));
            Directory.CreateDirectory(share);
            // a different file with the same name is already on the NAS: never replaced
            Directory.CreateDirectory(Path.Combine(nas, @"2025\01 January")); File.WriteAllText(Path.Combine(nas, @"2025\01 January\p0.jpg"), "someone else's file");
            var r = Nas.Run(lib, nas, false);
            Check("NAS back: copies the rest, verified", r.State == "ok" && r.Copied == 4 && r.Clashes == 1, r.State + " " + r.Copied + " " + r.Clashes + " " + r.Message);
            Check("NAS: the clashing file left alone", File.ReadAllText(Path.Combine(nas, @"2025\01 January\p0.jpg")) == "someone else's file");
            Check("NAS: same bytes as the library", Sha(File.ReadAllBytes(Path.Combine(nas, @"2025\01 January\p3.jpg"))) == lib.Index.ByPath(@"2025\01 January\p3.jpg").Sha);
            Check("NAS: no temp files left", !Directory.EnumerateFiles(nas, ".hallow-copy-*", SearchOption.AllDirectories).Any());
            r = Nas.Run(lib, nas, false); Check("NAS again: nothing to copy", r.Copied == 0);
            // removed from the library: kept on the NAS (mirror off by default)
            File.WriteAllText(Path.Combine(nas, "mine.txt"), "the user's own file on the NAS");
            File.Delete(Path.Combine(root, @"2025\01 January\p1.jpg")); lib.Scan();
            Nas.Run(lib, nas, new PhotosSettings().NasMirrorDeletes);
            Check("mirror removals OFF by default: the NAS keeps the copy", File.Exists(Path.Combine(nas, @"2025\01 January\p1.jpg")));
            r = Nas.Run(lib, nas, true);
            Check("mirror removals ON: the NAS copy is MOVED into 'Hallow Photos removed', never deleted", r.Moved == 1 && !File.Exists(Path.Combine(nas, @"2025\01 January\p1.jpg")) && Directory.EnumerateFiles(Path.Combine(nas, Nas.RemovedFolder), "p1.jpg", SearchOption.AllDirectories).Any());
            Check("mirror: files Hallow Photos didn't copy are never touched", File.Exists(Path.Combine(nas, "mine.txt")) && File.ReadAllText(Path.Combine(nas, @"2025\01 January\p0.jpg")) == "someone else's file");
            // the NAS goes away mid-way: offline, and a later run carries on
            Meta.WriteSample(Path.Combine(root, @"2025\02 February\new.jpg"), 40, 30, Colors.Green, Colors.Blue, new DateTime(2025, 2, 2)); lib.Scan();
            Directory.Move(share, share + "-away");
            r = Nas.Run(lib, nas, false); Check("NAS gone again: offline, 2 pending (the new one, and the clash that is never written over)", r.State == "offline" && r.Pending == 2, "" + r.Pending);
            Directory.Move(share + "-away", share);
            r = Nas.Run(lib, nas, false); Check("retry when it's back: copied", r.State == "ok" && r.Copied == 1 && File.Exists(Path.Combine(nas, @"2025\02 February\new.jpg")));
        }

        // 1.1.1: Hallow Photos' own dialog in place of the Windows message boxes. The dialog really waits (its nested frame) and is
        // answered by the test hook; the one real flow here (Mirror removals) uses a made-up library and settings in the temp folder.
        class NoSource : PresentationSource   // a key event needs an input source; the card only reads the key
        {
            Visual root;
            public override Visual RootVisual { get { return root; } set { root = value; } }
            public override bool IsDisposed { get { return false; } }
            protected override CompositionTarget GetCompositionTargetCore() { return null; }
        }
        static void DialogTests()
        {
            var here = Path.GetDirectoryName(Path.GetFullPath(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName));
            var src = Path.Combine(Path.GetDirectoryName(here), "src");
            var hits = new List<string>();
            if (Directory.Exists(src))
                foreach (var f in Directory.GetFiles(src, "*.cs"))
                {
                    var lines = File.ReadAllLines(f);
                    for (int i = 0; i < lines.Length; i++) if (Regex.IsMatch(lines[i], @"MessageBox\s*\.\s*Show") && !lines[i].Contains("last-resort")) hits.Add(Path.GetFileName(f) + ":" + (i + 1));
                }
            Check("no Windows message box call in src", Directory.Exists(src) && hits.Count == 0, Directory.Exists(src) ? string.Join(", ", hits) : "no src folder next to tests");
            Func<string, bool> usesBox = file =>
            {
                if (!File.Exists(file)) return true;
                var bytes = File.ReadAllBytes(file); var needle = Encoding.ASCII.GetBytes("MessageBox\0");
                for (int i = 0; i + needle.Length <= bytes.Length; i++) { int j = 0; while (j < needle.Length && bytes[i + j] == needle[j]) j++; if (j == needle.Length) return true; }
                return false;
            };
            Check("HallowPhotos.exe and the tests don't reference MessageBox at all", !usesBox(Path.Combine(Path.GetDirectoryName(here), "HallowPhotos.exe")) && !usesBox(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName));

            if (Application.Current == null) new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var s = new PhotosSettings { LibraryDir = Path.Combine(td, "LibDialogs"), NasDir = Path.Combine(td, "fakenas2", "photos") };
            Program.LoadTheme(Application.Current, s, false);
            var keepSnap = Snap.On; Snap.On = true;   // the window is built like --snap does (no tray, no timers) ...
            var e = new Engine(s); var w = new MainWindow(e, true);
            Snap.On = false;                           // ... and then asks like the real app
            var keepOff = HallowDialog.Offscreen; HallowDialog.Offscreen = true;
            int seen = 0, forced = 0; HallowDialog last = null;
            Func<Func<HallowDialog, int>, Action, HallowDialog> run = (answer, show) =>
            {
                last = null;
                HallowDialog.Shown = d => { seen++; last = d; int a = answer(d); if (a >= 0) d.Press(a); if (d.Waiting) { forced++; d.Cancel(); } };
                try { show(); } finally { HallowDialog.Shown = null; }
                return last;
            };
            Func<HallowDialog, Key, int> key = (d, k) => { var ev = new KeyEventArgs(Keyboard.PrimaryDevice, new NoSource(), 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent }; d.Card.RaiseEvent(ev); return -1; };
            try
            {
                bool r = true;
                run(d => d.Safe, () => r = HallowDialog.Confirm(w, "Delete it?", "Made-up question.", "Delete for good", "Cancel", true));
                Check("Confirm: the safe choice -> false", !r && last != null && !last.InWindow);
                run(d => 0, () => r = HallowDialog.Confirm(w, "Delete it?", "Made-up question.", "Delete for good", "Cancel", true));
                Check("Confirm: the action -> true", r);
                run(d => key(d, Key.Escape), () => r = HallowDialog.Confirm(w, "Delete it?", "", "Delete for good", "Cancel", true));
                Check("Esc -> the safe choice", !r && forced == 0);
                run(d => key(d, Key.Enter), () => r = HallowDialog.Confirm(w, "Delete it?", "", "Delete for good", "Cancel", true));
                Check("Enter with nothing focused -> the safe choice, never the action", !r && forced == 0);
                var red = last.Buttons[0].Background as SolidColorBrush;
                Check("the destructive action is red, the safe one a quiet Ghost button", red != null && red.Color == HallowDialog.Red && last.Buttons[1].Style == (Style)w.FindResource("Ghost"));
                var layer = last.Card.Parent as Grid;
                Check("the dimmed layer goes away and the window gets its own content back, switched on", layer != null && layer.Parent == null && w.Content is DockPanel && ((UIElement)w.Content).IsEnabled);
                bool still = false, moved = false;
                run(d => { var before = w.Content; w.Refresh(); w.Content = new DockPanel(); var lay = d.Card.Parent as Grid; still = d.Waiting; moved = lay != null && lay.Parent != null && ((Grid)lay.Parent) == w.Content; return d.Safe; },
                    () => r = HallowDialog.Confirm(w, "Delete it?", "", "Delete for good", "Cancel", true));
                Check("the window rebuilt while asking: still asking, the layer moves onto the new content", still && moved && !r);
                w.Content = null; w = new MainWindow(e, true);   // a fresh window for the real flow

                // Mirror removals asks first: Keep it off changes nothing; Turn on turns it on
                w.ShowPage("nas");
                Func<CheckBox> mirror = () => { var todo = new Stack<DependencyObject>(); todo.Push(w); while (todo.Count > 0) { var o = todo.Pop(); var cb = o as CheckBox; if (cb != null && cb.Content is TextBlock && ((TextBlock)cb.Content).Text.StartsWith("Mirror removals")) return cb; foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) todo.Push(c); } return null; };
                var m = mirror();
                Check("the Mirror removals switch is there (off)", m != null && m.IsChecked != true && !s.NasMirrorDeletes);
                if (m != null)
                {
                    var asked = run(d => d.Safe, () => { m.IsChecked = true; m.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); });
                    Check("turning it on asks first: [Turn on (red)] [Keep it off]", asked != null && asked.Title == "Turn on Mirror removals?" && asked.Danger && asked.Labels.SequenceEqual(new[] { "Turn on", "Keep it off" }));
                    Check("Keep it off: still off, switch back off", !s.NasMirrorDeletes && m.IsChecked != true);
                    m = mirror(); run(d => 0, () => { m.IsChecked = true; m.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); });
                    Check("Turn on: on", s.NasMirrorDeletes);
                    s.NasMirrorDeletes = false; s.Save();
                }
                Check("every dialog above was really shown", seen == 7, seen.ToString());
            }
            finally { HallowDialog.Shown = null; HallowDialog.Offscreen = keepOff; Snap.On = keepSnap; w.Content = null; }
        }

        static void StatusTests()
        {
            // (one library at a time: library.json now holds Lib3, the last one the tests used)
            var s = new PhotosSettings { LibraryDir = Path.Combine(td, "Lib3"), NasDir = Path.Combine(td, "fakenas", "photos") };
            var e = new Engine(s);
            var json = e.StatusJson(); var m = js.Deserialize<Dictionary<string, object>>(json);
            Check("status.json: app, version, counts", (string)m["app"] == "Photos" && (string)m["version"] == Program.Version && Convert.ToInt32(m["photos"]) == 5 && Convert.ToInt32(m["videos"]) == 0 && (bool)m["receiving"]);
            Check("status.json: never file names, folders, places or the NAS path", !json.Contains(td.Replace("\\", "\\\\")) && !json.Contains("p3.jpg") && !json.Contains("January") && !json.Contains("fakenas") && !json.Contains("Lib3"), json);
            File.WriteAllText(Path.Combine(Paths.Dir, "progress.json"), js.Serialize(new Dictionary<string, object> { { "device", "Test Phone" }, { "done", 11 }, { "total", 340 }, { "at", Family.Time(DateTime.Now) } }));
            e.Now = Engine.ReadProgress();
            Check("progress.json from Remote -> tray 'Backing up 12 of 340'", e.TrayText() == "Backing up 12 of 340", e.TrayText());
            File.WriteAllText(Path.Combine(Paths.Dir, "progress.json"), js.Serialize(new Dictionary<string, object> { { "device", "x" }, { "done", 1 }, { "total", 2 }, { "at", Family.Time(DateTime.Now.AddMinutes(-5)) } }));
            Check("an old progress.json is ignored", Engine.ReadProgress() == null);
            Check("search by date words", MainWindow.Matches(new Item { Taken = new DateTime(2024, 7, 3), P = "a.jpg" }, "july 2024") && MainWindow.Matches(new Item { Taken = new DateTime(2023, 12, 24), P = "a.jpg" }, "2023-12-24") && !MainWindow.Matches(new Item { Taken = new DateTime(2024, 7, 3), P = "a.jpg" }, "august"));
        }

        // 1.1: rotate (kept in the index, the file never changes) and delete (held for Undo, then the Recycle Bin - here the STAND-IN in the
        // temp folder, never Windows' own)
        static void EditTests()
        {
            Check("test mode: the Recycle Bin is the stand-in", Removals.Bin is TestRecycleBin && !(Removals.Bin is WindowsRecycleBin));
            var bin = new TestRecycleBin(); Removals.Bin = bin;
            Check("stand-in bin lives in the test folder", bin.Dir.StartsWith(td));
            Check("only a local fixed drive is offered Delete (a share or no path: never)", !WindowsRecycleBin.LocalFixed(@"\\nas\photos\a.jpg") && !WindowsRecycleBin.LocalFixed("") && !WindowsRecycleBin.LocalFixed("relative\\a.jpg"));
            Check("the real Recycle Bin refuses in test mode", !new WindowsRecycleBin().Recycle(Path.Combine(td, "nothing.jpg")));
            var root = Path.Combine(td, "Lib4"); var lib = new Library(root);
            var pa = Path.Combine(root, @"2024\07 July\a.jpg"); var pb = Path.Combine(root, @"2024\07 July\b.jpg");
            Meta.WriteSample(pa, 64, 40, Colors.Orange, Colors.Purple, new DateTime(2024, 7, 3, 10, 0, 0));
            Meta.WriteSample(pb, 50, 30, Colors.Red, Colors.Blue, new DateTime(2024, 7, 4, 10, 0, 0));
            lib.Scan();
            var a = lib.Index.ByPath(@"2024\07 July\a.jpg"); var shaBefore = Sha(File.ReadAllBytes(pa)); var timeBefore = File.GetLastWriteTimeUtc(pa);
            Thumbs.Make(pa, a.Id, false);
            // ---- rotate
            Check("rotate right: 90", Removals.Rotate(lib, a, 90) && a.Rot == 90);
            Check("rotate: the file itself is untouched (same SHA-256 and time - lossless, the phone's copy still matches)", Sha(File.ReadAllBytes(pa)) == shaBefore && File.GetLastWriteTimeUtc(pa) == timeBefore && a.Sha == shaBefore);
            var th = new System.Windows.Media.Imaging.BitmapImage(); th.BeginInit(); th.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; th.UriSource = new Uri(Thumbs.PathOf(a.Id)); th.EndInit();
            Check("rotate: the thumbnail is made again, turned (portrait now)", th.PixelHeight > th.PixelWidth, th.PixelWidth + "x" + th.PixelHeight);
            Check("rotate: saved in library.json as rot", File.ReadAllText(Paths.IndexFile).Contains("\"rot\":90"));
            Check("rotate: reloads", new Library(root).Index.ById(a.Id).Rot == 90);
            Removals.Rotate(lib, a, -90); Removals.Rotate(lib, a, -90);
            Check("rotate left twice from 90: 270", a.Rot == 270);
            Removals.Rotate(lib, a, 90); Check("back to 0: no rot in library.json", a.Rot == 0 && !File.ReadAllText(Paths.IndexFile).Contains("\"rot\""));
            Removals.Rotate(lib, a, 180);
            File.SetLastWriteTimeUtc(pa, timeBefore.AddMinutes(5)); lib.Scan();
            Check("scan: only the time changed - the turn stays", lib.Index.ByPath(@"2024\07 July\a.jpg").Rot == 180);
            a = lib.Index.ByPath(@"2024\07 July\a.jpg");
            Check("a video isn't turned", !Removals.Rotate(lib, new Item { Type = "video", Id = "0000000000000000", P = "x.mp4" }, 90));
            Check("odd values from an index: 0", Removals.NormRot(45) == 0 && Removals.NormRot(-90) == 270 && Removals.NormRot(450) == 90);
            // ---- delete, then Undo
            var r = Removals.Remove(lib, a);
            Check("delete: out of the library and the index at once", r != null && !File.Exists(pa) && lib.Index.ById(a.Id) == null && !File.ReadAllText(Paths.IndexFile).Contains(a.Id));
            Check("delete: held in the hidden holding folder (not the Recycle Bin yet)", File.Exists(r.Held[0]) && r.Held[0].StartsWith(Path.Combine(root, Removals.HoldName)) && (new DirectoryInfo(Path.Combine(root, Removals.HoldName)).Attributes & FileAttributes.Hidden) != 0 && bin.Recycled.Count == 0);
            Check("delete: a scan doesn't bring it back (the holding folder is skipped)", lib.Scan() >= 0 && lib.Index.ById(a.Id) == null);
            Check("undo: back where it was, same bytes, in the index with its turn", Removals.Undo(lib, r) && File.Exists(pa) && Sha(File.ReadAllBytes(pa)) == shaBefore && lib.Index.ById(a.Id) != null && lib.Index.ById(a.Id).Rot == 180);
            Check("undo: the holding folder is gone", !Directory.Exists(Path.Combine(root, Removals.HoldName)));
            Check("undo twice / commit after undo: nothing happens", !Removals.Undo(lib, r) && Removals.Commit(lib, r) == 0 && File.Exists(pa));
            // ---- delete, then the Recycle Bin (the stand-in)
            r = Removals.Remove(lib, a);
            Check("commit: to the Recycle Bin from where it was (so Restore puts it back in its month)", Removals.Commit(lib, r) == 1 && bin.Recycled.Count == 1 && bin.Recycled[0] == pa && !File.Exists(pa) && File.Exists(Path.Combine(bin.Dir, "a.jpg")));
            Check("commit: its thumbnail (our own cache) goes too; holding folder gone", !File.Exists(Thumbs.PathOf(a.Id)) && !Directory.Exists(Path.Combine(root, Removals.HoldName)));
            Check("commit: the other photo untouched", File.Exists(pb) && lib.Index.ByPath(@"2024\07 July\b.jpg") != null);
            // ---- undo when something new took the old name: "name (2)"
            var b = lib.Index.ByPath(@"2024\07 July\b.jpg"); var shaB = b.Sha;
            r = Removals.Remove(lib, b);
            Meta.WriteSample(pb, 30, 30, Colors.Green, Colors.Green, new DateTime(2024, 7, 5)); lib.Scan();
            Removals.Undo(lib, r);
            Check("undo: never writes over a new file - 'b (2).jpg'", File.Exists(Path.Combine(root, @"2024\07 July\b (2).jpg")) && Sha(File.ReadAllBytes(Path.Combine(root, @"2024\07 July\b (2).jpg"))) == shaB && lib.Index.BySha(shaB).P == @"2024\07 July\b (2).jpg");
            // ---- the Recycle Bin refuses: the file stays in the library (never deleted for good)
            bin.Refuse = true; var b2 = lib.Index.BySha(shaB); var pb2 = lib.Index.Full(b2);
            r = Removals.Remove(lib, b2);
            Check("refused by the Recycle Bin: back in the library, in the index again", Removals.Commit(lib, r) == 0 && File.Exists(pb2) && lib.Index.BySha(shaB) != null);
            bin.Refuse = false;
            // ---- no Recycle Bin on the drive: Delete isn't offered
            bin.NoBin = true; Check("no Recycle Bin on the drive: nothing removed", !Removals.CanDelete(lib) && Removals.Remove(lib, lib.Index.BySha(shaB)) == null && File.Exists(pb2)); bin.NoBin = false;
            // ---- a Live photo: both halves go (and come back) together
            var ph = Path.Combine(root, @"2021\05 May\IMG_7.HEIC"); var mv = Path.Combine(root, @"2021\05 May\IMG_7.MOV");
            Meta.WriteSample(ph, 40, 30, Colors.Teal, Colors.Gold, new DateTime(2021, 5, 31)); Directory.CreateDirectory(Path.GetDirectoryName(mv)); File.WriteAllBytes(mv, Encoding.ASCII.GetBytes("made-up live video"));
            lib.Scan();
            var lp = lib.Index.ByPath(@"2021\05 May\IMG_7.HEIC"); var lvid = lib.Index.ByPath(@"2021\05 May\IMG_7.MOV"); lp.Pair = lvid.Pair = "IMG_7"; lp.Dev = lvid.Dev = "P";
            Check("Live photo: the pair is found", Removals.WithPair(lib, lp).Count == 2);
            r = Removals.Remove(lib, lp);
            Check("Live photo: photo and video leave together", !File.Exists(ph) && !File.Exists(mv) && lib.Index.ById(lvid.Id) == null);
            Removals.Undo(lib, r);
            Check("Live photo: and come back together", File.Exists(ph) && File.Exists(mv) && lib.Index.ById(lp.Id) != null && lib.Index.ById(lvid.Id) != null);
            // ---- closed before the Recycle Bin: sent at the next start (Engine runs Flush)
            int before = bin.Recycled.Count;
            r = Removals.Remove(lib, lvid);
            var lib2 = new Library(root);   // "the next start"
            Check("held when the app closed: not in the index after a restart", lib2.Index.ById(lvid.Id) == null && lib2.Index.ById(lp.Id) == null);
            Check("next start: held files go to the Recycle Bin from where they were", Removals.Flush(lib2) == 2 && bin.Recycled.Count == before + 2 && bin.Recycled.Contains(mv) && !Directory.Exists(Path.Combine(root, Removals.HoldName)));
            Directory.CreateDirectory(Path.Combine(root, Removals.HoldName, "not-ours")); File.WriteAllText(Path.Combine(root, Removals.HoldName, "not-ours", "x.jpg"), "x");
            Check("flush: a folder without our removed.json is left alone", Removals.Flush(lib2) == 0 && File.Exists(Path.Combine(root, Removals.HoldName, "not-ours", "x.jpg")));
            // ---- older index files (1.0, no rot) load with no turn
            var old = Path.Combine(td, "Lib5");
            File.WriteAllText(Paths.IndexFile, "{\"version\":1,\"root\":" + js.Serialize(old) + ",\"updated\":\"2026-11-01T10:00:00\",\"items\":[{\"id\":\"0123456789abcdef\",\"p\":\"2024\\\\07 July\\\\x.jpg\",\"sha\":\"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\",\"size\":10,\"mtime\":1,\"t\":\"2024-07-03T10:00:00\",\"type\":\"image\",\"added\":\"2024-07-03T10:00:00\"}]}");
            var oi = new Library(old).Index.Snapshot();
            Check("a 1.0 library.json (no rot) loads with no turn", oi.Count == 1 && oi[0].Rot == 0);
        }
    }
}
