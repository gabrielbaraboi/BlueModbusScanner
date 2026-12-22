using System;
using System.IO;
using System.Text;

namespace ModbusScanner
{
    // Safe writing of the application's files (settings, lists, templates, simulated registers):
    // first to <file>.tmp, flushed to disk, then .tmp replaces the original.
    // A power failure during the write leaves either the old file or the new one – never an empty or half-written one.
    // For files in the application's folder the previous version is kept too, in “Copii de rezervă” (backup copies).
    static class SafeFile
    {
        public const string BackupFolder = "Copii de rezervă";

        public static void WriteAllText(string path, string text, Encoding enc)
        {
            path = Path.GetFullPath(path);
            string tmp = path + ".tmp";
            var pre = enc.GetPreamble();
            var body = enc.GetBytes(text ?? "");
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fs.Write(pre, 0, pre.Length);
                fs.Write(body, 0, body.Length);
                fs.Flush(true);
            }
            if (File.Exists(path))
            {
                var bak = BackupPath(path);
                if (bak != null)
                    try { Directory.CreateDirectory(Path.GetDirectoryName(bak)); File.Copy(path, bak, true); } catch { }
                try { File.Replace(tmp, path, null, true); }
                catch
                {
                    // File.Replace does not work on all disks (FAT, some network shares): the simple way
                    File.Copy(tmp, path, true);
                    try { File.Delete(tmp); } catch { }
                }
            }
            else File.Move(tmp, path);
        }

        // the backup copy is in %APPDATA%\BlueModbusScanner\Copii de rezervă\, with the same folder structure;
        // files saved by the user elsewhere (e.g. on the Desktop) get no copy
        public static string BackupPath(string path)
        {
            try
            {
                var root = Path.GetFullPath(Program.DataDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var full = Path.GetFullPath(path);
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
                var rel = full.Substring(root.Length);
                if (rel.StartsWith(BackupFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
                return Path.Combine(Path.Combine(root, BackupFolder), rel + ".bak");
            }
            catch { return null; }
        }

        // the file worth reading: the original if it is intact; otherwise the .tmp left by an interrupted write,
        // otherwise the backup copy. null if there is nothing.
        public static string ResolveForRead(string path)
        {
            if (Usable(path)) return path;
            if (Usable(path + ".tmp")) return path + ".tmp";
            var bak = BackupPath(path);
            if (bak != null && Usable(bak)) return bak;
            return File.Exists(path) ? path : null;
        }

        // a file cut by a power failure often has the right size but is full of zeros
        static bool Usable(string p)
        {
            try
            {
                if (!File.Exists(p)) return false;
                using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length == 0) return false;
                    var b = new byte[Math.Min(16, (int)fs.Length)];
                    int n = fs.Read(b, 0, b.Length);
                    for (int i = 0; i < n; i++) if (b[i] != 0) return true;
                    return false;
                }
            }
            catch { return false; }
        }
    }
}
