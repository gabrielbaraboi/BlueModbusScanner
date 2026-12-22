using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // U2 (1.15): connection assistant – how the device is connected → finds it → the first register read.
    // Appears by itself at the first start; then from the empty list and from Recent ▾.
    public partial class MainForm
    {
        bool firstRun;
        internal static bool AutoWizard = true;   // tests turn it off

        void ShowWizard() { using (var f = new WizardForm(this)) f.ShowDialog(this); }

        internal class WizHit { public ConnSettings S; public int Id; public int Ms; public string Note; }

        // the most common serial settings first
        internal static List<ConnSettings> SerialCombos(string port, bool all)
        {
            var l = new List<ConnSettings>();
            var bauds = all ? new[] { 9600, 19200, 38400, 57600, 115200, 4800, 2400 } : new[] { 9600, 19200 };
            foreach (var b in bauds)
                foreach (var p in b == 19200 ? new[] { Parity.Even, Parity.None, Parity.Odd } : new[] { Parity.None, Parity.Even, Parity.Odd })
                {
                    if (!all && p == Parity.Odd) continue;
                    l.Add(new ConnSettings { Type = Conn.Rtu, Port = port, Baud = b, Parity = p, StopBits = StopBits.One, Timeout = Math.Max(150, 16 * 11 * 1000 / b + 80) });
                }
            return l;
        }

        // tries the settings one by one; at the first that responds, checks all IDs and stops
        internal static List<WizHit> WizardSearch(List<ConnSettings> combos, List<int> ids, Func<bool> stop, Action<int, int, string> progress, TrafficHandler traffic, out string problem)
        {
            var hits = new List<WizHit>(); problem = null;
            int done = 0, total = combos.Count * ids.Count, corrupt = 0;
            foreach (var cs in combos)
            {
                var tr = Transport.Create(cs);
                if (traffic != null) tr.Traffic += traffic;
                try
                {
                    try { tr.Open(); } catch (Exception ex) { problem = FriendlyOpenError(ex, cs); return hits; }
                    var c = new ModbusClient(tr);
                    foreach (var id in ids)
                    {
                        if (stop()) return hits;
                        if (progress != null) progress(done, total, cs.Describe() + ", ID " + id);
                        done++;
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        try { c.ReadRegs((byte)id, Area.HoldingRegister, 0, 1); hits.Add(new WizHit { S = cs, Id = id, Ms = (int)sw.ElapsedMilliseconds, Note = Lang.T("responds") }); }
                        catch (ModbusException ex) { if (ex.Code != 10 && ex.Code != 11) hits.Add(new WizHit { S = cs, Id = id, Ms = (int)sw.ElapsedMilliseconds, Note = Lang.T("responds") }); }
                        catch (CrcException) { corrupt++; }
                        catch (TimeoutException ex) { if (ex.Message.IndexOf("incomplet", StringComparison.Ordinal) >= 0) corrupt++; }
                        catch (IOException) { if (!tr.IsOpen) try { tr.Open(); } catch (Exception ex) { problem = ex.Message; return hits; } }
                    }
                }
                finally { tr.Close(); }
                if (hits.Count > 1) hits.RemoveAll(h => h.Id == 255);   // 255 is only the fallback for direct TCP devices
                if (hits.Count > 0) return hits;
            }
            if (corrupt > 0) problem = Lang.T("Something arrives from the device, but damaged: probably another speed or parity. Check “Try all speeds”.");
            return hits;
        }

        // “40013” / “4x0013” = Modicon; “12” or “0x0C” = 0-based address, in the chosen area
        internal static bool ParseManualAddress(string s, Area chosen, out Area area, out int addr, out string how)
        {
            how = null; area = chosen;
            s = (s ?? "").Trim();
            bool modicon = (s.Length == 5 || s.Length == 6) && (s[0] == '3' || s[0] == '4') && s.IndexOf('x') < 0 || (s.Length > 2 && (s[1] == 'x' || s[1] == 'X') && s[0] != '0');
            if (modicon && Ui.TryParseModicon(s, out area, out addr)) { how = s + Lang.T(" in classic notation = ") + AreaInfo.Short(area) + " " + addr; return true; }
            area = chosen;
            if (Ui.ParseAddr(s, out addr)) { how = AreaInfo.Short(area) + " " + addr + Lang.T(" (in classic notation ") + Ui.Modicon(area, addr) + ")"; return true; }
            return false;
        }

        class WizardForm : AppForm
        {
            readonly MainForm main; readonly Panel host; readonly Label lStep, lTitle; internal readonly Button bNext, bBack;
            internal int Step; internal Conn Kind = Conn.Rtu;
            readonly Control[] pages = new Control[4];
            internal ComboBox cbPort; internal TextBox tbHost, tbIds; internal NumericUpDown nPort; internal CheckBox chkAll;
            internal ListView lvHits; Label lProg; ProgressBar pb; internal volatile bool Searching; volatile bool stop;
            internal TextBox tbAddr, tbExpect; internal ComboBox cbArea, cbType; internal Label lRead; internal Button bRead; internal Tag Read; internal bool Reading;
            Label lPort, lHost; Control rowPort, rowHost, rowTcpPort;
            readonly RadioButton[] kinds = new RadioButton[3];

            public WizardForm(MainForm main)
            {
                this.main = main;
                Text = Lang.T("Connection assistant"); Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false;
                ClientSize = new Size(600, 420);
                // everything in panels that lay themselves out: at 125–150 % fixed positions would overlap
                var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(18, 12, 18, 12) };
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                lStep = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(2, 0, 0, 0) };
                lTitle = new Label { AutoSize = true, Font = new Font("Segoe UI", 13f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 8) };
                host = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
                bNext = new Button { AutoSize = true, MinimumSize = new Size(110, 0), Text = Lang.T("Connect") };
                bBack = new Button { AutoSize = true, Text = Lang.T("Back") };
                var bClose = new Button { AutoSize = true, Text = Lang.T("Close"), DialogResult = DialogResult.Cancel };
                var foot = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 6, 0, 0) };
                foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                foot.Controls.Add(bClose, 0, 0); foot.Controls.Add(bBack, 2, 0); foot.Controls.Add(bNext, 3, 0);
                root.Controls.Add(lStep, 0, 0); root.Controls.Add(lTitle, 0, 1); root.Controls.Add(host, 0, 2); root.Controls.Add(foot, 0, 3);
                Controls.Add(root);
                CancelButton = bClose; AcceptButton = bNext;
                bNext.Click += (s, e) => Next(); bBack.Click += (s, e) => { stop = true; Go(Step - 1); };
                FormClosing += (s, e) => stop = true;
                pages[0] = PageKind(); pages[1] = PageSettings(); pages[2] = PageHits(); pages[3] = PageRegister();
                foreach (var p in pages) { p.Dock = DockStyle.Fill; p.Visible = false; host.Controls.Add(p); }
                Go(0);
            }

            static FlowLayoutPanel Col() { return new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false }; }
            static Label Txt(string s, bool muted) { return new Label { Text = s, AutoSize = true, MaximumSize = new Size(545, 0), Margin = new Padding(3, 3, 3, 8), ForeColor = muted ? Ui.Muted : Theme.Text }; }
            static FlowLayoutPanel Line(params Control[] c) { var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 6) }; foreach (var x in c) f.Controls.Add(x); return f; }
            static Label L(string s) { return new Label { Text = s, AutoSize = false, Size = new Size(150, 22), TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(3, 3, 3, 0) }; }

            Control PageKind()
            {
                var p = Col();
                var d = new[] { Lang.T("Directly to the PC, over RS485 or RS232, through a USB adapter"), Lang.T("On the network, through an Ethernet cable (Modbus TCP)"), Lang.T("Through a serial-to-Ethernet converter that sends RTU frames") };
                var x = new[] { Lang.T("Two wires, A and B (sometimes D+ / D−), and an adapter that appears as a COM port."), Lang.T("The device or gateway has an IP. Modbus TCP usually uses port 502."), Lang.T("Moxa, USR, Waveshare and others, in “transparent” mode. If you are not sure, try the option above first.") };
                var kk = new[] { Conn.Rtu, Conn.Tcp, Conn.RtuOverTcp };
                for (int i = 0; i < 3; i++)
                {
                    var k = kk[i];
                    kinds[i] = new RadioButton { Text = d[i], AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 8, 3, 0), Checked = i == 0 };
                    kinds[i].CheckedChanged += (s, e) => { if (((RadioButton)s).Checked) Kind = k; };
                    p.Controls.Add(kinds[i]);
                    var l = Txt(x[i], true); l.Margin = new Padding(22, 1, 3, 6); l.MaximumSize = new Size(520, 0); p.Controls.Add(l);
                }
                return p;
            }

            Control PageSettings()
            {
                var p = Col();
                cbPort = new ComboBox { Width = 260 };
                rowPort = Line(L(Lang.T("The adapter's port:")), cbPort); p.Controls.Add(rowPort);
                tbHost = new TextBox { Width = 160 }; rowHost = Line(L(Lang.T("The IP:")), tbHost); p.Controls.Add(rowHost);
                nPort = new NumericUpDown { Minimum = 1, Maximum = 65535, Width = 80, Value = 502 }; rowTcpPort = Line(L(Lang.T("The TCP port:")), nPort); p.Controls.Add(rowTcpPort);
                tbIds = new TextBox { Width = 160, Text = "1-10" }; p.Controls.Add(Line(L("Slave ID:"), tbIds));
                p.Controls.Add(Txt(Lang.T("The device's ID (address), from its menu. If you know it, enter just that; otherwise leave a range."), true));
                chkAll = new CheckBox { Text = Lang.T("Try all speeds and parities (takes longer)"), AutoSize = true }; p.Controls.Add(chkAll);
                return p;
            }

            Control PageHits()
            {
                var p = Col();
                lProg = new Label { AutoSize = false, Size = new Size(550, 40) }; p.Controls.Add(lProg);
                pb = new ProgressBar { Width = 550, Height = 12, Margin = new Padding(3, 0, 3, 8) }; p.Controls.Add(pb);
                lvHits = new ListView { Size = new Size(550, 190), View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, GridLines = true };
                lvHits.Columns.Add(Lang.T("Settings"), 300); lvHits.Columns.Add("ID", 60); lvHits.Columns.Add(Lang.T("Response"), 100);
                lvHits.SelectedIndexChanged += (s, e) => UpdateButtons(); lvHits.DoubleClick += (s, e) => Next();
                p.Controls.Add(lvHits);
                return p;
            }

            Control PageRegister()
            {
                var p = Col();
                p.Controls.Add(Txt(Lang.T("Take from the device's manual a register that is easy to check, for example the voltage or the temperature."), false));
                tbAddr = new TextBox { Width = 100 }; cbArea = Ui.AreaCombo(false); cbArea.Width = 200;
                p.Controls.Add(Line(L(Lang.T("Address in the manual:")), tbAddr, cbArea));
                cbType = Ui.Combo(200); cbType.Items.Add(new Item<int>(-1, Lang.T("I don't know")));
                foreach (var x in Codec.RegisterTypes) if (x != DataType.Bin16 && x != DataType.Hex16) cbType.Items.Add(new Item<int>((int)x, Codec.Name(x)));
                cbType.SelectedIndex = 0; p.Controls.Add(Line(L(Lang.T("Value type:")), cbType));
                tbExpect = new TextBox { Width = 100 }; var hint = new Label { Text = Lang.T("(optional; the type is worked out from it)"), AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(3, 6, 3, 0) };
                p.Controls.Add(Line(L(Lang.T("What the device shows:")), tbExpect, hint));
                bRead = new Button { Text = Lang.T("Read"), AutoSize = true }; bRead.Click += (s, e) => ReadFirst(); p.Controls.Add(bRead);
                lRead = new Label { AutoSize = false, Size = new Size(550, 90), Margin = new Padding(3, 8, 3, 0) }; p.Controls.Add(lRead);
                return p;
            }

            internal void Go(int step)
            {
                Step = Math.Max(0, Math.Min(3, step));
                for (int i = 0; i < 4; i++) pages[i].Visible = i == Step;
                lStep.Text = Lang.T("Step ") + (Step + 1) + Lang.T(" of 4");
                lTitle.Text = new[] { Lang.T("How is the device connected?"), Lang.T("Where should it be searched?"), Lang.T("Searching for the device"), Lang.T("The first register") }[Step];
                if (Step == 1)
                {
                    bool rtu = Kind == Conn.Rtu;
                    rowPort.Visible = chkAll.Visible = rtu; rowHost.Visible = rowTcpPort.Visible = !rtu;
                    if (rtu && cbPort.Items.Count == 0) { foreach (var x in CurrentPorts()) cbPort.Items.Add(main.PortLabel(x)); if (cbPort.Items.Count > 0) cbPort.SelectedIndex = cbPort.Items.Count - 1; }
                    if (tbHost.Text.Length == 0) tbHost.Text = main.tbHost.Text;
                }
                UpdateButtons();
            }

            WizHit Hit { get { return lvHits.SelectedItems.Count == 1 ? lvHits.SelectedItems[0].Tag as WizHit : null; } }

            void UpdateButtons()
            {
                bBack.Visible = Step > 0 && Step < 3;
                bNext.Text = Step == 0 ? Lang.T("Next") : Step == 1 ? Lang.T("Find") : Step == 2 ? (Searching ? Lang.T("Stop") : Lang.T("Use")) : Lang.T("Done");
                bNext.Enabled = Step != 2 || Searching || Hit != null;
            }

            internal void Next()
            {
                if (Step == 0) Go(1);
                else if (Step == 1) StartSearch();
                else if (Step == 2) { if (Searching) stop = true; else UseHit(); }
                else Done();
            }

            internal List<ConnSettings> Settings(out List<int> ids, out string err)
            {
                ids = new List<int>(); err = null;
                var u = new bool[256]; bool any;
                if (!ModbusSlave.ParseUnits(tbIds.Text, u, out any, out err) || any) { err = err ?? Lang.T("Enter actual IDs, e.g. 1-10."); return null; }
                for (int i = 1; i <= 247; i++) if (u[i]) ids.Add(i);
                if (Kind == Conn.Rtu)
                {
                    var port = PortName(cbPort.Text);
                    if (port.Length == 0) { err = Lang.T("There is no COM port. Plug the adapter into USB and come back to this step."); return null; }
                    return SerialCombos(port, chkAll.Checked);
                }
                if (tbHost.Text.Trim().Length == 0) { err = Lang.T("Enter the device's IP."); return null; }
                if (Kind == Conn.Tcp) { ids.Add(255); }   // direct TCP devices often respond at 255
                return new List<ConnSettings> { new ConnSettings { Type = Kind, Host = tbHost.Text.Trim(), TcpPort = (int)nPort.Value, Timeout = 600 } };
            }

            internal void StartSearch()
            {
                if (Searching) return;
                List<int> ids; string err;
                var combos = Settings(out ids, out err);
                if (combos == null) { MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (main.scanning || main.scan != null) { MessageBox.Show(this, Lang.T("A search is already running in the main window. Stop it first."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (main.Connected) main.Disconnect();
                Go(2); lvHits.Items.Clear(); stop = false; Searching = true; UpdateButtons();
                pb.Maximum = Math.Max(1, combos.Count * ids.Count); pb.Value = 0; lProg.ForeColor = Theme.Text; lProg.Text = Lang.T("Searching…");
                var th = new Thread(() =>
                {
                    string problem;
                    var hits = WizardSearch(combos, ids, () => stop, (d, n, s) => { try { BeginInvoke((Action)(() => { pb.Value = Math.Min(pb.Maximum, d); lProg.Text = Lang.T("Trying ") + s; })); } catch { } }, main.OnTraffic, out problem);
                    Searching = false;
                    try { BeginInvoke((Action)(() => SearchDone(hits, problem))); } catch { }
                }) { IsBackground = true, Name = "Wizard" };
                th.Start();
            }

            void SearchDone(List<WizHit> hits, string problem)
            {
                pb.Value = pb.Maximum;
                foreach (var h in hits) lvHits.Items.Add(new ListViewItem(new[] { h.S.Describe(), h.Id.ToString(CultureInfo.InvariantCulture), h.Ms + " ms" }) { Tag = h });
                if (hits.Count > 0) { lvHits.Items[0].Selected = true; lProg.ForeColor = Ui.Ok; lProg.Text = hits.Count == 1 ? Lang.T("The device was found.") : hits.Count > 5 ? Lang.T("It responds at several IDs. Some TCP devices answer on any ID: choose the one in their menu.") : Lang.T("Found ") + hits.Count + Lang.T(" devices. Choose one."); }
                else
                {
                    lProg.ForeColor = Ui.Err;
                    lProg.Text = problem ?? (stop ? Lang.T("Stopped.") : Kind == Conn.Rtu ? Lang.T("Nobody responded. Swap the A and B wires, check the power supply and the ID, then search again, possibly with all speeds.")
                        : Lang.T("The connection was made, but no ID responded. Check the ID or try ") + (Kind == Conn.Tcp ? Lang.T("the third option in step 1.") : Lang.T("the second option in step 1.")));
                }
                UpdateButtons();
            }

            internal void UseHit()
            {
                var h = Hit; if (h == null) return;
                var s = h.S.Clone(); s.Timeout = Math.Max(500, s.Timeout);
                main.ApplyConnSettings(s); main.nTimeout.Value = s.Timeout; main.lastSlave = h.Id;
                bNext.Enabled = false; lProg.ForeColor = Theme.Text; lProg.Text = Lang.T("Connecting…##2");
                main.afterConnect = () => { if (!IsDisposed && Visible) Go(3); };
                main.ToggleConnect();
            }

            internal void ReadFirst()
            {
                var c = main.client; if (Reading) return;
                Area area; int addr; string how;
                if (c == null) { Say(Lang.T("The connection was closed. Go back and search again."), Ui.Err); return; }
                if (!ParseManualAddress(tbAddr.Text, Ui.Get<Area>(cbArea), out area, out addr, out how)) { Say(Lang.T("Enter the address: a number, e.g. 40013, 12 or 0x0C."), Ui.Err); return; }
                Ui.Select(cbArea, area);
                double expect = 0; bool hasExpect = tbExpect.Text.Trim().Length > 0;
                if (hasExpect && (!Codec.TryParseNumber(tbExpect.Text.Trim(), out expect) || expect == 0)) { Say(Lang.T("“What the device shows”: a number other than 0, e.g. 230.4. Or leave it empty."), Ui.Err); return; }
                int ty = Ui.Get<int>(cbType);
                var t = new Tag { Name = "", Slave = (byte)main.lastSlave, Area = area, Address = addr, Type = AreaInfo.IsBit(area) ? DataType.Bool : ty >= 0 ? (DataType)ty : DataType.UInt16 };
                Read = null; Reading = true; bRead.Enabled = false; Say(Lang.T("Reading ") + how + "…", Ui.Muted);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string msg; Color col = Ui.Ok; bool ok = false;
                    try
                    {
                        if (AreaInfo.IsBit(area)) { bool b = c.ReadBits(t.Slave, area, addr, 1)[0]; msg = how + ": " + (b ? "1 (ON)" : "0 (OFF)"); }
                        else if (hasExpect)
                        {
                            int first; var regs = ReadAround(c, t, out first);
                            var g = GuessTypes(regs, first, addr, expect, 0.02, t.Type);
                            if (ty >= 0) g.RemoveAll(x => (int)x.Type != ty);
                            if (g.Count == 0) { msg = Lang.T("Read, but no interpretation gives ") + Codec.Fmt(expect) + Lang.T(". Check the address or the area (3x / 4x)."); col = Ui.Warn; }
                            else { var b = g[0]; t.Address = b.Address; t.Type = b.Type; t.Order = b.Order; t.Scale = b.Scale; msg = AreaInfo.Short(area) + " " + b.Address + " = " + b.Text + "\n" + Codec.Name(b.Type) + " " + Codec.OrderLabel(b.Type, b.Order) + (b.Scale != 1 ? Lang.T(", scale ") + Codec.Fmt(b.Scale) : "") + (b.Address != addr ? Lang.T(".  The address in the manual is shifted by 1 from the real one.") : ""); }
                        }
                        else { var r = c.ReadRegs(t.Slave, area, addr, t.Words); string txt; Codec.Decode(r, 0, t.Type, t.Order, 1, out txt); msg = how + " = " + txt + (ty < 0 ? Lang.T("\nRead as UINT16. If the value looks wrong, enter what the device shows and read again.") : ""); }
                        ok = true;
                    }
                    catch (ModbusException ex) { msg = ex.Message + Lang.T(". The device responds, but does not have this register: try another area (3x / 4x) or the address lower by 1."); col = Ui.Err; }
                    catch (Exception ex) { msg = ex.Message; col = Ui.Err; }
                    try { BeginInvoke((Action)(() => { Reading = false; bRead.Enabled = true; if (ok) Read = t; Say(msg, col); })); } catch { }
                });
            }

            void Say(string s, Color c) { lRead.Text = s; lRead.ForeColor = c; }

            internal void Done()
            {
                if (Read != null)
                {
                    main.PushUndo(Lang.T("Register from the assistant"));
                    lock (main.tagsLock) main.tags.Add(Read);
                    main.RebuildKeepSelection(new List<Tag> { Read });
                    main.StartPolling();
                }
                main.tabs.SelectedIndex = 0;
                DialogResult = DialogResult.OK; Close();
            }
        }
    }
}
