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
    public static partial class Run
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
                SettingsTests(); NameTests(); MetaTests(); OrganiserTests(); ScanTests(); NasTests(); StatusTests(); EditTests(); Photos12Tests(); DialogTests(); Photos13Tests(); Photos14Tests(); Photos15Tests();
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

        // 1.1: rotate (kept in the index, the file never changes); 1.2: delete goes to Trash (30 days), then the Recycle Bin - here the STAND-IN in the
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
            // ---- 1.2: delete -> Trash (30 days), then Restore
            var now = new DateTime(2026, 11, 28, 12, 0, 0);
            var r = lib.Trash.Put(new[] { a }, now);
            Check("trash: out of the library and the index at once", r.Count == 1 && !File.Exists(pa) && lib.Index.ById(a.Id) == null && !File.ReadAllText(Paths.IndexFile).Contains(a.Id));
            Check("trash: held in the hidden trash folder with its list (not the Recycle Bin)", File.Exists(lib.Trash.HeldPath(r[0])) && lib.Trash.HeldPath(r[0]).StartsWith(Path.Combine(root, Trash.FolderName)) && (new DirectoryInfo(lib.Trash.Dir).Attributes & FileAttributes.Hidden) != 0 && File.Exists(Path.Combine(lib.Trash.Dir, "trash.json")) && bin.Recycled.Count == 0);
            Check("trash: a scan doesn't bring it back (the trash folder is skipped)", lib.Scan() >= 0 && lib.Index.ById(a.Id) == null);
            Check("trash: 30 days left, survives a restart", r[0].DaysLeft(now) == 30 && r[0].DaysLeft(now.AddDays(29.5)) == 1 && new Library(root).Trash.Count == 1);
            Check("trash: the NAS mirror keeps its copy while it's in Trash", lib.Trash.Paths().Contains(@"2024\07 July\a.jpg"));
            Check("restore: back where it was, same bytes, in the index with its turn", lib.Trash.Restore(r) == 1 && File.Exists(pa) && Sha(File.ReadAllBytes(pa)) == shaBefore && lib.Index.ById(a.Id) != null && lib.Index.ById(a.Id).Rot == 180);
            Check("restore: the trash folder is gone (nothing in it)", !Directory.Exists(lib.Trash.Dir) && lib.Trash.Count == 0);
            Check("restore twice / empty after restore: nothing happens", lib.Trash.Restore(r) == 0 && lib.Trash.Empty(r) == 0 && File.Exists(pa));
            // ---- empty Trash -> the Recycle Bin (the stand-in), from where it was
            a = lib.Index.ById(a.Id); r = lib.Trash.Put(new[] { a }, now);
            Check("empty: to the Recycle Bin from where it was (so Windows' Restore puts it back in its month)", lib.Trash.EmptyAll() == 1 && bin.Recycled.Count == 1 && bin.Recycled[0] == pa && !File.Exists(pa) && File.Exists(Path.Combine(bin.Dir, "a.jpg")));
            Check("empty: its thumbnail (our own cache) goes too; trash folder gone", !File.Exists(Thumbs.PathOf(a.Id)) && !Directory.Exists(lib.Trash.Dir));
            Check("empty: the other photo untouched", File.Exists(pb) && lib.Index.ByPath(@"2024\07 July\b.jpg") != null);
            // ---- restore when something new took the old name: "name (2)"
            var b = lib.Index.ByPath(@"2024\07 July\b.jpg"); var shaB = b.Sha;
            r = lib.Trash.Put(new[] { b }, now);
            Meta.WriteSample(pb, 30, 30, Colors.Green, Colors.Green, new DateTime(2024, 7, 5)); lib.Scan();
            lib.Trash.Restore(r);
            Check("restore: never writes over a new file - 'b (2).jpg'", File.Exists(Path.Combine(root, @"2024\07 July\b (2).jpg")) && Sha(File.ReadAllBytes(Path.Combine(root, @"2024\07 July\b (2).jpg"))) == shaB && lib.Index.BySha(shaB).P == @"2024\07 July\b (2).jpg");
            // ---- the Recycle Bin refuses: it stays in Trash (never deleted for good)
            bin.Refuse = true; var b2 = lib.Index.BySha(shaB); var pb2 = lib.Index.Full(b2);
            r = lib.Trash.Put(new[] { b2 }, now);
            Check("refused by the Recycle Bin: still in Trash, the file still there", lib.Trash.EmptyAll() == 0 && lib.Trash.Count == 1 && File.Exists(lib.Trash.HeldPath(r[0])) && !File.Exists(pb2));
            bin.Refuse = false; lib.Trash.Restore(r);
            Check("...and can still be restored", File.Exists(pb2) && lib.Index.BySha(shaB) != null);
            // ---- after 30 days: to the Recycle Bin by itself
            r = lib.Trash.Put(new[] { lib.Index.BySha(shaB) }, now.AddDays(-31));
            Check("expire: not before 30 days", lib.Trash.Expire(now.AddDays(-2)) == 0 && lib.Trash.Count == 1);
            Check("expire: after 30 days it goes to the Recycle Bin", lib.Trash.Expire(now) == 1 && lib.Trash.Count == 0 && bin.Recycled.Contains(pb2));
            // ---- no Recycle Bin on the drive: Delete isn't offered
            bin.NoBin = true; Check("no Recycle Bin on the drive: nothing goes to Trash", !Removals.CanDelete(lib) && lib.Trash.Put(lib.Index.Snapshot(), now).Count == 0 && File.Exists(pb)); bin.NoBin = false;
            // ---- a Live photo: both halves go (and come back) together
            var ph = Path.Combine(root, @"2021\05 May\IMG_7.HEIC"); var mv = Path.Combine(root, @"2021\05 May\IMG_7.MOV");
            Meta.WriteSample(ph, 40, 30, Colors.Teal, Colors.Gold, new DateTime(2021, 5, 31)); Directory.CreateDirectory(Path.GetDirectoryName(mv)); File.WriteAllBytes(mv, Encoding.ASCII.GetBytes("made-up live video"));
            lib.Scan();
            var lp = lib.Index.ByPath(@"2021\05 May\IMG_7.HEIC"); var lvid = lib.Index.ByPath(@"2021\05 May\IMG_7.MOV"); lp.Pair = lvid.Pair = "IMG_7"; lp.Dev = lvid.Dev = "P";
            Check("Live photo: the pair is found", Removals.WithPair(lib, lp).Count == 2);
            r = lib.Trash.Put(new[] { lp }, now);
            Check("Live photo: photo and video go to Trash together", r.Count == 2 && !File.Exists(ph) && !File.Exists(mv) && lib.Index.ById(lvid.Id) == null);
            lib.Trash.Restore(r);
            Check("Live photo: and come back together", File.Exists(ph) && File.Exists(mv) && lib.Index.ById(lp.Id) != null && lib.Index.ById(lvid.Id) != null);
            // ---- a phone sends a photo again while it's in Trash: not added twice
            var lpSha = lp.Sha; var lpBytes = File.ReadAllBytes(ph);
            r = lib.Trash.Put(new[] { lp }, now);
            Stage(lib, lpBytes, ".heic", new Dictionary<string, object> { { "name", "IMG_7.HEIC" }, { "taken", Ms(new DateTime(2021, 5, 31)) }, { "device", "P" } });
            lib.ProcessIncoming();
            Check("organise: a copy of something in Trash isn't put back in the library (Restore brings it back)", lib.Index.BySha(lpSha) == null && !File.Exists(ph) && Directory.GetFiles(lib.Incoming).Length == 0);
            lib.Trash.Restore(r);
            // ---- 1.1 holds from before the update: sent on at the next start (Engine runs Flush)
            var hold = Path.Combine(root, Removals.HoldName, "abc123"); Directory.CreateDirectory(hold);
            File.WriteAllBytes(Path.Combine(hold, "old.jpg"), Jpeg(new DateTime(2020, 1, 2), 3));
            File.WriteAllText(Path.Combine(hold, "removed.json"), js.Serialize(new List<object> { new Dictionary<string, object> { { "p", @"2020\01 January\old.jpg" }, { "held", "old.jpg" } }, new Dictionary<string, object> { { "p", @"..\..\outside.jpg" }, { "held", "x.jpg" } } }));
            int before = bin.Recycled.Count;
            Check("1.1 hold at start: to the Recycle Bin from where it was; '..' paths ignored", Removals.Flush(lib) == 1 && bin.Recycled.Count == before + 1 && bin.Recycled.Last() == Path.Combine(root, @"2020\01 January\old.jpg") && !Directory.Exists(Path.Combine(root, Removals.HoldName)));
            Directory.CreateDirectory(Path.Combine(root, Removals.HoldName, "not-ours")); File.WriteAllText(Path.Combine(root, Removals.HoldName, "not-ours", "x.jpg"), "x");
            Check("flush: a folder without our removed.json is left alone", Removals.Flush(lib) == 0 && File.Exists(Path.Combine(root, Removals.HoldName, "not-ours", "x.jpg")));
            // ---- a trash.json someone edited: rooted or '..' paths are dropped
            var tj = Path.Combine(td, "Lib4b"); Directory.CreateDirectory(Path.Combine(tj, Trash.FolderName));
            File.WriteAllText(Path.Combine(tj, Trash.FolderName, "h.jpg"), "x");
            File.WriteAllText(Path.Combine(tj, Trash.FolderName, "trash.json"), "{\"version\":1,\"items\":[{\"id\":\"1\",\"p\":\"C:\\\\Windows\\\\x.jpg\",\"sha\":\"s\",\"size\":1,\"t\":\"2024-01-01T00:00:00\",\"held\":\"h.jpg\",\"deleted\":\"2026-11-01T00:00:00\"},{\"id\":\"2\",\"p\":\"..\\\\x.jpg\",\"sha\":\"s\",\"size\":1,\"t\":\"2024-01-01T00:00:00\",\"held\":\"h.jpg\",\"deleted\":\"2026-11-01T00:00:00\"},{\"id\":\"3\",\"p\":\"a\\\\x.jpg\",\"sha\":\"s\",\"size\":1,\"t\":\"2024-01-01T00:00:00\",\"held\":\"..\\\\h.jpg\",\"deleted\":\"2026-11-01T00:00:00\"}]}");
            Check("trash.json: paths outside the library are refused", new Library(tj).Trash.Count == 0);
            // ---- older index files (1.0, no rot) load with no turn
            var old = Path.Combine(td, "Lib5");
            File.WriteAllText(Paths.IndexFile, "{\"version\":1,\"root\":" + js.Serialize(old) + ",\"updated\":\"2026-11-01T10:00:00\",\"items\":[{\"id\":\"0123456789abcdef\",\"p\":\"2024\\\\07 July\\\\x.jpg\",\"sha\":\"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\",\"size\":10,\"mtime\":1,\"t\":\"2024-07-03T10:00:00\",\"type\":\"image\",\"added\":\"2024-07-03T10:00:00\"}]}");
            var oi = new Library(old).Index.Snapshot();
            Check("a 1.0 library.json (no rot) loads with no turn", oi.Count == 1 && oi[0].Rot == 0);
        }

        // 1.2: favourites, albums, On this day, the timeline layout (50,000 made-up items), look-alikes, crop, the map
        static Item Fake(int i, DateTime t) { var sha = i.ToString("x8") + new string('c', 56); return new Item { Id = sha.Substring(0, 16), Sha = sha, P = Library.MonthFolder(t) + "\\f" + i + ".jpg", Taken = t, Added = t, Size = 1000, W = 400, H = 300, Type = "image" }; }
        static void Photos12Tests()
        {
            var root = Path.Combine(td, "Lib12"); var lib = new Library(root);
            var p1 = Path.Combine(root, @"2025\11 November\x1.jpg"); var p2 = Path.Combine(root, @"2023\11 November\x2.jpg"); var p3 = Path.Combine(root, @"2026\03 March\x3.jpg");
            Meta.WriteSample(p1, 120, 90, Colors.Orange, Colors.Purple, new DateTime(2025, 11, 28, 9, 0, 0), 50.1, -5.1);
            Meta.WriteSample(p2, 120, 90, Colors.Teal, Colors.Gold, new DateTime(2023, 11, 28, 14, 0, 0), 35.6, 139.7);
            Meta.WriteSample(p3, 160, 80, Colors.Red, Colors.Blue, new DateTime(2026, 3, 1, 10, 0, 0));
            lib.Scan();
            var i1 = lib.Index.ByPath(@"2025\11 November\x1.jpg"); var i2 = lib.Index.ByPath(@"2023\11 November\x2.jpg"); var i3 = lib.Index.ByPath(@"2026\03 March\x3.jpg");
            // ---- the heart
            Check("favourite: on for all", Moments.ToggleFav(lib, new List<Item> { i1, i2 }) && i1.Fav && i2.Fav);
            Check("favourite: saved in library.json as fav (Remote ignores it), reloads", File.ReadAllText(Paths.IndexFile).Contains("\"fav\":true") && new Library(root).Index.ById(i1.Id).Fav);
            Check("favourite: mixed -> all on; all on -> all off", Moments.ToggleFav(lib, new List<Item> { i1, i3 }) && i3.Fav && !Moments.ToggleFav(lib, new List<Item> { i1, i3 }) && !i1.Fav && !i3.Fav && i2.Fav);
            File.SetLastWriteTimeUtc(p2, DateTime.UtcNow.AddMinutes(-3)); lib.Scan();
            Check("favourite: survives a scan (time changed)", lib.Index.ById(i2.Id).Fav);
            Check("search 'favourite' finds hearts", MainWindow.Matches(i2, "favourite") && !MainWindow.Matches(i3, "favourite"));
            Check("ById: one lookup table, kept in step", lib.Index.ById(i3.Id) == i3 && lib.Index.ById("nope") == null);
            // ---- albums made in the app (albums.json - the photos stay where they are)
            var st = AlbumStore.Load(); st.All.Clear(); st.Save();
            var al = st.Create("  Trip\u0007 to  the sea ", new[] { i1.Id, i2.Id }, new DateTime(2026, 11, 1));
            Check("album: made, name tidied", al.Name == "Trip to the sea" && al.Items.Count == 2 && File.Exists(AlbumStore.FilePath));
            Check("album: same name again -> 'trip to the sea (2)'", st.Create("trip to the sea", null, DateTime.Now).Name == "trip to the sea (2)");
            Check("album: empty name refused, long names cut", AlbumStore.CleanName("   ") == null && AlbumStore.CleanName(new string('x', 200)).Length == 80);
            Check("album: add (no doubles), remove", st.Add(al, new[] { i2.Id, i3.Id }) == 1 && al.Items.Count == 3 && st.Remove(al, new[] { i3.Id }) == 1 && al.Items.Count == 2);
            st.SetCover(al, i2.Id); Check("album: cover", AlbumStore.CoverOf(al, lib.Index, AlbumStore.ItemsOf(al, lib.Index)).Id == i2.Id);
            st.SetCover(al, i3.Id); Check("album: a cover must be in the album", al.Cover == i2.Id);
            Check("album: rename, reloads", st.Rename(al, "Sea") && AlbumStore.Load().All.Any(x => x.Name == "Sea" && x.Items.Count == 2 && x.Cover == i2.Id));
            Check("album: what's in it, newest first", AlbumStore.ItemsOf(al, lib.Index).Select(x => x.Id).SequenceEqual(new[] { i1.Id, i2.Id }));
            var nowT = new DateTime(2026, 11, 28, 12, 0, 0);
            var tr = lib.Trash.Put(new[] { i1 }, nowT);
            Check("album: a photo in Trash isn't shown, comes back on Restore", AlbumStore.ItemsOf(al, lib.Index).Count == 1 && lib.Trash.Restore(tr) == 1 && AlbumStore.ItemsOf(al, lib.Index).Count == 2);
            st.Remove(al, new[] { i2.Id }); Check("album: removing the cover clears it", al.Cover == null);
            var keep = File.Exists(p1) && File.Exists(p2);
            st.Delete(al); Check("album: delete removes the album only - never a photo", keep && File.Exists(p1) && File.Exists(p2) && AlbumStore.Load().ById(al.Id) == null);
            File.WriteAllText(AlbumStore.FilePath, "not json{"); Check("album: a broken albums.json loads as none (no crash)", AlbumStore.Load().All.Count == 0);
            // ---- On this day
            var mem = Moments.OnThisDay(lib.Index.Snapshot(), new DateTime(2026, 11, 28));
            Check("on this day: 28 November in 2025 and 2023, most recent first", mem.Count == 2 && mem[0].YearsAgo == 1 && mem[1].YearsAgo == 3 && mem[0].Items[0] == lib.Index.ById(i1.Id), mem.Count.ToString());
            Check("on this day: nothing on other days, never this year", Moments.OnThisDay(lib.Index.Snapshot(), new DateTime(2026, 11, 27)).Count == 0 && Moments.OnThisDay(lib.Index.Snapshot(), new DateTime(2026, 3, 1)).Count == 0);
            Check("on this day: words", Moments.Ago(1) == "1 year ago" && Moments.Ago(5) == "5 years ago");
            // ---- the timeline layout: 50,000 made-up items
            var many = new List<Item>(); var t = new DateTime(2026, 11, 27, 18, 0, 0); var rnd = new Random(3);
            for (int i = 0; i < 50000; i++) { t = t.AddMinutes(-rnd.Next(10, 230)); many.Add(Fake(i, t)); }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var rows = new List<GridRow>(); var cols = Layout.Cols(940); var tile = Layout.TileFor(940, cols);
            var end = Layout.Photos(rows, 0, many, cols, tile, true); sw.Stop();
            Check("layout: 50,000 items laid out fast (" + sw.ElapsedMilliseconds + " ms)", sw.ElapsedMilliseconds < 1500 && rows.Count > 1000);
            Check("layout: every item once, in order", rows.Where(r => r.Kind == RowKind.Tiles).SelectMany(r => r.Items).SequenceEqual(many));
            bool tight = true; for (int k = 1; k < rows.Count; k++) if (Math.Abs(rows[k].Y - (rows[k - 1].Y + rows[k - 1].H)) > 0.001) tight = false;
            Check("layout: rows stack exactly (each top = the last one's bottom)", tight && Math.Abs(end - (rows.Last().Y + rows.Last().H)) < 0.001);
            Check("layout: tiles fill the width", cols >= 5 && cols * (tile + Layout.Gap) <= 940 && Layout.Cols(500) == 3);
            Check("layout: a month heading before each month, a heading for each day (packed or its own row)", rows[0].Kind == RowKind.Month && rows.Count(r => r.Kind == RowKind.Month) == many.Select(i => i.Taken.Year * 12 + i.Taken.Month).Distinct().Count() && rows.Sum(r => r.Kind == RowKind.Day ? 1 : r.Days != null ? r.Days.Count : 0) == many.Select(i => i.Taken.Date).Distinct().Count());
            var sparse = new List<Item>(); var sd = new DateTime(2026, 11, 27, 20, 0, 0);   // 50,000 more, 1-4 a day (a quieter camera)
            while (sparse.Count < 50000) { var c4 = rnd.Next(1, 5); for (int q = 0; q < c4 && sparse.Count < 50000; q++) sparse.Add(Fake(1000000 + sparse.Count, sd.AddMinutes(-q * 7))); sd = sd.AddDays(-1); }
            var srows = new List<GridRow>(); sw.Restart(); Layout.Photos(srows, 0, sparse, cols, tile, true); sw.Stop();
            var unpacked = sparse.GroupBy(i => i.Taken.Date).Sum(g => 1 + (g.Count() + cols - 1) / cols) + sparse.Select(i => i.Taken.Year * 12 + i.Taken.Month).Distinct().Count(); var packedN = srows.Count(r => r.Days != null);
            Check("layout: 50,000 items, 1-4 a day, packed in " + sw.ElapsedMilliseconds + " ms: " + srows.Count + " rows instead of " + unpacked, srows.Count < unpacked * 0.5 && packedN > 1000 && sw.ElapsedMilliseconds < 1500 && srows.Where(r => r.Kind == RowKind.Tiles).SelectMany(r => r.Items).SequenceEqual(sparse));
            var rowsM = new List<GridRow>(); Layout.Photos(rowsM, 0, many, cols, tile, false);
            Check("layout: by month has no day headings and fewer rows", rowsM.All(r => r.Kind != RowKind.Day) && rowsM.Count < rows.Count);
            // ---- 1.2: short days share a row (each with its own heading); a long day gets its own rows
            var pk = new List<Item>(); var pd = new DateTime(2026, 6, 30, 20, 0, 0); int pid = 700000;
            Action<DateTime, int> day = (dd, cnt) => { for (int q = 0; q < cnt; q++) pk.Add(Fake(pid++, dd.AddMinutes(-q))); };
            day(pd, 2); day(pd.AddDays(-1), 1); day(pd.AddDays(-2), 3); day(pd.AddDays(-3), 2); day(pd.AddDays(-4), 9); day(pd.AddDays(-5), 1); day(new DateTime(2026, 5, 31, 12, 0, 0), 1);
            var prow = new List<GridRow>(); double pt = 120; int pc = 6;   // 6 across: 6 x 126 = 756 px
            var pend = Layout.Photos(prow, 0, pk, pc, pt, true);
            var packs = prow.Where(r => r.Days != null).ToList();
            Check("pack: 2 + 1 + 3 days fill a row of 6; the next 2-day starts the next row", packs.Count >= 2 && packs[0].Days.Select(d => d.Count).SequenceEqual(new[] { 2, 1, 3 }) && packs[1].Days.Select(d => d.Count).SequenceEqual(new[] { 2 }), string.Join(" | ", packs.Select(p => string.Join(",", p.Days.Select(d => d.Count)))));
            Check("pack: segments side by side, never overlapping or past the row; spare room goes between days", packs.All(p => p.Days.Zip(p.Days.Skip(1), (x1, x2) => x2.X >= x1.X + x1.Count * (pt + Layout.Gap) - 0.01 && x2.X <= x1.X + x1.Count * (pt + Layout.Gap) + Layout.DayGap + 0.01).All(b => b) && p.Days[0].X == 0 && p.Days.Last().X + p.Days.Last().Count * (pt + Layout.Gap) <= pc * (pt + Layout.Gap) + 0.01));
            var two = new List<GridRow>(); var tw = new List<Item>(); pid = 710000; for (int q = 0; q < 3; q++) for (int z = 0; z <= q % 2; z++) tw.Add(Fake(pid++, new DateTime(2026, 4, 20 - q, 10, 0, 0).AddMinutes(-z)));
            Layout.Photos(two, 0, tw, 6, 120, true); var tp = two.First(r => r.Days != null);
            Check("pack: with room to spare, days get the full extra gap", tp.Days.Count == 3 && Math.Abs(tp.Days[1].X - (1 * 126 + Layout.DayGap)) < 0.01 && Math.Abs(tp.Days[2].X - (3 * 126 + 2 * Layout.DayGap)) < 0.01, string.Join(",", tp.Days.Select(d => d.X)));
            var longIdx = prow.FindIndex(r => r.Kind == RowKind.Day);
            Check("pack: a day wider than a row gets its own heading row and full rows (6 + 3)", longIdx > 0 && prow[longIdx].Head == Layout.DayTitle(pd.AddDays(-4).Date) && prow[longIdx + 1].Items.Count == 6 && prow[longIdx + 2].Items.Count == 3 && prow[longIdx + 1].Days == null);
            Check("pack: the short day after a long one starts a new packed row", prow[longIdx + 3].Days != null && prow[longIdx + 3].Days[0].Date == pd.AddDays(-5).Date);
            Check("pack: a new month never shares a row", prow[longIdx + 4].Kind == RowKind.Month && prow[longIdx + 5].Days != null && prow[longIdx + 5].Items.All(x => x.Taken.Month == 5));
            Check("pack: every item once, in order; Start + index is its place (for the viewer)", prow.Where(r => r.Kind == RowKind.Tiles).SelectMany(r => r.Items).SequenceEqual(pk) && prow.Where(r => r.Kind == RowKind.Tiles).All(r => r.Items.Select((x, q) => pk[r.Start + q] == x).All(b => b)));
            Check("pack: a packed row holds its headings (row height = heading + tile)", packs.All(p => Math.Abs(p.H - (Layout.DayH + pt + Layout.Gap)) < 0.01));
            var j1 = Layout.JumpRow(prow, packs[1].Y + 30); var j2 = Layout.JumpRow(prow, prow[longIdx + 5].Y + 5);
            Check("scrubber: a jump into a packed row lands on its month heading", prow[j1].Kind == RowKind.Month && prow[j1].Date == new DateTime(2026, 6, 1) && prow[j2].Kind == RowKind.Month && prow[j2].Date == new DateTime(2026, 5, 1));
            var monthsRows = new List<GridRow>(); Layout.Photos(monthsRows, 0, pk, pc, pt, false);
            Check("month view as before: no packed rows", monthsRows.All(r => r.Days == null) && monthsRows.Count(r => r.Kind == RowKind.Tiles) == 4);
            var mid = rows[rows.Count / 2];
            Check("layout: the row at a height (binary search)", rows[Layout.RowAt(rows, mid.Y + 1)] == mid && Layout.RowAt(rows, -5) == 0 && Layout.RowAt(rows, end + 100) == rows.Count - 1);
            var mr = Layout.MonthRow(rows, 2020, 6);
            Check("scrubber: jump to June 2020 lands on its heading", mr >= 0 && rows[mr].Kind == RowKind.Month && rows[mr].Date == new DateTime(2020, 6, 1));
            var labels = Layout.ScrubLabels(rows, end, 600, 22);
            Check("scrubber: year labels, newest at the top, never crowded", labels.Count >= 3 && labels[0].Value == "2026" && labels.Zip(labels.Skip(1), (x, y) => y.Key - x.Key).All(d => d >= 22));
            Check("titles", Layout.MonthTitle(new DateTime(2024, 7, 3)) == "July 2024" && Layout.DayTitle(new DateTime(2024, 7, 3)) == "Wed 3 July" && Layout.Count(1, 0) == "1 photo" && Layout.Count(2, 1) == "2 photos · 1 video");
            var tl = new Timeline { Make = r => new Border(), FallbackWidth = 940, FallbackHeight = 600 };
            tl.SetRows(rows, false); tl.Offset = end / 2;
            Check("timeline: only what's on screen is drawn (" + tl.LiveCount + " of " + rows.Count + " rows)", tl.LiveCount > 0 && tl.LiveCount < 40);
            tl.End(); Check("timeline: End shows the oldest", tl.Offset > end - 700 && tl.LiveCount > 0 && tl.LiveCount < 40);
            // ---- look-alikes and exact copies
            var gray = new System.Windows.Media.Imaging.WriteableBitmap(90, 80, 96, 96, PixelFormats.Bgra32, null);
            Func<int, int, System.Windows.Media.Imaging.BitmapSource> img = (seed, shift) =>
            {
                var px = new byte[90 * 80 * 4]; var rr = new Random(seed);
                var vals = new int[10]; for (int k = 0; k < 10; k++) vals[k] = rr.Next(256);
                for (int y = 0; y < 80; y++) for (int x = 0; x < 90; x++) { var v = (byte)Math.Max(0, Math.Min(255, vals[(x / 9) % 10] + shift + y / 8)); int o = (y * 90 + x) * 4; px[o] = px[o + 1] = px[o + 2] = v; px[o + 3] = 255; }
                return System.Windows.Media.Imaging.BitmapSource.Create(90, 80, 96, 96, PixelFormats.Bgra32, null, px, 90 * 4);
            };
            ulong ha = Dupes.DHash(img(1, 0)), hb = Dupes.DHash(img(1, 12)), hc = Dupes.DHash(img(2, 0));
            Check("dhash: a brighter copy is the same picture, a different picture isn't", Dupes.Distance(ha, hb) <= Dupes.MaxDistance && Dupes.Distance(ha, hc) > Dupes.MaxDistance, Dupes.Distance(ha, hb) + " / " + Dupes.Distance(ha, hc));
            Check("distance: bits", Dupes.Distance(0, 0) == 0 && Dupes.Distance(0xFF, 0) == 8 && Dupes.Distance(ulong.MaxValue, 0) == 64);
            var d0 = new DateTime(2026, 5, 1, 10, 0, 0);
            var f1 = Fake(900001, d0); f1.Ph = ha; f1.HasPh = true; f1.W = 4000; f1.H = 3000; f1.Size = 5000000;
            var f2 = Fake(900002, d0.AddSeconds(3)); f2.Ph = hb; f2.HasPh = true; f2.W = 2000; f2.H = 1500; f2.Size = 900000;
            var f3 = Fake(900003, d0.AddSeconds(5)); f3.Ph = hc; f3.HasPh = true;
            var f4 = Fake(900004, d0.AddHours(30)); f4.Ph = ha; f4.HasPh = true;   // the same picture, but a day later: not grouped
            var copy = new Item { Id = f3.Id, Sha = f3.Sha, P = @"Old phone\f3.jpg", Taken = f3.Taken, Size = f3.Size, Type = "image" };
            var groups = Dupes.Find(new List<Item> { f1, f2, f3, f4 }, new List<Item> { copy }, new HashSet<string>());
            Check("find: an exact copy (same SHA-256) and a near one (look-alike within 2 hours)", groups.Count == 2 && groups.Any(g => g.Exact && g.Items.Count == 2 && g.Items.Contains(copy)) && groups.Any(g => !g.Exact && g.Items.Count == 2 && g.Items.Contains(f1) && g.Items.Contains(f2)), groups.Count.ToString());
            var near = groups.First(g => !g.Exact);
            Check("best: the biggest one is suggested", Dupes.Best(near) == f1);
            Check("not duplicates: remembered, not shown again", Dupes.Find(new List<Item> { f1, f2, f3, f4 }, new List<Item> { copy }, new HashSet<string> { near.Key }).Count == 1);
            Dupes.SaveNotDupes(new HashSet<string> { near.Key }); Check("not duplicates: saved", Dupes.LoadNotDupes().Contains(near.Key));
            var fp = Dupes.Fingerprint(lib, lib.Index.ById(i3.Id)); lib.Index.Save();
            Check("fingerprint: a real file, saved as ph", fp && lib.Index.ById(i3.Id).HasPh && File.ReadAllText(Paths.IndexFile).Contains("\"ph\":"));
            Check("fingerprint: reloads", new Library(root).Index.ById(i3.Id).Ph == lib.Index.ById(i3.Id).Ph);
            File.Copy(p3, Path.Combine(root, "copy-of-x3.jpg")); lib.Scan();
            Check("scan: an exact copy elsewhere isn't indexed twice, it's noted as an extra", lib.Index.Snapshot().Count(x => x.Sha == i3.Sha) == 1 && lib.Extras().Any(x => x.Sha == i3.Sha && x.P == "copy-of-x3.jpg"));
            // ---- crop: a new photo next to it, the original untouched
            var o3 = lib.Index.ById(i3.Id); var sha3 = Sha(File.ReadAllBytes(p3)); var st2 = AlbumStore.Load(); var alb = st2.Create("Crops", new[] { o3.Id }, DateTime.Now);
            Check("crop: pixels from the box (and never under 8)", Edits.CropPixels(new Rect(0.25, 0.5, 0.5, 0.5), 160, 80).Equals(new Int32Rect(40, 40, 80, 40)) && Edits.CropPixels(new Rect(0.99, 0.99, 0.001, 0.001), 160, 80).Width >= 8);
            var fit = Edits.Fit(1, 160, 80); Check("crop: square fits the photo", Math.Abs(fit.Width * 160 - fit.Height * 80) < 0.5 && fit.Height <= 1 && fit.Width <= 1);
            Check("crop: names", Edits.CroppedName("a.jpg") == "a (cropped).jpg" && Edits.CroppedName("b.png") == "b (cropped).png" && Edits.CroppedName("c.HEIC") == "c (cropped).jpg");
            string err; var made = Edits.SaveCrop(lib, st2, o3, new Rect(0, 0, 0.5, 1), out err);
            Check("crop: saved as a copy next to it", made != null && File.Exists(lib.Index.Full(made)) && made.P == @"2026\03 March\x3 (cropped).jpg", err);
            Check("crop: the original is untouched (same SHA-256)", Sha(File.ReadAllBytes(p3)) == sha3 && lib.Index.ById(o3.Id) != null);
            Check("crop: the copy's size, date and albums", made != null && made.W == 80 && made.H == 80 && made.Taken == o3.Taken && alb.Items.Contains(made.Id));
            var again = Edits.SaveCrop(lib, st2, o3, new Rect(0, 0, 1, 0.5), out err);
            Check("crop twice: 'x3 (cropped) (2).jpg' - never over the first", again != null && again.P == @"2026\03 March\x3 (cropped) (2).jpg" && File.Exists(lib.Index.Full(made)));
            o3.Rot = 90; var turned = Edits.SaveCrop(lib, null, o3, new Rect(0, 0, 1, 1), out err); o3.Rot = 0;
            Check("crop of a turned photo is upright (portrait)", turned != null && turned.H > turned.W && turned.Rot == 0);
            Check("a video can't be cropped", !Edits.CanCrop(new Item { Type = "video" }) && Edits.SaveCrop(lib, null, new Item { Type = "video", P = "v.mp4" }, new Rect(0, 0, 1, 1), out err) == null);
            // ---- the map
            var s0 = MapMath.ToScreen(50, -5, 4, 0, 0, 800, 400); var g0 = MapMath.ToGeo(s0, 4, 0, 0, 800, 400);
            Check("map: to the screen and back", Math.Abs(g0.X + 5) < 1e-9 && Math.Abs(g0.Y - 50) < 1e-9 && s0.X < 400 && s0.Y < 200);
            var pins = new List<Item>(); for (int k = 0; k < 10; k++) { var x = Fake(800000 + k, d0); x.Lat = 50.1 + k * 0.001; x.Lon = -5.1; pins.Add(x); }
            var far = Fake(800100, d0); far.Lat = -33.9; far.Lon = 151.2; pins.Add(far); pins.Add(Fake(800200, d0));   // the last one has no place
            var cl = MapMath.Group(pins, 800 / 360.0, 0, 0, 800, 400, 56);
            Check("map: close photos in one pin, far ones apart, no place = no pin", cl.Count == 2 && cl.Last().Items.Count == 10 && cl.First().Items.Count == 1);
            double sc, cx, cy; MapMath.Fit(pins.Take(10), 800, 400, out sc, out cx, out cy);
            Check("map: Show all zooms to the photos (capped)", Math.Abs(cy - 50.1045) < 0.01 && sc <= 800 / 360.0 * MapMath.MaxZoom + 1e-9 && sc > 800 / 360.0);
            MapMath.Fit(new List<Item>(), 800, 400, out sc, out cx, out cy); Check("map: no places: the whole world", Math.Abs(sc - 800 / 360.0) < 1e-9);
            Check("map: the outline is drawn on this PC (no tiles)", WorldOutline.Land != null && !WorldOutline.Land.IsEmpty() && WorldOutline.Shapes.Length > 10);
            // ---- status.json counts only
            var e = new Engine(new PhotosSettings { LibraryDir = root });
            var m = js.Deserialize<Dictionary<string, object>>(e.StatusJson());
            Check("status.json: favourites, trash and albums counted (numbers only)", m.ContainsKey("favourites") && m.ContainsKey("trash") && m.ContainsKey("albums") && !e.StatusJson().Contains("Crops"));
        }
    }
}
