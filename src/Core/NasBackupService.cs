using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace DeskBox
{
    public class NasBackupConfig
    {
        public List<string> Sources = new List<string>();
        public string TargetRoot = "";
    }
    public class NasBackupProgress { public int Done; public int Total; public string Current = ""; }
    public class NasBackupResult { public bool Ok; public int Copied; public int Skipped; public string Message = ""; }

    /// <summary>NAS incremental backup (E225). Coexists with DataBackupService.
    /// Incremental by SHA-256 hash diff; manifest checkpoint after each file
    /// enables pause/resume and offline continuation; versioned copies are
    /// kept; deletions NEVER propagate in either direction.</summary>
    public static class NasBackupService
    {
        private static string HashFile(string path)
        {
            try
            {
                using (var sha = SHA256.Create())
                using (var fs = File.OpenRead(path))
                    return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
            }
            catch (Exception ex) { AppLog.Write("NasBackup", "hash", AppLog.Redact(ex.Message)); return ""; }
        }
        private static string ManifestPath(string target) { return Path.Combine(target, "nas-manifest.txt"); }
        private static Dictionary<string, string> LoadManifest(string target)
        {
            var map = new Dictionary<string, string>();
            var p = ManifestPath(target);
            try
            {
            if (!File.Exists(p)) return map;
            foreach (var line in File.ReadAllLines(p))
            {
                var parts = line.Split(new[] { '|' }, 2);
                if (parts.Length == 2) map[parts[1]] = parts[0];
            }
            }
            catch (Exception ex) { AppLog.Write("NasBackup", "manifest", AppLog.Redact(ex.Message)); }
            return map;
        }
        private static void SaveManifest(string target, Dictionary<string, string> map)
        {
            try
            {
                // E454 alignment: locked-head atomic save (Contracts Json.SaveTextAtomic)
                // prevails over the cumulative hand-rolled tmp/replace.
                var lines = map.OrderBy(k => k.Key).Select(k => k.Value + "|" + k.Key).ToArray();
                Core.Json.SaveTextAtomic(ManifestPath(target),
                    lines.Length == 0 ? "" : string.Join("\n", lines) + "\n");
            }
            catch (Exception ex) { AppLog.Write("NasBackup", "manifest", AppLog.Redact(ex.Message)); }
        }
        public static NasBackupResult Run(NasBackupConfig cfg, CancellationToken ct, Action<NasBackupProgress> progress)
        {
            var result = new NasBackupResult { Ok = true };
            try
            {
                var manifest = LoadManifest(cfg.TargetRoot);
                var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
                var files = new List<Tuple<string, string>>();
                foreach (var src in cfg.Sources)
                    foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                        files.Add(Tuple.Create(f, Path.Combine(Path.GetFileName(src.TrimEnd('\\', '/')),
                            f.Substring(src.TrimEnd('\\', '/').Length).TrimStart('\\', '/'))));
                int done = 0;
                foreach (var item in files)
                {
                    if (ct.IsCancellationRequested) { result.Message = "paused"; SaveManifest(cfg.TargetRoot, manifest); return result; }
                    var hash = HashFile(item.Item1);
                    string known;
                    if (manifest.TryGetValue(item.Item2, out known) && known == hash) { result.Skipped++; }
                    else
                    {
                        var current = Path.Combine(cfg.TargetRoot, "current", item.Item2);
                        if (File.Exists(current) && known != null && HashFile(current) != known)
                        {
                            // Conflict: target changed independently; keep both versions.
                            var conflict = Path.Combine(cfg.TargetRoot, "conflicts", stamp, item.Item2);
                            try
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(conflict));
                                File.Copy(current, conflict, true);
                            }
                            catch (Exception ex) { AppLog.Write("warn", "NasBackup", AppLog.Redact(ex.Message)); }
                        }
                        var versioned = Path.Combine(cfg.TargetRoot, "versions", stamp, item.Item2);
                        Directory.CreateDirectory(Path.GetDirectoryName(versioned));
                        Directory.CreateDirectory(Path.GetDirectoryName(current));
                        File.Copy(item.Item1, versioned, true);
                        File.Copy(item.Item1, current, true);
                        manifest[item.Item2] = hash;
                        SaveManifest(cfg.TargetRoot, manifest); // checkpoint: resume-safe
                        result.Copied++;
                    }
                    done++;
                    if (progress != null) progress(new NasBackupProgress { Done = done, Total = files.Count, Current = item.Item2 });
                }
                // Deletions are intentionally never propagated to the target.
                result.Message = "done";
            }
            catch (Exception ex) { result.Ok = false; result.Message = AppLog.Redact(ex.Message); }
            return result;
        }
        public static NasBackupResult Restore(string targetRoot, string relativeOrNull, string destRoot, string versionOrNull)
        {
            var result = new NasBackupResult { Ok = true };
            try
            {
                var baseDir = versionOrNull == null ? Path.Combine(targetRoot, "current")
                    : Path.Combine(targetRoot, "versions", versionOrNull);
                var files = relativeOrNull == null
                    ? Directory.GetFiles(baseDir, "*", SearchOption.AllDirectories)
                    : new[] { Path.Combine(baseDir, relativeOrNull) };
                foreach (var f in files)
                {
                    var rel = f.Substring(baseDir.Length).TrimStart('\\', '/');
                    var dest = Path.Combine(destRoot, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Copy(f, dest, true);
                    result.Copied++;
                }
                // Restoring never deletes destination files absent from backup.
            }
            catch (Exception ex) { result.Ok = false; result.Message = AppLog.Redact(ex.Message); }
            return result;
        }
    }
}
