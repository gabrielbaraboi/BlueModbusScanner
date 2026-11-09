using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Modbus Scanner")]
[assembly: System.Reflection.AssemblyProduct("Modbus Scanner")]
[assembly: System.Reflection.AssemblyVersion("1.2.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.1.0")]

namespace ModbusScanner
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        public static string DataDir
        {
            get
            {
                var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModbusScanner");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        [STAThread]
        static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Report(e.ExceptionObject as Exception, true);
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Report(e.Exception, false);
                try { if (Environment.OSVersion.Version.Major >= 6) SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            catch (Exception ex) { Report(ex, true); }
        }

        static bool reported;

        public static void Report(Exception ex, bool fatal)
        {
            if (ex == null) return;
            if (fatal && reported) return;
            reported |= fatal;
            string text = "Versiune: " + typeof(Program).Assembly.GetName().Version
                + "\r\nWindows: " + Environment.OSVersion + "  |  .NET: " + Environment.Version
                + "\r\nData: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                + "\r\n\r\n" + ex;
            string file = null;
            foreach (var dir in new[] { AppDomain.CurrentDomain.BaseDirectory, Path.GetTempPath() })
            {
                try
                {
                    var p = Path.Combine(dir, "ModbusScanner_eroare.txt");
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
                    "Modbus Scanner – eroare", MessageBoxButtons.OK, fatal ? MessageBoxIcon.Error : MessageBoxIcon.Warning);
            }
            catch { }
        }
    }
}
