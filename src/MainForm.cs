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
    public partial class MainForm : Form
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

        const int ColChart = 0, ColName = 1, ColSlave = 2, ColArea = 3, ColAddr = 4, ColType = 5, ColOrder = 6, ColScale = 7, ColValue = 8, ColRaw = 9, ColTime = 10, ColStatus = 11;   // Ora înaintea Stării: starea poate fi un text lung, stă ultima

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

            root.Controls.Add(BuildConnection(), 0, 0);
            var btnAbout = new Button { Text = "ⓘ Despre", AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = new Padding(6, 3, 0, 0) };
            btnAbout.Click += (s, e) => ShowAbout();
            new ToolTip().SetToolTip(btnAbout, "Versiune, autor, manual (F1)");
            root.Controls.Add(btnAbout, 1, 0);
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.F1) { e.Handled = true; ShowAbout(); } };

            tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 4) };
            tabs.TabPages.Add(BuildReadTab());
            tabs.TabPages.Add(BuildChartTab());
            tabs.TabPages.Add(BuildDiscoveryTab());
            tabs.TabPages.Add(BuildRegScanTab());
            tabs.TabPages.Add(BuildTrafficTab());
            tabs.TabPages.Add(BuildTerminalTab());
            tabs.TabPages.Add(BuildSlaveTab());
            tabs.TabPages.Add(BuildParserTab());
            tabs.TabPages.Add(BuildHexTab());
            root.Controls.Add(tabs, 0, 1);
            root.SetColumnSpan(tabs, 2);

            poller.GetTags = () => { lock (tagsLock) return tags.ToArray(); };
            poller.CycleDone += OnCycleDone;

            uiTimer = new System.Windows.Forms.Timer { Interval = 250 };
            uiTimer.Tick += (s, e) => { RefreshGrid(); FlushTraffic(); RefreshStats(); };
            uiTimer.Start();

            LoadSettings();
            LoadAutoList();
            UpdateConnUi();
            FormClosing += (s, e) => { SaveSettings(); SaveAutoList(); StopLogging(); poller.Stop(); if (client != null) client.Close(); ShutdownTerminal(); StopSlave(); };
            DebugInit();
            TermInit();
        }

        partial void DebugInit(); // implementate doar in build-ul de test

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (HandleShortcut(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }
        partial void TermInit();

        // ================= conexiune =================

        Control BuildConnection()
        {
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = new Padding(0, 0, 0, 6), Padding = new Padding(0, 2, 0, 2) };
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
            cbPort = new ComboBox { Width = 90 };
            btnRefreshPorts = new Button { Text = "⟳", Width = 28, Height = 25 };
            btnRefreshPorts.Click += (s, e) => RefreshPorts();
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
            var tip = new ToolTip();
            tip.SetToolTip(nGap, "Pauza minimă între două cereri RTU.\nMărește-o dacă unele dispozitive răspund intermitent.");
            tip.SetToolTip(lg, "Pauza minimă între două cereri RTU.");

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
            string cur = cbPort.Text;
            cbPort.Items.Clear();
            string[] ports;
            try { ports = SerialPort.GetPortNames(); } catch { ports = new string[0]; }
            Array.Sort(ports, (a, b) => PortNum(a).CompareTo(PortNum(b)));
            foreach (var p in ports) cbPort.Items.Add(p);
            if (cur.Length > 0) cbPort.Text = cur;
            else if (ports.Length > 0) cbPort.Text = ports[ports.Length - 1];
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
                s.Port = cbPort.Text.Trim();
                if (s.Port.Length == 0) { error = "Alege portul COM."; return null; }
                int baud;
                if (!int.TryParse(cbBaud.Text.Trim(), out baud) || baud < 50 || baud > 4000000) { error = "Baud invalid."; return null; }
                s.Baud = baud;
                s.Parity = Ui.Get<Parity>(cbParity);
                s.DataBits = cbData.SelectedIndex == 1 ? 7 : 8;
                s.StopBits = cbStop.SelectedIndex == 1 ? StopBits.Two : StopBits.One;
            }
            else
            {
                s.Host = tbHost.Text.Trim();
                if (s.Host.Length == 0) { error = "Scrie adresa IP."; return null; }
                s.TcpPort = (int)nTcpPort.Value;
            }
            return s;
        }

        void ApplyConnSettings(ConnSettings s)
        {
            Ui.Select(cbConn, s.Type);
            if (s.Type == Conn.Rtu)
            {
                cbPort.Text = s.Port;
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
            if (!c) btnPoll.Text = "▶  Pornește citirea";
            UpdateDiscoveryUi();
        }

        void ToggleConnect()
        {
            if (Connected) { Disconnect(); return; }
            string err;
            var s = ReadConnSettings(out err);
            if (s == null) { SetConnStatus(err, true); return; }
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
                    if (fail != null)
                    {
                        t.Close();
                        SetConnStatus("Eroare: " + FriendlyOpenError(fail, s), true);
                        return;
                    }
                    client = new ModbusClient(t);
                    poller.Client = client;
                    SetConnStatus("Conectat: " + s.Describe(), false);
                    lblConn.ForeColor = Ui.Ok;
                    UpdateConnUi();
                    SaveSettings();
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
            client = null;
            poller.Client = null;
            SetConnStatus("Deconectat", false);
            UpdateConnUi();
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
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.Controls.Add(t);

            var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 0, 0, 4) };
            btnPoll = new Button { Text = "▶  Pornește citirea", AutoSize = true, Enabled = false };
            btnPoll.Click += (s, e) => { if (poller.Running) StopPolling(); else StartPolling(); };
            nInterval = new NumericUpDown { Minimum = 50, Maximum = 600000, Value = 1000, Increment = 100, Width = 75 };
            nInterval.ValueChanged += (s, e) => poller.IntervalMs = (int)nInterval.Value;
            btnAdd = new Button { Text = "+ Adaugă…", AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            btnAdd.Click += (s, e) => AddTags();
            btnDel = new Button { Text = "Șterge", AutoSize = true };
            btnDel.Click += (s, e) => DeleteSelected();
            btnWrite = new Button { Text = "✎ Scriere…", AutoSize = true, Enabled = false };
            btnWrite.Click += (s, e) => OpenWrite(SelectedTag());
            chkGroup = new CheckBox { Text = "Grupează citirile", AutoSize = true, Checked = true, Margin = new Padding(16, 7, 3, 0) };
            chkGroup.CheckedChanged += (s, e) => { poller.Group = chkGroup.Checked; nMaxRegs.Enabled = nGapRegs.Enabled = chkGroup.Checked; };
            nMaxRegs = new NumericUpDown { Minimum = 1, Maximum = 125, Value = 100, Width = 52 };
            nMaxRegs.ValueChanged += (s, e) => poller.MaxRegs = (int)nMaxRegs.Value;
            nGapRegs = new NumericUpDown { Minimum = 0, Maximum = 100, Value = 10, Width = 48 };
            nGapRegs.ValueChanged += (s, e) => poller.MaxGap = (int)nGapRegs.Value;
            var bOpen = new Button { Text = "Deschide listă ▾", AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            btnOpenList = bOpen;
            bOpen.Click += (s, e) => ShowOpenMenu(bOpen);
            var bSave = new Button { Text = "Salvează listă…", AutoSize = true };
            bSave.Click += (s, e) => SaveTemplate();

            bar.Controls.Add(btnPoll); bar.Controls.Add(Lbl("la fiecare")); bar.Controls.Add(nInterval); bar.Controls.Add(Lbl("ms"));
            bar.Controls.Add(btnAdd); bar.Controls.Add(btnDel); bar.Controls.Add(btnWrite);
            bar.Controls.Add(chkGroup); bar.Controls.Add(Lbl("max")); bar.Controls.Add(nMaxRegs); bar.Controls.Add(Lbl("reg, gol ≤")); bar.Controls.Add(nGapRegs);
            bar.Controls.Add(bOpen); bar.Controls.Add(bSave);
            var tip = new ToolTip();
            tip.SetToolTip(bOpen, "Șabloanele salvate (în %APPDATA%\\BlueModbusScanner\\Liste) sau o listă din alt fișier.  (Ctrl+O)");
            tip.SetToolTip(bSave, "Salvează lista ca șablon: ceri doar un nume, fișierul merge automat în AppData.  (Ctrl+S)");
            tip.SetToolTip(btnPoll, "Pornește / oprește citirea (F5)");
            tip.SetToolTip(btnAdd, "Adaugă registre (Ctrl+N sau Insert)");
            tip.SetToolTip(btnDel, "Șterge rândurile selectate (Delete)");
            tip.SetToolTip(btnWrite, "Scrie în registrul selectat (Ctrl+Enter sau dublu-click pe valoare)");
            tip.SetToolTip(chkGroup, "Registrele apropiate de pe același slave se citesc într-o singură cerere.\nDacă un bloc dă eroare de adresă, registrele lui se citesc separat automat.");
            tip.SetToolTip(nGapRegs, "Câte adrese nefolosite pot fi „sărite” într-un bloc.");
            t.Controls.Add(bar, 0, 0);

            grid = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersWidth = 24, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
            };
            grid.DefaultCellStyle.Font = new Font("Consolas", 10f);
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Grafic" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Nume" });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Slave" });
            var cArea = new DataGridViewComboBoxColumn { HeaderText = "Zonă", FlatStyle = FlatStyle.Flat };
            foreach (var a in AreaInfo.All) cArea.Items.Add(AreaInfo.Short(a));
            grid.Columns.Add(cArea);
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Adresă" });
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
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Valoare", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Brut (hex)", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ora", ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Stare", ReadOnly = true });
            foreach (DataGridViewColumn c in grid.Columns) { c.Resizable = DataGridViewTriState.True; c.MinimumWidth = 30; }
            grid.Columns[ColValue].DefaultCellStyle.Font = new Font("Consolas", 10.5f, FontStyle.Bold);
            grid.Columns[ColValue].DefaultCellStyle.ForeColor = Ui.Accent;
            foreach (int c in new[] { ColValue, ColRaw, ColStatus, ColTime }) grid.Columns[c].DefaultCellStyle.BackColor = Color.FromArgb(248, 249, 251);
            DefaultGridWidths();

            grid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (grid.IsCurrentCellDirty && (grid.CurrentCell is DataGridViewCheckBoxCell || grid.CurrentCell is DataGridViewComboBoxCell))
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += OnCellChanged;
            SetupGridEditing();
            grid.DataError += (s, e) => { e.ThrowException = false; };
            grid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0) return;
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
            t.Controls.Add(grid, 0, 1);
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
            t.Controls.Add(bottom, 0, 2);
            return page;
        }

        Label lblHint;
        System.Windows.Forms.Timer hintTimer;
        const string HintText = "Adrese 0-based. Cu mai multe rânduri selectate, schimbi totul deodată. Click pe antet = sortare, pe „Grafic” = bifează tot. Dublu-click pe valoare = scriere.";

        // mesaj scurt în bara de jos (ex. „Șablon salvat”), revine la text după 6 s
        void SetHint(string msg, bool info = false)
        {
            lblHint.Text = (info ? "ⓘ " : "✓ ") + msg; lblHint.ForeColor = info ? Ui.Accent : Ui.Ok;
            if (hintTimer == null)
            {
                hintTimer = new System.Windows.Forms.Timer { Interval = 6000 };
                hintTimer.Tick += (s, e) => { hintTimer.Stop(); lblHint.Text = HintText; lblHint.ForeColor = Ui.Muted; };
            }
            hintTimer.Stop(); hintTimer.Start();
        }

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
            r.Cells[ColType].Value = Codec.Name(t.Type);
            bool bit = AreaInfo.IsBit(t.Area);
            SetOrderCell(r.Cells[ColOrder] as DataGridViewComboBoxCell, bit ? DataType.Bool : t.Type, t.Order);
            r.Cells[ColScale].Value = bit ? "—" : t.Scale.ToString("R", CultureInfo.InvariantCulture);
            r.Cells[ColType].ReadOnly = bit;
            r.Cells[ColOrder].ReadOnly = bit;
            r.Cells[ColScale].ReadOnly = bit;
            r.Cells[ColAddr].ToolTipText = AddrTip(t.Area, t.Address);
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
            int pre = a == Area.Coil ? 0 : a == Area.DiscreteInput ? 1 : a == Area.InputRegister ? 3 : 4;
            int n = addr + 1;
            string modicon = n <= 9999 ? pre + n.ToString("D4") : pre + n.ToString("D5");
            return "Adresă 0-based " + addr + "   ·   Modicon " + modicon + "   ·   hex 0x" + addr.ToString("X4");
        }

        void RebuildGrid()
        {
            foreach (DataGridViewColumn c in grid.Columns) c.HeaderCell.SortGlyphDirection = SortOrder.None;
            fillingGrid = true;
            grid.Rows.Clear();
            Tag[] arr;
            lock (tagsLock) arr = tags.ToArray();
            var rows = new DataGridViewRow[arr.Length];
            for (int i = 0; i < arr.Length; i++)
            {
                var r = new DataGridViewRow();
                r.CreateCells(grid);
                FillRow(r, arr[i]);
                rows[i] = r;
            }
            grid.Rows.AddRange(rows);
            fillingGrid = false;
            SyncChartSeries();
            UpdateChartHeader();
        }

        void OnCellChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (fillingGrid || e.RowIndex < 0) return;
            var r = grid.Rows[e.RowIndex];
            var t = r.Tag as Tag;
            if (t == null) return;
            var raw = r.Cells[e.ColumnIndex].Value;
            var v = Convert.ToString(raw, CultureInfo.InvariantCulture) ?? "";
            ApplyCell(t, e.ColumnIndex, v, raw);

            // aceeași valoare pe toate rândurile selectate (Slave, Zonă, Tip, Ordine, Scală, Grafic)
            var multi = multiEdit; multiEdit = null;
            if (multi != null && multi.Contains(t) && multi.Count > 1 && MultiEditable(e.ColumnIndex))
            {
                foreach (var o in multi) if (o != t) ApplyCell(o, e.ColumnIndex, v, raw);
                fillingGrid = true;
                foreach (DataGridViewRow row in grid.Rows) if (multi.Contains(row.Tag as Tag)) FillRow(row, (Tag)row.Tag);
                foreach (DataGridViewRow row in grid.Rows) row.Selected = multi.Contains(row.Tag as Tag);
                fillingGrid = false;
                SetHint("Am schimbat " + grid.Columns[e.ColumnIndex].HeaderText + " pe " + multi.Count + " rânduri");
            }
            else
            {
                // reafiseaza valorile normalizate (ex. adresa hex -> zecimal)
                fillingGrid = true;
                FillRow(r, t);
                fillingGrid = false;
            }
            if (e.ColumnIndex == ColChart || e.ColumnIndex == ColName) SyncChartSeries();
            UpdateChartHeader();
        }

        static bool MultiEditable(int col)
        {
            return col == ColSlave || col == ColArea || col == ColType || col == ColOrder || col == ColScale || col == ColChart;
        }

        // schimbă un câmp al unui registru; întoarce false dacă valoarea nu se potrivește (ex. tip de registru pe un coil)
        bool ApplyCell(Tag t, int col, string v, object raw)
        {
            bool layout = false, ok = true;
            switch (col)
            {
                case ColChart: t.Chart = raw is bool ? (bool)raw : v == "True" || v == "1"; break;
                case ColName: t.Name = v.Trim(); break;
                case ColSlave:
                    byte sl;
                    if (byte.TryParse(v.Trim(), out sl)) { t.Slave = sl; lastSlave = sl; layout = true; } else ok = false;
                    break;
                case ColArea:
                    foreach (var a in AreaInfo.All) if (AreaInfo.Short(a) == v) t.Area = a;
                    if (AreaInfo.IsBit(t.Area)) t.Type = DataType.Bool; else if (t.Type == DataType.Bool) t.Type = DataType.Int16;
                    t.Order = Codec.Normalize(t.Type, t.Order);
                    layout = true; break;
                case ColAddr:
                    int ad;
                    if (Ui.ParseAddr(v, out ad)) { t.Address = ad; layout = true; } else ok = false;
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
                case ColScale:
                    double d;
                    if (!AreaInfo.IsBit(t.Area) && Codec.TryParseNumber(v, out d) && d != 0) t.Scale = d; else ok = false;
                    break;
            }
            if (layout) t.ResetRuntime();
            return ok;
        }

        void RefreshGrid()
        {
            if (grid.Rows.Count == 0) return;
            int first = Math.Max(0, grid.FirstDisplayedScrollingRowIndex);
            int last = Math.Min(grid.Rows.Count - 1, first + grid.DisplayedRowCount(true) + 1);
            for (int i = first; i <= last; i++)
            {
                var r = grid.Rows[i];
                var t = r.Tag as Tag;
                if (t == null) continue;
                SetCell(r.Cells[ColValue], t.HasValue ? t.ValueText : "");
                SetCell(r.Cells[ColRaw], t.RawText);
                SetCell(r.Cells[ColStatus], t.Status);
                SetCell(r.Cells[ColTime], t.HasValue ? t.Time.ToString("HH:mm:ss") : "");
                var bg = t.Error ? Color.FromArgb(253, 236, 236) : Color.Empty;
                if (r.DefaultCellStyle.BackColor != bg) r.DefaultCellStyle.BackColor = bg;
                var col = t.Error ? Ui.Err : (t.HasValue ? Color.Empty : Ui.Muted);
                if (r.Cells[ColStatus].Style.ForeColor != col) r.Cells[ColStatus].Style.ForeColor = col;
                var vcol = t.Error ? Color.Gray : Ui.Accent;
                if (r.Cells[ColValue].Style.ForeColor != vcol) r.Cells[ColValue].Style.ForeColor = vcol;
            }
            if (poller.Running)
                lblCycle.Text = "Ciclu: " + lastCycleMs + " ms  •  " + poller.Cycles + " cicluri";
        }

        static void SetCell(DataGridViewCell c, string v)
        {
            if (!string.Equals(c.Value as string, v)) c.Value = v;
        }

        void AddTags()
        {
            var cur = SelectedTag();
            var area = cur != null ? cur.Area : Area.HoldingRegister;
            var type = cur != null ? cur.Type : DataType.Int16;
            var order = cur != null ? cur.Order : WordOrder.ABCD;
            using (var d = new AddDialog(cur != null ? cur.Slave : lastSlave, area, type, order))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                lock (tagsLock) tags.AddRange(d.Result);
                if (d.Result.Count > 0) lastSlave = d.Result[0].Slave;
            }
            RebuildGrid();
            if (grid.Rows.Count > 0) grid.FirstDisplayedScrollingRowIndex = grid.Rows.Count - 1;
        }

        void DeleteSelected()
        {
            var sel = new List<Tag>();
            foreach (DataGridViewRow r in grid.SelectedRows) { var t = r.Tag as Tag; if (t != null) sel.Add(t); }
            if (sel.Count == 0 && grid.CurrentRow != null) { var t = grid.CurrentRow.Tag as Tag; if (t != null) sel.Add(t); }
            if (sel.Count == 0) return;
            lock (tagsLock) foreach (var t in sel) tags.Remove(t);
            RebuildGrid();
        }

        void OpenWrite(Tag t)
        {
            using (var d = new WriteDialog(() => client, t)) d.ShowDialog(this);
        }

        void StartPolling()
        {
            if (!Connected) return;
            int n;
            lock (tagsLock) n = tags.Count;
            if (n == 0) { MessageBox.Show(this, "Adaugă întâi registre de citit (butonul „+ Adaugă…”).", AboutForm.AppName); return; }
            poller.IntervalMs = (int)nInterval.Value;
            poller.Group = chkGroup.Checked;
            poller.MaxRegs = (int)nMaxRegs.Value;
            poller.MaxGap = (int)nGapRegs.Value;
            lock (tagsLock) foreach (var t in tags) t.Solo = false;
            poller.Cycles = 0;
            poller.Start();
            btnPoll.Text = "■  Oprește citirea";
        }

        void StopPolling()
        {
            poller.Stop();
            btnPoll.Text = "▶  Pornește citirea";
            lblCycle.Text = "Oprit";
        }

        void OnCycleDone(Tag[] snapshot, DateTime time, long ms)
        {
            lastCycleMs = ms;
            try { BeginInvoke(new Action(() => { AddChartPoints(snapshot, time); LogCycle(snapshot, time); })); } catch { }
        }

        // ================= liste =================

        string AutoListPath { get { return Path.Combine(Program.DataDir, "lista_curenta.mbl"); } }

        void LoadAutoList()
        {
            try
            {
                if (File.Exists(AutoListPath))
                {
                    var l = TagIO.Load(AutoListPath);
                    lock (tagsLock) { tags.Clear(); tags.AddRange(l); }
                }
            }
            catch { }
            RebuildGrid();
        }

        void SaveAutoList()
        {
            try { lock (tagsLock) TagIO.Save(AutoListPath, tags); } catch { }
        }

        void OpenList()
        {
            using (var d = new OpenFileDialog { Filter = "Listă de registre (*.mbl)|*.mbl|Toate fișierele|*.*" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var l = TagIO.Load(d.FileName);
                    lock (tagsLock) { tags.Clear(); tags.AddRange(l); }
                    RebuildGrid();
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Eroare la deschidere", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        void SaveList()
        {
            using (var d = new SaveFileDialog { Filter = "Listă de registre (*.mbl)|*.mbl", FileName = "lista.mbl" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { lock (tagsLock) TagIO.Save(d.FileName, tags); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Eroare la salvare", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        // ================= setari =================

        string SettingsPath { get { return Path.Combine(Program.DataDir, "setari.txt"); } }

        void SaveSettings()
        {
            try
            {
                var d = new Dictionary<string, string>();
                d["conn"] = ConnType.ToString();
                d["port"] = cbPort.Text; d["baud"] = cbBaud.Text;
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
                SaveWindowSettings(d);
                SaveChartSettings(d);
                SaveTerminalSettings(d);
                SaveRegScanSettings(d);
                SaveSlaveSettings(d);
                var sb = new StringBuilder();
                foreach (var kv in d) sb.Append(kv.Key).Append('=').Append(kv.Value).Append("\r\n");
                File.WriteAllText(SettingsPath, sb.ToString());
            }
            catch { }
        }

        void LoadSettings()
        {
            var d = new Dictionary<string, string>();
            try
            {
                if (File.Exists(SettingsPath))
                    foreach (var line in File.ReadAllLines(SettingsPath))
                    {
                        int eq = line.IndexOf('=');
                        if (eq > 0) d[line.Substring(0, eq)] = line.Substring(eq + 1);
                    }
            }
            catch { }
            string v;
            if (d.TryGetValue("list.template", out v)) currentTemplate = v;
            if (d.TryGetValue("conn", out v)) foreach (Conn c in Enum.GetValues(typeof(Conn))) if (c.ToString() == v) Ui.Select(cbConn, c);
            if (d.TryGetValue("port", out v) && v.Length > 0) cbPort.Text = v;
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
