using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // U1 (1.13): “Why doesn't it work?” – from the row's error and from what responds around it, the probable causes,
    // the most likely first, each with the button that checks or fixes it.
    enum DiagAct { None, ScanDevices, RaiseTimeout, TryVariants, ScanRegisters, LineTest, UseFc16, EditRow, RefreshPorts, OpenTraffic, Reconnect, SmallerBlock, TcpPort }

    class DiagItem
    {
        public string Title, Detail, Button; public DiagAct Act; public int Arg;
        public DiagItem(string title, string detail, DiagAct act = DiagAct.None, string button = null, int arg = 0) { Title = title; Detail = detail; Act = act; Button = button; Arg = arg; }
    }

    // everything the application knows when asked; separate from the UI, so the rules can be tested
    class DiagFacts
    {
        public string Error = "";
        public ConnSettings Conn;
        public int Slave = 1; public Area Area = Area.HoldingRegister; public int Address;
        public bool SameIdOk;      // other rows of the same ID respond
        public bool OtherIdsOk;    // other IDs respond
        public bool RowWorked;     // the row once had a good value
        public int MaxOkMs;        // the slowest good response
        public int TimeoutPercent; // how many of the requests to this ID time out
        public string Host = "";   // for connection errors
        public string LocalNet;    // null = the PC is on the device's network; otherwise the PC's addresses
    }

    static class Diagnosis
    {
        static readonly Regex Exc = new Regex(@"xcep(?:ți[ea]|tion) ([0-9A-F]{2})\b");

        public static int ExceptionCode(string err)
        {
            var m = Exc.Match(err ?? "");
            return m.Success ? int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : 0;
        }

        // errors when reading a row
        public static List<DiagItem> Row(DiagFacts f)
        {
            var l = new List<DiagItem>();
            var e = f.Error ?? "";
            bool serial = f.Conn == null || f.Conn.Type == Conn.Rtu, tcp = f.Conn != null && f.Conn.Type == Conn.Tcp;
            int to = f.Conn != null ? f.Conn.Timeout : 1000;
            int code = ExceptionCode(e);
            var note = Ui.SlaveIdNote(f.Slave, f.Conn != null ? f.Conn.Type : Conn.Rtu);

            if (code == 2)
            {
                l.Add(new DiagItem(Lang.T("The register does not exist at address ") + f.Address, Lang.T("The device responds, so the link is good. Often the address in the manual is higher by 1 (40001 notation) or the register is in another area (3x instead of 4x)."), DiagAct.TryVariants, Lang.T("Try the neighbouring addresses")));
                l.Add(new DiagItem(Lang.T("You do not know the exact address"), Lang.T("Find the registers that respond around it."), DiagAct.ScanRegisters, Lang.T("Find registers##2")));
                return l;
            }
            if (code == 1)
            {
                l.Add(new DiagItem(Lang.T("The device does not have the area ") + AreaInfo.Short(f.Area), Lang.T("It does not accept the read function FC0") + (int)f.Area + Lang.T(". Many meters have their values only in Input registers (3x) or only in Holding (4x)."), DiagAct.TryVariants, Lang.T("Try the other area")));
                return l;
            }
            if (code == 3)
            {
                l.Add(new DiagItem(Lang.T("Too many registers in one request"), Lang.T("Some devices accept only 16, 32 or 64 registers at a time."), DiagAct.SmallerBlock, Lang.T("Set maximum 32"), 32));
                l.Add(new DiagItem(Lang.T("The 32-bit value is cut"), Lang.T("Some devices need an even address or exactly the length in the manual."), DiagAct.TryVariants, Lang.T("Try the neighbouring addresses")));
                return l;
            }
            if (code == 10 || code == 11)
            {
                l.Add(new DiagItem(Lang.T("The gateway works, but the device behind it does not respond"), Lang.T("Check ID ") + f.Slave + Lang.T(", the speed and parity set in the gateway and the A / B wires to the device."), DiagAct.ScanDevices, Lang.T("Find the IDs")));
                return l;
            }
            if (code == 4 || code == 5 || code == 6)
            {
                l.Add(new DiagItem(code == 4 ? Lang.T("The device had an internal error") : Lang.T("The device is busy"), Lang.T("It received the request but cannot give the value now. Check whether that function is active in the device and read less often."), DiagAct.TryVariants, Lang.T("Try the neighbouring addresses")));
                return l;
            }
            if (e.Contains(Lang.T("disconnected")) || e.Contains(Lang.T("no longer exists")) || e.Contains(Lang.T("Connection lost")) || e.Contains(Lang.T("Connection closed")))
            {
                l.Add(new DiagItem(Lang.T("The link dropped"), serial ? Lang.T("The USB adapter was unplugged or the driver stopped. Plug it back in: reading resumes by itself.") : Lang.T("The device or gateway closed the connection. Maybe it restarted, or it accepts a single connection and another application is already connected."), DiagAct.Reconnect, Lang.T("Reconnect now")));
                return l;
            }
            if (e.Contains(Lang.T("Invalid Modbus TCP header")))
            {
                l.Add(new DiagItem(Lang.T("The device does not speak Modbus TCP on this port"), Lang.T("It is probably a gateway that sends RTU frames: choose “RTU over TCP” as Type, in the Connection bar.")));
                return l;
            }
            if (e.Contains(Lang.T("Response from ID")))
            {
                l.Add(new DiagItem(Lang.T("Another device answered"), Lang.T("There is another master on the line, or two devices have mixed settings. Disconnect the other master or check the IDs."), DiagAct.OpenTraffic, Lang.T("See the traffic")));
                return l;
            }
            if (e.Contains("CRC") || e.Contains("incomplet"))
            {
                if (f.RowWorked || f.SameIdOk || f.OtherIdsOk)
                    l.Add(new DiagItem(Lang.T("Interference on the line"), Lang.T("Sometimes it works, sometimes it arrives damaged: long cable or next to power lines, missing terminator, missing common ground."), DiagAct.LineTest, Lang.T("Measure the line")));
                else
                    l.Add(new DiagItem(Lang.T("Wrong speed or parity"), Lang.T("Something arrives from the device, but it cannot be understood."), DiagAct.ScanDevices, Lang.T("Find the settings")));
                l.Add(new DiagItem(Lang.T("Two devices with the same ID"), Lang.T("Both answer at once and the frames get mixed. Disconnect them one at a time.")));
                if (f.Conn == null || f.Conn.Gap < 20) l.Add(new DiagItem(Lang.T("Pause between requests too small"), Lang.T("Some USB adapters break the frames. Set “Pause ms” to 20–50 in the Connection bar.")));
                return l;
            }
            // timeout / no response
            if (note != null && note.StartsWith("⚠")) l.Add(new DiagItem(Lang.T("ID ") + f.Slave + Lang.T(" is not for reading"), note.Substring(2), DiagAct.EditRow, Lang.T("Change the ID")));
            if (f.SameIdOk)
            {
                // other rows of the same ID work: the device is fine
                l.Add(new DiagItem(Lang.T("The device is silent at this address"), Lang.T("Other rows of ID ") + f.Slave + Lang.T(" respond. Some devices do not return an exception for an address that does not exist, they do not answer at all."), DiagAct.TryVariants, Lang.T("Try the neighbouring addresses")));
                if (f.MaxOkMs > to * 0.6) l.Add(Raise(f, to));
                else l.Add(new DiagItem(Lang.T("Responses lost on the line"), Lang.T("If the row works sometimes, measure the line."), DiagAct.LineTest, Lang.T("Measure the line")));
                return l;
            }
            if (f.RowWorked)
                l.Add(new DiagItem(Lang.T("The device stopped or the link to it was interrupted"), Lang.T("It was responding until now. Check the power supply, the terminals and the cable to ID ") + f.Slave + (f.OtherIdsOk ? Lang.T("; the rest of the line works.") : ".")));
            if (f.OtherIdsOk)
            {
                if (!f.RowWorked)
                {
                    l.Add(new DiagItem(Lang.T("ID ") + f.Slave + Lang.T(" is not on the line"), Lang.T("Other devices respond with the same settings, so the connection is good. Check the ID in the device's menu and its power supply."), DiagAct.ScanDevices, Lang.T("Find the IDs")));
                    if (serial) l.Add(new DiagItem(Lang.T("The device has another speed or parity than the rest"), Lang.T("All devices on the same line must have the same settings."), DiagAct.ScanDevices, Lang.T("Find the settings")));
                }
                if (f.MaxOkMs > to * 0.6) l.Add(Raise(f, to));
                return l;
            }
            if (serial)
            {
                l.Add(new DiagItem(Lang.T("Settings different from the device's"), Lang.T("The speed, parity or ID do not match. The search tries them one by one."), DiagAct.ScanDevices, Lang.T("Find the settings")));
                l.Add(new DiagItem(Lang.T("A and B wires swapped"), Lang.T("The most common wiring mistake: swap them at the adapter. Nothing breaks. Some vendors label A / B the other way round.")));
                l.Add(new DiagItem(Lang.T("Device not powered or communication disabled in its menu"), Lang.T("See whether the communication LED blinks when you read. If it does not, the request does not reach it.")));
                if (f.Conn != null) l.Add(new DiagItem(Lang.T("Wrong COM port"), Lang.T("Currently selected: ") + f.Conn.Port + Lang.T(". Unplug the adapter and plug it back in: the new port appears and is selected automatically."), DiagAct.RefreshPorts, Lang.T("Reload the ports")));
            }
            else
            {
                l.Add(new DiagItem(Lang.T("Wrong ID"), Lang.T("The connection to ") + (f.Conn != null ? f.Conn.Host : Lang.T("device")) + Lang.T(" was made, but nobody responds at ID ") + f.Slave + "." + (tcp ? Lang.T(" For devices connected directly, try 1, 0 or 255.") : ""), DiagAct.ScanDevices, Lang.T("Find the IDs")));
                if (tcp) l.Add(new DiagItem(Lang.T("It is a gateway with RTU frames"), Lang.T("If there is a serial-to-Ethernet converter in between, choose “RTU over TCP” as Type.")));
                else l.Add(new DiagItem(Lang.T("It is an ordinary Modbus TCP device"), Lang.T("If it is not a serial converter, choose “Modbus TCP” as Type.")));
                l.Add(new DiagItem(Lang.T("The serial settings in the gateway"), Lang.T("The speed and parity in the gateway must be the same as those of the devices behind it.")));
            }
            l.Add(Raise(f, to));
            return l;
        }

        static DiagItem Raise(DiagFacts f, int to)
        {
            int want = Math.Min(10000, Math.Max(to * 2, f.MaxOkMs > 0 ? (int)Math.Ceiling(f.MaxOkMs * 3 / 100.0) * 100 : 1000));
            return new DiagItem(Lang.T("Timeout too small"), Lang.T("Now waiting ") + to + " ms." + (f.MaxOkMs > 0 ? Lang.T(" The slowest good response took ") + f.MaxOkMs + " ms." : Lang.T(" Through a gateway or at 1200–4800 baud it may take longer.")), DiagAct.RaiseTimeout, Lang.T("Set ") + want + " ms", want);
        }

        // errors when connecting
        public static List<DiagItem> Connect(DiagFacts f, bool portBusy)
        {
            var l = new List<DiagItem>();
            var c = f.Conn;
            if (c.Type == Conn.Rtu)
            {
                if (portBusy) l.Add(new DiagItem(c.Port + Lang.T(" is used by another application"), Lang.T("Close the other application (the device's software, CAS Modbus Scanner, a PLC online). A COM port can be opened only once."), DiagAct.Reconnect, Lang.T("Try again")));
                else
                {
                    l.Add(new DiagItem(c.Port + Lang.T(" does not exist now"), Lang.T("The adapter is unplugged, got another number or is missing its driver (CH340, FTDI, CP210x)."), DiagAct.RefreshPorts, Lang.T("Reload the ports")));
                    l.Add(new DiagItem(Lang.T("The adapter is stuck"), Lang.T("Unplug it from USB, wait a few seconds and plug it back in.")));
                }
                return l;
            }
            bool refused = Regex.IsMatch(f.Error ?? "", "refuz|refused|actively", RegexOptions.IgnoreCase);
            if (refused)
            {
                l.Add(new DiagItem(Lang.T("Port ") + c.TcpPort + Lang.T(" is closed"), Lang.T("At ") + c.Host + Lang.T(" there is something, but it does not listen on this port. ") + (c.TcpPort != 502 ? Lang.T("Modbus TCP usually uses 502.") : Lang.T("Check whether Modbus TCP is enabled in the device. For gateways the port is often 4001, 8899 or 26.")),
                    c.TcpPort != 502 ? DiagAct.TcpPort : DiagAct.None, c.TcpPort != 502 ? Lang.T("Try port 502") : null, 502));
                return l;
            }
            if (f.LocalNet != null)
                l.Add(new DiagItem(Lang.T("The PC is on another network"), Lang.T("The device has ") + c.Host + Lang.T(", and the PC has ") + f.LocalNet + Lang.T(". Give the PC an address on the same network (the first three numbers the same) or check the router / VPN.")));
            l.Add(new DiagItem(Lang.T("Wrong IP or device off"), Lang.T("At ") + c.Host + Lang.T(" nobody responds. Check the IP in the device's menu, the cable and the LED on the network socket."), DiagAct.ScanDevices, Lang.T("Find on the network")));
            l.Add(new DiagItem(Lang.T("A firewall blocks port ") + c.TcpPort, Lang.T("Especially through a VPN or between different networks. Ask whoever manages the network.")));
            return l;
        }

        // null if the PC has an address on the same /24 network as host (or host is not an IP); otherwise the PC's addresses
        public static string OtherNetwork(string host, IList<string> local)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(host ?? "", out ip) || ip.AddressFamily != AddressFamily.InterNetwork || local.Count == 0) return null;
            var h = ip.GetAddressBytes();
            if (h[0] == 127) return null;
            foreach (var s in local)
            {
                var b = IPAddress.Parse(s).GetAddressBytes();
                if (b[0] == h[0] && b[1] == h[1] && b[2] == h[2]) return null;
            }
            return string.Join(", ", new List<string>(local).ToArray());
        }

        public static List<string> LocalAddresses()
        {
            var l = new List<string>();
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var a in n.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork) l.Add(a.Address.ToString());
                }
            }
            catch { }
            return l;
        }
    }

    public partial class MainForm
    {
        Button btnWhy;
        string lastConnError; bool lastConnBusy; ConnSettings lastConnTried;

        void BuildWhyButton(Control bar)
        {
            btnWhy = new Button { Text = Lang.T("Why doesn't it work?"), AutoSize = true, Margin = new Padding(12, 3, 3, 3), Visible = false };
            new ToolTip().SetToolTip(btnWhy, Lang.T("The probable causes of the error, with buttons that check them."));
            btnWhy.Click += (s, e) => ShowWhy(null);
            bar.Controls.Add(btnWhy);
        }

        // the button appears only while there is an error to explain; it is last in the bar, so it moves nothing
        void UpdateWhyButton()
        {
            if (btnWhy == null) return;
            bool show = FirstErrorRow() != null || (!Connected && lastConnError != null);
            if (btnWhy.Visible != show) btnWhy.Visible = show;
        }

        Tag FirstErrorRow()
        {
            lock (tagsLock) foreach (var t in tags) if (t.Error && !t.Paused) return t;
            return null;
        }

        DiagFacts FactsFor(Tag t)
        {
            var f = new DiagFacts { Error = t.Status, Conn = connSettings, Slave = t.Slave, Area = t.Area, Address = t.Address, RowWorked = t.HasValue };
            // “No response – retry at…” = row skipped after a timeout
            if (f.Conn != null) { f.Conn = f.Conn.Clone(); if (client != null) f.Conn.Timeout = client.T.Timeout; }
            lock (tagsLock)
                foreach (var o in tags)
                {
                    if (o == t || !o.HasValue || o.Error || o.Paused) continue;
                    if (o.Slave == t.Slave) f.SameIdOk = true; else f.OtherIdsOk = true;
                }
            foreach (var s in poller.GetStats())
            {
                if (s.Ok > 0) f.MaxOkMs = Math.Max(f.MaxOkMs, s.MaxMs);
                if (s.Id == t.Slave && s.Requests > 0) f.TimeoutPercent = (int)(100 * s.Timeouts / s.Requests);
            }
            return f;
        }

        // t = the row asked about; null = the selected one if it has an error, otherwise the first with an error, otherwise the connection
        void ShowWhy(Tag t)
        {
            if (t == null)
            {
                var sel = SelectedTag();
                t = sel != null && sel.Error && !sel.Paused ? sel : FirstErrorRow();
            }
            if (!Connected && lastConnError != null) t = null;
            if (t == null && lastConnError == null) { Notify(Lang.T("There is no error now."), Lv.Info, false); return; }
            WhyForm f;
            if (t != null) f = new WhyForm(this, t, t.DisplayName + ", ID " + t.Slave + ", " + AreaInfo.Short(t.Area) + " " + t.Address, t.Status, Diagnosis.Row(FactsFor(t)));
            else
            {
                var facts = new DiagFacts { Error = lastConnError, Conn = lastConnTried };
                if (lastConnTried.Type != Conn.Rtu) facts.LocalNet = Diagnosis.OtherNetwork(lastConnTried.Host, Diagnosis.LocalAddresses());
                f = new WhyForm(this, null, Lang.T("The connection to ##2") + lastConnTried.Describe(), lastConnError, Diagnosis.Connect(facts, lastConnBusy));
            }
            using (f) f.ShowDialog(this);
            if (f.Chosen != null) RunDiagAction(f.Chosen, t);
        }

        void RunDiagAction(DiagItem it, Tag t)
        {
            switch (it.Act)
            {
                case DiagAct.ScanDevices: tabs.SelectedIndex = 2; Notify(Lang.T("Choose what to try and press Find. At the end, double-click the result to use the settings found."), Lv.Info, false); break;
                case DiagAct.ScanRegisters:
                    tabs.SelectedIndex = 3;
                    if (t != null)
                    {
                        nRsSlave.Value = Math.Max(nRsSlave.Minimum, Math.Min(nRsSlave.Maximum, t.Slave));
                        Ui.Select(cbRsArea, t.Area);
                        tbRsFrom.Text = Math.Max(0, t.Address - 100).ToString(CultureInfo.InvariantCulture);
                        tbRsTo.Text = Math.Min(65535, t.Address + 100).ToString(CultureInfo.InvariantCulture);
                    }
                    break;
                case DiagAct.LineTest: if (t != null) SelectRow(t); ShowLineTest(); break;
                case DiagAct.OpenTraffic: tabs.SelectedIndex = 4; break;
                case DiagAct.RefreshPorts: LoadPortNamesAsync(); Notify(Lang.T("The COM port list was reloaded."), Lv.Info, false); break;
                case DiagAct.SmallerBlock: nMaxRegs.Value = it.Arg; chkGroup.Checked = true; Notify(Lang.T("At most ") + it.Arg + Lang.T(" registers per request (⚙ Reading)."), Lv.Info); if (Connected && !poller.Running) ReadOnce(); break;
                case DiagAct.RaiseTimeout: nTimeout.Value = Math.Min(nTimeout.Maximum, it.Arg); ReconnectKeepReading("Timeout " + it.Arg + " ms"); break;
                case DiagAct.Reconnect: ReconnectKeepReading(Lang.T("Reconnecting")); break;
                case DiagAct.TcpPort: nTcpPort.Value = it.Arg; ReconnectKeepReading(Lang.T("Port ") + it.Arg); break;
                case DiagAct.EditRow: if (t != null) { SelectRow(t); grid.Focus(); grid.CurrentCell = grid.CurrentRow.Cells[ColSlave]; grid.BeginEdit(true); } break;
            }
        }

        void SelectRow(Tag t)
        {
            tabs.SelectedIndex = 0;
            if (IsCollapsed(GroupKey(t))) { ExpandFor(new List<Tag> { t }); ApplyFilter(); }
            int i = IndexOfTag(t);
            if (i < 0 || !grid.Rows[i].Visible) return;
            grid.ClearSelection();
            grid.CurrentCell = grid.Rows[i].Cells[ColName];
            grid.Rows[i].Selected = true;
        }

        // new settings (timeout, port) apply when the connection opens; cyclic reading continues if it was running
        void ReconnectKeepReading(string what)
        {
            bool was = poller.Running;
            if (Connected) Disconnect();
            if (was) afterConnect = StartPolling;
            ToggleConnect();
            Notify(what + Lang.T(": reconnecting…"), Lv.Info, false);
        }

        // ---------- “Try the neighbouring addresses” ----------

        internal class Variant { public Area Area; public int Address; public string Result; public bool Ok; }

        internal static List<Variant> VariantsFor(Area a, int addr)
        {
            var other = a == Area.HoldingRegister ? Area.InputRegister : a == Area.InputRegister ? Area.HoldingRegister : a == Area.Coil ? Area.DiscreteInput : Area.Coil;
            var l = new List<Variant>();
            foreach (var x in new[] { new { A = a, D = 0 }, new { A = a, D = -1 }, new { A = a, D = 1 }, new { A = other, D = 0 }, new { A = other, D = -1 }, new { A = other, D = 1 } })
                if (addr + x.D >= 0 && addr + x.D <= 65535) l.Add(new Variant { Area = x.A, Address = addr + x.D });
            return l;
        }

        internal static void TryVariant(ModbusClient c, Tag t, Variant v)
        {
            try
            {
                if (AreaInfo.IsBit(v.Area)) v.Result = c.ReadBits(t.Slave, v.Area, v.Address, 1)[0] ? "1 (ON)" : "0 (OFF)";
                else
                {
                    int n = Math.Min(t.Words, 65536 - v.Address);
                    var r = c.ReadRegs(t.Slave, v.Area, v.Address, n);
                    string txt = "";
                    if (n == t.Words) Codec.Decode(r, 0, t.Type, t.Order, t.Scale, out txt);
                    v.Result = Lang.T("responds: ") + txt;
                }
                v.Ok = true;
            }
            catch (Exception ex) { v.Result = ex.Message; }
        }

        void UseVariant(Tag t, Variant v)
        {
            PushUndo(Lang.T("Address found – ") + t.DisplayName);
            t.Area = v.Area; t.Address = v.Address;
            t.ResetRuntime();
            RebuildKeepSelection(new List<Tag> { t });
            Notify(t.DisplayName + Lang.T(": now ") + AreaInfo.Short(t.Area) + " " + t.Address + Lang.T("  (Ctrl+Z = undo)"));
            var c = client; if (c != null && !poller.Running) ThreadPool.QueueUserWorkItem(_ => { try { poller.ReadTagsNow(new List<Tag> { t }); } catch { } });
        }

        class WhyForm : AppForm
        {
            readonly MainForm main; readonly Tag tag;
            public DiagItem Chosen;
            internal readonly ListView list; readonly TableLayoutPanel t; readonly Action refit;
            internal bool Busy;

            public WhyForm(MainForm main, Tag tag, string what, string error, List<DiagItem> items)
            {
                this.main = main; this.tag = tag;
                Text = Lang.T("Why doesn't it work?");
                Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false;
                t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16, 12, 16, 12) };
                var head = new Label { Text = what, AutoSize = true, MaximumSize = new Size(640, 0), Font = new Font("Segoe UI", 11f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 2) };
                t.Controls.Add(head); t.SetColumnSpan(head, 2);
                var err = new Label { Text = error, AutoSize = true, MaximumSize = new Size(640, 0), ForeColor = Ui.Err, Margin = new Padding(0, 0, 0, 10) };
                t.Controls.Add(err); t.SetColumnSpan(err, 2);
                int n = 1;
                foreach (var it in items)
                {
                    var item = it;
                    var cell = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0, 0, 12, 10) };
                    cell.Controls.Add(new Label { Text = n++ + ". " + it.Title, AutoSize = true, MaximumSize = new Size(440, 0), Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 0, 0, 1) });
                    cell.Controls.Add(new Label { Text = it.Detail, AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(0) });
                    t.Controls.Add(cell);
                    if (it.Button != null)
                    {
                        var b = new Button { Text = it.Button, AutoSize = true, Margin = new Padding(0, 0, 0, 10), Anchor = AnchorStyles.Left | AnchorStyles.Top };
                        b.Click += (s, e) => { if (item.Act == DiagAct.TryVariants) RunVariants(); else { Chosen = item; DialogResult = DialogResult.OK; } };
                        t.Controls.Add(b);
                    }
                    else t.Controls.Add(new Label { Text = "", AutoSize = true });
                }
                list = new ListView { Size = new Size(620, 150), View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false, MultiSelect = false, Visible = false, Margin = new Padding(0, 0, 0, 8) };
                list.Columns.Add(Lang.T("Area"), 80); list.Columns.Add(Lang.T("Address"), 80); list.Columns.Add(Lang.T("Result (double-click = use the address)"), 440);
                list.DoubleClick += (s, e) =>
                {
                    var v = list.SelectedItems.Count == 1 ? list.SelectedItems[0].Tag as Variant : null;
                    if (v == null || !v.Ok) return;
                    main.UseVariant(tag, v); DialogResult = DialogResult.OK;
                };
                t.Controls.Add(list); t.SetColumnSpan(list, 2);
                var bClose = new Button { Text = Lang.T("Close"), AutoSize = true, DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Right };
                t.Controls.Add(bClose); t.SetColumnSpan(bClose, 2);
                CancelButton = bClose;
                Controls.Add(t);
                refit = Ui.Fit(this, t);
            }

            internal void RunVariants()
            {
                var c = main.client;
                if (Busy) return;
                list.Visible = true; refit();
                list.Items.Clear();
                if (c == null) { list.Items.Add(new ListViewItem(new[] { "", "", Lang.T("Connect first.") })); return; }
                Busy = true;
                var vs = VariantsFor(tag.Area, tag.Address);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    foreach (var v in vs)
                    {
                        TryVariant(c, tag, v);
                        var vv = v;
                        try { BeginInvoke((Action)(() => list.Items.Add(new ListViewItem(new[] { AreaInfo.Short(vv.Area), vv.Address.ToString(CultureInfo.InvariantCulture), vv.Result }) { Tag = vv, ForeColor = vv.Ok ? Ui.Ok : Ui.Muted }))); } catch { break; }
                    }
                    try { BeginInvoke((Action)(() => Busy = false)); } catch { Busy = false; }
                });
            }
        }
    }
}
