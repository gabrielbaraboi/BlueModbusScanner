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
        // conexiune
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

        // tab citire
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

        // indicii coloanelor = ordinea de pe ecran (Ora înaintea Stării: starea poate fi un text lung, stă ultima)
        const int ColChart = 0, ColName = 1, ColSlave = 2, ColArea = 3, ColAddr = 4, ColModicon = 5, ColPlc = 6, ColType = 7, ColOrder = 8, ColScale = 9,
                  ColDecimals = 10, ColInterval = 11, ColValue = 12, ColUnit = 13, ColMin = 14, ColMax = 15, ColRaw = 16, ColTime = 17, ColStatus = 18,
                  ColLimits = 19, ColDiff = 20, ColSpark = 21, ColGroup = 22, ColBits = 23;   // 1.13 – 1.16: la sfârșit ca indice, dar cu alt loc pe ecran (PlaceNewColumns)
        const int ColCount5 = 19;   // câte coloane aveau setările din 1.9 – 1.12
        static readonly int[] ColHiddenByDefault = { ColPlc, ColDecimals, ColInterval, ColMin, ColMax, ColLimits, ColDiff, ColSpark, ColGroup, ColBits };
        // setările din 1.8.0 – 1.8.3 aveau 17 coloane (fără Zecimale și Interval): indice vechi → indice nou
        static int ColFromV18(int old) { return old < ColDecimals ? old : old + 2; }
        // setările din 1.8.4 – 1.8.5 aveau 18 coloane (fără Interval)
        static int ColFromV184(int old) { return old < ColInterval ? old : old + 1; }
        // setările din 1.7 și mai vechi aveau 12 coloane, în altă ordine: indice vechi → indice nou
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
            root.SetColumnSpan(top, 2);   // „Despre” e acum „?” în capătul navigării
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
            AttachTabConnRows();   // Terminal și Slave: conexiunea lor sus, în locul barei principale
            tabs.SelectedIndexChanged += (s, e) => UpdateConnBarMode();
            var body = WrapTabsWithNav();   // C2: taburile grupate pe flux
            root.Controls.Add(body, 0, 1);
            root.SetColumnSpan(body, 2);
            Controls.Add(BuildStatusBar());   // după root: se așază jos, root ocupă restul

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
            UpdateTitle();
            Shown += (s, e) => { if (!string.IsNullOrEmpty(StartupFile)) OpenAnyFile(StartupFile); else if (firstRun && AutoWizard) BeginInvoke((Action)ShowWizard); };
            FormClosing += (s, e) => { SaveSettings(); SaveAutoList(); StopLogging(); poller.Stop(); if (client != null) client.Close(); ShutdownTerminal(); StopSlave(); };
            FormClosing += (s, e) => CloseDetachedWindows();   // după salvarea setărilor (care țin minte ferestrele separate)
            DebugInit();
            TermInit();
            SetupLook();                      // 1.10: tabele, butoane, separatoare, fundal alb
            Glyphs.ApplyAll(this);            // B10: aceleași pictograme pentru aceleași acțiuni
            Glyphs.ApplyTo(gridMenu.Items);
        }

        partial void DebugInit(); // implementate doar in build-ul de test

        public string StartupFile;   // fișier .mbl / .csv deschis cu dublu-click

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (HandleShortcut(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }
        partial void TermInit();

        // ================= conexiune =================

        Control BuildConnection()
        {
            var flow = new WrapFlow { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = new Padding(0, 0, 0, 6), Padding = new Padding(0, 2, 0, 2) };
            var title = new Label { Text = "Conexiune", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 6, 6, 0) };
            flow.Controls.Add(title);

            cbConn = Ui.Combo(150);
            cbConn.Items.Add(new Item<Conn>(Conn.Rtu, "Modbus RTU (COM)"));
            cbConn.Items.Add(new Item<Conn>(Conn.Tcp, "Modbus TCP"));
            cbConn.Items.Add(new Item<Conn>(Conn.RtuOverTcp, "RTU over TCP"));
            cbConn.SelectedIndex = 0;
            cbConn.SelectedIndexChanged += (s, e) => UpdateConnUi();
            flow.Controls.Add(Lbl("Tip:")); flow.Controls.Add(cbConn);

            pSerial = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(8, 0, 0, 0) };
            cbPort = new ComboBox { Width = 150, DropDownWidth = 330 };
            btnRefreshPorts = new Button { Text = "⟳", Width = 28, Height = 25 };
            btnRefreshPorts.Click += (s, e) => LoadPortNamesAsync();
            new ToolTip().SetToolTip(btnRefreshPorts, "Reîncarcă lista de porturi COM");
            cbBaud = new ComboBox { Width = 80 };
            foreach (var b in new[] { "1200", "2400", "4800", "9600", "19200", "38400", "57600", "115200" }) cbBaud.Items.Add(b);
            cbBaud.Text = "19200";
            cbParity = Ui.Combo(70);
            cbParity.Items.Add(new Item<Parity>(Parity.None, "N – fără")); cbParity.Items.Add(new Item<Parity>(Parity.Even, "E – pară")); cbParity.Items.Add(new Item<Parity>(Parity.Odd, "O – impară"));
            cbParity.DropDownWidth = 110; cbParity.SelectedIndex = 1;
            cbData = Ui.Combo(42); cbData.Items.Add("8"); cbData.Items.Add("7"); cbData.SelectedIndex = 0;
            cbStop = Ui.Combo(42); cbStop.Items.Add("1"); cbStop.Items.Add("2"); cbStop.SelectedIndex = 0;
            pSerial.Controls.Add(Lbl("Port:")); pSerial.Controls.Add(cbPort); pSerial.Controls.Add(btnRefreshPorts);
            pSerial.Controls.Add(Lbl("Baud:")); pSerial.Controls.Add(cbBaud);
            pSerial.Controls.Add(Lbl("Paritate:")); pSerial.Controls.Add(cbParity);
            pSerial.Controls.Add(Lbl("Date:")); pSerial.Controls.Add(cbData);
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
            var lg = Lbl("Pauză ms:");
            flow.Controls.Add(lg); flow.Controls.Add(nGap);
            var tip = new ToolTip { AutoPopDelay = 15000 };
            tip.SetToolTip(nGap, "Pauza minimă între două cereri RTU.\nMărește-o dacă unele dispozitive răspund intermitent.");
            tip.SetToolTip(lg, "Pauza minimă între două cereri RTU.");
            // A7: fiecare câmp își spune rostul, fără manual
            tip.SetToolTip(cbConn, "Modbus RTU (COM) = RS485 / RS232 printr-un port COM (adaptor USB).\n" +
                "Modbus TCP = aparat sau gateway în rețea, cadre Modbus TCP (port 502).\n" +
                "RTU over TCP = gateway care trimite cadre RTU cu CRC pe TCP, fără conversie (porturi uzuale 4001 / 502 / 8899).");
            tip.SetToolTip(cbPort, "Portul COM al adaptorului; în listă apare și numele lui (ex. USB-SERIAL CH340).\nUn adaptor nou conectat se alege singur. Enter = Conectează.");
            tip.SetToolTip(cbBaud, "Viteza liniei – trebuie să fie aceeași ca în aparat (de obicei 9600 sau 19200).\nNu știi? Căutare dispozitive le încearcă pe toate.");
            tip.SetToolTip(cbParity, "Paritatea din aparat: E (pară) e standardul Modbus RTU; multe aparate vin pe N (fără).");
            tip.SetToolTip(cbData, "Biți de date: aproape întotdeauna 8.");
            tip.SetToolTip(cbStop, "Biți de stop: 1 (cu paritate) sau 2 (unele aparate fără paritate cer 2).");
            tip.SetToolTip(tbHost, "IP-ul aparatului sau al gateway-ului (ex. 192.168.1.10). Enter = Conectează.");
            tip.SetToolTip(nTcpPort, "Portul TCP: 502 pentru Modbus TCP; la RTU over TCP, cel din setările gateway-ului (ex. 4001, 8899).");
            tip.SetToolTip(nTimeout, "Cât aștept răspunsul la o cerere. Pe RS485 lent sau prin gateway, 500…1000 ms.\nPrea mic = timeout-uri false; prea mare = un aparat lipsă încetinește tot ciclul.");
            tip.SetToolTip(lt, "Cât aștept răspunsul la o cerere.");

            btnConnect = new Button { Text = "Conectează", AutoSize = true, Margin = new Padding(14, 1, 3, 0) };
            btnConnect.Click += (s, e) => ToggleConnect();
            flow.Controls.Add(btnConnect);
            lblConn = new Label { AutoSize = true, Margin = new Padding(8, 6, 0, 0), ForeColor = Ui.Muted, Text = "Deconectat" };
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
                if (s.Port.Length == 0) { error = "Alege portul COM din listă (⟳ reîncarcă lista; adaptorul USB trebuie să fie conectat)."; return null; }
                int baud;
                if (!int.TryParse(cbBaud.Text.Trim(), out baud) || baud < 50 || baud > 4000000) { error = "Baud: un număr, de obicei 9600, 19200 sau 38400."; return null; }
                s.Baud = baud;
                s.Parity = Ui.Get<Parity>(cbParity);
                s.DataBits = cbData.SelectedIndex == 1 ? 7 : 8;
                s.StopBits = cbStop.SelectedIndex == 1 ? StopBits.Two : StopBits.One;
            }
            else
            {
                s.Host = tbHost.Text.Trim();
                if (s.Host.Length == 0) { error = "Scrie adresa IP a aparatului sau a gateway-ului (ex. 192.168.1.10)."; return null; }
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
            btnConnect.Text = c ? "Deconectează" : "Conectează";
            btnPoll.Enabled = c;
            btnWrite.Enabled = c;
            btnReadOnce.Enabled = c && !poller.Running;
            if (!c) btnPoll.Text = "▶  Pornește citirea";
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
            SetConnStatus("Se conectează…", false);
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
                        lastConnError = FriendlyOpenError(fail, s); lastConnBusy = fail is UnauthorizedAccessException; lastConnTried = s;   // 1.13: „De ce nu merge?”
                        t.Close();
                        SetConnStatus("Eroare: " + FriendlyOpenError(fail, s), true);
                        Notify("Conectarea a eșuat: " + FriendlyOpenError(fail, s), Lv.Error);
                        afterConnect = null;
                        return;
                    }
                    client = new ModbusClient(t);
                    poller.Client = client;
                    connDescription = s.Describe();
                    connSettings = s;
                    ResetLinkTracking();
                    poller.ResetStats();   // B3: statisticile pornesc de la conectare
                    AddRecent(s);          // B4
                    UpdateLinkStatus();   // „Port deschis” până la primul răspuns, apoi „Comunică”
                    Notify(s.Type == Conn.Rtu ? "Port deschis: " + s.Describe() + " – aștept primul răspuns de la aparat." : "Conectat: " + s.Describe());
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
            if (ex is UnauthorizedAccessException) return s.Port + " e folosit de alt program (închide-l și încearcă din nou).";
            if (ex is IOException && s.Type == Conn.Rtu) return s.Port + " nu există sau nu poate fi deschis (" + ex.Message + ")";
            return ex.Message;
        }

        void Disconnect()
        {
            StopPolling();
            if (client != null) client.Close();
            bool was = client != null;
            client = null;
            poller.Client = null;
            SetConnStatus("Deconectat", false);
            if (was) Notify("Deconectat (" + connDescription + ").", Lv.Info);
            link = Link.None;
            UpdateConnUi();
            UpdateTitle();
        }

        void SetConnStatus(string text, bool error)
        {
            lblConn.Text = text;
            lblConn.ForeColor = error ? Ui.Err : Ui.Muted;
        }

        // ================= tab citire / scriere =================

        TabPage BuildReadTab()
        {
            var page = new TabPage("Citire / scriere") { Padding = new Padding(6), UseVisualStyleBackColor = true };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0));   // 1.17: panoul de detalii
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
            btnPoll = new Button { Text = "▶  Pornește citirea", AutoSize = true, Enabled = false };
            btnPoll.Click += (s, e) => { if (poller.Running) StopPolling(); else StartPolling(); };
            nInterval = new NumericUpDown { Minimum = 50, Maximum = 600000, Value = 1000, Increment = 100, Width = 75 };
            nInterval.ValueChanged += (s, e) => poller.IntervalMs = (int)nInterval.Value;
            btnReadOnce = new Button { Text = "⟳ O dată", AutoSize = true, Enabled = false };
            btnReadOnce.Click += (s, e) => ReadOnce();
            btnAdd = new Button { Text = "+ Adaugă…", AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            btnAdd.Click += (s, e) => AddTags();
            btnDel = new Button { Text = "Șterge", AutoSize = true };
            btnDel.Click += (s, e) => DeleteSelected();
            btnWrite = new Button { Text = "✎ Scriere…", AutoSize = true, Enabled = false };
            btnWrite.Click += (s, e) => OpenWrite(SelectedTag());
            var bOpen = new Button { Text = "Deschide listă ▾", AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            btnOpenList = bOpen;
            bOpen.Click += (s, e) => ShowOpenMenu(bOpen);
            var bSave = new Button { Text = "Salvează ▾", AutoSize = true };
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
            chkOnlyErr = new CheckBox { Text = "doar cu erori", AutoSize = true, Margin = new Padding(6, 7, 3, 0) };
            chkOnlyErr.CheckedChanged += (s, e) => ApplyFilter();
            chkGroup = new CheckBox { Text = "Grupează citirile", AutoSize = true, Checked = true, Margin = new Padding(16, 7, 3, 0) };
            chkGroup.CheckedChanged += (s, e) => { poller.Group = chkGroup.Checked; nMaxRegs.Enabled = nGapRegs.Enabled = chkGroup.Checked; };
            nMaxRegs = new NumericUpDown { Minimum = 1, Maximum = 125, Value = 100, Width = 52 };
            nMaxRegs.ValueChanged += (s, e) => poller.MaxRegs = (int)nMaxRegs.Value;
            nGapRegs = new NumericUpDown { Minimum = 0, Maximum = 100, Value = 10, Width = 48 };
            nGapRegs.ValueChanged += (s, e) => poller.MaxGap = (int)nGapRegs.Value;
            chkSkipDead = new CheckBox { Text = "Sari peste ID-urile care nu răspund", AutoSize = true, Checked = true, Margin = new Padding(16, 7, 3, 0) };
            chkSkipDead.CheckedChanged += (s, e) => poller.SkipDead = chkSkipDead.Checked;

            bar.Controls.Add(btnPoll); bar.Controls.Add(Lbl("la fiecare")); bar.Controls.Add(nInterval); bar.Controls.Add(Lbl("ms")); bar.Controls.Add(btnReadOnce);
            btnRows = new Button { Text = "Rânduri ▾", AutoSize = true };
            btnRows.Click += (s, e) => ShowRowsMenu(btnRows);
            bar.Controls.Add(btnAdd); bar.Controls.Add(btnDel); bar.Controls.Add(btnWrite); bar.Controls.Add(btnRows);
            bar.Controls.Add(bOpen); bar.Controls.Add(bSave); bar.Controls.Add(bImpExp);
            var lSearch = Lbl("🔍"); lSearch.Margin = new Padding(0, 7, 0, 0);
            bar2.Controls.Add(lSearch); bar2.Controls.Add(tbFilter); bar2.Controls.Add(bClear); bar2.Controls.Add(chkOnlyErr);
            BuildReadOnlyToggle(bar2);   // 1.12
            BuildSnapshotButton(bar2);   // 1.13
            // B9: opțiunile de citire, schimbate rar, stau într-un meniu; în bară rămâne doar rezumatul lor
            btnReadOpts = new Button { Text = "⚙ Citire ▾", AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            btnReadOpts.Click += (s, e) => ShowReadOptions();
            lblReadOpts = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(3, 7, 3, 0), Cursor = Cursors.Hand };
            lblReadOpts.Click += (s, e) => ShowReadOptions();
            bar2.Controls.Add(btnReadOpts); bar2.Controls.Add(lblReadOpts);
            btnDetail = new Button { Text = "Detalii ▸", AutoSize = true, Margin = new Padding(10, 3, 3, 3) };   // 1.17
            btnDetail.Click += (s, e) => SetDetail(!detailOn);
            bar2.Controls.Add(btnDetail);
            BuildWhyButton(bar2);   // 1.13
            BuildReadOptions();
            bars.Controls.Add(bar, 0, 0); bars.Controls.Add(bar2, 0, 1);
            cycleBar = new CycleBar { Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 0) }; bars.Controls.Add(cycleBar, 0, 2);   // 1.17
            var tip = new ToolTip();
            tip.SetToolTip(bOpen, "Șabloanele salvate (în %APPDATA%\\BlueModbusScanner\\Liste) sau o listă din alt fișier.  (Ctrl+O)");
            tip.SetToolTip(bSave, "Ctrl+S = salvează direct în șablonul / fișierul deschis (titlul arată „*” când ai schimbări nesalvate).\nCtrl+Shift+S = salvează ca șablon nou: ceri doar un nume, fișierul merge în AppData.");
            tip.SetToolTip(bImpExp, "Lipește registre din Excel (Ctrl+V), importă CSV, exportă harta registrelor pentru SCADA sau tabelul cu valori.");
            tip.SetToolTip(btnPoll, "Pornește / oprește citirea (F5)");
            tip.SetToolTip(btnReadOnce, "Citește toată lista o singură dată, fără citire continuă (F6)");
            tip.SetToolTip(btnAdd, "Adaugă registre (Ctrl+N sau Insert)");
            tip.SetToolTip(btnDel, "Șterge rândurile selectate (Delete). Ctrl+Z anulează.");
            tip.SetToolTip(btnWrite, "Scrie în registrul selectat (Ctrl+Enter). Poți scrie și direct în coloana Valoare.");
            tip.SetToolTip(btnRows, "Ce poți face cu rândurile selectate: interpretează valoarea, setează pe mai multe, duplică, pauză, comută coil, min / max, coloane… (la fel ca click dreapta)");
            tip.SetToolTip(tbFilter, "Arată doar rândurile care conțin textul (nume, adresă, Modicon, ID, tip, unitate, stare). Ctrl+F, Esc golește.");
            tip.SetToolTip(chkOnlyErr, "Arată doar rândurile cu eroare (timeout, excepție…)");
            tip.SetToolTip(chkGroup, "Registrele apropiate de pe același slave se citesc într-o singură cerere.\nDacă un bloc dă eroare de adresă, registrele lui se citesc separat automat.");
            tip.SetToolTip(nGapRegs, "Câte adrese nefolosite pot fi „sărite” într-un bloc.");
            tip.SetToolTip(chkSkipDead, "Un ID care dă timeout de 2 ori la rând e sărit 10 s, ca restul să se citească repede.\nRândurile lui arată „Nu răspunde – reîncerc la …”.");
            tip.SetToolTip(btnDetail, "Panoul din dreapta: rândul ales cu valoarea mare, evoluția, pragurile și biții (Ctrl+I)");
            t.Controls.Add(bars, 0, 0); t.SetColumnSpan(bars, 2);

            grid = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersWidth = 24, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
            };
            grid.DefaultCellStyle.Font = new Font("Segoe UI", 9.5f);   // 1.10: text normal; cifrele (valoare, brut) rămân monospațiu
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Grafic" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Nume" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Slave" });
            var cArea = new DataGridViewComboBoxColumn { HeaderText = "Zonă", FlatStyle = FlatStyle.Flat };
            foreach (var a in AreaInfo.All) cArea.Items.Add(AreaInfo.Short(a));
            grid.Columns.Add(cArea);
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Adresă" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Modicon" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Adresă PLC" });
            var cType = new DataGridViewComboBoxColumn { HeaderText = "Tip", FlatStyle = FlatStyle.Flat };
            cType.Items.Add("BOOL");
            foreach (var x in Codec.RegisterTypes) cType.Items.Add(Codec.Name(x));
            grid.Columns.Add(cType);
            var cOrd = new DataGridViewComboBoxColumn { HeaderText = "Ordine", FlatStyle = FlatStyle.Flat };
            // toate etichetele posibile; fiecare rând primește apoi doar ce se potrivește tipului lui
            cOrd.Items.Add("—"); cOrd.Items.Add("AB"); cOrd.Items.Add("BA");
            foreach (WordOrder o in Enum.GetValues(typeof(WordOrder))) { cOrd.Items.Add(o.ToString()); cOrd.Items.Add(Codec.OrderLabel(DataType.Float64, o)); }
            grid.Columns.Add(cOrd);
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Scală" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Zecimale", ToolTipText = "Câte zecimale arată Valoare / Min / Max: auto (după tip) sau 0…6. Ca pe display-ul aparatului: 230.43 în loc de 230.4318." });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Interval", ToolTipText = "Cât de des se citește rândul: auto = la fiecare ciclu, sau ex. 10 s, 60 s, 5 min (contoare, temperaturi lente).\nAșa ciclul rămâne rapid pentru ce se schimbă des. „O dată” (F6) citește tot." });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Valoare" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Unitate" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Min", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Max", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Brut (hex)", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ora", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Stare", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Praguri", ToolTipText = "Domeniul normal: 210…240, „min 210” sau „max 50”. O valoare în afara lui se colorează și intră în Istoric, cu ora." });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Față de instantaneu", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Evoluție", ReadOnly = true, ToolTipText = "Ultimele " + ModbusScanner.Tag.SparkMax + " de valori citite." });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Grup", ToolTipText = "Numele grupului (ex. TG1, Chiller 2). Grupurile se arată din Rânduri ▾ → Grupează tabelul." });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Biți", ReadOnly = true, ToolTipText = "Biții registrului, cel mai mare în stânga. Dublu-click pe rând = numele biților." });
            PlaceNewColumns();
            foreach (int c in ColHiddenByDefault) grid.Columns[c].Visible = false;
            foreach (DataGridViewColumn c in grid.Columns) { c.Resizable = DataGridViewTriState.True; c.MinimumWidth = 30; }
            grid.Columns[ColValue].DefaultCellStyle.Font = new Font("Consolas", 11f, FontStyle.Bold);
            foreach (int c in new[] { ColRaw, ColMin, ColMax }) grid.Columns[c].DefaultCellStyle.Font = new Font("Consolas", 9.75f);
            grid.Columns[ColValue].DefaultCellStyle.ForeColor = Ui.Accent;
            foreach (int c in new[] { ColValue, ColRaw, ColStatus, ColTime, ColMin, ColMax }) grid.Columns[c].DefaultCellStyle.BackColor = Color.FromArgb(249, 249, 249);
            foreach (int c in new[] { ColMin, ColMax }) grid.Columns[c].DefaultCellStyle.ForeColor = Ui.Muted;
            // A6: numerele aliniate la dreapta, ca zecimalele să stea una sub alta (fontul e monospațiu)
            foreach (int c in new[] { ColValue, ColMin, ColMax, ColScale, ColDecimals }) grid.Columns[c].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            grid.Columns[ColValue].ToolTipText = "Valoarea citită. Scrii direct aici (Enter) ca să trimiți o valoare nouă – cere confirmare.";
            grid.Columns[ColModicon].ToolTipText = "Adresa în notația clasică (40001 = HR 0). Se poate edita: scrii 43010 și rândul trece pe HR 3009.";
            grid.Columns[ColPlc].ToolTipText = "Adresa în PLC (HD0, D100, X10…) pentru modelul ales din click dreapta pe antet → Model PLC. Se poate edita.";
            grid.Columns[ColUnit].ToolTipText = "Unitatea de măsură: apare în grafic, în logare și la export.";
            DefaultGridWidths();

            grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (grid.IsCurrentCellDirty && (grid.CurrentCell is DataGridViewCheckBoxCell || grid.CurrentCell is DataGridViewComboBoxCell))
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += OnCellChanged;
            grid.CellPainting += TintCell;         // 1.17: primul, doar culoarea de fundal
            grid.CellPainting += PaintSparkCell;   // 1.14
            grid.CellPainting += PaintRangeBar; grid.CellPainting += PaintBitsCell;   // 1.17
            SetupGroups();   // 1.16
            SetupGridEditing();
            grid.DataError += (s, e) => { e.ThrowException = false; };
            grid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var dt = TagAt(e.RowIndex);
                if (dt == null) return;   // cap de grup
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

        Label lblHint;   // ajutorul fix de sub tabel; mesajele merg în bara de stare comună (Notify)
        const string HintText = "Ctrl+K caută orice comandă. Adrese 0-based (Modicon în coloana alăturată). Mai multe rânduri + F2 = schimbi deodată. Scrii în Valoare = scriere. Ctrl+Z anulează, Ctrl+V lipește din Excel.";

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
            r.Cells[ColUnit].ToolTipText = IsEnumUnit(t.Unit) ? "Stări: " + t.Unit : "";
            r.Cells[ColModicon].Value = Ui.Modicon(t.Area, t.Address);
            r.Cells[ColModicon].ToolTipText = AddrTip(t.Area, t.Address);
            r.Cells[ColPlc].Value = Plc.Label(Plc.Get(AddrSync.PlcIndex), t.Area, t.Address);
            r.Cells[ColValue].ReadOnly = !AreaInfo.Writable(t.Area);
            var fore = t.Paused ? Theme.PausedText : Color.Empty;
            if (r.DefaultCellStyle.ForeColor != fore) r.DefaultCellStyle.ForeColor = fore;
        }

        // 1.17.1: la coil / discrete input lista are doar BOOL, la registre toate tipurile fără BOOL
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

        // lista de ordini a unei celule depinde de tipul rândului: 16 biți → AB / BA, 64 biți → 8 litere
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

        // adresa 0-based + notația clasică + hex, în tooltip
        static string AddrTip(Area a, int addr)
        {
            return "Adresă 0-based " + addr + "   ·   Modicon " + Ui.Modicon(a, addr) + "   ·   hex 0x" + addr.ToString("X4");
        }

        void RebuildGrid()
        {
            foreach (DataGridViewColumn c in grid.Columns) c.HeaderCell.SortGlyphDirection = SortOrder.None;
            fillingGrid = true;
            grid.Rows.Clear();
            Tag[] arr;
            lock (tagsLock) arr = tags.ToArray();
            var rows = BuildGridRows(arr);   // 1.16: cu capete de grup, dacă tabelul e grupat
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

            // scris direct în coloana Valoare = scriere în echipament (cu confirmare)
            if (col == ColValue)
            {
                fillingGrid = true;
                r.Cells[col].Value = t.HasValue ? DisplayValue(t) : "";
                fillingGrid = false;
                // Enter fără nicio schimbare: nu scriem nimic
                string same = !t.HasValue ? "" : AreaInfo.IsBit(t.Area) ? (t.Value != 0 ? "1" : "0") : t.ValueText;
                if (!many && (v.Trim() == same.Trim() || v == DisplayValue(t))) return;
                var targets = many ? multi : new List<Tag> { t };
                BeginInvoke((Action)(() => WriteInline(targets, v)));
                return;
            }

            var step = CaptureUndo("Schimbă " + ColumnTitle(col) + (many ? " pe " + multi.Count + " rânduri" : " – " + t.DisplayName));
            cellError = null;
            bool ok = ApplyCell(t, col, v, raw);
            if (many)
            {
                foreach (var o in multi) if (o != t && ApplyCell(o, col, v, raw)) ok = true;
                fillingGrid = true;
                foreach (DataGridViewRow row in grid.Rows) if (multi.Contains(row.Tag as Tag)) FillRow(row, (Tag)row.Tag);
                foreach (DataGridViewRow row in grid.Rows) row.Selected = row.Visible && multi.Contains(row.Tag as Tag);
                fillingGrid = false;
                Notify("Am schimbat " + ColumnTitle(col) + " pe " + multi.Count + " rânduri  (Ctrl+Z = anulează)");
            }
            else
            {
                // reafiseaza valorile normalizate (ex. adresa hex -> zecimal)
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
            // rândul trece în alt grup: după ce se termină editarea celulei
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

        // schimbă un câmp al unui registru; întoarce false dacă valoarea nu se potrivește (ex. tip de registru pe un coil)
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
                    if (byte.TryParse(v.Trim(), out sl)) { t.Slave = sl; lastSlave = sl; layout = true; } else { ok = false; cellError = "Slave ID: un număr 0…255."; }
                    break;
                case ColArea:
                    foreach (var a in AreaInfo.All) if (AreaInfo.Short(a) == v) SetBitArea(t, a);
                    layout = true; break;
                case ColAddr:
                    int ad;
                    if (Ui.ParseAddr(v, out ad)) { t.Address = ad; layout = true; } else { ok = false; cellError = "Adresă invalidă: 0…65535 sau hex 0x…; pentru 40001 folosește coloana Modicon."; }
                    break;
                case ColModicon:
                    Area ma; int maddr;
                    if (Ui.TryParseModicon(v, out ma, out maddr)) { SetBitArea(t, ma); t.Address = maddr; layout = true; }
                    else { ok = false; cellError = "Modicon: 40001 = HR 0, 30001 = IR 0, 00001 = coil 0, 10001 = DI 0 (5 sau 6 cifre)."; }
                    break;
                case ColPlc:
                    Area pa; int paddr; string perr;
                    var model = Plc.Get(AddrSync.PlcIndex);
                    if (model == null) { ok = false; cellError = "Alege întâi modelul de PLC: click dreapta pe antetul tabelului → Model PLC."; }
                    else if (Plc.TryParse(model, v, t.Area, out pa, out paddr, out perr)) { SetBitArea(t, pa); t.Address = paddr; layout = true; }
                    else { ok = false; cellError = perr; }
                    break;
                case ColType:
                    DataType dt;
                    if (Codec.TryParseType(v, out dt) && (dt == DataType.Bool) == AreaInfo.IsBit(t.Area))
                    {
                        // ordinea rămâne aceeași ca sens: la 16 biți CDAB devine AB, DCBA devine BA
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
                    else { ok = false; cellError = "Interval: auto, sau un timp ca 500 ms, 10 s, 60 s, 5 min."; }
                    break;
                case ColDecimals:
                    var dv = v.Trim().ToLowerInvariant();
                    int dec;
                    if (!UsesDecimals(t)) ok = false;
                    else if (dv.Length == 0 || dv == "auto" || dv == "a") t.Decimals = -1;
                    else if (int.TryParse(dv, NumberStyles.Integer, CultureInfo.InvariantCulture, out dec) && dec >= 0 && dec <= 6) t.Decimals = dec;
                    else { ok = false; cellError = "Zecimale: auto sau un număr 0…6."; }
                    break;
                case ColScale:
                    double d;
                    double off; string range;
                    if (v.Trim() == Scaling.Show(t)) break;   // neschimbat
                    if (!AreaInfo.IsBit(t.Area) && Scaling.TryParse(v, out d, out off, out range)) { t.Scale = d; t.Offset = off; t.Range = range; }
                    else { ok = false; cellError = Scaling.Help; }
                    break;
            }
            if (layout) t.ResetRuntime();
            return ok;
        }

        // „0.1”, „0,1”, „/10” (= 0.1), „x10”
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


        // un timeout pe ID 0 sau 248…255 își spune cauza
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
                fillingGrid = true;   // ce se schimbă aici nu sunt editări ale utilizatorului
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
                        SetCell(r.Cells[ColStatus], t.Paused ? "⏸ pauză – nu se citește" : StatusText(t));
                        SetCell(r.Cells[ColTime], t.HasValue ? t.Time.ToString("HH:mm:ss") : "");
                        SetCell(r.Cells[ColMin], FmtDec(t, t.Min));
                        SetCell(r.Cells[ColMax], FmtDec(t, t.Max));
                        if (snap != null) { SetCell(r.Cells[ColDiff], SnapText(t)); var dc = SnapChanged(t) ? Ui.Accent : Ui.Muted; if (r.Cells[ColDiff].Style.ForeColor != dc) r.Cells[ColDiff].Style.ForeColor = dc; }
                        int lim = Limits.State(t);
                        bool err = t.Error && !t.Paused;
                        // 1.10: rândul cu eroare nu mai e roz – are bară roșie în stânga și punct roșu în Stare
                        if (r.DefaultCellStyle.BackColor != Color.Empty) r.DefaultCellStyle.BackColor = Color.Empty;
                        // valoare schimbată de curând: fundal galben 1,5 s – vezi imediat ce se mișcă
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

        // valoarea + eticheta din „Unitate” când aceasta e o listă de stări („0=Oprit, 1=Pornit, 2=Avarie”)
        // C1: „auto”, „500 ms”, „10 s”, „5 min”; un număr simplu = secunde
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

        // B8: zecimalele alese pe rând (doar la tipurile numerice; HEX / BIN / coil rămân cum sunt)
        static bool UsesDecimals(Tag t) { return !AreaInfo.IsBit(t.Area) && t.Type != DataType.Hex16 && t.Type != DataType.Bin16 && t.Type != DataType.Bool; }

        static string FmtDec(Tag t, double v)
        {
            if (double.IsNaN(v)) return "";
            if (t.Decimals < 0 || !UsesDecimals(t) || double.IsInfinity(v)) return Codec.FmtValue(v, t.Type, t.Scale);
            return v.ToString("F" + t.Decimals, CultureInfo.InvariantCulture);
        }

        // 1.18: zecimalele alese pe rând; altfel, câte ajung ca să se citească ușor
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

        // A3: ce propune „+ Adaugă” – ultimul tip / ordine / număr folosit și adresa de după ultimul adăugat
        Area addArea = Area.HoldingRegister;
        DataType addType = DataType.Int16;
        WordOrder addOrder = WordOrder.ABCD;
        int addCount = 10, addNext = 0;

        void AddTags()
        {
            var cur = SelectedTag();
            // cu un rând selectat: același tip, imediat după el (ex. după FLOAT32 la 3000 → 3002)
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
                PushUndo("Adaugă " + Ui.Count(d.Result.Count, "registru", "registre"));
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
                Notify("Adăugate " + Ui.Count(d.Result.Count, "registru", "registre") + "  (Ctrl+Z = anulează)");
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
            PushUndo("Șterge " + sel.Count + (sel.Count == 1 ? " rând" : " rânduri"));
            int keepIndex = IndexOfTag(sel[0]);
            lock (tagsLock) foreach (var t in sel) tags.Remove(t);
            RebuildGrid();
            // selecția trece pe rândul de după cele șterse, ca să poți șterge mai departe cu Delete
            for (int i = Math.Min(Math.Max(0, keepIndex), grid.Rows.Count - 1); i >= 0 && i < grid.Rows.Count; i++)
                if (grid.Rows[i].Visible && TagAt(i) != null) { grid.ClearSelection(); grid.CurrentCell = grid.Rows[i].Cells[ColName]; grid.Rows[i].Selected = true; break; }
            Notify("Șterse " + sel.Count + (sel.Count == 1 ? " rând" : " rânduri") + "  (Ctrl+Z = anulează)");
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
            if (n == 0) { Notify("Lista e goală – adaugă întâi registre de citit (+ Adaugă…, Ctrl+N).", Lv.Warn, false); return; }
            poller.IntervalMs = (int)nInterval.Value;
            poller.Group = chkGroup.Checked;
            poller.MaxRegs = (int)nMaxRegs.Value;
            poller.MaxGap = (int)nGapRegs.Value;
            lock (tagsLock) foreach (var t in tags) t.Solo = false;
            poller.SkipDead = chkSkipDead.Checked;
            poller.Cycles = 0;
            cycleStart = DateTime.Now;   // 1.17
            poller.Start();
            Notify("Citirea a pornit: " + Ui.Count(n, "registru", "registre") + ", la fiecare " + nInterval.Value + " ms.", Lv.Info);
            btnPoll.Text = "■  Oprește citirea";
            btnReadOnce.Enabled = false;
        }

        void StopPolling()
        {
            if (poller.Running) Notify("Citirea s-a oprit după " + Ui.Count((int)poller.Cycles, "ciclu", "cicluri") + ".", Lv.Info);
            poller.Stop();
            btnPoll.Text = "▶  Pornește citirea";
            if (btnReadOnce != null) btnReadOnce.Enabled = Connected;
            lblCycle.Text = "Oprit";
        }

        void OnCycleDone(Tag[] snapshot, DateTime time, long ms)
        {
            lastCycleMs = ms;
            try { BeginInvoke(new Action(() => { cycleStart = time.AddMilliseconds(-ms); AddChartPoints(snapshot, time); TrackLimits(snapshot, time); LogCycle(snapshot, time); })); } catch { }
        }

        // ================= liste =================

        string AutoListPath { get { return FileWithSuffix("lista_curenta", ".mbl"); } }

        void LoadAutoList()
        {
            try
            {
                var p = SafeFile.ResolveForRead(AutoListPath);   // dacă fișierul e stricat: .tmp sau copia de rezervă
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
            using (var d = new OpenFileDialog { Filter = "Listă de registre (*.mbl)|*.mbl|Toate fișierele|*.*" })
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
                PushUndo("Deschide " + Path.GetFileName(path));
                lock (tagsLock) { tags.Clear(); tags.AddRange(l); }
                RebuildGrid();
                SetCurrentList(path);
                OfferListConnection(path, Path.GetFileNameWithoutExtension(path));   // B5
                Notify("Listă deschisă: " + Path.GetFileName(path) + "  (" + Ui.Count(l.Count, "registru", "registre") + ")");
            }
            catch (Exception ex) { Notify("Nu pot deschide " + Path.GetFileName(path) + ": " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, "Eroare la deschidere", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void SaveList()
        {
            using (var d = new SaveFileDialog { Filter = "Listă de registre (*.mbl)|*.mbl", FileName = "lista.mbl" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { lock (tagsLock) TagIO.Save(d.FileName, tags, currentListConn); SetCurrentList(d.FileName); Notify("Listă salvată: " + d.FileName); }
                catch (Exception ex) { Notify("Nu pot salva " + Path.GetFileName(d.FileName) + ": " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, "Eroare la salvare", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        // ================= setari =================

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
                // o fereastră în plus pornește de la setările ferestrei principale
                var p = SafeFile.ResolveForRead(SettingsPath);
                if (p == null && Program.Window > 1) p = SafeFile.ResolveForRead(Path.Combine(Program.DataDir, "setari.txt"));
                firstRun = p == null;   // 1.15: asistentul la prima pornire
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
