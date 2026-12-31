// Hallow Photos - private photo and video backup from your Android phone to your own PC (and on to your NAS), instead of a cloud.
// Hallow Photos for Android sends photos through Hallow Remote (1.24+), which already is the paired, private link between your phone and
// this PC; Remote checks every upload (link code, CSRF token, size, SHA-256) and puts it in the library's staging folder. This app
// organises them into <year>\<MM Month>\, keeps the index and thumbnails the phone browses, copies the library to a NAS if you want, and
// lives in the tray ("Backing up 12 of 340"). Part of the Hallow family: status.json (counts only), the family pipe, theme.json light /
// dark + accent, crash reports kept on this PC, updates from GitHub that ask first, --snap for developer pictures with made-up photos.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("Hallow Photos")]
[assembly: AssemblyProduct("Hallow Photos")]
[assembly: AssemblyCompany("Hallow")]
[assembly: AssemblyDescription("Private photo and video backup from your phone to your PC")]
[assembly: AssemblyVersion("1.5.1.0")]
[assembly: AssemblyFileVersion("1.5.1.0")]

namespace HallowPhotos
{
    public static class Program
    {
        public const string Version = "1.5.1";
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");   // a line to the running copy (Hallow family link)
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0)
            {
                // developer pictures only: a made-up library in a fresh temp folder - never your real Pictures, settings, NAS or phones
                if (si + 1 >= args.Length || args[si + 1].StartsWith("--")) return 3;   // a bare --snap never starts the app
                Snap.On = true; PhotosSettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Snaps.All(sa, args[si + 1]);
                return 0;
            }
            // "--organise" (developer tests only - refused without HALLOW_PHOTOS_TESTDIR): one pass of the engine without a window or tray:
            // receive.json for Hallow Remote, the library scanned, the staging folder organised, thumbnails (WPF), status.json - then exit
            if (args.Contains("--organise"))
            {
                if (!Paths.TestMode) return 3;
                var ts = PhotosSettings.Load(); ts.WriteReceive(); Thumbs.ShellOff = true;
                var e = new Engine(ts); Directory.CreateDirectory(e.Lib.Root);
                e.Lib.Scan(); e.Lib.ProcessIncoming();
                foreach (var it in e.Lib.Index.Snapshot()) Thumbs.Make(e.Lib.Index.Full(it), it.Id, it.Type == "video", it.Rot);
                Family.WriteStatus(e.StatusJson());
                return 0;
            }
            // 1.3: "--serve" (developer tests only - refused without HALLOW_PHOTOS_TESTDIR): the engine and its family pipe (the ".test" one)
            // without a window or tray, for the cross tests that heart photos through Hallow Remote; ends after 15 minutes at most
            if (args.Contains("--serve"))
            {
                if (!Paths.TestMode) return 3;
                Thumbs.ShellOff = true;
                var ts = PhotosSettings.Load(); var e = new Engine(ts); Directory.CreateDirectory(e.Lib.Root);
                e.Start();
                Thread.Sleep(TimeSpan.FromMinutes(15));
                return 0;
            }
            if (args.Any(a => a.StartsWith("--") && a != "--tray")) return 3;   // unknown flag: do nothing (never start the real app by accident)
            bool created;
            var mutex = new Mutex(true, @"Local\HallowPhotos" + (Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : ""), out created);
            var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HallowPhotosShow" + (Paths.TestMode ? "Test" : ""));
            if (!created) { showEvent.Set(); return 0; }
            Crash.Install();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var s = PhotosSettings.Load(); LoadTheme(app, s, null);
            app.DispatcherUnhandledException += (o, e) => { Crash.Write(e.Exception); e.Handled = true; Environment.Exit(1); };
            var engine = new Engine(s); engine.Start();
            var w = new MainWindow(engine, args.Contains("--tray"));
            new Thread(() => { while (showEvent.WaitOne()) w.Dispatcher.BeginInvoke(new Action(w.ShowFromTray)); }) { IsBackground = true }.Start();
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }

        public static string AccentHex = Accent.Default;
        public static string AccentText { get { return Look.IsLight ? Look.LightTextAccent(AccentHex) : AccentHex; } }
        // light mode: each dark colour of Theme.xaml (and the few in code) and its light one
        public static readonly Dictionary<string, string> LightMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "#22262D", "#E0E3E8" }, { "#0F1114", Look.LBg }, { "#16191D", Look.LPanel }, { "#1F2329", Look.LPanel2 }, { "#292E35", Look.LBorder }, { "#ECEEF1", Look.LText }, { "#8F959F", Look.LMuted },
            { "#C8414B", Look.LRed }, { "#E05A64", "#A82A35" }, { "#1E2227", Look.LPanel2 }, { "#454C56", "#B7BDC8" }, { "#FEFEFE", "#16181C" }, { "#555B66", "#7E838A" },
            { "#D3D6DB", "#FFFFFF" }, { "#6ED28C", Look.LGreen }, { "#1A1D22", Look.LPanel }, { "#131518", Look.LPanel }, { "#A98BE0", Look.LLilac }, { "#F0BE5A", Look.LAmber }, { "#C8CCD3", "#3A3F48" } };
        public static void LoadTheme(Application app, PhotosSettings set, bool? light)
        {
            string xaml;
            using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowPhotos.Theme.xaml")) using (var r = new StreamReader(st)) xaml = r.ReadToEnd();
            xaml = xaml.Replace(";assembly=HallowPhotos\"", ";assembly=" + Assembly.GetExecutingAssembly().GetName().Name + "\"");   // the tests' exe has its own name
            AccentHex = Snap.On ? Accent.Default : Accent.Current(set.UseHallowAccent);
            Look.IsLight = light ?? Look.Resolve(set.Look, Accent.FilePath);
            xaml = xaml.Replace("#F07821", AccentText);
            if (Look.IsLight) { var fill = Look.LightFill(AccentHex); xaml = Accent.ApplyTo(xaml, fill, Look.FillText(fill), true); } else xaml = Accent.ApplyTo(xaml, AccentHex);
            if (Look.IsLight) xaml = Look.Swap(xaml, LightMap);
            app.Resources.MergedDictionaries.Clear();
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(xaml));
        }
        static ImageSource icon;
        public static ImageSource AppIcon()
        {
            if (icon != null) return icon;
            using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowPhotos.hallow.ico"))
            {
                if (st == null) return null;
                var d = new IconBitmapDecoder(st, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                icon = d.Frames.OrderByDescending(f => f.PixelWidth).First(); icon.Freeze(); return icon;
            }
        }
    }

    // ---- what a phone is sending right now (progress.json from Hallow Remote: "Backing up 12 of 340")
    public class Progress { public string Device; public int Done, Total; public DateTime At; }

    // ---- the background work: organise what arrives, keep the index and thumbnails up to date, copy to the NAS, write status.json
    public class Engine
    {
        public PhotosSettings S; public Library Lib; public AlbumStore Albums = AlbumStore.Load();
        public volatile bool Scanning; public volatile string Activity = "";
        public NasResult NasLast; public volatile bool NasRunning; DateTime nasNext = DateTime.MinValue; int nasFails; bool nasDirty = true;
        public Progress Now;   // a phone backing up (seen in the last 90 s), or null
        public event Action Changed;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool rescan = true, nasAsked; FileSystemWatcher watcher; DateTime rescanAt = DateTime.MinValue;
        public Engine(PhotosSettings s) { S = s; Lib = new Library(s.Library); Lib.Changed = Fire; }
        void Fire() { var c = Changed; if (c != null) try { c(); } catch { } }

        public void Start()
        {
            S.WriteReceive();
            Family.Serve("Photos", Command);
            Thumbs.Made = id => Fire();
            Watch();
            new Thread(Loop) { IsBackground = true, Name = "photos engine", Priority = ThreadPriority.BelowNormal }.Start();
        }
        public void Poke() { wake.Set(); }
        public void Rescan() { rescan = true; wake.Set(); }
        public void NasNow() { nasAsked = true; nasNext = DateTime.MinValue; wake.Set(); }
        // the library folder moved: a new Library (the index is per folder)
        public void SetLibrary(string dir)
        {
            S.LibraryDir = dir; S.Save(); S.WriteReceive();
            Lib = new Library(S.Library); Lib.Changed = Fire; Watch(); Rescan(); Fire();
        }
        void Watch()
        {
            try { if (watcher != null) watcher.Dispose(); } catch { }
            try
            {
                Directory.CreateDirectory(Lib.Root);
                watcher = new FileSystemWatcher(Lib.Root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite };
                FileSystemEventHandler h = (o, e) =>
                {
                    if (e.FullPath.StartsWith(Lib.Incoming, StringComparison.OrdinalIgnoreCase)) { if (e.FullPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) wake.Set(); return; }
                    rescanAt = DateTime.UtcNow.AddSeconds(4);   // you changed the library yourself: looked at again shortly (once things settle)
                };
                watcher.Created += h; watcher.Deleted += h; watcher.Changed += h; watcher.Renamed += (o, e) => h(o, e);
                watcher.EnableRaisingEvents = true;
            }
            catch { }
        }
        // 1.1: you turned or deleted something in the viewer - the NAS copy (and status.json) catch up
        public void Edited() { nasDirty = true; wake.Set(); Fire(); }
        void Loop()
        {
            var lastStatus = DateTime.MinValue; string lastJson = null;
            try { Removals.Flush(Lib); } catch { }   // 1.1: deletes the app closed on before sending them on go to the Recycle Bin now
            var trashCheck = DateTime.MinValue;
            while (true)
            {
                try
                {
                    if (rescanAt != DateTime.MinValue && DateTime.UtcNow >= rescanAt) { rescanAt = DateTime.MinValue; rescan = true; }
                    if (rescan)
                    {
                        rescan = false; Scanning = true; Fire();
                        if (Lib.Scan((i, n) => { Activity = "Looking through your library - " + i.ToString("N0") + " of " + n.ToString("N0"); Fire(); }) > 0) nasDirty = true;
                        Scanning = false; Activity = ""; Fire();
                        foreach (var it in Lib.Index.Snapshot()) Thumbs.Want(Lib.Index.Full(it), it.Id, it.Type == "video", false, it.Rot);
                    }
                    if ((DateTime.UtcNow - trashCheck).TotalHours >= 1) { trashCheck = DateTime.UtcNow; if (Lib.Trash.Expire(DateTime.Now) > 0) { nasDirty = true; Fire(); } }   // 1.2: 30 days in Trash -> the Recycle Bin
                    var before = Lib.Index.Snapshot().Select(i => i.Id).ToList();
                    var n2 = Lib.ProcessIncoming();
                    if (n2 > 0)
                    {
                        nasDirty = true; var had = new HashSet<string>(before);
                        foreach (var it in Lib.Index.Snapshot().Where(i => !had.Contains(i.Id))) Thumbs.Want(Lib.Index.Full(it), it.Id, it.Type == "video", true, it.Rot);
                    }
                    var p = ReadProgress(); var changedP = (p == null) != (Now == null) || (p != null && Now != null && (p.Done != Now.Done || p.Total != Now.Total));
                    Now = p; if (changedP) Fire();
                    var offlineWait = NasLast != null && NasLast.State == "offline" && DateTime.UtcNow < nasNext;   // the NAS was away: wait for the next try
                    if (!string.IsNullOrWhiteSpace(S.NasDir) && (nasAsked || (S.NasAuto && !offlineWait && (nasDirty || DateTime.UtcNow >= nasNext)))) RunNas();
                    var json = StatusJson();
                    if (json != lastJson || (DateTime.UtcNow - lastStatus).TotalSeconds > 60) { WriteStatus(json); lastJson = json; lastStatus = DateTime.UtcNow; }
                }
                catch (Exception e) { Activity = ""; try { File.AppendAllText(Path.Combine(Paths.Dir, "engine.log"), DateTime.Now.ToString("s") + " " + e.GetType().Name + "\r\n"); } catch { } }
                wake.WaitOne(Now != null ? 1500 : 3000);
            }
        }
        void RunNas()
        {
            nasAsked = false; nasDirty = false; NasRunning = true; Fire();
            var r = Nas.Run(Lib, S.NasDir, S.NasMirrorDeletes, null, (i, n) => { if (i % 20 == 0) { Activity = "Copying to your NAS - " + i.ToString("N0") + " of " + n.ToString("N0"); Fire(); } });
            NasRunning = false; Activity = ""; NasLast = r;
            if (r.State == "offline") { nasFails++; nasNext = DateTime.UtcNow.AddMinutes(new[] { 1, 2, 5, 10, 30 }[Math.Min(4, nasFails - 1)]); }   // tries again: 1, 2, 5, 10, then every 30 minutes
            else { nasFails = 0; nasNext = DateTime.UtcNow.AddMinutes(30); }
            Fire();
        }
        public DateTime NasRetryAt { get { return nasNext.ToLocalTime(); } }

        static readonly JavaScriptSerializer js = new JavaScriptSerializer();
        public static Progress ReadProgress()
        {
            try
            {
                var f = Path.Combine(Paths.Dir, "progress.json"); if (!File.Exists(f)) return null;
                var m = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
                DateTime at; if (!DateTime.TryParse(m["at"] as string, CultureInfo.InvariantCulture, DateTimeStyles.None, out at) || (DateTime.Now - at).TotalSeconds > 90) return null;
                var p = new Progress { Device = m["device"] as string, Done = Convert.ToInt32(m["done"]), Total = Convert.ToInt32(m["total"]), At = at };
                return p.Total > 0 && p.Done < p.Total ? p : null;
            }
            catch { return null; }
        }
        public string TrayText()
        {
            var p = Now;
            if (p != null) return "Backing up " + (p.Done + 1).ToString("N0") + " of " + p.Total.ToString("N0");
            if (Scanning) return "Looking through your library";
            if (NasRunning) return "Copying to your NAS";
            return null;
        }

        // ---- the family link: status.json and the pipe (counts only - never file names, folders, places or the NAS path)
        public string StatusJson()
        {
            var st = Lib.GetStats(); var p = Now; var nas = NasLast;
            return Family.Json(new Dictionary<string, object> { { "app", "Photos" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", true },
                { "photos", st.Photos }, { "videos", st.Videos }, { "bytes", st.Bytes }, { "albums", st.Albums + Albums.All.Count }, { "favourites", st.Favourites }, { "trash", st.Trash }, { "phones", st.Phones.Count }, { "waiting", st.Waiting },
                { "lastBackup", st.LastBackup == null ? null : Family.Time(st.LastBackup.Value) }, { "receiving", S.Receive }, { "scanning", Scanning },
                { "backingUp", p == null ? null : new Dictionary<string, object> { { "done", p.Done }, { "total", p.Total } } },
                { "nas", new Dictionary<string, object> { { "on", !string.IsNullOrWhiteSpace(S.NasDir) }, { "state", string.IsNullOrWhiteSpace(S.NasDir) ? "off" : nas == null ? "waiting" : nas.State }, { "pending", string.IsNullOrWhiteSpace(S.NasDir) ? 0 : Nas.PendingCount(Lib, S.NasDir) }, { "lastCopy", nas == null ? null : Family.Time(nas.When) } } },
                { "lastCrash", Crash.LastTime() == null ? null : Family.Time(Crash.LastTime().Value) } });
        }
        public void WriteStatus(string json) { if (!Snap.On) Family.WriteStatus(json); }
        public Action ShowWindow;
        public event Action Hearts;   // 1.3: a heart changed from outside the window (the pipe) - the open page and viewer draw it again
        public event Action PhoneEdited;   // 1.4: albums or Trash changed from the phone
        readonly PhoneEdits phone = new PhoneEdits();
        public string Command(string line)
        {
            if (PhoneEdits.Takes(line)) { bool changed; var r = phone.Command(Lib, Albums, line, DateTime.Now, out changed); if (changed) { Edited(); var h = PhoneEdited; if (h != null) try { h(); } catch { } } return r; }
            if (line == "ping") return "ok " + Family.Json(new Dictionary<string, object> { { "app", "Photos" }, { "version", Program.Version }, { "look", Look.IsLight ? "light" : "dark" }, { "fav", 1 }, { "edit", 1 } });   // 1.3: "fav" - it takes "fav <id> on|off"; 1.4: "edit" - albums and Trash (PhoneEdits.cs)
            if (line == "status") return "ok " + StatusJson();
            if (line == "show") { if (ShowWindow != null) ShowWindow(); return "ok"; }
            if (line == "scan") { Rescan(); return "ok"; }
            if (line == "nas-copy") { if (string.IsNullOrWhiteSpace(S.NasDir)) return "error no NAS folder set"; NasNow(); return "ok"; }
            if (line.StartsWith("fav ")) { bool changed; var r = Moments.FavCommand(Lib, line.Substring(4), out changed); if (changed) { Edited(); var h = Hearts; if (h != null) try { h(); } catch { } } return r; }   // 1.3: a heart from the phone
            return "error unknown command";
        }
    }
}
