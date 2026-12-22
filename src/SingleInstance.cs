using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace ModbusScanner
{
    // A single main window.
    // - The first window started is “window 1”: it uses setari.txt and lista_curenta.mbl.
    // - A file opened by double-click while the application runs goes to window 1, which comes to the front.
    // - Starting the application again without a file opens an extra window (e.g. for another COM port);
    //   it keeps its settings and list in separate files (setari_2.txt, lista_curenta_2.mbl), so it no longer
    //   overwrites those of window 1.
    // On any error (e.g. Windows refuses the message between processes) the application starts normally.
    static class SingleInstance
    {
        const int MaxWindows = 9;
        public const int Magic = 0x424D53;   // “BMS”
        const int WM_COPYDATA = 0x004A;
        const uint SMTO_ABORTIFHUNG = 0x0002;

#pragma warning disable 414
        static Mutex held;   // held while the application runs: window 1 is “taken”
#pragma warning restore 414
        static uint queryMsg;

        [StructLayout(LayoutKind.Sequential)]
        struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, ref COPYDATASTRUCT lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

        public static uint QueryMessage
        {
            get
            {
                if (queryMsg == 0) try { queryMsg = RegisterWindowMessage("BlueModbusScanner.FereastraPrincipala"); } catch { }
                return queryMsg;
            }
        }

        static string MutexName(int n) { return "Local\\BlueModbusScanner.Fereastra" + n; }

        // window number: 1 if no other main window is running
        public static bool TryClaim(int n)
        {
            try
            {
                bool created;
                var m = new Mutex(true, MutexName(n), out created);
                if (created) { held = m; return true; }
                m.Close();
                return false;
            }
            catch (AbandonedMutexException) { return true; }
            catch { return n == 1; }   // without a mutex (unusual system): behave as a main window
        }

        public static int ClaimSecondary()
        {
            for (int n = 2; n <= MaxWindows; n++) if (TryClaim(n)) return n;
            return MaxWindows;
        }

        // sends the file to window 1; true if it was received
        public static bool HandOff(string file)
        {
            try
            {
                uint q = QueryMessage;
                if (q == 0) return false;
                var me = Process.GetCurrentProcess();
                foreach (var p in Process.GetProcessesByName(me.ProcessName))
                {
                    try
                    {
                        if (p.Id == me.Id) continue;
                        IntPtr h = p.MainWindowHandle, r;
                        if (h == IntPtr.Zero) continue;
                        if (SendMessageTimeout(h, q, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 2000, out r) == IntPtr.Zero || r.ToInt64() != Magic) continue;
                        try { AllowSetForegroundWindow(p.Id); } catch { }
                        IntPtr text = Marshal.StringToHGlobalUni(file);
                        try
                        {
                            var cds = new COPYDATASTRUCT { dwData = (IntPtr)Magic, cbData = (file.Length + 1) * 2, lpData = text };
                            if (SendMessageTimeout(h, WM_COPYDATA, IntPtr.Zero, ref cds, SMTO_ABORTIFHUNG, 5000, out r) == IntPtr.Zero || r.ToInt64() != Magic) continue;
                        }
                        finally { Marshal.FreeHGlobal(text); }
                        try { SetForegroundWindow(h); } catch { }
                        return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        // in window 1: recognizes messages from a new start. Returns the path of the received file, or null.
        public static bool Handle(ref System.Windows.Forms.Message m, out string file)
        {
            file = null;
            if (Program.Window != 1) return false;
            uint q = queryMsg;
            if (q != 0 && m.Msg == (int)q) { m.Result = (IntPtr)Magic; return true; }
            if (m.Msg != WM_COPYDATA) return false;
            try
            {
                var cds = (COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(COPYDATASTRUCT));
                if (cds.dwData.ToInt64() != Magic || cds.lpData == IntPtr.Zero) return false;
                file = Marshal.PtrToStringUni(cds.lpData);
                m.Result = (IntPtr)Magic;
                return true;
            }
            catch { return false; }
        }
    }
}
