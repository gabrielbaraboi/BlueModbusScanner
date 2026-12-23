using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    public partial class MainForm : AppForm
    {
        // connection
        ComboBox cbConn, cbPort, cbBaud, cbParity, cbData, cbStop;
        TextBox tbHost;
        NumericUpDown nTcpPort, nTimeout, nGap;
        FlowLayoutPanel pSerial, pTcp;
        Button btnConnect, btnRefreshPorts;
        Label lblConn;

        ModbusClient client;
        readonly Poller poller = new Poller();
        readonly List<Tag> tags = new List<Tag>();
        readonly object tagsLock = new object();

        // reading tab
        TabControl tabs;
        DataGridView grid;
        Button btnPoll, btnAdd, btnDel, btnWrite;
        NumericUpDown nInterval, nMaxRegs, nGapRegs;
        CheckBox chkGroup;
        Label lblCycle;
        System.Windows.Forms.Timer uiTimer;
        bool fillingGrid;
        int lastSlave = 1;
        long lastCycleMs;

        // column indices = the order on screen (Time before Status: the status may be a long text, so it is last)
        const int ColChart = 0, ColName = 1, ColSlave = 2, ColArea = 3, ColAddr = 4, ColModicon = 5, ColPlc = 6, ColType = 7, ColOrder = 8, ColScale = 9,
                  ColDecimals = 10, ColInterval = 11, ColValue = 12, ColUnit = 13, ColMin = 14, ColMax = 15, ColRaw = 16, ColTime = 17, ColStatus = 18,
                  ColLimits = 19, ColDiff = 20, ColSpark = 21, ColGroup = 22, ColBits = 23;   // 1.13 – 1.16: at the end as index, but placed elsewhere on screen (PlaceNewColumns)
        const int ColCount5 = 19;   // how many columns the settings of 1.9 – 1.12 had
        static readonly int[] ColHiddenByDefault = { ColPlc, ColDecimals, ColInterval, ColMin, ColMax, ColLimits, ColDiff, ColSpark, ColGroup, ColBits };
        // the settings of 1.8.0 – 1.8.3 had 17 columns (no Decimals and Interval): old index → new index
        static int ColFromV18(int old) { return old < ColDecimals ? old : old + 2; }
        // the settings of 1.8.4 – 1.8.5 had 18 columns (no Interval)
        static int ColFromV184(int old) { return old < ColInterval ? old : old + 1; }
        // the settings of 1.7 and older had 12 columns, in another order: old index → new index
        static readonly int[] ColFromV17 = { ColChart, ColName, ColSlave, ColArea, ColAddr, ColType, ColOrder, ColScale, ColValue, ColRaw, ColTime, ColStatus };

        public MainForm()
        {
            Text = AboutForm.AppName + " " + AboutForm.VersionText;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1200, 780);
            MinimumSize = new Size(900, 560);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(8) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);

            var top = WrapConnection(BuildConnection());
            root.Controls.Add(top, 0, 0);
            root.SetColumnSpan(top, 2);   // “About” is now “?” at the end of the navigation
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.F1) { e.Handled = true; ShowManual(tabs.SelectedIndex); } };

            tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 4) };
            tabs.TabPages.Add(BuildReadTab());
            tabs.TabPages.Add(BuildChartTab());
            tabs.TabPages.Add(BuildDiscoveryTab());
            tabs.TabPages.Add(BuildRegScanTab());
            tabs.TabPages.Add(BuildTrafficTab());
            var pTerm = BuildTerminalTab(); var pSlave = BuildSlaveTab(); var pParser = BuildParserTab(); var pHex = BuildHexTab();
            tabs.TabPages.Add(pTerm);
            tabs.TabPages.Add(pSlave);
            tabs.TabPages.Add(pParser);
            tabs.TabPages.Add(pHex);
            ownConnPages = new[] { pTerm, pSlave }; noConnPages = new[] { pParser, pHex };
            AttachTabConnRows();   // Terminal and Slave: their connection on top, in place of the main bar
            tabs.SelectedIndexChanged += (s, e) => UpdateConnBarMode();
            var body = WrapTabsWithNav();   // C2: tabs grouped by workflow
            root.Controls.Add(body, 0, 1);
            root.SetColumnSpan(body, 2);
            Controls.Add(BuildStatusBar());   // after root: docked at the bottom, root takes the rest

            poller.GetTags = () => { lock (tagsLock) return tags.ToArray(); };
            poller.CycleDone += OnCycleDone;

            uiTimer = new System.Windows.Forms.Timer { Interval = 250 };
            uiTimer.Tick += (s, e) => { RefreshGrid(); FlushTraffic(); RefreshStats(); UpdateDeadEvents(); UpdateLinkStats(); UpdateNavStatus(); UpdateNavBadges(); UpdateWhyButton(); AnimUi(); };
            SetupAnim();   // 1.17
            uiTimer.Start();

            InitAutoSave();
            SetupEnterConnect();
            BuildEmptyState();
            SetupDeadIdMenu();
            LoadSettings();
            LoadAutoList();
            RestoreCurrentList(currentPath);
            UpdateConnUi();
            SetupPortWatch();
            SetupDragDrop();
            SetupUpdate();                    // 1.19
            SetupChartHistory();              // 1.21
            UpdateTitle();
            Shown += (s, e) => { if (!string.IsNullOrEmpty(StartupFile)) OpenAnyFile(StartupFile); else if (firstRun && AutoWizard) BeginInvoke((Action)ShowWizard); };
            FormClosing += (s, e) => { SaveSettings(); SaveAutoList(); StopLogging(); poller.Stop(); SaveChartHistory(true); if (client != null) client.Close(); ShutdownTerminal(); StopSlave(); };
            FormClosing += (s, e) => CloseDetachedWindows();   // after saving the settings (which remember the separate windows)
            DebugInit();
            TermInit();
            SetupLook();                      // 1.10: tables, buttons, separators, white background
            Glyphs.ApplyAll(this);            // B10: the same icons for the same actions
            Glyphs.ApplyTo(gridMenu.Items);
        }

        partial void DebugInit(); // implemented only in the test build

        public string StartupFile;   // .mbl / .csv file opened by double-click

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (HandleShortcut(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }
        partial void TermInit();

        // ================= connection =================

        Control BuildConnection()
        {
            var flow = new WrapFlow { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = new Padding(0, 0, 0, 6), Padding = new Padding(0, 2, 0, 2) };
            var title = new Label { Text = Lang.T("Connection"), AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 6, 6, 0) };
            flow.Controls.Add(title);

            cbConn = Ui.Combo(150);
            cbConn.Items.Add(new Item<Conn>(Conn.Rtu, "Modbus RTU (COM)"));
            cbConn.Items.Add(new Item<Conn>(Conn.Tcp, "Modbus TCP"));
            cbConn.Items.Add(new Item<Conn>(Conn.RtuOverTcp, "RTU over TCP"));
            cbConn.SelectedIndex = 0;
            cbConn.SelectedIndexChanged += (s, e) => UpdateConnUi();
            flow.Controls.Add(Lbl(Lang.T("Type:"))); flow.Controls.Add(cbConn);

            pSerial = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(8, 0, 0, 0) };
            cbPort = new ComboBox { Width = 150, DropDownWidth = 330 };
            btnRefreshPorts = new Button { Text = "⟳", Width = 28, Height = 25 };
            btnRefreshPorts.Click += (s, e) => LoadPortNamesAsync();
            new ToolTip().SetToolTip(btnRefreshPorts, Lang.T("Reload the COM port list"));
            cbBaud = new ComboBox { Width = 80 };
            foreach (var b in new[] { "1200", "2400", "4800", "9600", "19200", "38400", "57600", "115200" }) cbBaud.Items.Add(b);
            cbBaud.Text = "19200";
            cbParity = Ui.Combo(70);
            cbParity.Items.Add(new Item<Parity>(Parity.None, Lang.T("N – none"))); cbParity.Items.Add(new Item<Parity>(Parity.Even, Lang.T("E – even"))); cbParity.Items.Add(new Item<Parity>(Parity.Odd, Lang.T("O – odd")));
            cbParity.DropDownWidth = 110; cbParity.SelectedIndex = 1;
            cbData = Ui.Combo(42); cbData.Items.Add("8"); cbData.Items.Add("7"); cbData.SelectedIndex = 0;
            cbStop = Ui.Combo(42); cbStop.Items.Add("1"); cbStop.Items.Add("2"); cbStop.SelectedIndex = 0;
            pSerial.Controls.Add(Lbl("Port:")); pSerial.Controls.Add(cbPort); pSerial.Controls.Add(btnRefreshPorts);
            pSerial.Controls.Add(Lbl("Baud:")); pSerial.Controls.Add(cbBaud);
            pSerial.Controls.Add(Lbl(Lang.T("Parity:"))); pSerial.Controls.Add(cbParity);
            pSerial.Controls.Add(Lbl(Lang.T("Data:"))); pSerial.Controls.Add(cbData);
            pSerial.Controls.Add(Lbl("Stop:")); pSerial.Controls.Add(cbStop);
            flow.Controls.Add(pSerial);

            pTcp = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(8, 0, 0, 0) };
            tbHost = new TextBox { Width = 130, Text = "192.168.1.10" };
            nTcpPort = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = 502, Width = 70 };
            pTcp.Controls.Add(Lbl("IP:")); pTcp.Controls.Add(tbHost);
            pTcp.Controls.Add(Lbl("Port:")); pTcp.Controls.Add(nTcpPort);
            flow.Controls.Add(pTcp);

            nTimeout = new NumericUpDown { Minimum = 20, Maximum = 10000, Value = 1000, Increment = 100, Width = 70 };
            nGap = new NumericUpDown { Minimum = 0, Maximum = 1000, Value = 10, Width = 55 };
            var lt = Lbl("Timeout ms:"); lt.Margin = new Padding(12, 6, 3, 0);
            flow.Controls.Add(lt); flow.Controls.Add(nTimeout);
            var lg = Lbl(Lang.T("Pause ms:"));
            flow.Controls.Add(lg); flow.Controls.Add(nGap);
            var tip = new ToolTip { AutoPopDelay = 15000 };
            tip.SetToolTip(nGap, Lang.T("Minimum pause between two RTU requests.\nRaise it if some devices respond intermittently."));
            tip.SetToolTip(lg, Lang.T("Minimum pause between two RTU requests."));
            // A7: each field explains itself, without the manual
            tip.SetToolTip(cbConn, Lang.T("Modbus RTU (COM) = RS485 / RS232 through a COM port (USB adapter).\n") +
                Lang.T("Modbus TCP = device or gateway on the network, Modbus TCP frames (port 502).\n") +
                Lang.T("RTU over TCP = gateway that carries RTU frames with CRC over TCP, without conversion (usual ports 4001 / 502 / 8899)."));
            tip.SetToolTip(cbPort, Lang.T("The adapter's COM port; the list also shows its name (e.g. USB-SERIAL CH340).\nA newly plugged adapter is selected automatically. Enter = Connect."));
            tip.SetToolTip(cbBaud, Lang.T("Line speed – must be the same as in the device (usually 9600 or 19200).\nNot sure? Find devices tries them all."));
            tip.SetToolTip(cbParity, Lang.T("The parity set in the device: E (even) is the Modbus RTU standard; many devices ship with N (none)."));
            tip.SetToolTip(cbData, Lang.T("Data bits: almost always 8."));
            tip.SetToolTip(cbStop, Lang.T("Stop bits: 1 (with parity) or 2 (some devices without parity need 2)."));
            tip.SetToolTip(tbHost, Lang.T("IP of the device or gateway (e.g. 192.168.1.10). Enter = Connect."));
            tip.SetToolTip(nTcpPort, Lang.T("TCP port: 502 for Modbus TCP; for RTU over TCP, the one in the gateway settings (e.g. 4001, 8899)."));
            tip.SetToolTip(nTimeout, Lang.T("How long to wait for the response to a request. On slow RS485 or through a gateway, 500…1000 ms.\nToo small = false timeouts; too large = one missing device slows down the whole cycle."));
            tip.SetToolTip(lt, Lang.T("How long to wait for the response to a request."));

            btnConnect = new Button { Text = Lang.T("Connect"), AutoSize = true, Margin = new Padding(14, 1, 3, 0) };
            btnConnect.Click += (s, e) => ToggleConnect();
            flow.Controls.Add(btnConnect);
            lblConn = new Label { AutoSize = true, Margin = new Padding(8, 6, 0, 0), ForeColor = Ui.Muted, Text = Lang.T("Disconnected") };
            flow.Controls.Add(lblConn);

            RefreshPorts();
            return flow;
        }

        void ShowAbout()
        {
            using (var f = new AboutForm()) f.ShowDialog(this);
        }

        static Label Lbl(string t) { return new Label { Text = t, AutoSize = true, Margin = new Padding(6, 6, 3, 0) }; }

        void RefreshPorts()
        {
            string cur = PortName(cbPort.Text);
            var ports = CurrentPorts();
            cbPort.BeginUpdate();
            cbPort.Items.Clear();
            foreach (var p in ports) cbPort.Items.Add(PortLabel(p));
            cbPort.EndUpdate();
            if (cur.Length > 0) cbPort.Text = PortLabel(cur);
            else if (ports.Length > 0) cbPort.Text = PortLabel(ports[ports.Length - 1]);
        }

        static int PortNum(string p)
        {
            int n; var digits = new StringBuilder();
            foreach (char c in p) if (char.IsDigit(c)) digits.Append(c);
            return int.TryParse(digits.ToString(), out n) ? n : 0;
        }

        Conn ConnType { get { return Ui.Get<Conn>(cbConn); } }

        ConnSettings ReadConnSettings(out string error)
        {
            error = null;
            var s = new ConnSettings();
            s.Type = ConnType;
            s.Timeout = (int)nTimeout.Value;
            s.Gap = (int)nGap.Value;
            if (s.Type == Conn.Rtu)
            {
                s.Port = PortName(cbPort.Text);
                if (s.Port.Length == 0) { error = Lang.T("Choose the COM port from the list (⟳ reloads the list; the USB adapter must be plugged in)."); return null; }
                int baud;
                if (!int.TryParse(cbBaud.Text.Trim(), out baud) || baud < 50 || baud > 4000000) { error = Lang.T("Baud: a number, usually 9600, 19200 or 38400."); return null; }
                s.Baud = baud;
                s.Parity = Ui.Get<Parity>(cbParity);
                s.DataBits = cbData.SelectedIndex == 1 ? 7 : 8;
                s.StopBits = cbStop.SelectedIndex == 1 ? StopBits.Two : StopBits.One;
            }
            else
            {
                s.Host = tbHost.Text.Trim();
                if (s.Host.Length == 0) { error = Lang.T("Enter the IP address of the device or gateway (e.g. 192.168.1.10)."); return null; }
                s.TcpPort = (int)nTcpPort.Value;
            }
            return s;
        }

        void ApplyConnSettings(ConnSettings s)
        {
            Ui.Select(cbConn, s.Type);
            if (s.Type == Conn.Rtu)
            {
                cbPort.Text = PortLabel(s.Port);
                cbBaud.Text = s.Baud.ToString(CultureInfo.InvariantCulture);
                Ui.Select(cbParity, s.Parity);
                cbData.SelectedIndex = s.DataBits == 7 ? 1 : 0;
                cbStop.SelectedIndex = s.StopBits == StopBits.Two ? 1 : 0;
            }
            else
            {
                tbHost.Text = s.Host;
                nTcpPort.Value = Math.Max(1, Math.Min(65535, s.TcpPort));
            }
            UpdateConnUi();
        }

        bool Connected { get { return client != null; } }

        void UpdateConnUi()
        {
            bool rtu = ConnType == Conn.Rtu;
            pSerial.Visible = rtu;
            pTcp.Visible = !rtu;
            nGap.Enabled = ConnType != Conn.Tcp;
            bool c = Connected;
            foreach (Control x in new Control[] { cbConn, pSerial, pTcp }) x.Enabled = !c;
            btnConnect.Text = c ? Lang.T("Disconnect") : Lang.T("Connect");
            btnPoll.Enabled = c;
            btnWrite.Enabled = c;
            btnReadOnce.Enabled = c && !poller.Running;
            if (!c) btnPoll.Text = Lang.T("▶  Start reading");
            UpdateDiscoveryUi();
        }

        void ToggleConnect()
        {
            if (Connected) { Disconnect(); return; }
            string err;
            var s = ReadConnSettings(out err);
            if (s == null) { SetConnStatus(err, true); Notify(err, Lv.Warn, false); afterConnect = null; return; }
            var t = Transport.Create(s);
            t.Traffic += OnTraffic;
            btnConnect.Enabled = false;
            SetConnStatus(Lang.T("Connecting…"), false);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Exception fail = null;
                try { t.Open(); } catch (Exception ex) { fail = ex; }
                BeginInvoke(new Action(() =>
                {
                    btnConnect.Enabled = true;
                    lastConnError = null;
                    if (fail != null)
                    {
                        lastConnError = FriendlyOpenError(fail, s); lastConnBusy = fail is UnauthorizedAccessException; lastConnTried = s;   // 1.13: “Why doesn't it work?”
                        t.Close();
                        SetConnStatus(Lang.T("Error: ") + FriendlyOpenError(fail, s), true);
                        Notify(Lang.T("Connection failed: ") + FriendlyOpenError(fail, s), Lv.Error);
                        afterConnect = null;
                        return;
                    }
                    client = new ModbusClient(t);
                    poller.Client = client;
                    connDescription = s.Describe();
                    connSettings = s;
                    ResetLinkTracking();
                    poller.ResetStats();   // B3: statistics start at connection
                    AddRecent(s);          // B4
                    UpdateLinkStatus();   // “Port open” until the first response, then “Communicating”
                    Notify(s.Type == Conn.Rtu ? Lang.T("Port open: ") + s.Describe() + Lang.T(" – waiting for the first response from the device.") : Lang.T("Connected: ") + s.Describe());
                    UpdateTitle();
                    UpdateConnUi();
                    SaveSettings();
                    var then = afterConnect; afterConnect = null;
                    if (then != null) then();
                }));
            });
        }

        static string FriendlyOpenError(Exception ex, ConnSettings s)
        {
            if (ex is UnauthorizedAccessException) return s.Port + Lang.T(" is used by another application (close it and try again).");
            if (ex is IOException && s.Type == Conn.Rtu) return s.Port + Lang.T(" does not exist or cannot be opened (") + ex.Message + ")";
            return ex.Message;
        }

        void Disconnect()
        {
            StopPolling();
            if (client != null) client.Close();
            bool was = client != null;
            client = null;
            poller.Client = null;
            SetConnStatus(Lang.T("Disconnected"), false);
            if (was) Notify(Lang.T("Disconnected (") + connDescription + ").", Lv.Info);
            link = Link.None;
            UpdateConnUi();
            UpdateTitle();
        }

        void SetConnStatus(string text, bool error)
        {
            lblConn.Text = text;
            lblConn.ForeColor = error ? Ui.Err : Ui.Muted;
        }

        // ================= read / write tab =================

        TabPage BuildReadTab()
        {
            var page = new TabPage(Lang.T("Read / write")) { Padding = new Padding(6), UseVisualStyleBackColor = true };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0));   // 1.17: details panel
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.Controls.Add(t);

            var bars = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 0, 0, 4) };
            bars.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bars.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bars.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bars.RowStyles.Add(new RowStyle(SizeType.Absolute, 3));
            var bar = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0) };
            var bar2 = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 2, 0, 0) };
            btnPoll = new Button { Text = Lang.T("▶  Start reading"), AutoSize = true, Enabled = false };
            btnPoll.Click += (s, e) => { if (poller.Running) StopPolling(); else StartPolling(); };
            nInterval = new NumericUpDown { Minimum = 50, Maximum = 600000, Value = 1000, Increment = 100, Width = 75 };
            nInterval.ValueChanged += (s, e) => poller.IntervalMs = (int)nInterval.Value;
            btnReadOnce = new Button { Text = Lang.T("⟳ Once"), AutoSize = true, Enabled = false };
            btnReadOnce.Click += (s, e) => ReadOnce();
            btnAdd = new Button { Text = Lang.T("+ Add…"), AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            btnAdd.Click += (s, e) => AddTags();
            btnDel = new Button { Text = Lang.T("Delete"), AutoSize = true };
            btnDel.Click += (s, e) => DeleteSelected();
            btnWrite = new Button { Text = Lang.T("✎ Write…"), AutoSize = true, Enabled = false };
            btnWrite.Click += (s, e) => OpenWrite(SelectedTag());
            var bOpen = new Button { Text = Lang.T("Open list ▾"), AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            btnOpenList = bOpen;
            bOpen.Click += (s, e) => ShowOpenMenu(bOpen);
            btnDevLib = new Button { Text = Lang.T("Device library…"), AutoSize = true };
            btnDevLib.Click += (s, e) => ShowDeviceLibrary();
            var bSave = new Button { Text = Lang.T("Save ▾"), AutoSize = true };
            bSave.Click += (s, e) => ShowSaveMenu(bSave);
            var bImpExp = new Button { Text = "Import / Export ▾", AutoSize = true };
            bImpExp.Click += (s, e) => ShowImportExportMenu(bImpExp);

            tbFilter = new TextBox { Width = 230, Margin = new Padding(3, 4, 0, 3) };
            tbFilter.TextChanged += (s, e) => { filterTimer.Stop(); filterTimer.Start(); };
            tbFilter.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { tbFilter.Text = ""; e.Handled = e.SuppressKeyPress = true; } else if (e.KeyCode == Keys.Down) { grid.Focus(); e.Handled = true; } };
            filterTimer = new System.Windows.Forms.Timer { Interval = 200 };
            filterTimer.Tick += (s, e) => { filterTimer.Stop(); ApplyFilter(); };
            var bClear = new Button { Text = "✕", Width = 26, Height = 24, Margin = new Padding(0, 3, 3, 3) };
            bClear.Click += (s, e) => { tbFilter.Text = ""; chkOnlyErr.Checked = false; if (snapOnlyChanged) { snapOnlyChanged = false; ApplyFilter(); } };
            chkOnlyErr = new CheckBox { Text = Lang.T("errors only"), AutoSize = true, Margin = new Padding(6, 7, 3, 0) };
            chkOnlyErr.CheckedChanged += (s, e) => ApplyFilter();
            chkGroup = new CheckBox { Text = Lang.T("Group reads"), AutoSize = true, Checked = true, Margin = new Padding(16, 7, 3, 0) };
            chkGroup.CheckedChanged += (s, e) => { poller.Group = chkGroup.Checked; nMaxRegs.Enabled = nGapRegs.Enabled = chkGroup.Checked; };
            nMaxRegs = new NumericUpDown { Minimum = 1, Maximum = 125, Value = 100, Width = 52 };
            nMaxRegs.ValueChanged += (s, e) => poller.MaxRegs = (int)nMaxRegs.Value;
            nGapRegs = new NumericUpDown { Minimum = 0, Maximum = 100, Value = 10, Width = 48 };
            nGapRegs.ValueChanged += (s, e) => poller.MaxGap = (int)nGapRegs.Value;
            chkSkipDead = new CheckBox { Text = Lang.T("Skip IDs that do not respond"), AutoSize = true, Checked = true, Margin = new Padding(16, 7, 3, 0) };
            chkSkipDead.CheckedChanged += (s, e) => poller.SkipDead = chkSkipDead.Checked;

            bar.Controls.Add(btnPoll); bar.Controls.Add(Lbl(Lang.T("every"))); bar.Controls.Add(nInterval); bar.Controls.Add(Lbl("ms")); bar.Controls.Add(btnReadOnce);
            btnRows = new Button { Text = Lang.T("Rows ▾"), AutoSize = true };
            btnRows.Click += (s, e) => ShowRowsMenu(btnRows);
            bar.Controls.Add(btnAdd); bar.Controls.Add(btnDel); bar.Controls.Add(btnWrite); bar.Controls.Add(btnRows);
            bar.Controls.Add(bOpen); bar.Controls.Add(btnDevLib); bar.Controls.Add(bSave); bar.Controls.Add(bImpExp);
            var lSearch = Lbl("🔍"); lSearch.Margin = new Padding(0, 7, 0, 0);
            bar2.Controls.Add(lSearch); bar2.Controls.Add(tbFilter); bar2.Controls.Add(bClear); bar2.Controls.Add(chkOnlyErr);
            BuildReadOnlyToggle(bar2);   // 1.12
            BuildSnapshotButton(bar2);   // 1.13
            // B9: reading options, rarely changed, live in a menu; the bar only keeps their summary
            btnReadOpts = new Button { Text = Lang.T("⚙ Reading ▾"), AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            btnReadOpts.Click += (s, e) => ShowReadOptions();
            lblReadOpts = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(3, 7, 3, 0), Cursor = Cursors.Hand };
            lblReadOpts.Click += (s, e) => ShowReadOptions();
            bar2.Controls.Add(btnReadOpts); bar2.Controls.Add(lblReadOpts);
            btnDetail = new Button { Text = Lang.T("Details ▸"), AutoSize = true, Margin = new Padding(10, 3, 3, 3) };   // 1.17
            btnDetail.Click += (s, e) => SetDetail(!detailOn);
            bar2.Controls.Add(btnDetail);
            BuildWhyButton(bar2);   // 1.13
            BuildReadOptions();
            bars.Controls.Add(bar, 0, 0); bars.Controls.Add(bar2, 0, 1);
            cycleBar = new CycleBar { Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 0) }; bars.Controls.Add(cycleBar, 0, 2);   // 1.17
            var tip = new ToolTip();
            tip.SetToolTip(btnDevLib, Lang.T("Ready-made register lists for meters and other devices: choose the model and the slave ID."));
            tip.SetToolTip(bOpen, Lang.T("Saved templates (in %APPDATA%\\BlueModbusScanner\\Liste) or a list from another file.  (Ctrl+O)"));
            tip.SetToolTip(bSave, Lang.T("Ctrl+S = saves straight to the open template / file (the title shows “*” when there are unsaved changes).\nCtrl+Shift+S = saves as a new template: you only give a name, the file goes to AppData."));
            tip.SetToolTip(bImpExp, Lang.T("Paste registers from Excel (Ctrl+V), import CSV, export the register map for SCADA or the table with values."));
            tip.SetToolTip(btnPoll, Lang.T("Start / stop reading (F5)"));
            tip.SetToolTip(btnReadOnce, Lang.T("Read the whole list once, without continuous reading (F6)"));
            tip.SetToolTip(btnAdd, Lang.T("Add registers (Ctrl+N or Insert)"));
            tip.SetToolTip(btnDel, Lang.T("Delete the selected rows (Delete). Ctrl+Z undoes it."));
            tip.SetToolTip(btnWrite, Lang.T("Write to the selected register (Ctrl+Enter). You can also type directly in the Value column."));
            tip.SetToolTip(btnRows, Lang.T("What you can do with the selected rows: interpret the value, set on several, duplicate, pause, toggle coil, min / max, columns… (same as right-click)"));
            tip.SetToolTip(tbFilter, Lang.T("Show only the rows that contain the text (name, address, Modicon, ID, type, unit, status). Ctrl+F, Esc clears."));
            tip.SetToolTip(chkOnlyErr, Lang.T("Show only the rows with an error (timeout, exception…)"));
            tip.SetToolTip(chkGroup, Lang.T("Nearby registers of the same slave are read in a single request.\nIf a block returns an address error, its registers are read separately, automatically."));
            tip.SetToolTip(nGapRegs, Lang.T("How many unused addresses can be “jumped over” in a block."));
            tip.SetToolTip(chkSkipDead, Lang.T("An ID that times out twice in a row is skipped for 10 s, so the rest is read quickly.\nIts rows show “No response – retry at …”."));
            tip.SetToolTip(btnDetail, Lang.T("The panel on the right: the selected row with a large value, trend, limits and bits (Ctrl+I)"));
            t.Controls.Add(bars, 0, 0); t.SetColumnSpan(bars, 2);

            grid = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersWidth = 24, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
            };
            grid.DefaultCellStyle.Font = new Font("Segoe UI", 9.5f);   // 1.10: normal text; digits (value, raw) stay monospaced
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = Lang.T("Chart") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Name") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Slave" });
            var cArea = new DataGridViewComboBoxColumn { HeaderText = Lang.T("Area"), FlatStyle = FlatStyle.Flat };
            foreach (var a in AreaInfo.All) cArea.Items.Add(AreaInfo.Short(a));
            grid.Columns.Add(cArea);
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Address") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Modicon" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("PLC address") });
            var cType = new DataGridViewComboBoxColumn { HeaderText = Lang.T("Type"), FlatStyle = FlatStyle.Flat };
            cType.Items.Add("BOOL");
            foreach (var x in Codec.RegisterTypes) cType.Items.Add(Codec.Name(x));
            grid.Columns.Add(cType);
            var cOrd = new DataGridViewComboBoxColumn { HeaderText = Lang.T("Order"), FlatStyle = FlatStyle.Flat };
            // all possible labels; each row then gets only what fits its type
            cOrd.Items.Add("—"); cOrd.Items.Add("AB"); cOrd.Items.Add("BA");
            foreach (WordOrder o in Enum.GetValues(typeof(WordOrder))) { cOrd.Items.Add(o.ToString()); cOrd.Items.Add(Codec.OrderLabel(DataType.Float64, o)); }
            grid.Columns.Add(cOrd);
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Scale") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Decimals"), ToolTipText = Lang.T("How many decimals Value / Min / Max show: auto (by type) or 0…6. Like the device display: 230.43 instead of 230.4318.") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Interval", ToolTipText = Lang.T("How often the row is read: auto = every cycle, or e.g. 10 s, 60 s, 5 min (meters, slow temperatures).\nThis keeps the cycle fast for what changes often. “Once” (F6) reads everything.") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Value") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Unit") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Min", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Max", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Raw (hex)"), ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Time"), ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Status"), ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Limits"), ToolTipText = Lang.T("Normal range: 210…240, “min 210” or “max 50”. A value outside it is coloured and goes to History, with the time.") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Since snapshot"), ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Trend"), ReadOnly = true, ToolTipText = Lang.T("Last ") + ModbusScanner.Tag.SparkMax + Lang.T(" values read.") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Group"), ToolTipText = Lang.T("Group name (e.g. TG1, Chiller 2). Groups are shown from Rows ▾ → Group the table.") });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Lang.T("Bits"), ReadOnly = true, ToolTipText = Lang.T("The register's bits, highest on the left. Double-click the row = bit names.") });
            PlaceNewColumns();
            foreach (int c in ColHiddenByDefault) grid.Columns[c].Visible = false;
            foreach (DataGridViewColumn c in grid.Columns) { c.Resizable = DataGridViewTriState.True; c.MinimumWidth = 30; }
            grid.Columns[ColValue].DefaultCellStyle.Font = new Font("Consolas", 11f, FontStyle.Bold);
            foreach (int c in new[] { ColRaw, ColMin, ColMax }) grid.Columns[c].DefaultCellStyle.Font = new Font("Consolas", 9.75f);
            grid.Columns[ColValue].DefaultCellStyle.ForeColor = Ui.Accent;
            foreach (int c in new[] { ColValue, ColRaw, ColStatus, ColTime, ColMin, ColMax }) grid.Columns[c].DefaultCellStyle.BackColor = Color.FromArgb(249, 249, 249);
            foreach (int c in new[] { ColMin, ColMax }) grid.Columns[c].DefaultCellStyle.ForeColor = Ui.Muted;
            // A6: numbers aligned to the right, so decimals line up (monospaced font)
            foreach (int c in new[] { ColValue, ColMin, ColMax, ColScale, ColDecimals }) grid.Columns[c].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            grid.Columns[ColValue].ToolTipText = Lang.T("The value read. Type directly here (Enter) to send a new value – it asks for confirmation.");
            grid.Columns[ColModicon].ToolTipText = Lang.T("The address in classic notation (40001 = HR 0). Editable: type 43010 and the row moves to HR 3009.");
            grid.Columns[ColPlc].ToolTipText = Lang.T("The PLC address (HD0, D100, X10…) for the model chosen by right-clicking the header → PLC model. Editable.");
            grid.Columns[ColUnit].ToolTipText = Lang.T("Unit of measure: appears in the chart, in logging and in exports.");
            DefaultGridWidths();

            grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (grid.IsCurrentCellDirty && (grid.CurrentCell is DataGridViewCheckBoxCell || grid.CurrentCell is DataGridViewComboBoxCell))
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += OnCellChanged;
            grid.CellPainting += TintCell;         // 1.17: first, only the background colour
            grid.CellPainting += PaintSparkCell;   // 1.14
            grid.CellPainting += PaintRangeBar; grid.CellPainting += PaintBitsCell;   // 1.17
            SetupGroups();   // 1.16
            SetupGridEditing();
            grid.DataError += (s, e) => { e.ThrowException = false; };
            grid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var dt = TagAt(e.RowIndex);
                if (dt == null) return;   // group header
                if (dt != null && e.ColumnIndex == ColStatus && dt.Error && !dt.Paused) { ShowWhy(dt); return; }   // 1.13
                if (e.ColumnIndex == ColBits) { EditBitNames(); return; }   // 1.17
                if (e.ColumnIndex == ColValue || e.ColumnIndex == ColRaw || e.ColumnIndex == ColStatus || e.ColumnIndex == ColTime)
                    OpenWrite(TagAt(e.RowIndex));
            };
            grid.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete && !grid.IsCurrentCellInEditMode) { DeleteSelected(); e.Handled = true; }
                else if (e.KeyCode == Keys.Space && !grid.IsCurrentCellInEditMode && grid.CurrentCell != null && grid.CurrentCell.ColumnIndex == ColChart)
                { ToggleChartSelected(); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter && e.Control && !grid.IsCurrentCellInEditMode) { OpenWrite(SelectedTag()); e.Handled = true; }
            };
            grid.MouseWheel += (s, e) =>
            {
                if ((Control.ModifierKeys & Keys.Control) == 0) return;
                Zoom(e.Delta > 0 ? 1 : -1);
                var he = e as HandledMouseEventArgs;
                if (he != null) he.Handled = true;
            };
            t.Controls.Add(grid, 0, 1);
            BuildDetail(t);   // 1.17
            SetupGridMenus();

            var bottom = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            lblCycle = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 4, 20, 0) };
            bottom.Controls.Add(lblCycle);
            lblHint = new Label
            {
                AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 4, 0, 0),
                Text = HintText
            };
            bottom.Controls.Add(lblHint);
            t.Controls.Add(bottom, 0, 2); t.SetColumnSpan(bottom, 2);
            return page;
        }

        Label lblHint;   // the fixed help under the table; messages go to the shared status bar (Notify)
        static readonly string HintText = Lang.T("Ctrl+K finds any command. Addresses are 0-based (Modicon in the next column). Several rows + F2 = change them at once. Typing in Value = write. Ctrl+Z undoes, Ctrl+V pastes from Excel.");

        Tag TagAt(int row)
        {
            if (row < 0 || row >= grid.Rows.Count) return null;
            return grid.Rows[row].Tag as Tag;
        }

        Tag SelectedTag()
        {
            if (grid.CurrentRow != null) return TagAt(grid.CurrentRow.Index);
            return null;
        }

        void FillRow(DataGridViewRow r, Tag t)
        {
            r.Tag = t;
            r.Cells[ColChart].Value = t.Chart;
            r.Cells[ColName].Value = t.Name;
            r.Cells[ColSlave].Value = t.Slave.ToString(CultureInfo.InvariantCulture);
            r.Cells[ColArea].Value = AreaInfo.Short(t.Area);
            r.Cells[ColAddr].Value = t.Address.ToString(CultureInfo.InvariantCulture);
            bool bit = AreaInfo.IsBit(t.Area);
            SetTypeCell(r.Cells[ColType] as DataGridViewComboBoxCell, bit, t.Type);
            SetOrderCell(r.Cells[ColOrder] as DataGridViewComboBoxCell, bit ? DataType.Bool : t.Type, t.Order);
            r.Cells[ColScale].Value = bit ? "—" : Scaling.Show(t);
            r.Cells[ColScale].ToolTipText = bit ? "" : Scaling.Help;
            r.Cells[ColType].ReadOnly = bit;
            r.Cells[ColOrder].ReadOnly = bit;
            r.Cells[ColScale].ReadOnly = bit;
            r.Cells[ColDecimals].Value = !UsesDecimals(t) ? "—" : t.Decimals < 0 ? "auto" : t.Decimals.ToString(CultureInfo.InvariantCulture);
            r.Cells[ColDecimals].ReadOnly = !UsesDecimals(t);
            r.Cells[ColInterval].Value = IntervalText(t.IntervalMs);
            r.Cells[ColAddr].ToolTipText = AddrTip(t.Area, t.Address);
            r.Cells[ColUnit].Value = t.Unit;
            r.Cells[ColLimits].Value = Limits.Show(t);
            r.Cells[ColGroup].Value = t.Group;
            r.Cells[ColBits].Value = Bits.Count(t) == 0 ? "—" : "";
            r.Cells[ColUnit].ToolTipText = IsEnumUnit(t.Unit) ? Lang.T("States: ") + t.Unit : "";
            r.Cells[ColModicon].Value = Ui.Modicon(t.Area, t.Address);
            r.Cells[ColModicon].ToolTipText = AddrTip(t.Area, t.Address);
            r.Cells[ColPlc].Value = Plc.Label(Plc.Get(AddrSync.PlcIndex), t.Area, t.Address);
            r.Cells[ColValue].ReadOnly = !AreaInfo.Writable(t.Area);
            var fore = t.Paused ? Theme.PausedText : Color.Empty;
            if (r.DefaultCellStyle.ForeColor != fore) r.DefaultCellStyle.ForeColor = fore;
        }

        // 1.17.1: for coil / discrete input the list has only BOOL, for registers all types without BOOL
        static void SetTypeCell(DataGridViewComboBoxCell c, bool bit, DataType type)
        {
            if (c == null) return;
            int want = bit ? 1 : Codec.RegisterTypes.Length;
            if (c.Items.Count != want)
            {
                c.Items.Clear();
                if (bit) c.Items.Add("BOOL"); else foreach (var x in Codec.RegisterTypes) c.Items.Add(Codec.Name(x));
            }
            c.Value = bit ? "BOOL" : Codec.Name(type);
        }

        // a cell's order list depends on the row type: 16 bits → AB / BA, 64 bits → 8 letters
        static void SetOrderCell(DataGridViewComboBoxCell c, DataType type, WordOrder o)
        {
            if (c == null) return;
            var want = new List<string>();
            if (type == DataType.Bool) want.Add("—");
            else foreach (var x in Codec.OrdersFor(type)) want.Add(Codec.OrderLabel(type, x));
            bool same = c.Items.Count == want.Count;
            for (int i = 0; same && i < want.Count; i++) same = (c.Items[i] as string) == want[i];
            if (!same) { c.Items.Clear(); foreach (var w in want) c.Items.Add(w); }
            c.Value = Codec.OrderLabel(type, o);
        }

        // 0-based address + classic notation + hex, in the tooltip
        static string AddrTip(Area a, int addr)
        {
            return Lang.T("0-based address ") + addr + "   ·   Modicon " + Ui.Modicon(a, addr) + "   ·   hex 0x" + addr.ToString("X4");
        }

        void RebuildGrid()
        {
            foreach (DataGridViewColumn c in grid.Columns) c.HeaderCell.SortGlyphDirection = SortOrder.None;
            fillingGrid = true;
            grid.Rows.Clear();
            Tag[] arr;
            lock (tagsLock) arr = tags.ToArray();
            var rows = BuildGridRows(arr);   // 1.16: with group headers, if the table is grouped
            grid.Rows.AddRange(rows);
            fillingGrid = false;
            UpdateEmptyState();
            if (FilterActive || groupMode > 0) ApplyFilter();
            SyncChartSeries();
            UpdateChartHeader();
            UpdateBottomLine();
        }

        void OnCellChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (fillingGrid || e.RowIndex < 0) return;
            var r = grid.Rows[e.RowIndex];
            var t = r.Tag as Tag;
            if (t == null) return;
            int col = e.ColumnIndex;
            var raw = r.Cells[col].Value;
            var v = Convert.ToString(raw, CultureInfo.InvariantCulture) ?? "";
            var multi = multiEdit; multiEdit = null;
            bool many = multi != null && multi.Contains(t) && multi.Count > 1 && MultiEditable(col);

            // typing directly in the Value column = writing to the device (with confirmation)
            if (col == ColValue)
            {
                fillingGrid = true;
                r.Cells[col].Value = t.HasValue ? DisplayValue(t) : "";
                fillingGrid = false;
                // Enter without any change: nothing is written
                string same = !t.HasValue ? "" : AreaInfo.IsBit(t.Area) ? (t.Value != 0 ? "1" : "0") : t.ValueText;
                if (!many && (v.Trim() == same.Trim() || v == DisplayValue(t))) return;
                var targets = many ? multi : new List<Tag> { t };
                BeginInvoke((Action)(() => WriteInline(targets, v)));
                return;
            }

            var step = CaptureUndo(Lang.T("Change ") + ColumnTitle(col) + (many ? Lang.T(" on ") + multi.Count + Lang.T(" rows") : " – " + t.DisplayName));
            cellError = null;
            bool ok = ApplyCell(t, col, v, raw);
            if (many)
            {
                foreach (var o in multi) if (o != t && ApplyCell(o, col, v, raw)) ok = true;
                fillingGrid = true;
                foreach (DataGridViewRow row in grid.Rows) if (multi.Contains(row.Tag as Tag)) FillRow(row, (Tag)row.Tag);
                foreach (DataGridViewRow row in grid.Rows) row.Selected = row.Visible && multi.Contains(row.Tag as Tag);
                fillingGrid = false;
                Notify(Lang.T("Changed ") + ColumnTitle(col) + Lang.T(" on ") + multi.Count + Lang.T(" rows  (Ctrl+Z = undo)"));
            }
            else
            {
                // redisplays the normalized values (e.g. hex address -> decimal)
                fillingGrid = true;
                FillRow(r, t);
                fillingGrid = false;
                if (!ok && cellError != null) Notify(cellError, Lv.Warn, false);
            }
            if (ok && col == ColSlave)
            {
                var note = Ui.SlaveIdNote(t.Slave, ConnType);
                if (note != null) Notify(note.Substring(2), note.StartsWith("⚠") ? Lv.Warn : Lv.Info);
            }
            if (ok) PushUndoStep(step);
            if (col == ColChart || col == ColName || col == ColUnit) SyncChartSeries();
            UpdateChartHeader();
            // the row moves to another group: after the cell edit ends
            if (ok && groupMode > 0 && (col == ColSlave || col == ColGroup)) { var keep = many ? multi : new List<Tag> { t }; BeginInvoke((Action)(() => RebuildKeepSelection(keep))); }
        }

        string cellError;

        static bool MultiEditable(int col)
        {
            return col == ColSlave || col == ColArea || col == ColType || col == ColOrder || col == ColScale || col == ColDecimals || col == ColInterval || col == ColChart || col == ColUnit || col == ColValue || col == ColLimits || col == ColGroup;
        }

        string ColumnTitle(int col)
        {
            return grid.Columns[col].HeaderText.TrimStart('☐', '☑', '◪', ' ');
        }

        static void SetBitArea(Tag t, Area a)
        {
            t.Area = a;
            if (AreaInfo.IsBit(a)) t.Type = DataType.Bool; else if (t.Type == DataType.Bool) t.Type = DataType.Int16;
            t.Order = Codec.Normalize(t.Type, t.Order);
        }

        // changes one field of a register; returns false if the value does not fit (e.g. a register type on a coil)
        bool ApplyCell(Tag t, int col, string v, object raw)
        {
            bool layout = false, ok = true;
            switch (col)
            {
                case ColChart: t.Chart = raw is bool ? (bool)raw : v == "True" || v == "1"; break;
                case ColName: t.Name = v.Trim(); break;
                case ColUnit: t.Unit = v.Trim(); break;
                case ColGroup: t.Group = TagIO.Clean(v).Trim(); break;
                case ColLimits:
                    double ll, lh;
                    if (Limits.TryParse(v, out ll, out lh)) { t.LimLo = ll; t.LimHi = lh; t.LimTold = 0; } else { ok = false; cellError = Limits.Help; }
                    break;
                case ColSlave:
                    byte sl;
                    if (byte.TryParse(v.Trim(), out sl)) { t.Slave = sl; lastSlave = sl; layout = true; } else { ok = false; cellError = Lang.T("Slave ID: a number 0…255."); }
                    break;
                case ColArea:
                    foreach (var a in AreaInfo.All) if (AreaInfo.Short(a) == v) SetBitArea(t, a);
                    layout = true; break;
                case ColAddr:
                    int ad;
                    if (Ui.ParseAddr(v, out ad)) { t.Address = ad; layout = true; } else { ok = false; cellError = Lang.T("Invalid address: 0…65535 or hex 0x…; for 40001 use the Modicon column."); }
                    break;
                case ColModicon:
                    Area ma; int maddr;
                    if (Ui.TryParseModicon(v, out ma, out maddr)) { SetBitArea(t, ma); t.Address = maddr; layout = true; }
                    else { ok = false; cellError = Lang.T("Modicon: 40001 = HR 0, 30001 = IR 0, 00001 = coil 0, 10001 = DI 0 (5 or 6 digits)."); }
                    break;
                case ColPlc:
                    Area pa; int paddr; string perr;
                    var model = Plc.Get(AddrSync.PlcIndex);
                    if (model == null) { ok = false; cellError = Lang.T("Choose the PLC model first: right-click the table header → PLC model."); }
                    else if (Plc.TryParse(model, v, t.Area, out pa, out paddr, out perr)) { SetBitArea(t, pa); t.Address = paddr; layout = true; }
                    else { ok = false; cellError = perr; }
                    break;
                case ColType:
                    DataType dt;
                    if (Codec.TryParseType(v, out dt) && (dt == DataType.Bool) == AreaInfo.IsBit(t.Area))
                    {
                        // the order keeps its meaning: on 16 bits CDAB becomes AB, DCBA becomes BA
                        t.Type = dt; t.Order = Codec.Normalize(dt, t.Order); layout = true;
                    }
                    else ok = false;
                    break;
                case ColOrder:
                    WordOrder wo;
                    if (!AreaInfo.IsBit(t.Area) && Codec.TryParseOrder(t.Type, v, out wo)) t.Order = wo; else ok = false;
                    break;
                case ColInterval:
                    int iv;
                    if (TryParseInterval(v, out iv)) t.IntervalMs = iv;
                    else { ok = false; cellError = Lang.T("Interval: auto, or a time such as 500 ms, 10 s, 60 s, 5 min."); }
                    break;
                case ColDecimals:
                    var dv = v.Trim().ToLowerInvariant();
                    int dec;
                    if (!UsesDecimals(t)) ok = false;
                    else if (dv.Length == 0 || dv == "auto" || dv == "a") t.Decimals = -1;
                    else if (int.TryParse(dv, NumberStyles.Integer, CultureInfo.InvariantCulture, out dec) && dec >= 0 && dec <= 6) t.Decimals = dec;
                    else { ok = false; cellError = Lang.T("Decimals: auto or a number 0…6."); }
                    break;
                case ColScale:
                    double d;
                    double off; string range;
                    if (v.Trim() == Scaling.Show(t)) break;   // unchanged
                    if (!AreaInfo.IsBit(t.Area) && Scaling.TryParse(v, out d, out off, out range)) { t.Scale = d; t.Offset = off; t.Range = range; }
                    else { ok = false; cellError = Scaling.Help; }
                    break;
            }
            if (layout) t.ResetRuntime();
            return ok;
        }

        // “0.1”, “0,1”, “/10” (= 0.1), “x10”
        internal static bool TryParseScale(string v, out double d)
        {
            v = (v ?? "").Trim().Replace(" ", "");
            if (v.StartsWith("/") || v.StartsWith(":"))
            {
                double div;
                if (Codec.TryParseNumber(v.Substring(1), out div) && div != 0) { d = 1 / div; return true; }
                d = 0; return false;
            }
            if (v.StartsWith("x", StringComparison.OrdinalIgnoreCase) || v.StartsWith("*") || v.StartsWith("×")) v = v.Substring(1);
            return Codec.TryParseNumber(v, out d) && d != 0 && !double.IsNaN(d) && !double.IsInfinity(d);
        }


        // a timeout on ID 0 or 248…255 explains itself
        string StatusText(Tag t)
        {
            if (Limits.State(t) != 0) return "⚠ " + Limits.StateText(t);
            if (!t.Error || (t.Slave != 0 && t.Slave < 248)) return t.Status;
            var note = Ui.SlaveIdNote(t.Slave, ConnType);
            return note != null && note.StartsWith("⚠") ? note.Substring(2) + "  ·  " + t.Status : t.Status;
        }
        bool highlightChanges = true;

        void RefreshGrid()
        {
            UpdateLinkStatus();
            CheckWrites();   // 1.17
            if (grid.Rows.Count > 0)
            {
                fillingGrid = true;   // what changes here is not a user edit
                try
                {
                    int first = Math.Max(0, grid.FirstDisplayedScrollingRowIndex);
                    int want = grid.DisplayedRowCount(true) + 2;
                    var now = DateTime.Now; bool bitsOn = grid.Columns[ColBits].Visible;
                    var editCell = grid.IsCurrentCellInEditMode ? grid.CurrentCell : null;
                    for (int i = first, shown = 0; i < grid.Rows.Count && shown < want; i++)
                    {
                        var r = grid.Rows[i];
                        if (!r.Visible) continue;
                        shown++;
                        var t = r.Tag as Tag;
                        if (t == null) { var gh = r.Tag as GroupHead; if (gh != null) SetCell(r.Cells[ColName], GroupSummary(gh)); continue; }
                        NoteChange(t, now, i);   // 1.17
                        var vc = r.Cells[ColValue];
                        if (vc != editCell) SetCell(vc, t.HasValue ? DisplayValue(t) : "");
                        SetCell(r.Cells[ColRaw], t.RawText);
                        SetCell(r.Cells[ColStatus], t.Paused ? Lang.T("⏸ paused – not read") : StatusText(t));
                        SetCell(r.Cells[ColTime], t.HasValue ? t.Time.ToString("HH:mm:ss") : "");
                        SetCell(r.Cells[ColMin], FmtDec(t, t.Min));
                        SetCell(r.Cells[ColMax], FmtDec(t, t.Max));
                        if (snap != null) { SetCell(r.Cells[ColDiff], SnapText(t)); var dc = SnapChanged(t) ? Ui.Accent : Ui.Muted; if (r.Cells[ColDiff].Style.ForeColor != dc) r.Cells[ColDiff].Style.ForeColor = dc; }
                        int lim = Limits.State(t);
                        bool err = t.Error && !t.Paused;
                        // 1.10: a row with an error is no longer pink – it has a red bar on the left and a red dot in Status
                        if (r.DefaultCellStyle.BackColor != Color.Empty) r.DefaultCellStyle.BackColor = Color.Empty;
                        // value changed recently: yellow background for 1.5 s – shows at once what moves
                        var vb = highlightChanges && !AnimOn && !err && (now - t.Changed).TotalMilliseconds < 1500 ? Theme.Changed1 : lim != 0 ? LimitBack : Color.Empty;
                        if (vc.Style.BackColor != vb) vc.Style.BackColor = vb;
                        var col = err ? Ui.Err : lim != 0 ? LimitColor : (t.HasValue && !t.Paused ? Color.Empty : Ui.Muted);
                        if (r.Cells[ColStatus].Style.ForeColor != col) r.Cells[ColStatus].Style.ForeColor = col;
                        var vcol = err || t.Paused ? Theme.PausedText : lim != 0 ? LimitColor : Ui.Accent;
                        if (vc.Style.ForeColor != vcol) vc.Style.ForeColor = vcol;
                        if (!string.Equals(vc.Tag as string, t.RawText)) { vc.Tag = t.RawText; vc.ToolTipText = ValueTip(t); if (bitsOn) { var bc = r.Cells[ColBits]; bc.ToolTipText = Bits.Describe(t); grid.InvalidateCell(bc); } }
                    }
                }
                finally { fillingGrid = false; }
                if (grid.Columns[ColSpark].Visible) grid.InvalidateColumn(ColSpark);
            }
            if (detailOn) { if (detail.Current != null) NoteBits(detail.Current, DateTime.Now); detail.Tick(); }
            UpdateBottomLine();
        }

        // the value + the label from “Unit” when that is a list of states (“0=Off, 1=On, 2=Fault”)
        // C1: “auto”, “500 ms”, “10 s”, “5 min”; a plain number = seconds
        internal static bool TryParseInterval(string v, out int ms)
        {
            ms = 0;
            var s = (v ?? "").Trim().ToLowerInvariant().Replace(",", ".");
            if (s.Length == 0 || s == "auto" || s == "a" || s == "0") return true;
            double mult = 1000;
            if (s.EndsWith("ms")) { mult = 1; s = s.Substring(0, s.Length - 2); }
            else if (s.EndsWith("min")) { mult = 60000; s = s.Substring(0, s.Length - 3); }
            else if (s.EndsWith("m")) { mult = 60000; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("h")) { mult = 3600000; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("s")) { mult = 1000; s = s.Substring(0, s.Length - 1); }
            double d;
            if (!double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) || d < 0 || d * mult > 24 * 3600000.0) return false;
            ms = (int)Math.Round(d * mult);
            return true;
        }

        internal static string IntervalText(int ms)
        {
            if (ms <= 0) return "auto";
            if (ms < 1000) return ms + " ms";
            if (ms % 60000 == 0 && ms >= 60000) return (ms / 60000) + " min";
            return (ms / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + " s";
        }

        // B8: decimals chosen per row (only for numeric types; HEX / BIN / coil stay as they are)
        static bool UsesDecimals(Tag t) { return !AreaInfo.IsBit(t.Area) && t.Type != DataType.Hex16 && t.Type != DataType.Bin16 && t.Type != DataType.Bool; }

        static string FmtDec(Tag t, double v)
        {
            if (double.IsNaN(v)) return "";
            if (t.Decimals < 0 || !UsesDecimals(t) || double.IsInfinity(v)) return Codec.FmtValue(v, t.Type, t.Scale);
            return v.ToString("F" + t.Decimals, CultureInfo.InvariantCulture);
        }

        // 1.18: decimals chosen per row; otherwise as many as needed for easy reading
        internal static string NiceValue(Tag t, double v)
        {
            if (double.IsNaN(v)) return "—";
            return t.Decimals >= 0 && UsesDecimals(t) ? FmtDec(t, v) : UsesDecimals(t) ? Codec.Nice(v) : FmtDec(t, v);
        }

        static string ValueShown(Tag t) { return t.Decimals >= 0 && UsesDecimals(t) && !double.IsNaN(t.Value) ? FmtDec(t, t.Value) : t.ValueText; }

        static string DisplayValue(Tag t)
        {
            string label = EnumLabel(t.Unit, t.Value);
            if (label == null) return ValueShown(t);
            string v = AreaInfo.IsBit(t.Area) ? (t.Value != 0 ? "1" : "0") : ValueShown(t);
            return v + "  (" + label + ")";
        }

        public static bool IsEnumUnit(string unit) { return unit != null && unit.IndexOf('=') > 0; }

        public static string EnumLabel(string unit, double value)
        {
            if (!IsEnumUnit(unit) || double.IsNaN(value)) return null;
            foreach (var part in unit.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                double k;
                if (Codec.TryParseNumber(part.Substring(0, eq), out k) && Math.Abs(k - value) < 1e-9) return part.Substring(eq + 1).Trim();
            }
            return null;
        }

        static void SetCell(DataGridViewCell c, string v)
        {
            if (!string.Equals(c.Value as string, v)) c.Value = v;
        }

        // A3: what “+ Add” suggests – last type / order / count used and the address after the last one added
        Area addArea = Area.HoldingRegister;
        DataType addType = DataType.Int16;
        WordOrder addOrder = WordOrder.ABCD;
        int addCount = 10, addNext = 0;

        void AddTags()
        {
            var cur = SelectedTag();
            // with a row selected: the same type, right after it (e.g. after FLOAT32 at 3000 → 3002)
            var area = cur != null ? cur.Area : addArea;
            var type = cur != null ? (cur.Type == DataType.Bool ? addType : cur.Type) : addType;
            var order = cur != null && !AreaInfo.IsBit(cur.Area) ? cur.Order : addOrder;
            int addr = cur != null ? cur.Address + cur.Words : addNext;
            if (addr > 65535) addr = 0;
            double scale = cur != null && !AreaInfo.IsBit(cur.Area) ? cur.Scale : 1;
            using (var d = new AddDialog(cur != null ? cur.Slave : lastSlave, area, type, order, addr, addCount, scale))
            {
                var conn = ConnType;
                d.SlaveNote = id => Ui.SlaveIdNote(id, conn);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                PushUndo(Lang.T("Add ") + Ui.Count(d.Result.Count, Lang.T("register"), Lang.T("registers")));
                lock (tagsLock) tags.AddRange(d.Result);
                if (d.Result.Count > 0)
                {
                    var first = d.Result[0]; var last = d.Result[d.Result.Count - 1];
                    lastSlave = first.Slave;
                    addArea = first.Area;
                    if (first.Type != DataType.Bool) { addType = first.Type; addOrder = first.Order; }
                    addCount = d.Result.Count;
                    addNext = Math.Min(65535, last.End + 1);
                }
                RebuildKeepSelection(d.Result);
                Notify(Lang.T("Added ") + Ui.Count(d.Result.Count, Lang.T("register"), Lang.T("registers")) + Lang.T("  (Ctrl+Z = undo)"));
                SaveSettings();
            }
            ScrollToLastVisible();
        }

        void SaveAddSettings(Dictionary<string, string> d)
        {
            var ci = CultureInfo.InvariantCulture;
            d["add.area"] = addArea.ToString(); d["add.type"] = addType.ToString(); d["add.order"] = addOrder.ToString();
            d["add.count"] = addCount.ToString(ci); d["add.next"] = addNext.ToString(ci);
        }

        void LoadAddSettings(Dictionary<string, string> d)
        {
            string v; int n;
            if (d.TryGetValue("add.area", out v)) try { addArea = (Area)Enum.Parse(typeof(Area), v); } catch { }
            if (d.TryGetValue("add.type", out v)) try { var t = (DataType)Enum.Parse(typeof(DataType), v); if (t != DataType.Bool) addType = t; } catch { }
            if (d.TryGetValue("add.order", out v)) try { addOrder = (WordOrder)Enum.Parse(typeof(WordOrder), v); } catch { }
            if (d.TryGetValue("add.count", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= 2000) addCount = n;
            if (d.TryGetValue("add.next", out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= 65535) addNext = n;
        }

        void DeleteSelected()
        {
            var sel = SelectedTags();
            if (sel.Count == 0) return;
            PushUndo(Lang.T("Delete ") + sel.Count + (sel.Count == 1 ? Lang.T(" row") : Lang.T(" rows")));
            int keepIndex = IndexOfTag(sel[0]);
            lock (tagsLock) foreach (var t in sel) tags.Remove(t);
            RebuildGrid();
            // the selection moves to the row after the deleted ones, so you can keep deleting with Delete
            for (int i = Math.Min(Math.Max(0, keepIndex), grid.Rows.Count - 1); i >= 0 && i < grid.Rows.Count; i++)
                if (grid.Rows[i].Visible && TagAt(i) != null) { grid.ClearSelection(); grid.CurrentCell = grid.Rows[i].Cells[ColName]; grid.Rows[i].Selected = true; break; }
            Notify(Lang.T("Deleted ") + sel.Count + (sel.Count == 1 ? Lang.T(" row") : Lang.T(" rows")) + Lang.T("  (Ctrl+Z = undo)"));
        }

        void OpenWrite(Tag t)
        {
            if (WriteRefused()) return;
            using (var d = new WriteDialog(() => client, t, lastSlave))
            {
                d.ConnText = connDescription;
                d.Verified = FlashWritten;   // 1.17
                if (WriteMulti) d.Multi = true;   // P7
                d.Done = (msg, ok) => Notify(msg, !ok ? Lv.Error : msg.Contains("✓") || msg.Contains("broadcast") ? Lv.Ok : Lv.Warn);
                d.ShowDialog(this);
                if (d.UsedSlave >= 0) lastSlave = d.UsedSlave;
            }
        }

        void StartPolling()
        {
            if (!Connected) return;
            int n;
            lock (tagsLock) n = tags.Count;
            if (n == 0) { Notify(Lang.T("The list is empty – add registers to read first (+ Add…, Ctrl+N)."), Lv.Warn, false); return; }
            poller.IntervalMs = (int)nInterval.Value;
            poller.Group = chkGroup.Checked;
            poller.MaxRegs = (int)nMaxRegs.Value;
            poller.MaxGap = (int)nGapRegs.Value;
            lock (tagsLock) foreach (var t in tags) t.Solo = false;
            poller.SkipDead = chkSkipDead.Checked;
            poller.Cycles = 0;
            cycleStart = DateTime.Now;   // 1.17
            poller.Start();
            Notify(Lang.T("Reading started: ") + Ui.Count(n, Lang.T("register"), Lang.T("registers")) + Lang.T(", every ") + nInterval.Value + " ms.", Lv.Info);
            btnPoll.Text = Lang.T("■  Stop reading");
            btnReadOnce.Enabled = false;
        }

        void StopPolling()
        {
            if (poller.Running) Notify(Lang.T("Reading stopped after ") + Ui.Count((int)poller.Cycles, Lang.T("cycle"), Lang.T("cycles")) + ".", Lv.Info);
            poller.Stop();
            btnPoll.Text = Lang.T("▶  Start reading");
            if (btnReadOnce != null) btnReadOnce.Enabled = Connected;
            lblCycle.Text = Lang.T("Stopped");
        }

        void OnCycleDone(Tag[] snapshot, DateTime time, long ms)
        {
            lastCycleMs = ms;
            try { BeginInvoke(new Action(() => { cycleStart = time.AddMilliseconds(-ms); AddChartPoints(snapshot, time); TrackLimits(snapshot, time); LogCycle(snapshot, time); })); } catch { }
        }

        // ================= lists =================

        string AutoListPath { get { return FileWithSuffix("lista_curenta", ".mbl"); } }

        void LoadAutoList()
        {
            try
            {
                var p = SafeFile.ResolveForRead(AutoListPath);   // if the file is damaged: .tmp or the backup copy
                if (p != null)
                {
                    var l = TagIO.Load(p);
                    lock (tagsLock) { tags.Clear(); tags.AddRange(l); }
                    if (p == AutoListPath) lastListText = ListText();
                }
            }
            catch { }
            RebuildGrid();
        }

        void OpenList()
        {
            using (var d = new OpenFileDialog { Filter = Lang.T("Register list (*.mbl)|*.mbl|All files|*.*") })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                OpenListFile(d.FileName);
            }
        }

        void OpenListFile(string path)
        {
            try
            {
                var l = TagIO.Load(path);
                PushUndo(Lang.T("Open ") + Path.GetFileName(path));
                lock (tagsLock) { tags.Clear(); tags.AddRange(l); }
                RebuildGrid();
                SetCurrentList(path);
                OfferListConnection(path, Path.GetFileNameWithoutExtension(path));   // B5
                Notify(Lang.T("List opened: ") + Path.GetFileName(path) + "  (" + Ui.Count(l.Count, Lang.T("register"), Lang.T("registers")) + ")");
            }
            catch (Exception ex) { Notify(Lang.T("Cannot open ") + Path.GetFileName(path) + ": " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, Lang.T("Open error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void SaveList()
        {
            using (var d = new SaveFileDialog { Filter = Lang.T("Register list (*.mbl)|*.mbl"), FileName = Lang.T("list.mbl") })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { lock (tagsLock) TagIO.Save(d.FileName, tags, currentListConn); SetCurrentList(d.FileName); Notify(Lang.T("List saved: ") + d.FileName); }
                catch (Exception ex) { Notify(Lang.T("Cannot save ") + Path.GetFileName(d.FileName) + ": " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, Lang.T("Save error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        // ================= settings =================

        string SettingsPath { get { return FileWithSuffix("setari", ".txt"); } }

        void SaveSettings()
        {
            try
            {
                var d = new Dictionary<string, string>();
                d["conn"] = ConnType.ToString();
                d["port"] = PortName(cbPort.Text); d["baud"] = cbBaud.Text;
                d["parity"] = Ui.Get<Parity>(cbParity).ToString();
                d["data"] = cbData.Text; d["stop"] = cbStop.Text;
                d["host"] = tbHost.Text; d["tcpport"] = nTcpPort.Value.ToString(CultureInfo.InvariantCulture);
                d["timeout"] = nTimeout.Value.ToString(CultureInfo.InvariantCulture);
                d["gap"] = nGap.Value.ToString(CultureInfo.InvariantCulture);
                d["interval"] = nInterval.Value.ToString(CultureInfo.InvariantCulture);
                d["group"] = chkGroup.Checked ? "1" : "0";
                d["maxregs"] = nMaxRegs.Value.ToString(CultureInfo.InvariantCulture);
                d["maxgap"] = nGapRegs.Value.ToString(CultureInfo.InvariantCulture);
                d["slave"] = lastSlave.ToString(CultureInfo.InvariantCulture);
                d["list.template"] = currentTemplate;
                d["list.path"] = currentPath;
                SaveWindowSettings(d);
                SaveAddSettings(d);
                SaveLinkSettings(d);
                SaveBigSettings(d);
                SaveNavSettings(d);
                SaveLookSettings(d);
                SaveAssistSettings(d);
                SaveGroupSettings(d);
                SaveDetailSettings(d);
                SaveUpdateSettings(d);
                SaveChartSettings(d);
                SaveTerminalSettings(d);
                SaveRegScanSettings(d);
                SaveSlaveSettings(d);
                var sb = new StringBuilder();
                foreach (var kv in d) sb.Append(kv.Key).Append('=').Append(kv.Value).Append("\r\n");
                var text = sb.ToString();
                if (text == lastSettingsText) return;
                SafeFile.WriteAllText(SettingsPath, text, new UTF8Encoding(false));
                lastSettingsText = text;
            }
            catch { }
        }

        void LoadSettings()
        {
            var d = new Dictionary<string, string>();
            try
            {
                // an extra window starts from the settings of the main window
                var p = SafeFile.ResolveForRead(SettingsPath);
                if (p == null && Program.Window > 1) p = SafeFile.ResolveForRead(Path.Combine(Program.DataDir, "setari.txt"));
                firstRun = p == null;   // 1.15: the assistant at the first start
                if (p != null)
                    foreach (var line in File.ReadAllLines(p))
                    {
                        int eq = line.IndexOf('=');
                        if (eq > 0) d[line.Substring(0, eq)] = line.Substring(eq + 1);
                    }
            }
            catch { }
            string v;
            if (d.TryGetValue("list.template", out v)) currentTemplate = v;
            if (d.TryGetValue("list.path", out v)) currentPath = v;
            if (d.TryGetValue("conn", out v)) foreach (Conn c in Enum.GetValues(typeof(Conn))) if (c.ToString() == v) Ui.Select(cbConn, c);
            if (d.TryGetValue("port", out v) && v.Length > 0) cbPort.Text = PortLabel(PortName(v));
            if (d.TryGetValue("baud", out v) && v.Length > 0) cbBaud.Text = v;
            if (d.TryGetValue("parity", out v)) foreach (Parity p in Enum.GetValues(typeof(Parity))) if (p.ToString() == v) Ui.Select(cbParity, p);
            if (d.TryGetValue("data", out v)) cbData.SelectedIndex = v == "7" ? 1 : 0;
            if (d.TryGetValue("stop", out v)) cbStop.SelectedIndex = v == "2" ? 1 : 0;
            if (d.TryGetValue("host", out v) && v.Length > 0) tbHost.Text = v;
            SetNum(nTcpPort, d, "tcpport"); SetNum(nTimeout, d, "timeout"); SetNum(nGap, d, "gap");
            SetNum(nInterval, d, "interval"); SetNum(nMaxRegs, d, "maxregs"); SetNum(nGapRegs, d, "maxgap");
            if (d.TryGetValue("group", out v)) chkGroup.Checked = v == "1";
            int sl;
            if (d.TryGetValue("slave", out v) && int.TryParse(v, out sl)) lastSlave = sl;
            LoadAddSettings(d);
            LoadLinkSettings(d);
            LoadBigSettings(d);
            LoadNavSettings(d);
            LoadAssistSettings(d);
            LoadGroupSettings(d);
            LoadDetailSettings(d);
            LoadUpdateSettings(d);
            LoadChartSettings(d);
            LoadTerminalSettings(d);
            LoadRegScanSettings(d);
            LoadSlaveSettings(d);
            LoadWindowSettings(d);
            RunParser();
        }

        static void SetNum(NumericUpDown n, Dictionary<string, string> d, string key)
        {
            string v; decimal x;
            if (d.TryGetValue(key, out v) && decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out x))
                n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, x));
        }
    }
}
