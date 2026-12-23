// Hallow Photos 1.2 - duplicates and look-alikes.
// Exact copies: the same SHA-256 (a copy you made in another folder of the library - the index lists one, the scan notes the others).
// Look-alikes: a 64-bit "difference hash" of each photo (the photo shrunk to 9 x 8 grey squares; each bit says whether a square is
// brighter than its right-hand neighbour), kept in library.json as "ph". Two photos taken within two hours of each other whose hashes
// differ in at most 4 of the 64 bits are shown together (bursts, the same shot saved twice, a resized copy). 1.3: or Looser (8 bits),
// and within a day or a week - a set never spans more than that. You pick the one to keep;
// the others go to Trash - nothing is deleted here, and "Not duplicates" remembers your answer (dupes.json).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowPhotos
{
    public class DupeGroup
    {
        public bool Exact; public List<Item> Items = new List<Item>();
        public string Key { get { return string.Join("+", Items.Select(i => i.Id + ":" + i.P.ToLowerInvariant()).OrderBy(x => x, StringComparer.Ordinal)); } }
    }

    public static class Dupes
    {
        public const int MaxDistance = 4, LooserDistance = 8;   // 1.3: "Close" (as 1.2) and "Looser" (a crop, a filter, a slightly moved camera)
        public static readonly TimeSpan Window = TimeSpan.FromHours(2);
        public static readonly int[] WindowHours = { 2, 24, 168 };   // 1.3: within 2 hours (as 1.2), a day or a week - a wider, slower search
        public static int DistanceFor(string similar) { return similar == "looser" ? LooserDistance : MaxDistance; }
        public static TimeSpan WindowFor(int hours) { return TimeSpan.FromHours(WindowHours.Contains(hours) ? hours : 2); }

        // ---- the fingerprint: grey 9 x 8 (each square the average of its pixels), bit = left brighter than right
        public static ulong DHash(BitmapSource src)
        {
            var g = new FormatConvertedBitmap(src, PixelFormats.Gray8, null, 0);
            int w = g.PixelWidth, h = g.PixelHeight, stride = w; var px = new byte[w * h]; g.CopyPixels(px, stride, 0);
            var cells = new double[8, 9];
            for (int cy = 0; cy < 8; cy++)
                for (int cx = 0; cx < 9; cx++)
                {
                    int x0 = cx * w / 9, x1 = Math.Max(x0 + 1, (cx + 1) * w / 9), y0 = cy * h / 8, y1 = Math.Max(y0 + 1, (cy + 1) * h / 8);
                    double sum = 0; int n = 0;
                    for (int y = y0; y < y1 && y < h; y++) for (int x = x0; x < x1 && x < w; x++) { sum += px[y * stride + x]; n++; }
                    cells[cy, cx] = n == 0 ? 0 : sum / n;
                }
            ulong bits = 0; int b = 0;
            for (int cy = 0; cy < 8; cy++) for (int cx = 0; cx < 8; cx++, b++) if (cells[cy, cx] > cells[cy, cx + 1]) bits |= 1UL << b;
            return bits;
        }
        public static int Distance(ulong a, ulong b) { var x = a ^ b; int n = 0; while (x != 0) { x &= x - 1; n++; } return n; }

        // the photo's fingerprint, from the photo itself (small decode, upright by its EXIF - not your turn), else from our thumbnail
        public static bool Fingerprint(Library lib, Item it)
        {
            if (it.Type == "video") return false;
            BitmapSource s = Thumbs.Decode(lib.Index.Full(it), 72);
            if (s == null) { var f = Thumbs.PathOf(it.Id); if (File.Exists(f)) s = Thumbs.Decode(f, 72); }
            if (s == null) return false;
            try { var h = DHash(s); lock (lib.Index.Lock) { it.Ph = h; it.HasPh = true; } return true; } catch { return false; }
        }
        // the photos still without one (run in the background; library.json saved by the caller)
        public static List<Item> Missing(Library lib) { return lib.Index.Snapshot().Where(i => i.Type != "video" && !i.HasPh).ToList(); }

        // ---- the groups: exact copies first, then look-alikes (newest first); "Not duplicates" answers left out
        public static List<DupeGroup> Find(List<Item> items, List<Item> extras, HashSet<string> notDupes) { return Find(items, extras, notDupes, MaxDistance, Window); }
        // 1.3: how alike (bits that may differ) and how far apart in time - wider windows look at up to 400 photos after each one
        public static List<DupeGroup> Find(List<Item> items, List<Item> extras, HashSet<string> notDupes, int maxDistance, TimeSpan window)
        {
            var groups = new List<DupeGroup>();
            var bySha = items.GroupBy(i => i.Sha).ToDictionary(g => g.Key, g => g.First());
            foreach (var g in (extras ?? new List<Item>()).GroupBy(x => x.Sha))
            {
                Item main; if (!bySha.TryGetValue(g.Key, out main)) continue;
                var dg = new DupeGroup { Exact = true }; dg.Items.Add(main); dg.Items.AddRange(g.Where(x => !string.Equals(x.P, main.P, StringComparison.OrdinalIgnoreCase)));
                if (dg.Items.Count > 1) groups.Add(dg);
            }
            // look-alikes: compare each photo with the ones taken up to two hours (1.3: or a day / a week) after it (bursts sit together in time)
            var list = items.Where(i => i.HasPh && i.Type != "video" && !i.NoDate).OrderBy(i => i.Taken).ToList();
            int cap = window > Window ? 400 : 80;
            var parent = new int[list.Count]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
            var last = new int[list.Count]; for (int i = 0; i < last.Length; i++) last[i] = i;   // 1.3: each set's newest; a set never spans more than the window (no chains of a week after a week)
            Func<int, int> find = null; find = x => { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1, seen = 0; j < list.Count && seen < cap && list[j].Taken - list[i].Taken <= window; j++, seen++)
                    if (Distance(list[i].Ph, list[j].Ph) <= maxDistance)
                    {
                        int a = find(i), b = find(j); if (a == b) continue;
                        int first = Math.Min(a, b), newest = Math.Max(last[a], last[b]);   // the root is always the set's oldest (sorted by time)
                        if (list[newest].Taken - list[first].Taken > window) continue;
                        parent[Math.Max(a, b)] = first; last[first] = newest;
                    }
            foreach (var g in Enumerable.Range(0, list.Count).GroupBy(find).Where(g => g.Count() > 1))
            {
                var dg = new DupeGroup { Exact = false }; dg.Items.AddRange(g.Select(k => list[k]).OrderBy(x => x.Taken));
                groups.Add(dg);
            }
            if (notDupes != null) groups.RemoveAll(g => notDupes.Contains(g.Key));
            return groups.OrderByDescending(g => g.Exact).ThenByDescending(g => g.Items.Max(i => i.Taken)).ToList();
        }

        // the one to keep by default: the most pixels, then the biggest file, then the one in the library's own month folders, then the oldest
        public static Item Best(DupeGroup g)
        {
            return g.Items.OrderByDescending(i => (long)i.W * i.H).ThenByDescending(i => i.Size).ThenBy(i => i.Album != null ? 1 : 0).ThenBy(i => i.Added).ThenBy(i => i.P, StringComparer.OrdinalIgnoreCase).First();
        }

        // ---- "Not duplicates": remembered in dupes.json (keys only: ids and paths inside the library)
        static string FilePath { get { return Path.Combine(Paths.Dir, "dupes.json"); } }
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public static HashSet<string> LoadNotDupes()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            try { if (File.Exists(FilePath)) foreach (var o in (System.Collections.ArrayList)js.Deserialize<Dictionary<string, object>>(File.ReadAllText(FilePath))["notDupes"]) { var s = o as string; if (s != null) set.Add(s); } } catch { }
            return set;
        }
        public static void SaveNotDupes(HashSet<string> set)
        {
            if (PhotosSettings.Frozen && !Paths.TestMode) return;
            try
            {
                Directory.CreateDirectory(Paths.Dir);
                File.WriteAllText(FilePath + ".tmp", js.Serialize(new Dictionary<string, object> { { "version", 1 }, { "notDupes", set.OrderBy(x => x, StringComparer.Ordinal).ToList() } }), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(FilePath + ".tmp", FilePath, null); else File.Move(FilePath + ".tmp", FilePath);
            }
            catch { }
        }
    }
}
