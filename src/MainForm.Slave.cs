using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    public enum SimKind { Fix, Rampa, Sinus, Aleator, Contor, Comuta }

    // a simulated register
    public class SimPoint
    {
        public string Name = "";
        public Area Area = Area.HoldingRegister;
        public int Address;
        public DataType Type = DataType.Int16;
        public WordOrder Order = WordOrder.ABCD;
        public double Scale = 1;
        public SimKind Sim = SimKind.Fix;
        public double Value, Min, Max = 100, Period = 60;
        public DateTime LastWrite;
        public string LastWriteText = "";
        public bool Written;
        internal double Acc;            // counter / last random value
        internal double NextRandomAt;
        internal DateTime ReadAt; internal bool ReadLit; internal volatile bool ReadNew;   // 1.18: just read by the master

        public bool IsBit { get { return AreaInfo.IsBit(Area); } }
        public int Words { get { return IsBit ? 1 : Codec.Words(Type); } }
        public SimPoint Clone() { return (SimPoint)MemberwiseClone(); }   // for Undo / Redo in Slave

        // 1.17.1: a bit is only Fixed or Random, between 0 and 1. Toggle / Ramp etc. from older lists become Random.
        public void FixBit()
        {
            if (!IsBit) { if (wasBit) { Max = 100; wasBit = false; } return; }
            wasBit = true;
            if (Sim != SimKind.Fix) Sim = SimKind.Aleator;
            Min = 0; Max = 1; Value = Value != 0 ? 1 : 0;
        }
        bool wasBit;

        public static string SimText(SimKind k)
        {
            switch (k)
            {
                case SimKind.Rampa: return Lang.T("Ramp");
                case SimKind.Sinus: return Lang.T("Sine");
                case SimKind.Aleator: return Lang.T("Random");
                case SimKind.Contor: return Lang.T("Counter");
                case SimKind.Comuta: return Lang.T("Toggle");
                default: return Lang.T("Fixed");
            }
        }

        public static SimKind ParseSim(string s)
        {
            foreach (SimKind k in Enum.GetValues(typeof(SimKind))) if (SimText(k) == s || k.ToString() == s) return k;
            return SimKind.Fix;
        }
    }

    public partial class MainForm
    {
        ComboBox cbSMode, cbSPort, cbSBaud, cbSParity, cbSData, cbSStop, cbSForceEx;
        NumericUpDown nSTcpPort, nSDelay, nSMaxRegs;
        TextBox tbSUnits; LogBox tbSLog;
        FlowLayoutPanel pSTcp, pSSerial;
        CheckBox chkSStrict, chkSSilent, chkSLog, chkSDecode;
        Button btnSStart;
        Label lblSStatus, lblSStats;
        DataGridView gridSlave;
        TabPage slavePage;

        readonly SlaveMemory slaveMem = new SlaveMemory();
        ModbusSlave slave;
        readonly List<SimPoint> simPoints = new List<SimPoint>();
        readonly object simLock = new object();
        readonly List<string> slaveQueue = new List<string>();
        readonly DecodeContext slaveCtx = new DecodeContext();
        System.Windows.Forms.Timer slaveTimer;
        readonly System.Diagnostics.Stopwatch simClock = System.Diagnostics.Stopwatch.StartNew();
        readonly Random simRnd = new Random();
        bool slaveFilling;
        int slaveDropped;

        // B11: the same order as in Read / write (Name, Area, Address, Modicon, Type, Order, Scale, Value…)
        const int SP_NAME = 0, SP_AREA = 1, SP_ADDR = 2, SP_MOD = 3, SP_TYPE = 4, SP_ORDER = 5, SP_SCALE = 6, SP_SIM = 7, SP_VAL = 8, SP_MIN = 9, SP_MAX = 10, SP_PER = 11, SP_WR = 12;

        string SlavePointsPath { get { return FileWithSuffix("slave_registre", ".txt"); } }

        TabPage BuildSlaveTab()
        {
            var page = new TabPage("Slave (simulator)") { Padding = new Padding(6), UseVisualStyleBackColor = true };
            slavePage = page;
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
            page.Controls.Add(t);

            // ---- row 1: connection ----
            var r1 = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
            slaveConnRow = r1;   // moves up to the top bar (AttachTabConnRows)
            cbSMode = Ui.Combo(150);
            cbSMode.Items.Add(new Item<SlaveMode>(SlaveMode.Tcp, "Modbus TCP (server)"));
            cbSMode.Items.Add(new Item<SlaveMode>(SlaveMode.RtuOverTcp, "RTU over TCP (server)"));
            cbSMode.Items.Add(new Item<SlaveMode>(SlaveMode.Rtu, "Modbus RTU (COM)"));
            cbSMode.SelectedIndex = 0;
            cbSMode.SelectedIndexChanged += (s, e) => UpdateSlaveUi();
            r1.Controls.Add(Lbl(Lang.T("Mode:"))); r1.Controls.Add(cbSMode);
            btnSFromMain = new Button { Text = Lang.T("From the main connection"), AutoSize = true, Margin = new Padding(3, 1, 8, 0) };
            btnSFromMain.Click += (s, e) => SlaveFromMain();
            new ToolTip().SetToolTip(btnSFromMain, Lang.T("Copies the main connection's settings (the Connection bar in Read / write): COM port, baud rate, parity (or the TCP port, so the simulator listens where the bar connects)."));
            r1.Controls.Add(btnSFromMain);

            pSTcp = Flow();
            nSTcpPort = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = 502, Width = 70 };
            pSTcp.Controls.Add(Lbl("Port:")); pSTcp.Controls.Add(nSTcpPort);
            r1.Controls.Add(pSTcp);

            pSSerial = Flow();
            cbSPort = new ComboBox { Width = 150, DropDownWidth = 330 };
            var bRef = new Button { Text = "⟳", Width = 28, Height = 25 };
            bRef.Click += (s, e) => LoadPortNamesAsync();
            new ToolTip().SetToolTip(bRef, Lang.T("Reload the COM port list"));
            cbSBaud = new ComboBox { Width = 80 };
            foreach (var b in new[] { "1200", "2400", "4800", "9600", "19200", "38400", "57600", "115200" }) cbSBaud.Items.Add(b);
            cbSBaud.Text = "19200";
            cbSParity = Ui.Combo(70);
            cbSParity.Items.Add(new Item<Parity>(Parity.None, Lang.T("N – none"))); cbSParity.Items.Add(new Item<Parity>(Parity.Even, Lang.T("E – even"))); cbSParity.Items.Add(new Item<Parity>(Parity.Odd, Lang.T("O – odd")));
            cbSParity.DropDownWidth = 110; cbSParity.SelectedIndex = 1;
            cbSData = Ui.Combo(42); cbSData.Items.Add("8"); cbSData.Items.Add("7"); cbSData.SelectedIndex = 0;
            cbSStop = Ui.Combo(42); cbSStop.Items.Add("1"); cbSStop.Items.Add("2"); cbSStop.SelectedIndex = 0;
            pSSerial.Controls.Add(Lbl("Port:")); pSSerial.Controls.Add(cbSPort); pSSerial.Controls.Add(bRef);
            pSSerial.Controls.Add(Lbl("Baud:")); pSSerial.Controls.Add(cbSBaud); pSSerial.Controls.Add(Lbl(Lang.T("Parity:"))); pSSerial.Controls.Add(cbSParity);
            pSSerial.Controls.Add(Lbl(Lang.T("Data:"))); pSSerial.Controls.Add(cbSData); pSSerial.Controls.Add(Lbl("Stop:")); pSSerial.Controls.Add(cbSStop);
            r1.Controls.Add(pSSerial);
            FillPorts(cbSPort);

            tbSUnits = new TextBox { Width = 150, Text = "1" };
            r1.Controls.Add(Lbl(Lang.T("Slave IDs:"))); r1.Controls.Add(tbSUnits);
            btnSStart = new Button { Text = Lang.T("▶ Start slave"), AutoSize = true, Margin = new Padding(12, 1, 3, 0) };
            btnSStart.Click += (s, e) => { if (slave != null) StopSlave(); else StartSlave(); };
            r1.Controls.Add(btnSStart);
            lblSStatus = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(8, 6, 0, 0), Text = Lang.T("Stopped") };
            r1.Controls.Add(lblSStatus);
            var tip = new ToolTip();
            tip.SetToolTip(tbSUnits, Lang.T("Which IDs it answers: 1   or   1,2,5-7   or   * (any ID).\nAll IDs see the same registers."));
            tip.SetToolTip(nSTcpPort, Lang.T("The port it listens on. The master (SCADA, HMI, another PC) connects to this PC's IP on this port.\nOn the first start Windows may ask for a firewall permission."));
            t.Controls.Add(r1, 0, 0);

            // ---- row 2: behaviour / faults ----
            var r2 = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 2, 0, 2) };
            chkSStrict = new CheckBox { Text = Lang.T("Exception 02 for addresses not in the table"), AutoSize = true, Margin = new Padding(6, 6, 14, 0) };
            chkSStrict.CheckedChanged += (s, e) => ApplySlaveOptions();
            nSMaxRegs = new NumericUpDown { Minimum = 1, Maximum = 125, Value = 125, Width = 55 };
            nSMaxRegs.ValueChanged += (s, e) => ApplySlaveOptions();
            nSDelay = new NumericUpDown { Minimum = 0, Maximum = 30000, Value = 0, Increment = 10, Width = 65 };
            nSDelay.ValueChanged += (s, e) => ApplySlaveOptions();
            chkSSilent = new CheckBox { Text = Lang.T("Do not respond (timeout)"), AutoSize = true, Margin = new Padding(14, 6, 10, 0) };
            chkSSilent.CheckedChanged += (s, e) => ApplySlaveOptions();
            cbSForceEx = Ui.Combo(170);
            cbSForceEx.Items.Add(new Item<byte>(0, Lang.T("normal response")));
            cbSForceEx.Items.Add(new Item<byte>(1, Lang.T("exception 01 – illegal function")));
            cbSForceEx.Items.Add(new Item<byte>(2, Lang.T("exception 02 – illegal address")));
            cbSForceEx.Items.Add(new Item<byte>(3, Lang.T("exception 03 – illegal value")));
            cbSForceEx.Items.Add(new Item<byte>(4, Lang.T("exception 04 – device failure")));
            cbSForceEx.Items.Add(new Item<byte>(6, Lang.T("exception 06 – busy")));
            cbSForceEx.DropDownWidth = 210; cbSForceEx.SelectedIndex = 0;
            cbSForceEx.SelectedIndexChanged += (s, e) => ApplySlaveOptions();
            r2.Controls.Add(chkSStrict);
            r2.Controls.Add(Lbl(Lang.T("Max registers/request:"))); r2.Controls.Add(nSMaxRegs);
            r2.Controls.Add(Lbl(Lang.T("Response delay ms:"))); r2.Controls.Add(nSDelay);
            r2.Controls.Add(chkSSilent);
            r2.Controls.Add(Lbl(Lang.T("Respond with:"))); r2.Controls.Add(cbSForceEx);
            tip.SetToolTip(chkSStrict, Lang.T("Checked: like a real device, reading an address that is not in the table returns exception 02.\nUnchecked: any address responds (with 0 if it is not in the table)."));
            tip.SetToolTip(nSMaxRegs, Lang.T("More registers in one request = exception 03 (some devices accept only 32 or 64)."));
            tip.SetToolTip(chkSSilent, Lang.T("Receives the requests but does not respond: the master sees a timeout. Good for testing communication alarms."));
            t.Controls.Add(r2, 0, 1);

            // ---- row 3: registers ----
            var r3 = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 4, 0, 2) };
            var bAdd = new Button { Text = Lang.T("+ Add…"), AutoSize = true };
            bAdd.Click += (s, e) => SlaveAdd();
            var bFromRead = new Button { Text = Lang.T("From Read / write"), AutoSize = true };
            bFromRead.Click += (s, e) => { List<Tag> l; lock (tagsLock) l = new List<Tag>(tags); SlaveLoadTags(l, Lang.T("the list in Read / write")); };
            var bTpl = new Button { Text = Lang.T("From template ▾"), AutoSize = true };
            bTpl.Click += (s, e) => SlaveTemplateMenu(bTpl);
            var bDel = new Button { Text = Lang.T("Delete"), AutoSize = true };
            bDel.Click += (s, e) => SlaveDeleteSelected();
            var bClear = new Button { Text = Lang.T("Clear table"), AutoSize = true };
            bClear.Click += (s, e) =>
            {
                int n; lock (simLock) n = simPoints.Count;
                if (n == 0) return;
                PushSlaveUndo();   // B11: can be undone, as in Read / write – no longer asks for confirmation
                lock (simLock) simPoints.Clear();
                RebuildSlaveMap(); FillSlaveGrid();
                Notify(Lang.T("Slave: table cleared (") + Ui.Count(n, Lang.T("register"), Lang.T("registers")) + Lang.T(")  ·  Ctrl+Z = undo"));
            };
            r3.Controls.AddRange(new Control[] { bAdd, bFromRead, bTpl, bDel, bClear });
            // B11: filter, as in Read / write
            var lS = Lbl("🔍"); lS.Margin = new Padding(12, 7, 0, 0);
            tbSFilter = new TextBox { Width = 160, Margin = new Padding(3, 4, 0, 3) };
            tbSFilter.TextChanged += (s, e) => ApplySlaveFilter();
            tbSFilter.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { tbSFilter.Text = ""; e.Handled = e.SuppressKeyPress = true; } };
            new ToolTip().SetToolTip(tbSFilter, Lang.T("Show only the registers that contain the text (name, address, Modicon, type, simulation). Esc clears."));
            r3.Controls.Add(lS); r3.Controls.Add(tbSFilter);
            r3.Controls.Add(new Label
            {
                AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(12, 7, 0, 0),
                Text = Lang.T("Simulation: Fixed = the value written by you or by the master · Ramp / Sine between Min and Max, over a Period · Random · Counter: from Min, +Max every Period · Toggle: Min ↔ Max. Bits: only Fixed or Random (0 / 1)")
            });
            t.Controls.Add(r3, 0, 2);

            gridSlave = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersWidth = 24, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2
            };
            gridSlave.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Name"), Width = 180, MinimumWidth = 180, FillWeight = 45, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            var cArea = new DataGridViewComboBoxColumn { HeaderText = Lang.T("Area"), Width = 92, FlatStyle = FlatStyle.Flat };
            foreach (var a in AreaInfo.All) cArea.Items.Add(AreaInfo.Short(a));
            gridSlave.Columns.Add(cArea);
            gridSlave.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Address"), Width = 62 });
            gridSlave.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Modicon", Width = 70, ToolTipText = Lang.T("The address in classic notation (40001 = HR 0). Editable, as in Read / write.") });
            var cType = new DataGridViewComboBoxColumn { HeaderText = Lang.T("Type"), Width = 86, FlatStyle = FlatStyle.Flat };
            cType.Items.Add("BOOL");
            foreach (var x in Codec.RegisterTypes) cType.Items.Add(Codec.Name(x));
            gridSlave.Columns.Add(cType);
            var cOrd = new DataGridViewComboBoxColumn { HeaderText = Lang.T("Order"), Width = 74, FlatStyle = FlatStyle.Flat };
            cOrd.Items.Add("—"); cOrd.Items.Add("AB"); cOrd.Items.Add("BA");
            foreach (WordOrder o in Enum.GetValues(typeof(WordOrder))) { cOrd.Items.Add(o.ToString()); cOrd.Items.Add(Codec.OrderLabel(DataType.Float64, o)); }
            gridSlave.Columns.Add(cOrd);
            gridSlave.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Scale"), Width = 50 });
            var cSim = new DataGridViewComboBoxColumn { HeaderText = Lang.T("Simulation"), Width = 84, FlatStyle = FlatStyle.Flat };
            foreach (SimKind k in Enum.GetValues(typeof(SimKind))) cSim.Items.Add(SimPoint.SimText(k));
            gridSlave.Columns.Add(cSim);
            gridSlave.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Value"), Width = 110 });
            gridSlave.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Min", Width = 64 });
            gridSlave.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Max", Width = 64 });
            gridSlave.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Period s"), Width = 88 });
            gridSlave.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Written by master"), Width = 170, MinimumWidth = 170, FillWeight = 55, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true });
            gridSlave.DefaultCellStyle.Font = new Font("Segoe UI", 9.5f);
            gridSlave.Columns[SP_VAL].DefaultCellStyle.Font = new Font("Consolas", 10.5f, FontStyle.Bold);
            gridSlave.Columns[SP_VAL].DefaultCellStyle.ForeColor = Ui.Accent;
            gridSlave.Columns[SP_VAL].DefaultCellStyle.BackColor = Color.FromArgb(249, 249, 249);
            foreach (int c in new[] { SP_SCALE, SP_VAL, SP_MIN, SP_MAX, SP_PER }) gridSlave.Columns[c].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            foreach (DataGridViewColumn c in gridSlave.Columns) { c.SortMode = DataGridViewColumnSortMode.Programmatic; if (c.AutoSizeMode != DataGridViewAutoSizeColumnMode.Fill) c.MinimumWidth = 30; }
            gridSlave.CellPainting += TintSlaveCell;   // 1.18
            gridSlave.ColumnHeaderMouseClick += (s, e) => { if (e.Button == MouseButtons.Left) SlaveSortBy(e.ColumnIndex); };
            gridSlave.Columns[SP_WR].DefaultCellStyle.ForeColor = Color.FromArgb(176, 82, 0);
            gridSlave.Columns[SP_WR].DefaultCellStyle.BackColor = Color.FromArgb(249, 249, 249);
            gridSlave.CellClick += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var col = gridSlave.Columns[e.ColumnIndex];
                if (col is DataGridViewComboBoxColumn)
                {
                    gridSlave.CurrentCell = gridSlave.Rows[e.RowIndex].Cells[e.ColumnIndex];
                    gridSlave.BeginEdit(true);
                    var cb = gridSlave.EditingControl as ComboBox;
                    if (cb != null) cb.DroppedDown = true;
                }
            };
            gridSlave.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (gridSlave.IsCurrentCellDirty && gridSlave.CurrentCell.OwningColumn is DataGridViewComboBoxColumn)
                    gridSlave.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            gridSlave.CellValueChanged += (s, e) => { if (!slaveFilling && e.RowIndex >= 0) SlaveCellChanged(e.RowIndex, e.ColumnIndex); };
            // several rows selected: a change in Area/Type/Order/Scale/Simulation/Min/Max/Period applies to all
            gridSlave.CellBeginEdit += (s, e) =>
            {
                var pm = slavePending; slavePending = null; slaveMulti = null;
                if (!SlaveMultiCol(e.ColumnIndex)) return;
                var p0 = gridSlave.Rows[e.RowIndex].Tag as SimPoint;
                if (pm != null && pm.Contains(p0)) { slaveMulti = pm; return; }
                if (gridSlave.SelectedRows.Count > 1 && gridSlave.Rows[e.RowIndex].Selected) slaveMulti = SelectedSim();
            };
            gridSlave.DataError += (s, e) => { e.ThrowException = false; };
            gridSlave.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete && !gridSlave.IsCurrentCellInEditMode) { SlaveDeleteSelected(); e.Handled = true; } };
            BuildSlaveMenu();
            t.Controls.Add(gridSlave, 0, 3);

            // ---- log ----
            var logPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 4, 0, 0) };
            logPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            logPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var lb = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            chkSLog = new CheckBox { Text = Lang.T("Request / response log"), AutoSize = true, Checked = true, Margin = new Padding(3, 6, 10, 0) };
            chkSDecode = new CheckBox { Text = Lang.T("Decode"), AutoSize = true, Checked = true, Margin = new Padding(3, 6, 10, 0) };
            var bLogClear = new Button { Text = Lang.T("Clear"), AutoSize = true };
            bLogClear.Click += (s, e) => tbSLog.Clear();
            var bLogParse = new Button { Text = "→ Parser", AutoSize = true };
            bLogParse.Click += (s, e) => SendToParser(tbSLog.SelectionLength > 0 ? tbSLog.SelectedText : tbSLog.Text);
            var bStatReset = new Button { Text = Lang.T("Reset statistics"), AutoSize = true };
            bStatReset.Click += (s, e) => { if (slave != null) slave.Stats.Reset(); UpdateSlaveStats(); };
            lblSStats = new Label { AutoSize = true, Margin = new Padding(14, 7, 0, 0), Font = new Font("Consolas", 9.5f) };
            lb.Controls.AddRange(new Control[] { chkSLog, chkSDecode, bLogClear, bLogParse, bStatReset, lblSStats });
            logPanel.Controls.Add(lb, 0, 0);
            tbSLog = new LogBox { Dock = DockStyle.Fill };
            logPanel.Controls.Add(tbSLog, 0, 1);
            t.Controls.Add(logPanel, 0, 4);

            slaveTimer = new System.Windows.Forms.Timer { Interval = 250 };
            slaveTimer.Tick += (s, e) => SlaveTick();
            slaveTimer.Start();

            LoadSlavePoints();
            UpdateSlaveUi();
            return page;
        }

        Button btnSFromMain;

        // A10: the simulator with the same settings as the Connection bar
        void SlaveFromMain()
        {
            if (slave != null) { lblSStatus.Text = Lang.T("Stop the simulator first."); lblSStatus.ForeColor = Ui.Err; return; }
            var c = ConnType;
            Ui.Select(cbSMode, c == Conn.Rtu ? SlaveMode.Rtu : c == Conn.RtuOverTcp ? SlaveMode.RtuOverTcp : SlaveMode.Tcp);
            if (c == Conn.Rtu)
            {
                cbSPort.Text = PortLabel(PortName(cbPort.Text)); cbSBaud.Text = cbBaud.Text;
                Ui.Select(cbSParity, Ui.Get<Parity>(cbParity)); cbSData.SelectedIndex = cbData.SelectedIndex; cbSStop.SelectedIndex = cbStop.SelectedIndex;
                lblSStatus.Text = Lang.T("Settings copied from Connection: ") + PortName(cbPort.Text) + " " + cbBaud.Text + " " + cbData.Text + ConnSettings.ParityText(Ui.Get<Parity>(cbParity)) + cbStop.Text;
            }
            else
            {
                nSTcpPort.Value = nTcpPort.Value;
                lblSStatus.Text = Lang.T("Settings copied from Connection: listening on port ") + nTcpPort.Value + Lang.T(" (the bar above connects to 127.0.0.1:") + nTcpPort.Value + ")";
            }
            lblSStatus.ForeColor = Ui.Muted;
            UpdateSlaveUi();
        }

        void UpdateSlaveUi()
        {
            var m = Ui.Get<SlaveMode>(cbSMode);
            pSTcp.Visible = m != SlaveMode.Rtu;
            pSSerial.Visible = m == SlaveMode.Rtu;
            bool on = slave != null;
            cbSMode.Enabled = !on; pSTcp.Enabled = !on; pSSerial.Enabled = !on; tbSUnits.Enabled = !on;
            if (btnSFromMain != null) btnSFromMain.Enabled = !on;
            btnSStart.Text = on ? Lang.T("■ Stop slave") : Lang.T("▶ Start slave");
            UpdateSlaveStats();
        }

        void ApplySlaveOptions()
        {
            if (slave == null) return;
            slave.Strict = chkSStrict.Checked;
            slave.MaxRegs = (int)nSMaxRegs.Value;
            slave.DelayMs = (int)nSDelay.Value;
            slave.Silent = chkSSilent.Checked;
            slave.ForceException = cbSForceEx.SelectedItem != null ? Ui.Get<byte>(cbSForceEx) : (byte)0;
        }

        void StartSlave()
        {
            if (Ui.Get<SlaveMode>(cbSMode) == SlaveMode.Rtu && !string.IsNullOrEmpty(cbSPort.Text) && !ReleaseMainPort(cbSPort.Text, Lang.T("start the simulator on it"))) return;
            var sl = new ModbusSlave(slaveMem);
            bool any; string err;
            if (!ModbusSlave.ParseUnits(tbSUnits.Text, sl.Units, out any, out err)) { MessageBox.Show(this, err, "Slave", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            sl.AnyUnit = any;
            sl.Frame += OnSlaveFrame;
            sl.Info += (m, isErr) => SlaveLogLine("-- " + m, isErr);
            sl.ClientsChanged += () => { try { BeginInvoke((Action)UpdateSlaveStats); } catch { } };
            sl.Written += OnSlaveWritten; sl.WasRead += OnSlaveRead;
            var m2 = Ui.Get<SlaveMode>(cbSMode);
            try
            {
                if (m2 == SlaveMode.Rtu)
                {
                    int baud; if (!int.TryParse(cbSBaud.Text, out baud) || baud < 300) baud = 19200;
                    if (PortName(cbSPort.Text).Length == 0) throw new InvalidOperationException(Lang.T("Choose the COM port from the list (⟳ reloads the list)."));
                    sl.StartSerial(PortName(cbSPort.Text), baud, Ui.Get<Parity>(cbSParity), cbSData.Text == "7" ? 7 : 8, cbSStop.Text == "2" ? StopBits.Two : StopBits.One);
                    lblSStatus.Text = Lang.T("Listening on ") + PortName(cbSPort.Text) + " " + baud + " " + ConnSettings.ParityText(Ui.Get<Parity>(cbSParity)) + ", ID " + tbSUnits.Text.Trim();
                }
                else
                {
                    sl.StartTcp((int)nSTcpPort.Value, m2 == SlaveMode.RtuOverTcp);
                    lblSStatus.Text = Lang.T("Listening on port ") + nSTcpPort.Value + " (" + LocalIps() + "), ID " + tbSUnits.Text.Trim();
                }
            }
            catch (Exception ex)
            {
                string msg = ex.Message;
                if (ex is UnauthorizedAccessException) msg = Lang.T("Port ") + PortName(cbSPort.Text) + Lang.T(" is used by another application (or by the Modbus connection / Terminal in this one).");
                else if (ex is System.Net.Sockets.SocketException && ((System.Net.Sockets.SocketException)ex).ErrorCode == 10048)
                    msg = Lang.T("Port ") + nSTcpPort.Value + Lang.T(" is already used by another application. Choose another port (e.g. 5020).");
                lblSStatus.Text = Lang.T("Error: ") + msg; lblSStatus.ForeColor = Ui.Err;
                Notify(Lang.T("Slave: does not start – ") + msg, Lv.Error);
                return;
            }
            slave = sl;
            ApplySlaveOptions();
            slaveCtx.Reset();
            lblSStatus.ForeColor = Ui.Ok;
            Notify(Lang.T("Slave started: ") + lblSStatus.Text);
            UpdateSlaveUi();
        }

        void StopSlave()
        {
            var s = slave; slave = null;
            if (s != null) s.Stop();
            if (s != null && !IsDisposed && !Disposing) Notify(Lang.T("Slave stopped."), Lv.Info);
            lblSStatus.Text = Lang.T("Stopped"); lblSStatus.ForeColor = Ui.Muted;
            UpdateSlaveUi();
        }

        static string LocalIps()
        {
            var l = new List<string>();
            try
            {
                foreach (var a in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
                    if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a)) l.Add(a.ToString());
            }
            catch { }
            return l.Count > 0 ? string.Join(", ", l.ToArray()) : "127.0.0.1";
        }

        // ---------- log ----------

        void OnSlaveFrame(bool tx, string who, byte[] data, string note)
        {
            if (chkSLog == null || !chkSLog.Checked) return;
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + (tx ? "  TX  " : "  RX  ") + Codec.Hex(data) + (note != null ? "    ← " + note : "");
            if (chkSDecode.Checked && note == null && data.Length > 0)
            {
                try
                {
                    var proto = slave != null && slave.Mode == SlaveMode.Tcp ? FrameProto.Tcp : FrameProto.Rtu;
                    var sb = new StringBuilder(line);
                    lock (slaveCtx)
                        foreach (var f in MbDecoder.Decode(data, proto, !tx, slaveCtx))
                            sb.Append("\r\n               ↳ ").Append(f.Summary);
                    line = sb.ToString();
                }
                catch { }
            }
            SlaveLogLine(line, false);
        }

        void SlaveLogLine(string line, bool err)
        {
            lock (slaveQueue)
            {
                if (slaveQueue.Count > 3000) { slaveDropped++; return; }
                slaveQueue.Add(line);
            }
        }

        void FlushSlaveLog()
        {
            string[] lines;
            lock (slaveQueue)
            {
                if (slaveQueue.Count == 0) return;
                lines = slaveQueue.ToArray(); slaveQueue.Clear();
            }
            var sb = new StringBuilder();
            foreach (var l in lines) sb.Append(l).Append("\r\n");
            if (slaveDropped > 0) { sb.Append("… " + slaveDropped + Lang.T(" lines skipped (too much traffic)\r\n")); slaveDropped = 0; }
            tbSLog.AppendLog(sb.ToString(), 400000, 200000);
        }

        void UpdateSlaveStats()
        {
            if (lblSStats == null) return;
            var s = slave;
            if (s == null) { lblSStats.Text = ""; return; }
            var st = s.Stats;
            lblSStats.Text = Lang.T("Requests: ") + st.Requests + Lang.T("   Responses: ") + st.Replies + Lang.T("   Exceptions: ") + st.Exceptions +
                Lang.T("   No response: ") + st.Ignored + Lang.T("   Bad CRC: ") + st.CrcErrors + (s.Mode != SlaveMode.Rtu ? Lang.T("   Masters connected: ") + s.ClientCount : "");
        }

        // ---------- simulation ----------

        void SlaveTick()
        {
            FlushSlaveLog();
            UpdateSlaveStats();
            double t = simClock.Elapsed.TotalSeconds;
            List<SimPoint> pts;
            lock (simLock) pts = new List<SimPoint>(simPoints);
            foreach (var p in pts)
            {
                if (p.Sim == SimKind.Fix) continue;
                double per = p.Period > 0.1 ? p.Period : 0.1;
                if (p.IsBit)
                {
                    bool v;
                    if (p.Sim == SimKind.Aleator) { if (t >= p.NextRandomAt) { p.Acc = simRnd.Next(2); p.NextRandomAt = t + per; } v = p.Acc != 0; }
                    else v = ((long)Math.Floor(t / per)) % 2 == 1;
                    slaveMem.SetBit(p.Area, p.Address, v);
                    p.Value = v ? 1 : 0;
                    continue;
                }
                double val;
                switch (p.Sim)
                {
                    case SimKind.Rampa: val = p.Min + (p.Max - p.Min) * ((t % per) / per); break;
                    case SimKind.Sinus: val = (p.Min + p.Max) / 2 + (p.Max - p.Min) / 2 * Math.Sin(2 * Math.PI * t / per); break;
                    case SimKind.Aleator:
                        if (t >= p.NextRandomAt) { p.Acc = p.Min + simRnd.NextDouble() * (p.Max - p.Min); p.NextRandomAt = t + Math.Min(per, 1); }
                        val = p.Acc; break;
                    case SimKind.Contor:
                        val = p.Min + p.Max * (t / per) + p.Acc; break;
                    case SimKind.Comuta: val = ((long)Math.Floor(t / per)) % 2 == 1 ? p.Max : p.Min; break;
                    default: val = p.Value; break;
                }
                p.Value = val;
                WritePoint(p, val);
            }
            if (slavePage != null && tabs.SelectedTab == slavePage) RefreshSlaveValues();
        }

        // writes an engineering value to the slave memory, with the point's type, order and scale
        void WritePoint(SimPoint p, double val)
        {
            if (p.IsBit) { slaveMem.SetBit(p.Area, p.Address, val != 0); return; }
            if (p.Address + p.Words > 65536) return;
            double raw = p.Scale != 0 ? val / p.Scale : val;
            bool isFloat = p.Type == DataType.Float32 || p.Type == DataType.Float64;
            if (!isFloat)
            {
                raw = Math.Round(raw);
                double lo, hi;
                switch (p.Type)
                {
                    case DataType.Int16: lo = short.MinValue; hi = short.MaxValue; break;
                    case DataType.Int32: lo = int.MinValue; hi = int.MaxValue; break;
                    case DataType.UInt32: lo = 0; hi = uint.MaxValue; break;
                    case DataType.Int64: lo = -9.2e18; hi = 9.2e18; break;
                    case DataType.UInt64: lo = 0; hi = 1.8e19; break;
                    default: lo = 0; hi = ushort.MaxValue; break;
                }
                raw = Math.Max(lo, Math.Min(hi, raw));
            }
            string err;
            var w = Codec.Encode(p.Type, p.Order, 1, raw.ToString("R", CultureInfo.InvariantCulture), out err);
            if (w != null) slaveMem.SetRegs(p.Area, p.Address, w);
        }

        string ReadPointText(SimPoint p)
        {
            if (p.IsBit) return slaveMem.GetBit(p.Area, p.Address) ? "1" : "0";
            if (p.Address + p.Words > 65536) return "?";
            var w = slaveMem.GetRegs(p.Area, p.Address, p.Words);
            string text;
            Codec.Decode(w, 0, p.Type, p.Order, p.Scale, out text);
            return text;
        }

        double ReadPointValue(SimPoint p)
        {
            if (p.IsBit) return slaveMem.GetBit(p.Area, p.Address) ? 1 : 0;
            var w = slaveMem.GetRegs(p.Area, p.Address, p.Words);
            string text;
            return Codec.Decode(w, 0, p.Type, p.Order, p.Scale, out text);
        }

        // called from the slave thread when the master writes
        void OnSlaveWritten(Area area, int addr, int count)
        {
            var now = DateTime.Now;
            lock (simLock)
                foreach (var p in simPoints)
                {
                    if (p.Area != area) continue;
                    if (p.Address + p.Words - 1 < addr || p.Address > addr + count - 1) continue;
                    p.Written = true; p.LastWrite = now;
                    if (p.Sim != SimKind.Fix) p.Sim = SimKind.Fix;   // otherwise the simulation would overwrite the written value at once
                }
            try { BeginInvoke((Action)(() => { SlaveAfterMasterWrite(); })); } catch { }
        }

        void SlaveAfterMasterWrite()
        {
            List<SimPoint> pts;
            lock (simLock) pts = new List<SimPoint>(simPoints);
            foreach (var p in pts)
                if (p.Written)
                {
                    p.Written = false;
                    p.Value = ReadPointValue(p);
                    p.LastWriteText = p.LastWrite.ToString("HH:mm:ss") + "  →  " + ReadPointText(p);
                }
            FillSlaveGrid(true);
        }

        void RefreshSlaveValues()
        {
            if (gridSlave.IsCurrentCellInEditMode) return;
            slaveFilling = true;
            foreach (DataGridViewRow row in gridSlave.Rows)
            {
                var p = row.Tag as SimPoint; if (p == null) continue;
                var txt = ReadPointText(p);
                if (!Equals(row.Cells[SP_VAL].Value, txt)) row.Cells[SP_VAL].Value = txt;
                if (!Equals(row.Cells[SP_WR].Value, p.LastWriteText)) row.Cells[SP_WR].Value = p.LastWriteText;
            }
            slaveFilling = false;
        }

        void RebuildSlaveMap()
        {
            slaveMem.ClearDefined();
            lock (simLock) foreach (var p in simPoints) slaveMem.Define(p.Area, p.Address, p.Words);
        }

        void FillSlaveGrid(bool keepScroll = true)
        {
            slaveFilling = true;
            int first = gridSlave.FirstDisplayedScrollingRowIndex;
            var sel = new List<SimPoint>();
            foreach (DataGridViewRow r in gridSlave.SelectedRows) { var p = r.Tag as SimPoint; if (p != null) sel.Add(p); }
            gridSlave.Rows.Clear();
            List<SimPoint> pts;
            lock (simLock) pts = new List<SimPoint>(simPoints);
            var rows = new List<DataGridViewRow>();
            foreach (var p in pts)
            {
                p.FixBit();
                var row = new DataGridViewRow();
                row.CreateCells(gridSlave, p.Name, AreaInfo.Short(p.Area), p.Address.ToString(CultureInfo.InvariantCulture), Ui.Modicon(p.Area, p.Address),
                    p.IsBit ? "BOOL" : Codec.Name(p.Type), Codec.OrderLabel(p.IsBit ? DataType.Bool : p.Type, p.Order), p.IsBit ? "—" : Codec.Fmt(p.Scale), SimPoint.SimText(p.Sim),
                    ReadPointText(p), Codec.Fmt(p.Min), Codec.Fmt(p.Max), Codec.Fmt(p.Period), p.LastWriteText);
                row.Tag = p;
                SetTypeCell(row.Cells[SP_TYPE] as DataGridViewComboBoxCell, p.IsBit, p.Type);
                SetOrderCell(row.Cells[SP_ORDER] as DataGridViewComboBoxCell, p.IsBit ? DataType.Bool : p.Type, p.Order);
                if (p.IsBit) { row.Cells[SP_ORDER].ReadOnly = true; row.Cells[SP_SCALE].ReadOnly = true; row.Cells[SP_TYPE].ReadOnly = true; row.Cells[SP_MIN].ReadOnly = row.Cells[SP_MAX].ReadOnly = true; SetBitSims(row.Cells[SP_SIM] as DataGridViewComboBoxCell, p.Sim); }
                if (p.Sim == SimKind.Fix || p.IsBit) { row.Cells[SP_MIN].Style.ForeColor = Ui.Muted; row.Cells[SP_MAX].Style.ForeColor = Ui.Muted; }
                if (p.Sim == SimKind.Fix) row.Cells[SP_PER].Style.ForeColor = Ui.Muted;
                rows.Add(row);
            }
            gridSlave.Rows.AddRange(rows.ToArray());
            foreach (DataGridViewRow r in gridSlave.Rows) r.Selected = sel.Contains(r.Tag as SimPoint);
            ApplySlaveFilter();
            if (keepScroll && first >= 0 && first < gridSlave.Rows.Count) try { gridSlave.FirstDisplayedScrollingRowIndex = first; } catch { }
            slaveFilling = false;
        }

        static void SetBitSims(DataGridViewComboBoxCell c, SimKind now)
        {
            if (c == null) return;
            c.Items.Clear(); c.Items.Add(SimPoint.SimText(SimKind.Fix)); c.Items.Add(SimPoint.SimText(SimKind.Aleator));
            c.Value = SimPoint.SimText(now);
        }

        List<SimPoint> slaveMulti, slavePending;

        static bool SlaveMultiCol(int c)
        {
            return c == SP_AREA || c == SP_TYPE || c == SP_ORDER || c == SP_SCALE || c == SP_SIM || c == SP_MIN || c == SP_MAX || c == SP_PER;
        }

        void SlaveCellChanged(int row, int col)
        {
            var p = gridSlave.Rows[row].Tag as SimPoint;
            if (p == null) return;
            PushSlaveUndo();
            string s = Convert.ToString(gridSlave.Rows[row].Cells[col].Value) ?? "";
            bool remap = false, refill = false;
            SlaveApply(p, col, s, ref remap, ref refill);
            var multi = slaveMulti; slaveMulti = null;
            if (multi != null && multi.Count > 1 && multi.Contains(p) && SlaveMultiCol(col))
            {
                foreach (var o in multi) if (o != p) SlaveApply(o, col, s, ref remap, ref refill);
                refill = true;
                BeginInvoke((Action)(() => { foreach (DataGridViewRow r in gridSlave.Rows) r.Selected = multi.Contains(r.Tag as SimPoint); }));
            }
            if (remap) RebuildSlaveMap();
            if (refill) BeginInvoke((Action)(() => FillSlaveGrid()));
        }

        void SlaveApply(SimPoint p, int col, string s, ref bool remap, ref bool refill)
        {
            double d;
            switch (col)
            {
                case SP_NAME: p.Name = s; break;
                case SP_AREA:
                    foreach (var a in AreaInfo.All) if (AreaInfo.Short(a) == s) p.Area = a;
                    remap = refill = true; break;
                case SP_ADDR:
                    int addr;
                    if (Ui.ParseAddr(s, out addr) && addr >= 0 && addr <= 65535) p.Address = addr;
                    remap = refill = true; break;
                case SP_MOD:
                    Area ma; int maddr;
                    if (Ui.TryParseModicon(s, out ma, out maddr))
                    {
                        p.Area = ma; p.Address = maddr;
                        if (p.IsBit) p.Type = DataType.Int16;
                    }
                    remap = refill = true; break;
                case SP_TYPE:
                    DataType t;
                    if (Codec.TryParseType(s, out t) && t != DataType.Bool && !p.IsBit) { p.Type = t; p.Order = Codec.Normalize(t, p.Order); }
                    remap = refill = true; break;
                case SP_ORDER:
                    WordOrder wo;
                    if (!p.IsBit && Codec.TryParseOrder(p.Type, s, out wo)) p.Order = wo;
                    refill = true; break;
                case SP_SCALE: if (Codec.TryParseNumber(s, out d) && d != 0) p.Scale = d; break;
                case SP_SIM:
                    p.Sim = SimPoint.ParseSim(s);
                    if (p.Sim == SimKind.Contor) p.Acc = p.Value - p.Min - p.Max * (simClock.Elapsed.TotalSeconds / Math.Max(0.1, p.Period));
                    refill = true; break;
                case SP_VAL:
                    if (p.IsBit) { string sl = s.Trim().ToLowerInvariant(); d = (sl == "1" || sl == "on" || sl == "true" || sl == "da") ? 1 : 0; }
                    else if (!Codec.TryParseNumber(s, out d)) { refill = true; break; }
                    p.Value = d;
                    if (p.Sim != SimKind.Fix) p.Sim = SimKind.Fix;
                    WritePoint(p, d);
                    refill = true; break;
                case SP_MIN: if (Codec.TryParseNumber(s, out d)) p.Min = d; break;
                case SP_MAX: if (Codec.TryParseNumber(s, out d)) p.Max = d; break;
                case SP_PER: if (Codec.TryParseNumber(s, out d) && d > 0) p.Period = d; break;
            }
            p.FixBit();
            if (col == SP_ORDER || col == SP_SCALE || col == SP_TYPE) { if (p.Sim == SimKind.Fix) WritePoint(p, p.Value); }
        }

        // ---------- sources of registers ----------

        static SimPoint FromTag(Tag g)
        {
            return new SimPoint
            {
                Name = g.Name.Length > 0 ? g.Name : g.AutoName(), Area = g.Area, Address = g.Address,
                Type = AreaInfo.IsBit(g.Area) ? DataType.Int16 : g.Type, Order = g.Order, Scale = g.Scale == 0 ? 1 : g.Scale,
                Sim = SimKind.Fix, Min = 0, Max = 100, Period = 60
            };
        }

        void SlaveLoadTags(List<Tag> list, string source)
        {
            if (list.Count == 0) { MessageBox.Show(this, Lang.T("The list is empty."), "Slave"); return; }
            bool replace = true;
            if (simPoints.Count > 0)
            {
                int n; lock (simLock) n = simPoints.Count;
                int r = Ui.Ask(this, Lang.T("Slave – new registers"),
                    Lang.T("The simulator already has ") + Ui.Count(n, Lang.T("register"), Lang.T("registers")) + Lang.T(".\nWhat to do with ") + (list.Count == 1 ? Lang.T("the register") : Lang.T("the ") + Ui.Count(list.Count, Lang.T("register"), Lang.T("registers"))) + Lang.T(" from ##2") + source + "?",
                    Lang.T("“Replace” deletes the registers simulated now (Ctrl+Z brings them back). “Add” keeps them and puts the new ones after them."),
                    1, Lang.T("Replace"), Lang.T("Add"), Lang.T("Cancel"));
                if (r != 0 && r != 1) return;
                replace = r == 0;
            }
            var ids = new SortedDictionary<int, bool>();
            PushSlaveUndo();
            lock (simLock)
            {
                if (replace) simPoints.Clear();
                foreach (var g in list) { simPoints.Add(FromTag(g)); ids[g.Slave] = true; }
            }
            if (slave == null && ids.Count > 0)
            {
                var l = new List<string>(); foreach (var k in ids.Keys) l.Add(k.ToString());
                tbSUnits.Text = string.Join(",", l.ToArray());
            }
            RebuildSlaveMap();
            lock (simLock) foreach (var p in simPoints) if (p.Sim == SimKind.Fix) WritePoint(p, p.Value);
            FillSlaveGrid(false);
        }

        void SlaveAdd()
        {
            using (var d = new AddDialog(1, Area.HoldingRegister, DataType.Int16, WordOrder.ABCD))
            {
                if (d.ShowDialog(this) != DialogResult.OK || d.Result.Count == 0) return;
                PushSlaveUndo();
                lock (simLock) foreach (var g in d.Result) simPoints.Add(FromTag(g));
                RebuildSlaveMap();
                FillSlaveGrid();
            }
        }

        void SlaveTemplateMenu(Control anchor)
        {
            var m = new ContextMenuStrip();
            var names = TemplateNames();
            if (names.Count == 0) m.Items.Add(new ToolStripMenuItem(Lang.T("(no template saved)")) { Enabled = false });
            foreach (var n in names)
            {
                string name = n;
                m.Items.Add(name, null, (s, e) =>
                {
                    try { SlaveLoadTags(TagIO.Load(TemplatePath(name)), Lang.T("template “") + name + "”"); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, Lang.T("Open error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
                });
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.T("From another file…"), null, (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Filter = Lang.T("Register list (*.mbl)|*.mbl|All files|*.*") })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    try { SlaveLoadTags(TagIO.Load(dlg.FileName), Path.GetFileName(dlg.FileName)); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, Lang.T("Open error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }
            });
            m.Closed += (s, e) => BeginInvoke((Action)(() => m.Dispose()));
            m.Show(anchor, new Point(0, anchor.Height));
        }

        List<SimPoint> SelectedSim()
        {
            var l = new List<SimPoint>();
            foreach (DataGridViewRow r in gridSlave.SelectedRows) { var p = r.Tag as SimPoint; if (p != null) l.Add(p); }
            if (l.Count == 0 && gridSlave.CurrentRow != null) { var p = gridSlave.CurrentRow.Tag as SimPoint; if (p != null) l.Add(p); }
            return l;
        }

        void SlaveDeleteSelected()
        {
            var sel = SelectedSim(); if (sel.Count == 0) return;
            PushSlaveUndo();
            lock (simLock) foreach (var p in sel) simPoints.Remove(p);
            RebuildSlaveMap(); FillSlaveGrid();
            Notify("Slave: " + Ui.Count(sel.Count, Lang.T("register deleted"), Lang.T("registers deleted")) + Lang.T("  (Ctrl+Z = undo)"));
        }

        void BuildSlaveMenu()
        {
            var m = new ContextMenuStrip();
            var sim = new ToolStripMenuItem(Lang.T("Simulation"));
            foreach (SimKind k in Enum.GetValues(typeof(SimKind)))
            {
                var kk = k;
                sim.DropDownItems.Add(SimPoint.SimText(k), null, (s, e) => { PushSlaveUndo(); foreach (var p in SelectedSim()) { p.Sim = kk; p.FixBit(); } FillSlaveGrid(); });
            }
            // only bits selected: Fixed and Random
            sim.DropDownOpening += (s, e) =>
            {
                var l = SelectedSim(); bool bits = l.Count > 0; foreach (var p in l) if (!p.IsBit) bits = false;
                for (int i = 0; i < sim.DropDownItems.Count; i++) sim.DropDownItems[i].Visible = !bits || i == (int)SimKind.Fix || i == (int)SimKind.Aleator;
            };
            m.Items.Add(sim);
            m.Items.Add(Lang.T("Value…"), null, (s, e) =>
            {
                var sel = SelectedSim(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, "Slave", Lang.T("Value for ") + sel.Count + Lang.T(" registers (they switch to Fixed):"), Codec.Fmt(sel[0].Value),
                    x => { double dd; return Codec.TryParseNumber(x, out dd) ? null : Lang.T("Value: a number (e.g. 230.5 or -12)."); });
                double d; if (v == null || !Codec.TryParseNumber(v, out d)) return;
                PushSlaveUndo();
                foreach (var p in sel) { p.Sim = SimKind.Fix; p.Value = d; WritePoint(p, d); }
                FillSlaveGrid();
            });
            m.Items.Add(Lang.T("Min / Max / Period…"), null, (s, e) =>
            {
                var sel = SelectedSim(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, "Slave", Lang.T("Min; Max; Period (s) for ") + sel.Count + Lang.T(" registers, e.g. 0; 100; 60"), Codec.Fmt(sel[0].Min) + "; " + Codec.Fmt(sel[0].Max) + "; " + Codec.Fmt(sel[0].Period),
                    x => { var pp = x.Split(';'); double dd; foreach (var q in pp) if (q.Trim().Length > 0 && !Codec.TryParseNumber(q, out dd)) return Lang.T("Enter three numbers separated by “;”: Min; Max; Period in seconds (e.g. 0; 100; 60)."); return null; });
                if (v == null) return;
                var parts = v.Split(';');
                PushSlaveUndo();
                double a, b, c;
                foreach (var p in sel)
                {
                    if (parts.Length > 0 && Codec.TryParseNumber(parts[0], out a)) p.Min = a;
                    if (parts.Length > 1 && Codec.TryParseNumber(parts[1], out b)) p.Max = b;
                    if (parts.Length > 2 && Codec.TryParseNumber(parts[2], out c) && c > 0) p.Period = c;
                }
                FillSlaveGrid();
            });
            m.Items.Add(Lang.T("Clear the master's writes"), null, (s, e) => { foreach (var p in SelectedSim()) p.LastWriteText = ""; FillSlaveGrid(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.T("Delete rows"), null, (s, e) => SlaveDeleteSelected());
            gridSlave.ContextMenuStrip = m;
            gridSlave.CellMouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    slavePending = null;
                    if (e.RowIndex >= 0 && SlaveMultiCol(e.ColumnIndex) && Control.ModifierKeys == Keys.None && gridSlave.SelectedRows.Count > 1 && gridSlave.Rows[e.RowIndex].Selected)
                        slavePending = SelectedSim();
                    return;
                }
                if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
                if (!gridSlave.Rows[e.RowIndex].Selected) { gridSlave.ClearSelection(); gridSlave.Rows[e.RowIndex].Selected = true; }
            };
        }

        // ---------- automatic saving ----------

        void SaveSlavePoints()
        {
            try
            {
                var sb = new StringBuilder();
                var ci = CultureInfo.InvariantCulture;
                lock (simLock)
                    foreach (var p in simPoints)
                        sb.Append(p.Name.Replace('\t', ' ')).Append('\t').Append((int)p.Area).Append('\t').Append(p.Address).Append('\t')
                          .Append(p.Type).Append('\t').Append(p.Order).Append('\t').Append(p.Scale.ToString("R", ci)).Append('\t')
                          .Append(p.Sim).Append('\t').Append(p.Value.ToString("R", ci)).Append('\t').Append(p.Min.ToString("R", ci)).Append('\t')
                          .Append(p.Max.ToString("R", ci)).Append('\t').Append(p.Period.ToString("R", ci)).Append("\r\n");
                var text = sb.ToString();
                if (text == lastSlaveText) return;
                SafeFile.WriteAllText(SlavePointsPath, text, new UTF8Encoding(true));
                lastSlaveText = text;
            }
            catch { }
        }

        void LoadSlavePoints()
        {
            try
            {
                var path = SafeFile.ResolveForRead(SlavePointsPath);
                if (path == null) return;
                var ci = CultureInfo.InvariantCulture;
                foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    var f = line.Split('\t');
                    if (f.Length < 11) continue;
                    var p = new SimPoint { Name = f[0] };
                    int a; if (int.TryParse(f[1], out a) && Enum.IsDefined(typeof(Area), a)) p.Area = (Area)a;
                    int.TryParse(f[2], out p.Address);
                    try { p.Type = (DataType)Enum.Parse(typeof(DataType), f[3]); } catch { }
                    try { p.Order = (WordOrder)Enum.Parse(typeof(WordOrder), f[4]); } catch { }
                    double.TryParse(f[5], NumberStyles.Float, ci, out p.Scale); if (p.Scale == 0) p.Scale = 1;
                    p.Sim = SimPoint.ParseSim(f[6]);
                    double.TryParse(f[7], NumberStyles.Float, ci, out p.Value);
                    double.TryParse(f[8], NumberStyles.Float, ci, out p.Min);
                    double.TryParse(f[9], NumberStyles.Float, ci, out p.Max);
                    double.TryParse(f[10], NumberStyles.Float, ci, out p.Period); if (p.Period <= 0) p.Period = 60;
                    simPoints.Add(p);
                }
                RebuildSlaveMap();
                foreach (var p in simPoints) WritePoint(p, p.Value);
                FillSlaveGrid(false);
            }
            catch { }
        }

        void SaveSlaveSettings(Dictionary<string, string> d)
        {
            d["slave.mode"] = Ui.Get<SlaveMode>(cbSMode).ToString();
            d["slave.tcpport"] = nSTcpPort.Value.ToString(CultureInfo.InvariantCulture);
            d["slave.com"] = PortName(cbSPort.Text);
            d["slave.baud"] = cbSBaud.Text;
            d["slave.parity"] = Ui.Get<Parity>(cbSParity).ToString();
            d["slave.data"] = cbSData.Text;
            d["slave.stop"] = cbSStop.Text;
            d["slave.units"] = tbSUnits.Text;
            d["slave.strict"] = chkSStrict.Checked ? "1" : "0";
            d["slave.maxregs"] = nSMaxRegs.Value.ToString(CultureInfo.InvariantCulture);
            SaveSlavePoints();
        }

        void LoadSlaveSettings(Dictionary<string, string> d)
        {
            string v;
            if (d.TryGetValue("slave.mode", out v)) foreach (SlaveMode m in Enum.GetValues(typeof(SlaveMode))) if (m.ToString() == v) Ui.Select(cbSMode, m);
            decimal n;
            if (d.TryGetValue("slave.tcpport", out v) && decimal.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= 65535) nSTcpPort.Value = n;
            if (d.TryGetValue("slave.com", out v) && v.Length > 0) cbSPort.Text = PortLabel(PortName(v));
            if (d.TryGetValue("slave.baud", out v) && v.Length > 0) cbSBaud.Text = v;
            if (d.TryGetValue("slave.parity", out v)) foreach (Parity p in new[] { Parity.None, Parity.Even, Parity.Odd }) if (p.ToString() == v) Ui.Select(cbSParity, p);
            if (d.TryGetValue("slave.data", out v) && (v == "7" || v == "8")) cbSData.Text = v;
            if (d.TryGetValue("slave.stop", out v) && (v == "1" || v == "2")) cbSStop.Text = v;
            if (d.TryGetValue("slave.units", out v) && v.Trim().Length > 0) tbSUnits.Text = v;
            if (d.TryGetValue("slave.strict", out v)) chkSStrict.Checked = v == "1";
            if (d.TryGetValue("slave.maxregs", out v) && decimal.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= 125) nSMaxRegs.Value = n;
            UpdateSlaveUi();
        }
    }
}
