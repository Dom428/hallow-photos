// Hallow Photos - where things live, and the settings. Everything stays on this PC: %APPDATA%\HallowPhotos (settings, the library's
// index, thumbnails, status.json) and the library folder you pick (default Pictures\Hallow Photos). HALLOW_PHOTOS_TESTDIR (developer
// tests and --snap only) moves all of it into that folder, so tests never see your real Pictures, settings or NAS.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace HallowPhotos
{
    public static class Paths
    {
        public static string TestDir { get { var t = Environment.GetEnvironmentVariable("HALLOW_PHOTOS_TESTDIR"); return string.IsNullOrEmpty(t) ? null : t; } }
        public static bool TestMode { get { return TestDir != null; } }
        public static string Dir { get { return TestDir != null ? Path.Combine(TestDir, "HallowPhotos") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowPhotos"); } }
        public static string ThumbDir { get { return Path.Combine(Dir, "thumbs"); } }
        public static string IndexFile { get { return Path.Combine(Dir, "library.json"); } }
        public static string DefaultLibrary
        {
            get
            {
                if (TestDir != null) return Path.Combine(TestDir, "Pictures", "Hallow Photos");
                var pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (string.IsNullOrEmpty(pics)) pics = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
                return Path.Combine(pics, "Hallow Photos");
            }
        }
        public const string IncomingName = ".hallow-incoming";   // the staging folder inside the library (same drive: finished files are moved, not copied)
    }

    [DataContract]
    public class PhotosSettings
    {
        [DataMember] public string LibraryDir = "";        // "" = Pictures\Hallow Photos
        [DataMember] public bool Receive = true;           // take photos from phones (through Hallow Remote)
        [DataMember] public int MaxMB = 16384;             // the biggest single file a phone may send (videos)
        [DataMember] public string NasDir = "";            // Copy to NAS: a folder or \\server\share path ("" = off)
        [DataMember] public bool NasAuto = true;           // copy new items by itself (when a NAS folder is set)
        [DataMember] public bool NasMirrorDeletes = false; // also take away NAS copies of items you removed from the library (moved into "Hallow Photos removed" on the NAS, never deleted)
        [DataMember] public bool TrayOnClose = true;
        [DataMember] public bool UseHallowAccent = true;
        [DataMember] public string Look = "follow";
        [DataMember] public string LastUpdateCheck = "";
        [DataMember] public string LastCrashShown = "";
        [DataMember] public double WinW = 1000, WinH = 700;
        [DataMember] public string View = "photos";        // photos / favourites / albums / map (1.0 and 1.1 wrote "timeline" = photos)
        [DataMember] public string Group = "day";          // 1.2: the timeline under day headings ("day") or month headings only ("month")
        [DataMember] public string Similar = "close";      // 1.3: look-alikes - "close" (at most 4 of the 64 fingerprint bits differ) or "looser" (8)
        [DataMember] public int SimilarHours = 2;          // 1.3: look-alikes taken within 2 hours, a day (24) or a week (168) of each other
        [OnDeserializing] void D(StreamingContext c) { LibraryDir = ""; Receive = true; MaxMB = 16384; NasDir = ""; NasAuto = true; NasMirrorDeletes = false; TrayOnClose = true; UseHallowAccent = true; Look = "follow"; LastUpdateCheck = ""; LastCrashShown = ""; WinW = 1000; WinH = 700; View = "photos"; Group = "day"; Similar = "close"; SimilarHours = 2; }

        public string Library { get { return string.IsNullOrWhiteSpace(LibraryDir) ? Paths.DefaultLibrary : LibraryDir; } }
        public string Incoming { get { return Path.Combine(Library, Paths.IncomingName); } }
        public long MaxBytes { get { return Math.Max(50, Math.Min(65536, MaxMB)) * 1048576L; } }

        static string FilePath { get { return Path.Combine(Paths.Dir, "settings.json"); } }
        public static bool Frozen;
        public static PhotosSettings Load()
        {
            PhotosSettings s = null;
            try { if (File.Exists(FilePath)) using (var f = File.OpenRead(FilePath)) s = (PhotosSettings)new DataContractJsonSerializer(typeof(PhotosSettings)).ReadObject(f); } catch { }
            return s ?? new PhotosSettings();
        }
        static readonly object saveLock = new object();
        public void Save()
        {
            if (Frozen) return;
            lock (saveLock)
                try
                {
                    Directory.CreateDirectory(Paths.Dir); var tmp = FilePath + ".tmp";
                    using (var f = File.Create(tmp)) new DataContractJsonSerializer(typeof(PhotosSettings)).WriteObject(f, this);
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                }
                catch { }
        }

        // receive.json - what Hallow Remote (1.24+) reads: whether to take photos, where to put them, the size cap (no settings, no NAS)
        public void WriteReceive()
        {
            if (Frozen) return;
            try
            {
                Directory.CreateDirectory(Paths.Dir); var f = Path.Combine(Paths.Dir, "receive.json");
                var json = Family.Json(new Dictionary<string, object> { { "on", Receive }, { "incoming", Incoming }, { "library", Library }, { "maxMB", (int)(MaxBytes / 1048576) }, { "version", Program.Version } });
                File.WriteAllText(f + ".tmp", json); if (File.Exists(f)) File.Replace(f + ".tmp", f, null); else File.Move(f + ".tmp", f);
            }
            catch { }
        }
    }
}
