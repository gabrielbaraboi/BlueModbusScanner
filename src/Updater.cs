using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ModbusScanner
{
    // 1.19: actualizarea din program, fără interfață (fereastra e în MainForm.Update.cs).
    // Fiecare release de pe GitHub are lângă programe un fișier mic, actualizare.txt:
    //     versiune=1.19.0
    //     data=22 decembrie 2026
    //     nou=o noutate            (câte un rând pentru fiecare)
    //     instalare=nume|mărime|sha256      (installer-ul)
    //     portabil=nume|mărime|sha256       (exe, manual, citește-mă: varianta fără installer)
    // Se citește de la o adresă fixă, fără cont și fără date trimise. Un fișier descărcat se folosește numai dacă
    // mărimea și SHA-256 sunt cele din listă.
    class UpdateFile { public string Name, Sha; public long Size; }

    class UpdateInfo
    {
        public Version Ver; public string Date = "";
        public readonly List<string> News = new List<string>();
        public UpdateFile Setup;
        public readonly List<UpdateFile> Portable = new List<UpdateFile>();
        public string Text;

        public string VerText { get { return Ver.Major + "." + Ver.Minor + "." + Ver.Build; } }

        public static UpdateInfo Parse(string text)
        {
            var u = new UpdateInfo { Text = text };
            foreach (var raw in (text ?? "").TrimStart('\uFEFF').Split('\n'))
            {
                var line = raw.Trim(); int eq = line.IndexOf('=');
                if (eq < 1) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                if (k == "versiune")
                {
                    if (!Regex.IsMatch(v, @"^\d{1,4}\.\d{1,4}\.\d{1,4}$")) throw new FormatException("versiune greșită în lista de actualizare");
                    u.Ver = new Version(v);
                }
                else if (k == "data") u.Date = v;
                else if (k == "nou") u.News.Add(v);
                else if (k == "instalare") u.Setup = ParseFile(v);
                else if (k == "portabil") u.Portable.Add(ParseFile(v));
            }
            if (u.Ver == null || u.Setup == null || !u.Portable.Exists(f => f.Name == Updater.ExeName)) throw new FormatException("lista de actualizare e incompletă");
            return u;
        }

        static UpdateFile ParseFile(string v)
        {
            var p = v.Split('|'); long n;
            // numele nu poate conține un drum: fișierul ajunge doar în folderul nostru
            if (p.Length != 3 || !Regex.IsMatch(p[0], @"^[A-Za-z0-9][A-Za-z0-9._\-]{0,99}$") || !Regex.IsMatch(p[2], "^[0-9a-fA-F]{64}$")
                || !long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < 1 || n > 200L * 1024 * 1024)
                throw new FormatException("fișier greșit în lista de actualizare");
            return new UpdateFile { Name = p[0], Size = n, Sha = p[2].ToLowerInvariant() };
        }
    }

    static class Updater
    {
        public const string ExeName = "BlueModbusScanner.exe", AfterArg = "--dupa-actualizare", OldExt = ".vechi";
        const string GitHub = "https://github.com/gabrielbaraboi/BlueModbusScanner-releases/releases";
        internal static string Base = GitHub;   // testele pun aici un server local

        public static bool Auto = true;         // caută singur, o dată pe zi

        public static string PageOf(UpdateInfo u) { return u == null ? GitHub : GitHub + "/tag/v" + u.VerText; }
        public static Version Current { get { var v = typeof(Updater).Assembly.GetName().Version; return new Version(v.Major, v.Minor, v.Build); } }
        public static string BaseDir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static bool Installed { get { return File.Exists(Path.Combine(BaseDir, "Dezinstalare.exe")); } }
        public static string TempDir { get { return Path.Combine(Path.GetTempPath(), "BlueModbusScanner_actualizare"); } }

        // ---------- rețea (pe fir separat) ----------

        static HttpWebRequest Request(string url)
        {
            // TLS 1.2 (GitHub nu primește altceva); .NET 4.0 nu are numele în enum
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
            catch (NotSupportedException) { throw new WebException("Windows-ul acesta nu are TLS 1.2. Descarcă versiunea nouă din browser."); }
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "BlueModbusScanner/" + Current; r.Timeout = 15000; r.ReadWriteTimeout = 20000; r.AllowAutoRedirect = true;
            r.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            if (r.Proxy != null) r.Proxy.Credentials = CredentialCache.DefaultCredentials;
            return r;
        }

        static HttpWebResponse Open(string url)
        {
            var r = (HttpWebResponse)Request(url).GetResponse();
            if (url.StartsWith("https:", StringComparison.Ordinal) && r.ResponseUri.Scheme != "https") { r.Close(); throw new WebException("adresa de descărcare nu e sigură (https)"); }
            return r;
        }

        // ultima versiune publicată; null dacă nu există încă niciuna
        public static UpdateInfo Fetch()
        {
            try
            {
                using (var r = Open(Base + "/latest/download/actualizare.txt"))
                using (var s = r.GetResponseStream())
                {
                    var ms = new MemoryStream(); var buf = new byte[8192]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > 256 * 1024) throw new FormatException("lista de actualizare e prea mare"); }
                    return UpdateInfo.Parse(Encoding.UTF8.GetString(ms.ToArray()));
                }
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) return null;
                throw;
            }
        }

        public static string Explain(Exception ex)
        {
            var w = ex as WebException;
            if (w == null) return ex.Message;
            var r = w.Response as HttpWebResponse;
            if (r != null) return "serverul a răspuns cu " + (int)r.StatusCode;
            switch (w.Status)
            {
                case WebExceptionStatus.NameResolutionFailure: case WebExceptionStatus.ProxyNameResolutionFailure: case WebExceptionStatus.ConnectFailure: return "nu ajung la GitHub (nu e internet sau e blocat)";
                case WebExceptionStatus.Timeout: return "GitHub nu răspunde";
                case WebExceptionStatus.TrustFailure: case WebExceptionStatus.SecureChannelFailure: return "conexiunea sigură cu GitHub nu s-a putut face (proxy sau TLS 1.2 lipsă)";
                case WebExceptionStatus.RequestCanceled: return "oprit";
            }
            return w.Message;
        }

        // fișierele de care are nevoie varianta de față
        public static List<UpdateFile> Needed(UpdateInfo u, bool installed) { return installed ? new List<UpdateFile> { u.Setup } : u.Portable; }

        public static string SizeText(IEnumerable<UpdateFile> l) { long n = 0; foreach (var f in l) n += f.Size; return (n / 1048576.0).ToString("0.0", CultureInfo.GetCultureInfo("ro-RO")) + " MB"; }

        // progress: 0…1; întoarce false = oprit de utilizator
        public static void Download(UpdateInfo u, List<UpdateFile> files, string dir, Func<double, bool> progress)
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            long all = 0, done = 0; foreach (var f in files) all += f.Size;
            foreach (var f in files)
            {
                var path = Path.Combine(dir, f.Name); long got = 0;
                using (var r = Open(Base + "/download/v" + u.VerText + "/" + f.Name))
                using (var s = r.GetResponseStream())
                using (var o = File.Create(path))
                {
                    var buf = new byte[32768]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        o.Write(buf, 0, n); got += n; done += n;
                        if (got > f.Size) break;
                        if (!progress((double)done / all)) throw new WebException("oprit", WebExceptionStatus.RequestCanceled);
                    }
                }
                if (!Check(path, f)) throw new IOException("fișierul descărcat (" + f.Name + ") nu e întreg sau a fost schimbat; nu l-am folosit");
            }
        }

        public static bool Check(string path, UpdateFile f)
        {
            if (!File.Exists(path) || new FileInfo(path).Length != f.Size) return false;
            using (var h = SHA256.Create())
            using (var s = File.OpenRead(path))
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant() == f.Sha;
        }

        // ---------- instalarea ----------

        // Alte ferestre ale programului (altă listă, alt COM): exe-ul e același fișier, trebuie închise întâi.
        internal static Func<int> OtherWindows = () =>
        {
            int n = 0; var me = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcessesByName(me.ProcessName))
            {
                try { if (p.Id != me.Id && string.Equals(p.MainModule.FileName, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) n++; }
                catch { }
            }
            return n;
        };

        // Varianta portabilă: Windows lasă redenumirea unui exe care rulează, deci vechiul devine „.vechi” și cel nou îi ia locul.
        // Merge totul sau nimic: la prima eroare se pun la loc fișierele vechi.
        public static void ReplacePortable(UpdateInfo u, string from, string to, string exeName)
        {
            var done = new List<string>();
            try
            {
                foreach (var f in u.Portable)
                {
                    var src = Path.Combine(from, f.Name);
                    if (!Check(src, f)) throw new IOException("fișierul descărcat (" + f.Name + ") nu mai e întreg");
                    var dst = Path.Combine(to, f.Name == ExeName ? exeName : f.Name);
                    if (File.Exists(dst + OldExt)) File.Delete(dst + OldExt);
                    if (File.Exists(dst))
                    {
                        try { File.Move(dst, dst + OldExt); }
                        catch (IOException) { throw new IOException(f.Name + " e deschis în alt program. Închide-l și încearcă din nou."); }
                    }
                    done.Add(dst);
                    File.Copy(src, dst, false);
                }
            }
            catch (Exception ex)
            {
                done.Reverse();
                foreach (var dst in done)
                    try { if (File.Exists(dst)) File.Delete(dst); if (File.Exists(dst + OldExt)) File.Move(dst + OldExt, dst); } catch { }
                if (ex is UnauthorizedAccessException) throw new IOException("nu am voie să scriu în folderul programului (" + to + ")");
                throw;
            }
        }

        internal static Action<string, string> Start = (file, args) => Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false });

        // pornește înlocuirea; după ea programul trebuie închis imediat
        public static void Apply(UpdateInfo u, string dir, bool installed)
        {
            if (installed)
            {
                var setup = Path.Combine(dir, u.Setup.Name);
                if (!Check(setup, u.Setup)) throw new IOException("installer-ul descărcat nu mai e întreg");
                Start(setup, "/S /UPDATE");   // așteaptă închiderea programului, instalează și îl pornește din nou
            }
            else
            {
                var exe = Application.ExecutablePath;
                ReplacePortable(u, dir, Path.GetDirectoryName(exe), Path.GetFileName(exe));
                Start(exe, AfterArg + " " + Process.GetCurrentProcess().Id);
            }
        }

        // la pornirea de după actualizare: așteaptă ieșirea celui vechi, apoi șterge ce a rămas
        public static void AfterRestart(string[] args)
        {
            int pid;
            if (args.Length > 1 && int.TryParse(args[1], out pid) && pid > 0)
                try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(30000); } catch { }
            CleanUp();
        }

        public static void CleanUp()
        {
            for (int i = 0; i < 10; i++)
            {
                bool left = false;
                try { foreach (var f in Directory.GetFiles(BaseDir, "*" + OldExt)) try { if (IsOurs(f)) File.Delete(f); } catch { left = true; } } catch { }
                if (!left) break;
                System.Threading.Thread.Sleep(200);
            }
            try { if (Directory.Exists(TempDir)) Directory.Delete(TempDir, true); } catch { }   // installer-ul poate fi încă deschis: se șterge data viitoare
        }

        // doar copiile făcute de noi
        static bool IsOurs(string f)
        {
            var n = Path.GetFileNameWithoutExtension(f);
            return n == Path.GetFileName(Application.ExecutablePath) || n == AboutForm.ManualFile || n == "CITESTE.txt";
        }
    }
}
