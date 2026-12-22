using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ModbusScanner
{
    // COM ports: the adapter's name next to COM (e.g. “COM5 – USB-SERIAL CH340”) and automatic selection
    // of the adapter that was just plugged into USB.
    public partial class MainForm
    {
        System.Windows.Forms.Timer portTimer;
        string[] knownPorts = new string[0];
        readonly Dictionary<string, string> portNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int namesBusy;

        // “COM5  –  USB-SERIAL CH340” → “COM5”
        static string PortName(string text)
        {
            text = (text ?? "").Trim();
            int sp = text.IndexOf(' ');
            return sp > 0 ? text.Substring(0, sp) : text;
        }

        string PortLabel(string port)
        {
            string n;
            lock (portNames) if (portNames.TryGetValue(port, out n) && n.Length > 0) return port + "  –  " + n;
            return port;
        }

        static string[] CurrentPorts()
        {
            string[] p;
            try { p = SerialPort.GetPortNames(); } catch { p = new string[0]; }
            var l = new List<string>();
            foreach (var x in p) if (!l.Contains(x)) l.Add(x);   // on some PCs the same port appears twice
            l.Sort((a, b) => PortNum(a).CompareTo(PortNum(b)));
            return l.ToArray();
        }

        void SetupPortWatch()
        {
            knownPorts = CurrentPorts();
            LoadPortNamesAsync();
            portTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            portTimer.Tick += (s, e) => CheckPorts();
            portTimer.Start();
        }

        void CheckPorts()
        {
            var now = CurrentPorts();
            var added = new List<string>();
            foreach (var p in now) if (Array.IndexOf(knownPorts, p) < 0) added.Add(p);
            bool removed = false;
            foreach (var p in knownPorts) if (Array.IndexOf(now, p) < 0) removed = true;
            knownPorts = now;
            if (added.Count == 0 && !removed) return;
            LoadPortNamesAsync(added.Count > 0 ? added[added.Count - 1] : null);
        }

        // adapter names from the Windows registry (without WMI): HKLM\SYSTEM\CurrentControlSet\Enum\…\Device Parameters\PortName
        void LoadPortNamesAsync(string selectNew = null)
        {
            if (Interlocked.Exchange(ref namesBusy, 1) == 1) { if (selectNew != null) BeginInvoke((Action)(() => AfterPortsChanged(selectNew))); return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try { ReadPortNames(d); } catch { }
                lock (portNames) { portNames.Clear(); foreach (var kv in d) portNames[kv.Key] = kv.Value; }
                Interlocked.Exchange(ref namesBusy, 0);
                try { BeginInvoke((Action)(() => AfterPortsChanged(selectNew))); } catch { }
            });
        }

        void AfterPortsChanged(string selectNew)
        {
            // A10: Terminal and Slave have the same list (with the adapter's name) and also select the new adapter, if not started
            if (cbTPort != null) { FillPorts(cbTPort); if (selectNew != null && termLink == null) cbTPort.Text = PortLabel(selectNew); }
            if (cbSPort != null) { FillPorts(cbSPort); if (selectNew != null && slave == null) cbSPort.Text = PortLabel(selectNew); }
            if (cbPort.DroppedDown) return;
            RefreshPorts();
            if (selectNew == null || Connected || ConnType != Conn.Rtu) return;
            cbPort.Text = PortLabel(selectNew);
            SetConnStatus(Lang.T("New adapter: ") + PortLabel(selectNew) + Lang.T(" – selected"), false);
        }

        static void ReadPortNames(Dictionary<string, string> d)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            using (var en = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum"))
            {
                if (en == null) return;
                foreach (var bus in new[] { "USB", "FTDIBUS", "ACPI", "BTHENUM", "PCI", "Root", "SWD" })
                {
                    RegistryKey busKey = null;
                    try { busKey = en.OpenSubKey(bus); } catch { }
                    if (busKey == null) continue;
                    using (busKey)
                        foreach (var dev in SafeNames(busKey))
                        {
                            RegistryKey devKey = null;
                            try { devKey = busKey.OpenSubKey(dev); } catch { }
                            if (devKey == null) continue;
                            using (devKey)
                                foreach (var inst in SafeNames(devKey))
                                {
                                    try
                                    {
                                        using (var ik = devKey.OpenSubKey(inst))
                                        using (var dp = ik == null ? null : ik.OpenSubKey("Device Parameters"))
                                        {
                                            var port = dp == null ? null : dp.GetValue("PortName") as string;
                                            if (port == null || !port.StartsWith("COM", StringComparison.OrdinalIgnoreCase)) continue;
                                            var name = (ik.GetValue("FriendlyName") as string) ?? (ik.GetValue("DeviceDesc") as string) ?? "";
                                            int semi = name.LastIndexOf(';');           // “@oem12.inf,%desc%;USB Serial Port”
                                            if (semi >= 0) name = name.Substring(semi + 1);
                                            name = name.Replace("(" + port + ")", "").Trim();
                                            if (name.Length > 0) d[port] = name;
                                        }
                                    }
                                    catch { }
                                }
                        }
                }
            }
        }

        static string[] SafeNames(RegistryKey k)
        {
            try { return k.GetSubKeyNames(); } catch { return new string[0]; }
        }
    }
}
