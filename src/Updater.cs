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
    // 1.19: updating from the application, without UI (the window is in MainForm.Update.cs).
    // Every GitHub release has a small file next to the programs, actualizare.txt (the names are fixed: 1.19 reads them):
    //     versiune=1.20.0
    //     data=22 decembrie 2026   /   date=22 December 2026
    //     nou=what is new, in Romanian   /   new=what is new, in English   (one line for each)
    //     instalare=name|size|sha256      (the installer)
    //     portabil=name|size|sha256       (exe, manual, readme: the variant without an installer)
    // Read from a fixed address, without an account and without sending data. A downloaded file is used only if
    // its size and SHA-256 are the ones in the list.
    class UpdateFile { public string Name, Sha; public long Size; }

    class UpdateInfo
    {
        public Version Ver; public string Date { get { return Lang.Code == "ro" ? (dateRo.Length > 0 ? dateRo : dateEn) : (dateEn.Length > 0 ? dateEn : dateRo); } }
        public readonly List<string> NewsRo = new List<string>(), NewsEn = new List<string>(); string dateEn = "", dateRo = "";
        // each language falls back to the other one
        public List<string> News { get { bool ro = Lang.Code == "ro" ? NewsRo.Count > 0 : NewsEn.Count == 0; return ro ? NewsRo : NewsEn; } }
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
                    if (!Regex.IsMatch(v, @"^\d{1,4}\.\d{1,4}\.\d{1,4}$")) throw new FormatException(Lang.T("wrong version in the update list"));
                    u.Ver = new Version(v);
                }
                else if (k == "data") u.dateRo = v;
                else if (k == "date") u.dateEn = v;
                else if (k == "nou") u.NewsRo.Add(v);
                else if (k == "new") u.NewsEn.Add(v);
                else if (k == "instalare") u.Setup = ParseFile(v);
                else if (k == "portabil") u.Portable.Add(ParseFile(v));
            }
            if (u.Ver == null || u.Setup == null || !u.Portable.Exists(f => f.Name == Updater.ExeName)) throw new FormatException(Lang.T("the update list is incomplete"));
            return u;
        }

        static UpdateFile ParseFile(string v)
        {
            var p = v.Split('|'); long n;
            // the name cannot contain a path: the file lands only in our folder
            if (p.Length != 3 || !Regex.IsMatch(p[0], @"^[A-Za-z0-9][A-Za-z0-9._\-]{0,99}$") || !Regex.IsMatch(p[2], "^[0-9a-fA-F]{64}$")
                || !long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < 1 || n > 200L * 1024 * 1024)
                throw new FormatException(Lang.T("wrong file in the update list"));
            return new UpdateFile { Name = p[0], Size = n, Sha = p[2].ToLowerInvariant() };
        }
    }

    static class Updater
    {
        public const string ExeName = "BlueModbusScanner.exe", AfterArg = "--dupa-actualizare", OldExt = ".vechi", RestartArg = "--restart";
        const string GitHub = "https://github.com/gabrielbaraboi/BlueModbusScanner/releases";
        internal static string Base = GitHub;   // tests put a local server here

        public static bool Auto = true;         // checks by itself, once a day

        public static string PageOf(UpdateInfo u) { return u == null ? GitHub : GitHub + "/tag/v" + u.VerText; }
        public static Version Current { get { var v = typeof(Updater).Assembly.GetName().Version; return new Version(v.Major, v.Minor, v.Build); } }
        public static string BaseDir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static bool Installed { get { return File.Exists(Path.Combine(BaseDir, "Dezinstalare.exe")); } }
        public static string TempDir { get { return Path.Combine(Path.GetTempPath(), "BlueModbusScanner_actualizare"); } }

        // ---------- network (on a separate thread) ----------

        static HttpWebRequest Request(string url)
        {
            // TLS 1.2 (GitHub accepts nothing older); .NET 4.0 does not have the name in the enum
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
            catch (NotSupportedException) { throw new WebException(Lang.T("This Windows does not have TLS 1.2. Download the new version from a browser.")); }
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "BlueModbusScanner/" + Current; r.Timeout = 15000; r.ReadWriteTimeout = 20000; r.AllowAutoRedirect = true;
            r.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            if (r.Proxy != null) r.Proxy.Credentials = CredentialCache.DefaultCredentials;
            return r;
        }

        static HttpWebResponse Open(string url)
        {
            var r = (HttpWebResponse)Request(url).GetResponse();
            if (url.StartsWith("https:", StringComparison.Ordinal) && r.ResponseUri.Scheme != "https") { r.Close(); throw new WebException(Lang.T("the download address is not secure (https)")); }
            return r;
        }

        // a small file, with a size limit (device library)
        internal static byte[] GetBytes(string url, int max)
        {
            using (var r = Open(url))
            using (var s = r.GetResponseStream())
            {
                var ms = new MemoryStream(); var buf = new byte[8192]; int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > max) throw new WebException(Lang.T("the file is too large")); }
                return ms.ToArray();
            }
        }

        // the last published version; null if there is none yet
        public static UpdateInfo Fetch()
        {
            try
            {
                using (var r = Open(Base + "/latest/download/actualizare.txt"))
                using (var s = r.GetResponseStream())
                {
                    var ms = new MemoryStream(); var buf = new byte[8192]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > 256 * 1024) throw new FormatException(Lang.T("the update list is too large")); }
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
            if (r != null) return Lang.T("the server answered with ") + (int)r.StatusCode;
            switch (w.Status)
            {
                case WebExceptionStatus.NameResolutionFailure: case WebExceptionStatus.ProxyNameResolutionFailure: case WebExceptionStatus.ConnectFailure: return Lang.T("GitHub cannot be reached (no internet or it is blocked)");
                case WebExceptionStatus.Timeout: return Lang.T("GitHub does not respond");
                case WebExceptionStatus.TrustFailure: case WebExceptionStatus.SecureChannelFailure: return Lang.T("the secure connection to GitHub failed (proxy or missing TLS 1.2)");
                case WebExceptionStatus.RequestCanceled: return "oprit";
            }
            return w.Message;
        }

        // the files needed by the current variant
        public static List<UpdateFile> Needed(UpdateInfo u, bool installed) { return installed ? new List<UpdateFile> { u.Setup } : u.Portable; }

        public static string SizeText(IEnumerable<UpdateFile> l) { long n = 0; foreach (var f in l) n += f.Size; return (n / 1048576.0).ToString("0.0", CultureInfo.GetCultureInfo("ro-RO")) + " MB"; }

        // progress: 0…1; returns false = stopped by the user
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
                if (!Check(path, f)) throw new IOException(Lang.T("the downloaded file (") + f.Name + Lang.T(") is incomplete or was changed; it was not used"));
            }
        }

        public static bool Check(string path, UpdateFile f)
        {
            if (!File.Exists(path) || new FileInfo(path).Length != f.Size) return false;
            using (var h = SHA256.Create())
            using (var s = File.OpenRead(path))
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant() == f.Sha;
        }

        // ---------- installing ----------

        // Other windows of the application (another list, another COM): the exe is the same file, they must be closed first.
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

        // Portable variant: Windows allows renaming a running exe, so the old one becomes “.vechi” and the new one takes its place.
        // All or nothing: at the first error the old files are put back.
        public static void ReplacePortable(UpdateInfo u, string from, string to, string exeName)
        {
            var done = new List<string>();
            try
            {
                foreach (var f in u.Portable)
                {
                    var src = Path.Combine(from, f.Name);
                    if (!Check(src, f)) throw new IOException(Lang.T("the downloaded file (") + f.Name + Lang.T(") is no longer complete"));
                    var dst = Path.Combine(to, f.Name == ExeName ? exeName : f.Name);
                    if (File.Exists(dst + OldExt)) File.Delete(dst + OldExt);
                    if (File.Exists(dst))
                    {
                        try { File.Move(dst, dst + OldExt); }
                        catch (IOException) { throw new IOException(f.Name + Lang.T(" is open in another application. Close it and try again.")); }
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
                if (ex is UnauthorizedAccessException) throw new IOException(Lang.T("no permission to write in the application folder (") + to + ")");
                throw;
            }
        }

        internal static Action<string, string> Start = (file, args) => Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false });

        // starts the replacement; the application must be closed right after
        public static void Apply(UpdateInfo u, string dir, bool installed)
        {
            if (installed)
            {
                var setup = Path.Combine(dir, u.Setup.Name);
                if (!Check(setup, u.Setup)) throw new IOException(Lang.T("the downloaded installer is no longer complete"));
                Start(setup, "/S /UPDATE");   // waits for the application to close, installs and starts it again
            }
            else
            {
                var exe = Application.ExecutablePath;
                ReplacePortable(u, dir, Path.GetDirectoryName(exe), Path.GetFileName(exe));
                Start(exe, AfterArg + " " + Process.GetCurrentProcess().Id);
            }
        }

        // at the start after an update: waits for the old one to exit, then deletes what is left
        public static void AfterRestart(string[] args)
        {
            WaitForOld(args);
            CleanUp();
        }

        public static void WaitForOld(string[] args)
        {
            int pid;
            if (args.Length > 1 && int.TryParse(args[1], out pid) && pid > 0)
                try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(30000); } catch { }
        }

        // same program, new process (e.g. after changing the language); the caller closes this one
        public static void Restart() { Start(Application.ExecutablePath, RestartArg + " " + Process.GetCurrentProcess().Id); }

        public static void CleanUp()
        {
            for (int i = 0; i < 10; i++)
            {
                bool left = false;
                try { foreach (var f in Directory.GetFiles(BaseDir, "*" + OldExt)) try { if (IsOurs(f)) File.Delete(f); } catch { left = true; } } catch { }
                if (!left) break;
                System.Threading.Thread.Sleep(200);
            }
            try { if (Directory.Exists(TempDir)) Directory.Delete(TempDir, true); } catch { }   // the installer may still be open: deleted next time
        }

        // only the copies made by us
        static bool IsOurs(string f)
        {
            var n = Path.GetFileNameWithoutExtension(f);
            return n == Path.GetFileName(Application.ExecutablePath) || n == AboutForm.ManualFile || n == "CITESTE.txt" || n == "README.txt";
        }
    }
}
