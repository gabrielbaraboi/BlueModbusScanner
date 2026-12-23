using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("BlueModbus Scanner")]
[assembly: System.Reflection.AssemblyProduct("BlueModbus Scanner")]
[assembly: System.Reflection.AssemblyDescription("Modbus RTU / TCP test tool – read, write, scan, decode, import / export, slave simulator")]
[assembly: System.Reflection.AssemblyCompany("Gabriel Baraboi")]
[assembly: System.Reflection.AssemblyCopyright("© 2026 Gabriel Baraboi")]
[assembly: System.Reflection.AssemblyVersion("1.21.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.21.0.0")]

namespace ModbusScanner
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        // 1 = main window; 2, 3… = extra windows, with their own settings and list (see SingleInstance)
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
                        // the application used to be called "Modbus Scanner": take over the old settings and lists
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
                bool restarted = args != null && args.Length > 0 && args[0] == Updater.RestartArg;
                if (restarted) Updater.WaitForOld(args);
                string file = !updated && !restarted && args != null && args.Length > 0 ? args[0] : null;
                try
                {
                    if (!SingleInstance.TryClaim(1))
                    {
                        // already running: the file opens in the existing window
                        if (file != null && SingleInstance.HandOff(file)) return;
                        Window = SingleInstance.ClaimSecondary();
                    }
                }
                catch { Window = 1; }
                // theme and scaling come from the settings, before the first window
                var sf = Path.Combine(DataDir, "setari" + WindowSuffix + ".txt");
                if (!File.Exists(sf)) sf = Path.Combine(DataDir, "setari.txt");
                Theme.EarlyInit(sf);
                Lang.Init(sf);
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
            string text = AboutForm.AppName + Lang.T(" – author: ") + AboutForm.Author + Lang.T("\r\nVersion: ") + typeof(Program).Assembly.GetName().Version
                + "\r\nWindows: " + Environment.OSVersion + "  |  .NET: " + Environment.Version
                + Lang.T("\r\nDate: ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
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
                    (fatal ? Lang.T("The application stopped because of an error.") : Lang.T("An error occurred (the application keeps running)."))
                    + "\r\n\r\n" + ex.GetType().Name + ": " + ex.Message
                    + (file != null ? Lang.T("\r\n\r\nFull details are saved in:\r\n") + file : ""),
                    AboutForm.AppName + Lang.T(" – error"), MessageBoxButtons.OK, fatal ? MessageBoxIcon.Error : MessageBoxIcon.Warning);
            }
            catch { }
        }
    }
}
