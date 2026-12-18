using System;
using System.IO;
using System.Text;

namespace ModbusScanner
{
    // Scriere sigură a fișierelor programului (setări, liste, șabloane, registrele simulate):
    // întâi în <fișier>.tmp, scris până pe disc, apoi .tmp înlocuiește originalul.
    // O cădere de tensiune în timpul scrierii lasă fie fișierul vechi, fie pe cel nou – niciodată unul gol sau pe jumătate.
    // Pentru fișierele din folderul programului se păstrează și versiunea anterioară, în „Copii de rezervă”.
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
                    // File.Replace nu merge pe toate discurile (FAT, unele share-uri de rețea): varianta simplă
                    File.Copy(tmp, path, true);
                    try { File.Delete(tmp); } catch { }
                }
            }
            else File.Move(tmp, path);
        }

        // copia de rezervă stă în %APPDATA%\BlueModbusScanner\Copii de rezervă\, cu aceeași structură de foldere;
        // fișierele salvate de utilizator în altă parte (ex. pe Desktop) nu primesc copie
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

        // fișierul din care merită citit: originalul dacă e întreg; altfel .tmp rămas de la o scriere întreruptă,
        // altfel copia de rezervă. null dacă nu există nimic.
        public static string ResolveForRead(string path)
        {
            if (Usable(path)) return path;
            if (Usable(path + ".tmp")) return path + ".tmp";
            var bak = BackupPath(path);
            if (bak != null && Usable(bak)) return bak;
            return File.Exists(path) ? path : null;
        }

        // un fișier tăiat de o cădere de tensiune are adesea mărimea corectă, dar e plin de zerouri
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
