using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    public partial class MainForm
    {
        class ScanHit { public ConnSettings Settings; public int Id = -1; public List<object[]> Group; }   // Group (1.18): the rows collapsed here – ID, ms, ScanHit

        Panel pScanRtu, pScanTcp;
        CheckedListBox clbBaud, clbParity, clbStop;
        NumericUpDown nIdFrom, nIdTo, nScanTimeout, nScanPort;
        ComboBox cbScanFc;
        TextBox tbScanAddr, tbIpFrom, tbIpTo;
        CheckBox chkStopFirst;
        Button btnScan, btnIpScan, btnScanStop, btnUseHit;
        ProgressBar pbScan;
        Label lblScan, lblEstimate;
        DataGridView gridScan;
        volatile bool scanStop;
        IdMap idMap;   // 1.17: ID map
        bool scanning;

        static readonly int[] Bauds = { 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200 };

        TabPage BuildDiscoveryTab()
        {
            var page = new TabPage(Lang.T("Find devices")) { Padding = new Padding(6), UseVisualStyleBackColor = true };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 360));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.Controls.Add(t);

            var left = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            t.Controls.Add(left, 0, 0);

            // --- RTU ---
            pScanRtu = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            var gr = new TableLayoutPanel { ColumnCount = 3, AutoSize = true };
            clbBaud = new CheckedListBox { Width = 95, Height = 140, CheckOnClick = true, IntegralHeight = false };
            foreach (var b in Bauds) clbBaud.Items.Add(b.ToString(CultureInfo.InvariantCulture), b == 9600 || b == 19200);
            clbParity = new CheckedListBox { Width = 95, Height = 62, CheckOnClick = true, IntegralHeight = false };
            clbParity.Items.Add(Lang.T("N – none"), true); clbParity.Items.Add(Lang.T("E – even"), true); clbParity.Items.Add(Lang.T("O – odd"), false);
            clbStop = new CheckedListBox { Width = 80, Height = 44, CheckOnClick = true, IntegralHeight = false };
            clbStop.Items.Add("1", true); clbStop.Items.Add("2", false);
            gr.Controls.Add(new Label { Text = "Baud:", AutoSize = true }, 0, 0);
            gr.Controls.Add(new Label { Text = Lang.T("Parity:"), AutoSize = true }, 1, 0);
            gr.Controls.Add(new Label { Text = Lang.T("Stop bits:"), AutoSize = true }, 2, 0);
            gr.Controls.Add(clbBaud, 0, 1);
            gr.Controls.Add(clbParity, 1, 1);
            gr.Controls.Add(clbStop, 2, 1);
            pScanRtu.Controls.Add(gr);
            foreach (var c in new[] { clbBaud, clbParity, clbStop }) c.ItemCheck += (s, e) => { if (IsHandleCreated) BeginInvoke(new Action(UpdateEstimate)); };
            left.Controls.Add(pScanRtu);

            // --- TCP ---
            pScanTcp = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            var gt = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
            tbIpFrom = new TextBox { Width = 120, Text = "192.168.1.1" };
            tbIpTo = new TextBox { Width = 120, Text = "192.168.1.254" };
            nScanPort = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = 502, Width = 70 };
            Ui.Row(gt, Lang.T("From IP:"), tbIpFrom);
            Ui.Row(gt, Lang.T("To IP:"), tbIpTo);
            Ui.Row(gt, "Port:", nScanPort);
            btnIpScan = new Button { Text = Lang.T("Find on the network##button"), AutoSize = true };
            btnIpScan.Click += (s, e) => StartIpScan();
            gt.Controls.Add(btnIpScan); gt.SetColumnSpan(btnIpScan, 2);
            var ipHint = new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(300, 0),
                Text = Lang.T("Finds the IPs with the Modbus port open and checks whether they answer a read (ID 1). For the IDs behind a gateway, use the search below on the connection's IP.") };
            gt.Controls.Add(ipHint); gt.SetColumnSpan(ipHint, 2);
            pScanTcp.Controls.Add(gt);
            left.Controls.Add(pScanTcp);

            // --- common ---
            var gc = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
            var idRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            nIdFrom = new NumericUpDown { Minimum = 0, Maximum = 255, Value = 1, Width = 55 };
            nIdTo = new NumericUpDown { Minimum = 0, Maximum = 255, Value = 247, Width = 55 };
            idRow.Controls.Add(nIdFrom); idRow.Controls.Add(new Label { Text = Lang.T("to"), AutoSize = true, Margin = new Padding(4, 6, 4, 0) }); idRow.Controls.Add(nIdTo);
            Ui.Row(gc, Lang.T("Slave IDs:"), idRow);
            nScanTimeout = new NumericUpDown { Minimum = 20, Maximum = 5000, Value = 100, Increment = 10, Width = 70 };
            Ui.Row(gc, Lang.T("Timeout / attempt ms:"), nScanTimeout);
            cbScanFc = Ui.Combo(170);
            cbScanFc.Items.Add(new Item<Area>(Area.HoldingRegister, "03 – holding register"));
            cbScanFc.Items.Add(new Item<Area>(Area.InputRegister, "04 – input register"));
            cbScanFc.Items.Add(new Item<Area>(Area.Coil, "01 – coil"));
            cbScanFc.Items.Add(new Item<Area>(Area.DiscreteInput, "02 – discrete input"));
            cbScanFc.SelectedIndex = 0;
            Ui.Row(gc, Lang.T("Test request:"), cbScanFc);
            tbScanAddr = new TextBox { Width = 70, Text = "0" };
            Ui.Row(gc, Lang.T("Test address:"), tbScanAddr);
            chkStopFirst = new CheckBox { Text = Lang.T("Stop at the first device found"), AutoSize = true };
            gc.Controls.Add(chkStopFirst); gc.SetColumnSpan(chkStopFirst, 2);
            btnScan = new Button { Text = Lang.T("🔍  Find IDs"), AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
            btnScan.Click += (s, e) => StartIdScan();
            btnScanStop = new Button { Text = Lang.T("Stop"), AutoSize = true, Enabled = false, Margin = new Padding(6, 8, 0, 0) };
            btnScanStop.Click += (s, e) => { scanStop = true; };
            var sb = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            sb.Controls.Add(btnScan); sb.Controls.Add(btnScanStop);
            gc.Controls.Add(sb); gc.SetColumnSpan(sb, 2);
            lblEstimate = new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(300, 0), Margin = new Padding(0, 6, 0, 0) };
            gc.Controls.Add(lblEstimate); gc.SetColumnSpan(lblEstimate, 2);
            var scanHint = new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(300, 0), Margin = new Padding(0, 6, 0, 0),
                Text = Lang.T("A device that answers with an exception (e.g. illegal address) exists and has the right settings – only the test address is not mapped.") };
            gc.Controls.Add(scanHint); gc.SetColumnSpan(scanHint, 2);
            left.Controls.Add(gc);
            foreach (var n in new[] { nIdFrom, nIdTo, nScanTimeout }) n.ValueChanged += (s, e) => UpdateEstimate();

            // --- results ---
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // otherwise, at 150 %, the bottom row widened the list past the window edge
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(right, 1, 0);
            var top = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            pbScan = new ProgressBar { Width = 260, Height = 18, Margin = new Padding(3, 5, 8, 3) };
            lblScan = new Label { AutoSize = true, Margin = new Padding(0, 6, 0, 0), ForeColor = Ui.Muted };
            top.Controls.Add(pbScan); top.Controls.Add(lblScan);
            right.Controls.Add(top, 0, 0);
            idMap = new IdMap { Dock = DockStyle.Top, Margin = new Padding(3, 0, 3, 4) };   // 1.17
            idMap.Picked += SelectHit;
            right.Controls.Add(idMap, 0, 1);
            gridScan = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersVisible = false, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false
            };
            gridScan.DefaultCellStyle.Font = new Font("Segoe UI", 9.5f);
            gridScan.Columns.Add("s", Lang.T("Settings")); gridScan.Columns[0].Width = 200;
            gridScan.Columns.Add("i", "ID"); gridScan.Columns[1].Width = 70;
            gridScan.Columns.Add("r", Lang.T("Result")); gridScan.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            gridScan.Columns.Add("t", "ms"); gridScan.Columns[3].Width = 55;
            gridScan.CellDoubleClick += (s, e) => { if (e.RowIndex < 0) return; var h = gridScan.Rows[e.RowIndex].Tag as ScanHit; if (h != null && h.Group != null) ExpandHits(e.RowIndex); else UseHitAndConnect(); };
            right.Controls.Add(gridScan, 0, 2);
            var bottom = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            btnUseHit = new Button { Text = Lang.T("Use and connect"), AutoSize = true };
            btnUseHit.Click += (s, e) => UseHitAndConnect();
            var bCopyOnly = new Button { Text = Lang.T("Only copy the settings"), AutoSize = true };
            bCopyOnly.Click += (s, e) => UseHit();
            new ToolTip().SetToolTip(btnUseHit, Lang.T("Puts the settings of the selected device in the Connection bar, connects and switches to Read / write.\nThe slave ID found becomes the default for “+ Add”. (double-click the row = the same)"));
            new ToolTip().SetToolTip(bCopyOnly, Lang.T("Only copies the settings to the Connection bar, without connecting (as in older versions)."));
            var bClr = new Button { Text = Lang.T("Clear list"), AutoSize = true };
            bClr.Click += (s, e) => gridScan.Rows.Clear();
            var bIdent = new Button { Text = Lang.T("Identify"), AutoSize = true };
            bIdent.Click += (s, e) => IdentifyHit();
            new ToolTip().SetToolTip(bIdent, Lang.T("Reads the vendor, model and version (FC43). Works only for devices that support the function."));
            bottom.Controls.Add(btnUseHit); bottom.Controls.Add(bCopyOnly); bottom.Controls.Add(bIdent); bottom.Controls.Add(bClr);
            bottom.Controls.Add(new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(10, 7, 0, 0), Text = Lang.T("Double-click a result = use and connect.") });
            right.Controls.Add(bottom, 0, 3);

            UpdateEstimate();
            return page;
        }

        void UpdateDiscoveryUi()
        {
            if (pScanRtu == null) return;
            bool rtu = ConnType == Conn.Rtu;
            pScanRtu.Visible = rtu;
            pScanTcp.Visible = !rtu;
            btnScan.Text = rtu ? Lang.T("🔍  Find (baud × parity × ID)") : Lang.T("🔍  Find IDs on ") + (ConnType == Conn.Tcp ? Lang.T("the IP") : Lang.T("the gateway")) + Lang.T(" of the connection");
            btnScan.Enabled = btnIpScan.Enabled = !scanning;
            btnScanStop.Enabled = scanning;
            UpdateEstimate();
        }

        List<T> Checked<T>(CheckedListBox c, Func<int, T> map)
        {
            var l = new List<T>();
            for (int i = 0; i < c.Items.Count; i++) if (c.GetItemChecked(i)) l.Add(map(i));
            return l;
        }

        int CombosCount()
        {
            if (ConnType != Conn.Rtu) return 1;
            return clbBaud.CheckedItems.Count * clbParity.CheckedItems.Count * clbStop.CheckedItems.Count;
        }

        void UpdateEstimate()
        {
            if (lblEstimate == null || cbConn == null) return;
            int ids = Math.Max(0, (int)nIdTo.Value - (int)nIdFrom.Value + 1);
            int combos = CombosCount();
            double secs = combos * ids * (double)nScanTimeout.Value / 1000.0;
            lblEstimate.Text = combos + (combos == 1 ? Lang.T(" combination") : Lang.T(" combinations")) + " × " + ids + Lang.T(" IDs  →  at most ~") + FmtDur(secs)
                + Lang.T(" (less when devices respond).");
        }

        static string FmtDur(double s)
        {
            if (s < 60) return Math.Ceiling(s) + " s";
            if (s < 3600) return Math.Floor(s / 60) + " min " + Math.Round(s % 60) + " s";
            return Math.Floor(s / 3600) + " h " + Math.Round(s % 3600 / 60) + " min";
        }

        void AddHit(ScanHit hit, string settings, string id, string result, string ms, Color color)
        {
            BeginInvoke(new Action(() =>
            {
                int i = gridScan.Rows.Add(settings, id, result, ms);
                gridScan.Rows[i].Tag = hit;
                if (color != Color.Empty) gridScan.Rows[i].DefaultCellStyle.ForeColor = color;
                GroupHits();
                gridScan.FirstDisplayedScrollingRowIndex = gridScan.Rows.Count - 1;
            }));
        }

        // ---------- V4 (1.18): “ID 59–125, 67 devices” instead of 67 identical rows ----------

        const int GroupFrom = 5;

        static int HitCount(ScanHit h) { return h.Group != null ? h.Group.Count : 1; }

        // the rows at the end with the same settings, the same response and consecutive IDs
        void GroupHits()
        {
            int last = gridScan.Rows.Count - 1, first = last, n = 0;
            for (int i = last; i >= 0; i--)
            {
                var r = gridScan.Rows[i]; var h = r.Tag as ScanHit; if (h == null || h.Id < 0) break;
                if (i < last) { var q = gridScan.Rows[i + 1]; var qh = (ScanHit)q.Tag; if (!Equals(r.Cells[0].Value, q.Cells[0].Value) || BaseResult(r) != BaseResult(q) || h.Id + HitCount(h) != qh.Id) break; }
                first = i; n += HitCount(h);
            }
            if (n < GroupFrom || first == last) return;
            var all = new List<object[]>();
            for (int i = first; i <= last; i++) { var h = (ScanHit)gridScan.Rows[i].Tag; if (h.Group != null) all.AddRange(h.Group); else all.Add(new object[] { h.Id, Convert.ToString(gridScan.Rows[i].Cells[3].Value), h }); }
            var row = gridScan.Rows[first]; var one = (ScanHit)all[0][2]; string res = BaseResult(row);
            row.Tag = new ScanHit { Settings = one.Settings, Id = one.Id, Group = all };
            row.Cells[1].Value = one.Id + "–" + all[all.Count - 1][0];
            row.Cells[2].Value = res + "   " + Ui.Count(all.Count, Lang.T("device"), Lang.T("devices")) + GroupHint;
            row.Cells[3].Value = "";
            for (int i = last; i > first; i--) gridScan.Rows.RemoveAt(i);
        }

        static readonly string GroupHint = Lang.T(", double-click shows them all");
        static string BaseResult(DataGridViewRow r) { var s = Convert.ToString(r.Cells[2].Value); int i = ((ScanHit)r.Tag).Group != null ? s.IndexOf("   ", StringComparison.Ordinal) : -1; return i >= 0 ? s.Substring(0, i) : s; }

        void ExpandHits(int rowIndex)
        {
            var row = gridScan.Rows[rowIndex]; var h = row.Tag as ScanHit; if (h == null || h.Group == null) return;
            string set = Convert.ToString(row.Cells[0].Value), res = BaseResult(row); var col = row.DefaultCellStyle.ForeColor;
            gridScan.Rows.RemoveAt(rowIndex);
            for (int i = 0; i < h.Group.Count; i++)
            {
                var g = h.Group[i]; gridScan.Rows.Insert(rowIndex + i, set, g[0].ToString(), res, (string)g[1]);
                gridScan.Rows[rowIndex + i].Tag = g[2]; gridScan.Rows[rowIndex + i].DefaultCellStyle.ForeColor = col;
            }
            gridScan.CurrentCell = gridScan.Rows[rowIndex].Cells[0];
        }

        // the row of an ID; if it is collapsed in a group, expands it
        void SelectHit(int id)
        {
            for (int i = 0; i < gridScan.Rows.Count; i++) { var h = gridScan.Rows[i].Tag as ScanHit; if (h != null && h.Group != null && id >= h.Id && id < h.Id + h.Group.Count) { ExpandHits(i); break; } }
            foreach (DataGridViewRow r in gridScan.Rows) { var h = r.Tag as ScanHit; if (h != null && h.Id == id) { gridScan.CurrentCell = r.Cells[0]; r.Selected = true; gridScan.Focus(); break; } }
        }

        void ScanProgress(int done, int total, string text)
        {
            BeginInvoke(new Action(() =>
            {
                pbScan.Maximum = Math.Max(1, total);
                pbScan.Value = Math.Min(pbScan.Maximum, done);
                lblScan.Text = text;
            }));
        }

        void ScanFinished(string text)
        {
            BeginInvoke(new Action(() =>
            {
                scanning = false;
                lblScan.Text = text;
                Notify(Lang.T("Find devices: ") + text, Lv.Info);
                UpdateDiscoveryUi();
            }));
        }

        bool BeginScan()
        {
            if (scanning) return false;
            scanning = true; scanStop = false;
            UpdateDiscoveryUi();
            return true;
        }

        // ---------------- ID search (RTU: also baud/parity/stop) ----------------

        void StartIdScan()
        {
            string err;
            var baseS = ReadConnSettings(out err);
            if (baseS == null) { lblScan.Text = err; return; }
            int from = (int)nIdFrom.Value, to = (int)nIdTo.Value;
            if (to < from) { lblScan.Text = Lang.T("The ID range is reversed."); return; }
            int addr;
            if (!Ui.ParseAddr(tbScanAddr.Text, out addr)) { lblScan.Text = Lang.T("Test address: a number 0…65535 (a register that surely exists, e.g. 0)."); return; }
            var area = Ui.Get<Area>(cbScanFc);
            int timeout = (int)nScanTimeout.Value;
            bool stopFirst = chkStopFirst.Checked;

            var combos = new List<ConnSettings>();
            if (baseS.Type == Conn.Rtu)
            {
                if (Connected && !ReleaseMainPort(baseS.Port, Lang.T("start the search"))) return;
                var bauds = Checked(clbBaud, i => Bauds[i]);
                var pars = Checked(clbParity, i => i == 0 ? Parity.None : i == 1 ? Parity.Even : Parity.Odd);
                var stops = Checked(clbStop, i => i == 0 ? StopBits.One : StopBits.Two);
                if (bauds.Count == 0 || pars.Count == 0 || stops.Count == 0) { lblScan.Text = Lang.T("Check at least one baud rate, one parity and one stop bit."); return; }
                foreach (var b in bauds) foreach (var p in pars) foreach (var st in stops)
                {
                    var c = baseS.Clone(); c.Baud = b; c.Parity = p; c.StopBits = st;
                    // minimum timeout for the request + response to fit at that baud rate
                    c.Timeout = Math.Max(timeout, (int)(16 * 11 * 1000.0 / b) + 30);
                    combos.Add(c);
                }
            }
            else
            {
                var c = baseS.Clone(); c.Timeout = timeout; combos.Add(c);
            }
            if (!BeginScan()) return;
            idMap.Clear();

            var th = new Thread(() =>
            {
                int total = combos.Count * (to - from + 1), done = 0, found = 0, responders = 0;
                string end = null, slowNote = "";
                try
                {
                    foreach (var cs in combos)
                    {
                        if (scanStop) break;
                        idMap.NextPass();
                        // 1.17.1: device slower than the timeout – its response arrives while another ID is being asked. It is recognized by ID,
                        // the timeout is raised and the search resumes from it; otherwise the device looked missing although it responded.
                        var sent = new Dictionary<int, long>(); var foundIds = new List<int>(); var clock = Stopwatch.StartNew();
                        int lateId = -1, raises = 0; long lateMs = 0; int asked = -1;
                        TrafficHandler watch = (tx, data, note) =>
                        {
                            if (tx || data == null) return;
                            bool stale = note == Lang.T("old response ignored");
                            int u = cs.Type == Conn.Tcp ? (stale && data.Length > 6 ? data[6] : -1) : note == null && data.Length > 2 && data[0] != asked ? data[0] : -1;
                            long at;
                            if (u < 0 || !sent.TryGetValue(u, out at) || foundIds.Contains(u)) return;
                            if (lateId < 0 || u < lateId) { lateId = u; lateMs = clock.ElapsedMilliseconds - at; }
                        };
                        var tr = Transport.Create(cs);
                        tr.Traffic += OnTraffic; tr.Traffic += watch;
                        var cl = new ModbusClient(tr);
                        try { tr.Open(); }
                        catch (Exception ex)
                        {
                            AddHit(null, cs.Describe(), "", Lang.T("Cannot open: ") + FriendlyOpenError(ex, cs), "", Ui.Err);
                            if (cs.Type != Conn.Rtu || ex is UnauthorizedAccessException || ex is IOException) { end = Lang.T("Stopped – the connection cannot be opened."); break; }
                            done += to - from + 1;
                            continue;
                        }
                        int corrupt = 0, foundHere = 0, gatewayNo = 0;
                        try
                        {
                            for (int id = from; (id <= to || (lateId >= 0 && raises < 5)) && !scanStop; id++)
                            {
                                if (id == 0 && cs.Type == Conn.Rtu) { done++; continue; } // 0 = broadcast on RTU
                                if (foundIds.Contains(id)) { done++; continue; }   // on resume: already in the list
                                ScanProgress(done, total, cs.Describe() + "  –  ID " + id + Lang.T("   (found: ") + found + ")");
                                idMap.Begin(id); int bad0 = corrupt, gw0 = gatewayNo;
                                var sw = Stopwatch.StartNew();
                                string res = null;
                                Color col = Ui.Ok;
                                asked = id; if (!sent.ContainsKey(id)) sent[id] = clock.ElapsedMilliseconds;
                                // after the last ID there are no more requests where a late response could show up: ask it a few more times
                                for (int tries = id != to ? 1 : foundIds.Count > 0 ? 4 : Math.Max(4, 1200 / Math.Max(20, cs.Timeout)); tries > 0 && res == null && lateId < 0 && end == null && corrupt == bad0 && gatewayNo == gw0 && !scanStop; tries--)
                                try
                                {
                                    if (AreaInfo.IsBit(area)) cl.ReadBits((byte)id, area, addr, 1); else cl.ReadRegs((byte)id, area, addr, 1);
                                    res = Lang.T("Responds ✓");
                                }
                                catch (ModbusException ex)
                                {
                                    // 0A/0B = the gateway responds, but the device behind it does NOT
                                    if (ex.Code == 10 || ex.Code == 11) gatewayNo++;
                                    else { res = Lang.T("Responds with ") + ex.Message.ToLowerInvariant() + Lang.T(" – the device exists"); col = Ui.Accent; }
                                }
                                catch (CrcException) { corrupt++; }
                                catch (TimeoutException ex) { if (ex.Message.IndexOf("incomplet", StringComparison.Ordinal) >= 0) corrupt++; }
                                catch (IOException ex)
                                {
                                    if (cs.Type != Conn.Rtu && !tr.IsOpen)
                                    {
                                        AddHit(null, cs.Describe(), id.ToString(), Lang.T("Connection closed: ") + ex.Message, "", Ui.Err);
                                        try { tr.Open(); } catch { end = Lang.T("Stopped – the TCP connection was lost."); }
                                    }
                                    else corrupt++;
                                }
                                if (end != null) break;
                                if (lateId >= 0 && raises < 5 && res == null)
                                {
                                    raises++;
                                    int want = (int)Math.Min(10000, Math.Max(cs.Timeout * 2L, lateMs * 3 / 2 + 50));
                                    slowNote = Lang.T(" A response arrived only after ") + lateMs + Lang.T(" ms, so the timeout was raised automatically to ") + want + " ms.";
                                    // with RTU frames, responses that arrive between two requests are flushed from the buffer: there may have been one before the one seen
                                    if (cs.Type != Conn.Tcp) lateId = Math.Max(from, lateId - (int)(lateMs / Math.Max(20, cs.Timeout)) - 1);
                                    done -= id - lateId; id = lateId - 1; corrupt = bad0;
                                    tr.Close(); cs.Timeout = want;
                                    tr = Transport.Create(cs); tr.Traffic += OnTraffic; tr.Traffic += watch; cl = new ModbusClient(tr);
                                    try { tr.Open(); } catch (Exception ex) { end = Lang.T("Stopped – the connection could not be reopened: ") + ex.Message; break; }
                                    sent.Clear(); lateId = -1; asked = -1;
                                    continue;
                                }
                                if (raises >= 5) lateId = -1;   // otherwise left for the next step: resumes from the slow device
                                done++;
                                idMap.Set(id, res != null ? (col == Ui.Ok ? IdMap.St.Found : IdMap.St.FoundEx) : corrupt > bad0 ? IdMap.St.Bad : IdMap.St.Silent, res != null ? res + "  ·  " + cs.Describe() : corrupt > bad0 ? Lang.T("damaged response") : Lang.T("no response"));
                                if (res != null)
                                {
                                    found++; foundHere++; foundIds.Add(id);
                                    AddHit(new ScanHit { Settings = cs, Id = id }, cs.Describe(), id.ToString(), res, sw.ElapsedMilliseconds.ToString(), col);
                                    if (stopFirst) { scanStop = true; break; }
                                }
                            }
                        }
                        finally { tr.Close(); }
                        if (foundHere == 0 && corrupt > 0)
                            AddHit(null, cs.Describe(), "", corrupt + Lang.T(" corrupted responses (CRC/incomplete) – there is traffic, but probably another baud rate or parity"), "", Ui.Err);
                        if (gatewayNo > 0)
                            AddHit(null, cs.Describe(), "", Lang.T("The gateway answered ") + gatewayNo + Lang.T(" IDs with “device does not respond” (0A/0B) – nothing is connected there"), "", Ui.Muted);
                        if (foundHere > 0) responders++;
                        if (cs.Type != Conn.Rtu && foundHere > 10 && foundHere == to - from + 1)
                            AddHit(null, cs.Describe(), "", Lang.T("Responds on all IDs – normal for many TCP PLCs (they ignore the ID)"), "", Ui.Muted);
                        if (end != null) break;
                    }
                }
                catch (Exception ex) { end = Lang.T("Error: ") + ex.Message; }
                idMap.End();
                ScanProgress(done, total, "");
                if (found == 0 && slowNote.Length == 0 && !scanStop) slowNote = Lang.T(" If the device responds slower than ") + timeout + Lang.T(" ms, raise Timeout / attempt.");
                ScanFinished(end ?? ((scanStop ? Lang.T("Stopped. ") : Lang.T("Done. ")) + found + (found == 1 ? Lang.T(" device found.") : Lang.T(" devices found.")) + slowNote));
            }) { IsBackground = true, Name = "Scan" };
            th.Start();
        }

        // ---------------- IP search ----------------

        static bool ParseIp(string s, out uint v)
        {
            v = 0;
            IPAddress ip;
            if (!IPAddress.TryParse((s ?? "").Trim(), out ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
            var b = ip.GetAddressBytes();
            v = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
            return true;
        }

        static string IpText(uint v) { return (v >> 24) + "." + ((v >> 16) & 255) + "." + ((v >> 8) & 255) + "." + (v & 255); }

        void StartIpScan()
        {
            uint a, b;
            if (!ParseIp(tbIpFrom.Text, out a) || !ParseIp(tbIpTo.Text, out b)) { lblScan.Text = Lang.T("IP: four numbers 0…255 separated by dots (e.g. 192.168.1.1 – 192.168.1.254)."); return; }
            if (b < a) { var x = a; a = b; b = x; }
            if (b - a > 4095) { lblScan.Text = Lang.T("At most 4096 addresses at a time."); return; }
            int port = (int)nScanPort.Value;
            int timeout = Math.Max(150, (int)nScanTimeout.Value * 3);
            var mode = ConnType == Conn.RtuOverTcp ? Conn.RtuOverTcp : Conn.Tcp;
            if (!BeginScan()) return;

            int total = (int)(b - a + 1), done = 0, found = 0;
            uint next = a;
            object qlock = new object();
            int workers = Math.Min(48, total);
            int alive = workers;
            for (int w = 0; w < workers; w++)
            {
                var th = new Thread(() =>
                {
                    while (!scanStop)
                    {
                        uint ip;
                        lock (qlock) { if (next > b || next < a) break; ip = next; next++; }
                        string host = IpText(ip);
                        var sw = Stopwatch.StartNew();
                        try
                        {
                            var c = TcpUtil.Connect(host, port, timeout);
                            long connectMs = sw.ElapsedMilliseconds;
                            c.Close();
                            // open port: also check a Modbus read at ID 1
                            var cs = new ConnSettings { Type = mode, Host = host, TcpPort = port, Timeout = Math.Max(300, timeout) };
                            var tr = Transport.Create(cs);
                            var cl = new ModbusClient(tr);
                            string res; Color col = Ui.Ok;
                            try { cl.ReadRegs(1, Area.HoldingRegister, 0, 1); res = Lang.T("Port open, speaks Modbus ✓"); }
                            catch (ModbusException ex)
                            {
                                if (ex.Code == 10 || ex.Code == 11) { res = Lang.T("Modbus gateway (ID 1 does not respond behind it – find the IDs with “Find IDs”)"); col = Ui.Accent; }
                                else { res = Lang.T("Port open, speaks Modbus (") + ex.Message.ToLowerInvariant() + ")"; col = Ui.Accent; }
                            }
                            catch (TimeoutException) { res = Lang.T("Port open, but ID 1 does not respond. For other IDs: connect to it and press “Find IDs”."); col = Ui.Muted; }
                            catch (Exception ex) { res = Lang.T("Port open, but it does not answer the test read (") + ex.Message + ")"; col = Ui.Muted; }
                            finally { tr.Close(); }
                            Interlocked.Increment(ref found);
                            AddHit(new ScanHit { Settings = cs, Id = 1 }, (mode == Conn.Tcp ? "TCP " : "RTU/TCP ") + host + ":" + port, "1", res, connectMs.ToString(), col);
                        }
                        catch { }
                        int d = Interlocked.Increment(ref done);
                        if (d % 4 == 0 || d == total) ScanProgress(d, total, Lang.T("Network: ") + d + " / " + total + Lang.T(" addresses checked   (found: ") + found + ")");
                    }
                    if (Interlocked.Decrement(ref alive) == 0)
                        ScanFinished((scanStop ? Lang.T("Stopped. ") : Lang.T("Done. ")) + found + (found == 1 ? Lang.T(" device found on the network.") : Lang.T(" devices found on the network.")));
                }) { IsBackground = true, Name = "IpScan" };
                th.Start();
            }
        }

        void UseHit()
        {
            if (gridScan.CurrentRow == null) return;
            var hit = gridScan.CurrentRow.Tag as ScanHit;
            if (hit == null || hit.Settings == null) { lblScan.Text = Lang.T("The selected row is not a device that was found."); return; }
            if (Connected) Disconnect();
            ApplyConnSettings(hit.Settings);
            if (hit.Id >= 0) lastSlave = hit.Id;
            lblScan.Text = Lang.T("The settings were copied to Connection") + (hit.Id >= 0 ? " (slave ID " + hit.Id + Lang.T(" becomes the default for “Add”).") : ".");
            Notify(lblScan.Text, Lv.Info);
        }

        void SaveDiscoverySettings(Dictionary<string, string> d)
        {
            d["scanbauds"] = string.Join(",", Checked(clbBaud, i => i.ToString()).ToArray());
            d["scanpar"] = string.Join(",", Checked(clbParity, i => i.ToString()).ToArray());
            d["scanstop"] = string.Join(",", Checked(clbStop, i => i.ToString()).ToArray());
            d["scanfrom"] = nIdFrom.Value.ToString(CultureInfo.InvariantCulture);
            d["scanto"] = nIdTo.Value.ToString(CultureInfo.InvariantCulture);
            d["scantimeout"] = nScanTimeout.Value.ToString(CultureInfo.InvariantCulture);
            d["ipfrom"] = tbIpFrom.Text; d["ipto"] = tbIpTo.Text;
        }

        void LoadDiscoverySettings(Dictionary<string, string> d)
        {
            string v;
            if (d.TryGetValue("scanbauds", out v)) SetChecked(clbBaud, v);
            if (d.TryGetValue("scanpar", out v)) SetChecked(clbParity, v);
            if (d.TryGetValue("scanstop", out v)) SetChecked(clbStop, v);
            SetNum(nIdFrom, d, "scanfrom"); SetNum(nIdTo, d, "scanto"); SetNum(nScanTimeout, d, "scantimeout");
            if (d.TryGetValue("ipfrom", out v) && v.Length > 0) tbIpFrom.Text = v;
            if (d.TryGetValue("ipto", out v) && v.Length > 0) tbIpTo.Text = v;
            UpdateEstimate();
        }

        static void SetChecked(CheckedListBox c, string csv)
        {
            var on = new List<string>(csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            for (int i = 0; i < c.Items.Count; i++) c.SetItemChecked(i, on.Contains(i.ToString()));
        }
    }
}
