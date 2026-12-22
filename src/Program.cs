using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("BlueModbus Scanner")]
[assembly: System.Reflection.AssemblyProduct("BlueModbus Scanner")]
[assembly: System.Reflection.AssemblyDescription("Unealtă de test Modbus RTU / TCP – citire, scriere, căutare, decodare, import / export, simulator slave")]
[assembly: System.Reflection.AssemblyCompany("Gabriel Baraboi")]
[assembly: System.Reflection.AssemblyCopyright("© 2026 Gabriel Baraboi")]
[assembly: System.Reflection.AssemblyVersion("1.19.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.19.1.0")]

namespace ModbusScanner
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        // 1 = fereastra principală; 2, 3… = ferestre în plus, cu setările și lista lor (vezi SingleInstance)
        public static int Window = 1;
        public static string WindowSuffix { get { return Window <= 1 ? "" : "_" + Window; } }

        public static string DataDir
        {
            get
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var d = Path.Combine(root, "BlueModbusScanner");
                if (!Directory.Exists(d))
                {
                    try
                    {
                        Directory.CreateDirectory(d);
                        // programul se numea "Modbus Scanner": preluăm setările și listele vechi
                        var old = Path.Combine(root, "ModbusScanner");
                        if (Directory.Exists(old))
                            foreach (var f in Directory.GetFiles(old))
                                File.Copy(f, Path.Combine(d, Path.GetFileName(f)), false);
                    }
                    catch { }
                }
                return d;
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Report(e.ExceptionObject as Exception, true);
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Report(e.Exception, false);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool updated = args != null && args.Length > 0 && args[0] == Updater.AfterArg;
                if (updated) Updater.AfterRestart(args);
                string file = !updated && args != null && args.Length > 0 ? args[0] : null;
                try
                {
                    if (!SingleInstance.TryClaim(1))
                    {
                        // programul rulează deja: fișierul se deschide în fereastra existentă
                        if (file != null && SingleInstance.HandOff(file)) return;
                        Window = SingleInstance.ClaimSecondary();
                    }
                }
                catch { Window = 1; }
                // tema și scalarea, din setări, înainte de prima fereastră
                var sf = Path.Combine(DataDir, "setari" + WindowSuffix + ".txt");
                if (!File.Exists(sf)) sf = Path.Combine(DataDir, "setari.txt");
                Theme.EarlyInit(sf);
                var form = new MainForm();
                if (file != null) form.StartupFile = file;
                form.AfterUpdate = updated;
                Application.Run(form);
            }
            catch (Exception ex) { Report(ex, true); }
        }

        static bool reported;

        public static void Report(Exception ex, bool fatal)
        {
            if (ex == null) return;
            if (fatal && reported) return;
            reported |= fatal;
            string text = AboutForm.AppName + " – autor: " + AboutForm.Author + "\r\nVersiune: " + typeof(Program).Assembly.GetName().Version
                + "\r\nWindows: " + Environment.OSVersion + "  |  .NET: " + Environment.Version
                + "\r\nData: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                + "\r\n\r\n" + ex;
            string file = null;
            foreach (var dir in new[] { AppDomain.CurrentDomain.BaseDirectory, Path.GetTempPath() })
            {
                try
                {
                    var p = Path.Combine(dir, "BlueModbusScanner_eroare.txt");
                    File.WriteAllText(p, text);
                    file = p; break;
                }
                catch { }
            }
            try
            {
                MessageBox.Show(
                    (fatal ? "Aplicația s-a oprit din cauza unei erori." : "A apărut o eroare (aplicația merge mai departe).")
                    + "\r\n\r\n" + ex.GetType().Name + ": " + ex.Message
                    + (file != null ? "\r\n\r\nDetaliile complete sunt salvate în:\r\n" + file : ""),
                    AboutForm.AppName + " – eroare", MessageBoxButtons.OK, fatal ? MessageBoxIcon.Error : MessageBoxIcon.Warning);
            }
            catch { }
        }
    }
}
