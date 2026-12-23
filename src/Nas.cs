// Hallow Photos - Copy to NAS: mirrors the library into a folder you pick (a NAS share like \\nas\photos, another drive...). Copies only:
// a file is written under a temporary name, checked (same size and SHA-256 as the library's), then given its real name - and never over
// a different file that's already there (that one is left alone and counted as a clash). Nothing on the NAS is ever deleted. Only if you
// turn on "Mirror removals" (with a warning) are the NAS copies of items you removed from the library moved into "Hallow Photos removed"
// on the NAS - and only copies Hallow Photos made itself (nas.json lists them). When the NAS can't be reached it tries again later.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace HallowPhotos
{
    public class NasResult
    {
        public string State = "off";   // off / ok / offline / error
        public int Copied, Pending, Clashes, Moved, Total; public string Message;
        public DateTime When = DateTime.Now;
    }

    public static class Nas
    {
        public const string RemovedFolder = "Hallow Photos removed";
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static string ManifestFile { get { return Path.Combine(Paths.Dir, "nas.json"); } }

        // the files Hallow Photos itself copied to this NAS folder (paths inside the library)
        public static HashSet<string> Copied(string nasDir) { return Read(nasDir, "copied"); }
        // ... and the ones that were there already (the same size): on the NAS, but never Hallow Photos' to move
        public static HashSet<string> Found(string nasDir) { return Read(nasDir, "found"); }
        static HashSet<string> Read(string nasDir, string key)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(ManifestFile)) return set;
                var m = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(ManifestFile));
                if (!string.Equals(m["dir"] as string, nasDir, StringComparison.OrdinalIgnoreCase) || !m.ContainsKey(key)) return set;
                foreach (var o in (System.Collections.ArrayList)m[key]) set.Add((string)o);
            }
            catch { }
            return set;
        }
        static void SaveCopied(string nasDir, HashSet<string> set, HashSet<string> found)
        {
            try
            {
                Directory.CreateDirectory(Paths.Dir);
                File.WriteAllText(ManifestFile + ".tmp", js.Serialize(new Dictionary<string, object> { { "dir", nasDir }, { "copied", set.OrderBy(x => x).ToList() }, { "found", found.OrderBy(x => x).ToList() } }));
                if (File.Exists(ManifestFile)) File.Replace(ManifestFile + ".tmp", ManifestFile, null); else File.Move(ManifestFile + ".tmp", ManifestFile);
            }
            catch { }
        }
        public static int PendingCount(Library lib, string nasDir) { if (string.IsNullOrWhiteSpace(nasDir)) return 0; var c = Copied(nasDir); var f = Found(nasDir); return lib.Index.Snapshot().Count(i => !c.Contains(i.P) && !f.Contains(i.P)); }

        public static bool Reachable(string nasDir)
        {
            try
            {
                if (Directory.Exists(nasDir)) return true;
                var parent = Path.GetDirectoryName(nasDir.TrimEnd('\\'));
                return parent != null && Directory.Exists(parent);   // the share is there; the folder is made on the first copy
            }
            catch { return false; }
        }

        public static NasResult Run(Library lib, string nasDir, bool mirrorRemovals, Func<bool> stop = null, Action<int, int> progress = null)
        {
            var r = new NasResult();
            if (string.IsNullOrWhiteSpace(nasDir)) return r;
            nasDir = nasDir.Trim().TrimEnd('\\');
            var items = lib.Index.Snapshot(); r.Total = items.Count;
            var copied = Copied(nasDir); var found = Found(nasDir);
            r.Pending = items.Count(i => !copied.Contains(i.P) && !found.Contains(i.P));
            if (!Reachable(nasDir)) { r.State = "offline"; r.Message = "The NAS folder can't be reached - trying again later"; return r; }
            try { Directory.CreateDirectory(nasDir); } catch (Exception e) { r.State = "offline"; r.Message = e.Message; return r; }
            int n = 0;
            foreach (var it in items)
            {
                if (stop != null && stop()) break;
                n++; if (progress != null) progress(n, items.Count);
                var dest = Path.Combine(nasDir, it.P);
                try
                {
                    if (File.Exists(dest))
                    {
                        if (new FileInfo(dest).Length == it.Size) { if (!copied.Contains(it.P) && found.Add(it.P)) r.Pending--; continue; }   // already there (ours, or the same file put there before)
                        r.Clashes++; continue;   // a different file with this name: never written over
                    }
                    var src = lib.Index.Full(it); if (!File.Exists(src)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    var tmp = Path.Combine(Path.GetDirectoryName(dest), ".hallow-copy-" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".part");
                    try
                    {
                        File.Copy(src, tmp, false);
                        if (new FileInfo(tmp).Length != it.Size || Library.Hash(tmp) != it.Sha) { File.Delete(tmp); r.State = "error"; r.Message = "A copy didn't match - it will be copied again"; continue; }
                        if (File.Exists(dest)) { File.Delete(tmp); r.Clashes++; continue; }
                        File.Move(tmp, dest);
                        try { File.SetLastWriteTimeUtc(dest, File.GetLastWriteTimeUtc(src)); } catch { }
                    }
                    catch { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } throw; }   // only ever our own half-written copy
                    copied.Add(it.P); r.Copied++; r.Pending--;
                }
                catch (IOException e)
                {
                    if (!Reachable(nasDir)) { r.State = "offline"; r.Message = "The NAS went away - trying again later"; SaveCopied(nasDir, copied, found); return r; }
                    r.State = "error"; r.Message = e.Message;
                }
                catch (UnauthorizedAccessException e) { r.State = "error"; r.Message = e.Message; }
            }
            if (mirrorRemovals)
            {
                var have = new HashSet<string>(items.Select(i => i.P), StringComparer.OrdinalIgnoreCase);
                have.UnionWith(lib.Trash.Paths());   // 1.2: in Trash for now (restorable) - its NAS copy waits until Trash is emptied
                var stamp = DateTime.Now.ToString("yyyy-MM-dd");
                foreach (var rel in copied.Where(p => !have.Contains(p)).ToList())
                {
                    try
                    {
                        var f = Path.Combine(nasDir, rel);
                        if (File.Exists(f))
                        {
                            var to = Path.Combine(nasDir, RemovedFolder, stamp, rel); Directory.CreateDirectory(Path.GetDirectoryName(to));
                            File.Move(f, Library.Unique(Path.GetDirectoryName(to), Path.GetFileName(to))); r.Moved++;
                        }
                        copied.Remove(rel);
                    }
                    catch { }
                }
            }
            var inLib = new HashSet<string>(items.Select(i => i.P), StringComparer.OrdinalIgnoreCase); found.RemoveWhere(p => !inLib.Contains(p));
            SaveCopied(nasDir, copied, found);
            if (r.State == "off") r.State = "ok";
            return r;
        }
    }
}
