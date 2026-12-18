using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Pași scoși din lucrul zilnic (etapa 3):
    //  A2  „Folosește și conectează” din Căutare dispozitive
    //  A4  Enter în câmpurile de conexiune = Conectează
    //  A5  tabelul gol arată pașii de început
    //  A11 portul COM ținut de conexiunea principală: întreabă „Deconectez?” în loc să blocheze
    public partial class MainForm
    {
        Action afterConnect;   // ce se face după o conectare reușită (ex. trecerea pe Citire / scriere)

        // ---------- A11 / A2: portul COM e deschis în bara Conexiune ----------

        // true dacă portul nu e ținut de conexiunea principală sau utilizatorul a acceptat deconectarea
        bool ReleaseMainPort(string port, string thenWhat)
        {
            port = PortName(port);
            if (!Connected || connSettings == null || connSettings.Type != Conn.Rtu) return true;
            if (!string.Equals(PortName(connSettings.Port), port, StringComparison.OrdinalIgnoreCase)) return true;
            string note = logWriter != null
                ? "Atenție: logarea în fișier merge acum și nu va mai primi valori."
                : poller.Running ? "Citirea din Citire / scriere se oprește." : null;
            int r = Ui.Ask(this, "Port ocupat",
                port + " e deschis în bara Conexiune (" + connDescription + ").\nÎl deconectez acolo și " + thenWhat + "?",
                note, 0, "Deconectează și continuă", "Anulează");
            if (r != 0) return false;
            Disconnect();
            Notify(port + " eliberat din bara Conexiune, ca să " + thenWhat + ".", Lv.Info);
            return true;
        }

        // ---------- A4: Enter = Conectează ----------

        void SetupEnterConnect()
        {
            foreach (var c in new Control[] { tbHost, nTcpPort, cbPort, cbBaud })
                c.KeyDown += (s, e) =>
                {
                    if (e.KeyCode != Keys.Enter || e.Modifiers != Keys.None) return;
                    e.Handled = e.SuppressKeyPress = true;   // fără „ding”
                    if (!Connected && btnConnect.Enabled) ToggleConnect();
                };
        }

        // ---------- A5: tabel gol ----------

        Panel emptyPanel;

        void BuildEmptyState()
        {
            emptyPanel = new Panel { BackColor = SystemColors.Window, Size = new Size(560, 136), Visible = false };
            var title = new Label { Text = "Lista e goală", AutoSize = true, Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Ui.Muted, Location = new Point(0, 0) };
            var sub = new Label { Text = "Adaugă registrele de citit – alege de unde pornești:", AutoSize = true, ForeColor = Ui.Muted, Location = new Point(2, 34) };
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Location = new Point(0, 62), BackColor = SystemColors.Window };
            var bAdd = new Button { Text = "+ Adaugă registre…", AutoSize = true, UseVisualStyleBackColor = true };
            bAdd.Click += (s, e) => AddTags();
            var bOpen = new Button { Text = "Deschide un șablon ▾", AutoSize = true, UseVisualStyleBackColor = true };
            bOpen.Click += (s, e) => ShowOpenMenu(bOpen);
            var bPaste = new Button { Text = "Lipește din Excel (Ctrl+V)", AutoSize = true, UseVisualStyleBackColor = true };
            bPaste.Click += (s, e) => PasteFromClipboard();
            var bFind = new Button { Text = "Caută dispozitive", AutoSize = true, UseVisualStyleBackColor = true };
            bFind.Click += (s, e) => tabs.SelectedIndex = 2;
            row.Controls.Add(bAdd); row.Controls.Add(bOpen); row.Controls.Add(bPaste); row.Controls.Add(bFind);
            var hint = new Label { Text = "Lista se salvează singură; o regăsești la următoarea pornire.", AutoSize = true, ForeColor = Ui.Muted, Location = new Point(2, 104) };
            emptyPanel.Controls.Add(title); emptyPanel.Controls.Add(sub); emptyPanel.Controls.Add(row); emptyPanel.Controls.Add(hint);
            grid.Controls.Add(emptyPanel);
            emptyPanel.Layout += (s, e) =>
            {
                var w = Math.Max(row.PreferredSize.Width, title.PreferredWidth) + 4;
                if (emptyPanel.Width != w) emptyPanel.Width = w;
            };
            grid.Resize += (s, e) => PlaceEmptyState();
        }

        void PlaceEmptyState()
        {
            if (emptyPanel == null) return;
            int top = grid.ColumnHeadersVisible ? grid.ColumnHeadersHeight : 0;
            emptyPanel.Location = new Point(Math.Max(8, (grid.ClientSize.Width - emptyPanel.Width) / 2), Math.Max(top + 8, top + (grid.ClientSize.Height - top - emptyPanel.Height) / 3));
        }

        void UpdateEmptyState()
        {
            if (emptyPanel == null) return;
            bool empty = grid.Rows.Count == 0;
            if (emptyPanel.Visible != empty) emptyPanel.Visible = empty;
            if (empty) PlaceEmptyState();
        }

        // ---------- bara de sus: conexiunea tab-ului deschis ----------
        // Sus stă mereu bara de conexiune pe care o folosește tab-ul: Terminal și Slave își au acolo conexiunea lor,
        // toate celelalte (inclusiv Parser și HEX, care nu comunică) bara Conexiune principală.
        // Zona are aceeași înălțime pe toate tab-urile: navigarea și zona de lucru nu se mută.

        TabPage[] ownConnPages = new TabPage[0], noConnPages = new TabPage[0];
        FlowLayoutPanel connFlow;
        WrapFlow termConnRow, slaveConnRow;
        Panel connHost;
        readonly List<FlowLayoutPanel> connBars = new List<FlowLayoutPanel>();
        bool connSyncQueued;

        Control WrapConnection(Control flow)
        {
            connFlow = (FlowLayoutPanel)flow;
            connFlow.Dock = DockStyle.Top; connFlow.Margin = new Padding(0);
            connHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0, 0, 0, 6), Height = 40 };
            connHost.Controls.Add(connFlow);
            connBars.Add(connFlow);
            connHost.Resize += (s, e) => QueueConnSync();
            Shown += (s, e) => SyncConnHost();
            connFlow.SizeChanged += (s, e) => QueueConnSync();
            BuildRecentButton();   // B4
            BuildLinkStats();      // B3
            return connHost;
        }

        // rândul de conexiune al Terminalului / Slave-ului urcă din tab în bara de sus, cu titlul lui
        void AttachTabConnRow(WrapFlow row, string title)
        {
            if (row.Parent != null) row.Parent.Controls.Remove(row);
            var t = new Label { Text = title, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 6, 6, 0) };
            row.Controls.Add(t); row.Controls.SetChildIndex(t, 0);
            row.Dock = DockStyle.Top; row.Margin = new Padding(0); row.Padding = connFlow.Padding; row.Visible = false;
            connHost.Controls.Add(row);
            connBars.Add(row);
            row.SizeChanged += (s, e) => QueueConnSync();
        }

        void AttachTabConnRows()
        {
            AttachTabConnRow(termConnRow, "Terminal");
            AttachTabConnRow(slaveConnRow, "Slave");
            UpdateConnBarMode();
        }

        FlowLayoutPanel ActiveConnBar
        {
            get
            {
                if (tabs != null && ownConnPages.Length == 2)
                {
                    if (tabs.SelectedTab == ownConnPages[0] && termConnRow != null) return termConnRow;
                    if (tabs.SelectedTab == ownConnPages[1] && slaveConnRow != null) return slaveConnRow;
                }
                return connFlow;
            }
        }

        void UpdateConnBarMode()
        {
            if (connHost == null) return;
            var active = ActiveConnBar;
            foreach (var b in connBars) if (b != active && b.Visible) b.Visible = false;
            if (!active.Visible) active.Visible = true;
            SyncConnHost();
        }

        void QueueConnSync()
        {
            if (connSyncQueued || !IsHandleCreated) return;
            connSyncQueued = true;
            BeginInvoke((Action)(() => { connSyncQueued = false; SyncConnHost(); }));
        }

        // înălțimea zonei = cea mai înaltă dintre bare la lățimea de acum. Barele ascunse se măsoară și ele
        // (arătate o clipă, fără desenare), ca zona să nu se schimbe când treci de pe un tab pe altul.
        void SyncConnHost()
        {
            if (connHost == null) return;
            int w = connHost.ClientSize.Width;
            if (w <= 0) return;
            var active = ActiveConnBar;
            int h = 0;
            connHost.SuspendLayout();
            try
            {
                foreach (var b in connBars)
                {
                    bool show = b != active && !b.Visible && connHost.Visible;
                    if (show) b.Visible = true;
                    int bh = connHost.Visible ? b.GetPreferredSize(new Size(w, 0)).Height : EstimateRowHeight(b);
                    if (show) b.Visible = false;
                    h = Math.Max(h, bh);
                }
            }
            finally { connHost.ResumeLayout(false); }
            h += connHost.Padding.Vertical;
            if (connHost.Height != h) connHost.Height = h;
            else connHost.PerformLayout();
        }

        // înălțimea unei bare pe un singur rând, înainte ca ea să fi fost afișată
        static int EstimateRowHeight(FlowLayoutPanel bar)
        {
            int h = 0;
            foreach (Control c in bar.Controls)
                if (!(c is Panel)) h = Math.Max(h, c.GetPreferredSize(Size.Empty).Height + c.Margin.Vertical);
            return h + bar.Padding.Vertical;
        }

        // ---------- A12: „Rânduri ▾” – meniul de click dreapta, și pentru cine nu folosește click dreapta ----------

        Button btnRows;

        void ShowRowsMenu(Control anchor)
        {
            if (grid.Rows.Count == 0) { Notify("Lista e goală – adaugă întâi registre.", Lv.Info, false); return; }
            if (SelectedTags().Count == 0 && grid.CurrentRow == null)
                foreach (DataGridViewRow r in grid.Rows) if (r.Visible) { grid.CurrentCell = r.Cells[ColName]; r.Selected = true; break; }
            gridMenu.Show(anchor, new Point(0, anchor.Height));
        }

        // ---------- A13: click pe „⚠ ID 3 nu răspunde” ----------

        void SetupDeadIdMenu()
        {
            lblCycle.Click += (s, e) =>
            {
                var ids = poller.Busy ? poller.FailingIds() : new List<byte>();
                if (ids.Count == 0) return;
                ids.Sort();
                var m = new ContextMenuStrip();
                foreach (var id in ids)
                {
                    byte x = id;
                    if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(new ToolStripMenuItem("ID " + x + " nu răspunde") { Enabled = false });
                    m.Items.Add("Arată doar rândurile ID " + x, null, (a, b) => { tabs.SelectedIndex = 0; chkOnlyErr.Checked = false; tbFilter.Text = "id:" + x; ApplyFilter(); });
                    m.Items.Add("Reîncearcă acum", null, (a, b) => { poller.RetryNow(x); Notify("Reîncerc acum ID " + x + ".", Lv.Info, false); });
                    m.Items.Add("Pune ID " + x + " pe pauză", null, (a, b) => PauseSlave(x));
                }
                m.Closed += (a, b) => BeginInvoke((Action)(() => m.Dispose()));
                m.Show(lblCycle, new Point(0, lblCycle.Height));
            };
            var tip = new ToolTip();
            lblCycle.MouseEnter += (s, e) =>
            {
                bool dead = poller.Busy && poller.FailingIds().Count > 0;
                lblCycle.Cursor = dead ? Cursors.Hand : Cursors.Default;
                tip.SetToolTip(lblCycle, dead ? "Click: arată doar rândurile ID-ului, reîncearcă acum sau pune-l pe pauză" : "");
            };
        }

        void PauseSlave(byte id)
        {
            var l = new List<Tag>();
            lock (tagsLock) foreach (var t in tags) if (t.Slave == id && !t.Paused) l.Add(t);
            if (l.Count == 0) return;
            PushUndo("Pauză pe ID " + id);
            foreach (var t in l) t.Paused = true;
            RebuildKeepSelection(SelectedTags());
            Notify("ID " + id + " pe pauză: " + Ui.Count(l.Count, "rând", "rânduri") + " nu se mai citesc (Ctrl+Z = anulează).");
        }

        // ---------- B9: opțiunile de citire într-un meniu ----------

        Button btnReadOpts;
        Label lblReadOpts;
        Form readOptsForm;
        FlowLayoutPanel readOptsPanel;

        void BuildReadOptions()
        {
            readOptsPanel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Padding = new Padding(10, 8, 10, 8) };
            chkGroup.Margin = new Padding(3, 3, 3, 3);
            readOptsPanel.Controls.Add(chkGroup);
            var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(20, 0, 3, 2) };
            r.Controls.Add(Lbl("max")); r.Controls.Add(nMaxRegs); r.Controls.Add(Lbl("registre pe cerere"));
            readOptsPanel.Controls.Add(r);
            var r2 = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(20, 0, 3, 6) };
            r2.Controls.Add(Lbl("gol ≤")); r2.Controls.Add(nGapRegs); r2.Controls.Add(Lbl("adrese nefolosite în bloc"));
            readOptsPanel.Controls.Add(r2);
            chkSkipDead.Margin = new Padding(3, 3, 3, 3);
            readOptsPanel.Controls.Add(chkSkipDead);
            ReadOptionsExtra(readOptsPanel);
            // o fereastră mică, fără bară de titlu mare, care se închide când dai click în altă parte (sau Esc)
            readOptsForm = new Form
            {
                Text = "Opțiuni de citire și scriere", FormBorderStyle = FormBorderStyle.FixedToolWindow, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                MinimizeBox = false, MaximizeBox = false, KeyPreview = true, Font = Font, AutoScaleMode = AutoScaleMode.Dpi
            };
            readOptsForm.Controls.Add(readOptsPanel);
            readOptsForm.Deactivate += (s, e) => readOptsForm.Hide();
            readOptsForm.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) { readOptsForm.Hide(); e.Handled = true; } };
            readOptsForm.FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; readOptsForm.Hide(); } };
            EventHandler upd = (s, e) => UpdateReadOptsSummary();
            chkGroup.CheckedChanged += upd; nMaxRegs.ValueChanged += upd; nGapRegs.ValueChanged += upd; chkSkipDead.CheckedChanged += upd;
            UpdateReadOptsSummary();
        }

        partial void ReadOptionsExtra(FlowLayoutPanel p);   // etapa 5: reîncercări, FC16

        void ShowReadOptions()
        {
            if (readOptsForm.Visible) { readOptsForm.Hide(); return; }
            readOptsPanel.PerformLayout();
            readOptsForm.ClientSize = readOptsPanel.GetPreferredSize(Size.Empty);
            readOptsForm.Location = btnReadOpts.PointToScreen(new Point(0, btnReadOpts.Height));
            if (readOptsForm.Owner == null) readOptsForm.Show(this); else readOptsForm.Show();
            readOptsForm.Activate();
        }

        void UpdateReadOptsSummary()
        {
            if (lblReadOpts == null) return;
            var parts = new List<string>();
            parts.Add(chkGroup.Checked ? "grupat, max " + nMaxRegs.Value + " reg, gol ≤ " + nGapRegs.Value : "fiecare registru separat");
            if (chkSkipDead.Checked) parts.Add("sare ID-urile care nu răspund");
            ReadOptionsSummaryExtra(parts);
            lblReadOpts.Text = string.Join("  ·  ", parts.ToArray());
        }

        partial void ReadOptionsSummaryExtra(List<string> parts);

        // ---------- B11: Slave – filtru, sortare, Anulează / Refă, ca în Citire / scriere ----------

        TextBox tbSFilter;
        readonly List<List<SimPoint>> slaveUndo = new List<List<SimPoint>>(), slaveRedo = new List<List<SimPoint>>();
        int slaveSortCol = -1; bool slaveSortDesc;

        List<SimPoint> SlaveSnapshot() { var l = new List<SimPoint>(); lock (simLock) foreach (var p in simPoints) l.Add(p.Clone()); return l; }

        void PushSlaveUndo()
        {
            slaveUndo.Add(SlaveSnapshot());
            if (slaveUndo.Count > 50) slaveUndo.RemoveAt(0);
            slaveRedo.Clear();
        }

        void SlaveRestore(List<SimPoint> snap)
        {
            lock (simLock) { simPoints.Clear(); foreach (var p in snap) simPoints.Add(p.Clone()); }
            RebuildSlaveMap();
            lock (simLock) foreach (var p in simPoints) WritePoint(p, p.Value);
            FillSlaveGrid();
        }

        void SlaveUndo()
        {
            if (slaveUndo.Count == 0) { Notify("Slave: nu mai am ce anula.", Lv.Info, false); return; }
            gridSlave.EndEdit();
            slaveRedo.Add(SlaveSnapshot());
            var s = slaveUndo[slaveUndo.Count - 1]; slaveUndo.RemoveAt(slaveUndo.Count - 1);
            SlaveRestore(s);
            Notify("Slave: anulat  (Ctrl+Y = refă)", Lv.Ok, false);
        }

        void SlaveRedo()
        {
            if (slaveRedo.Count == 0) { Notify("Slave: nu mai am ce reface.", Lv.Info, false); return; }
            gridSlave.EndEdit();
            slaveUndo.Add(SlaveSnapshot());
            var s = slaveRedo[slaveRedo.Count - 1]; slaveRedo.RemoveAt(slaveRedo.Count - 1);
            SlaveRestore(s);
            Notify("Slave: refăcut", Lv.Ok, false);
        }

        void ApplySlaveFilter()
        {
            if (tbSFilter == null || gridSlave == null) return;
            var words = Norm(tbSFilter.Text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 0 && gridSlave.CurrentRow != null) try { gridSlave.CurrentCell = null; } catch { }
            foreach (DataGridViewRow r in gridSlave.Rows)
            {
                var p = r.Tag as SimPoint;
                bool vis = true;
                if (p != null && words.Length > 0)
                {
                    var h = Norm(p.Name + " | " + AreaInfo.Short(p.Area) + " | " + p.Address + " | " + Ui.Modicon(p.Area, p.Address) + " | " + (p.IsBit ? "bool" : Codec.Name(p.Type)) + " | " + SimPoint.SimText(p.Sim));
                    foreach (var w in words) if (h.IndexOf(w, StringComparison.Ordinal) < 0) { vis = false; break; }
                }
                if (r.Visible != vis) { if (!vis) r.Selected = false; try { r.Visible = vis; } catch { } }
            }
            tbSFilter.BackColor = words.Length > 0 ? Color.FromArgb(255, 250, 225) : SystemColors.Window;
        }

        void SlaveSortBy(int col)
        {
            if (col == SP_WR) return;
            slaveSortDesc = slaveSortCol == col && !slaveSortDesc;
            slaveSortCol = col;
            PushSlaveUndo();
            Comparison<SimPoint> cmp;
            switch (col)
            {
                case SP_NAME: cmp = (a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); break;
                case SP_TYPE: cmp = (a, b) => a.Type.CompareTo(b.Type); break;
                case SP_SIM: cmp = (a, b) => a.Sim.CompareTo(b.Sim); break;
                case SP_SCALE: cmp = (a, b) => a.Scale.CompareTo(b.Scale); break;
                case SP_VAL: cmp = (a, b) => a.Value.CompareTo(b.Value); break;
                case SP_MIN: cmp = (a, b) => a.Min.CompareTo(b.Min); break;
                case SP_MAX: cmp = (a, b) => a.Max.CompareTo(b.Max); break;
                case SP_PER: cmp = (a, b) => a.Period.CompareTo(b.Period); break;
                default: cmp = (a, b) => a.Area != b.Area ? a.Area.CompareTo(b.Area) : a.Address.CompareTo(b.Address); break;   // Zonă, Adresă, Modicon, Ordine
            }
            lock (simLock)
            {
                var idx = new Dictionary<SimPoint, int>();
                for (int i = 0; i < simPoints.Count; i++) idx[simPoints[i]] = i;
                bool desc = slaveSortDesc;
                simPoints.Sort((a, b) => { int c = cmp(a, b); if (desc) c = -c; return c != 0 ? c : idx[a].CompareTo(idx[b]); });
            }
            FillSlaveGrid();
            foreach (DataGridViewColumn c in gridSlave.Columns) c.HeaderCell.SortGlyphDirection = SortOrder.None;
            gridSlave.Columns[col].HeaderCell.SortGlyphDirection = slaveSortDesc ? SortOrder.Descending : SortOrder.Ascending;
            Notify("Slave: sortat după " + gridSlave.Columns[col].HeaderText + "  (Ctrl+Z = anulează)", Lv.Ok, false);
        }

        // ---------- C2: taburile grupate pe flux ----------
        // Un singur rând de navigare, cu cele 9 taburi în trei grupuri: Lucru · Căutare · Diagnoză.
        // Nimic nu dispare și ordinea rămâne; antetul vechi al taburilor se ascunde (Ctrl+Tab merge în continuare).

        FlowLayoutPanel nav;
        readonly List<RadioButton> navButtons = new List<RadioButton>();
        bool navSync;

        static readonly string[] NavGroupNames = { "Lucru", "Căutare", "Diagnoză", "Simulare" };
        static readonly string[] NavGroupTips =
        {
            "Ce folosești zilnic: citești, scrii, urmărești pe grafic și loghezi.",
            "Când nu știi încă setările sau adresele: găsește dispozitivele de pe linie și registrele care răspund.",
            "Când ceva nu merge: cadrele pe fir, terminal brut, decodor de cadre, convertor HEX.",
            "Programul se dă drept echipament Modbus (slave): testezi un SCADA, un HMI sau un PLC fără aparatul real."
        };
        static readonly Color NavSelBack = Color.FromArgb(0, 90, 158);       // tab ales: albastru închis, text alb
        static readonly Color NavHoverBack = Color.FromArgb(220, 232, 246);
        static readonly Color NavGroupBack = Color.FromArgb(228, 235, 244);  // celula cu numele grupului
        static readonly Color NavGroupText = Color.FromArgb(25, 55, 95);
        static readonly Color NavLine = Color.FromArgb(140, 160, 185);       // chenarul grupului
        static readonly int[][] NavGroupTabs = { new[] { 0, 1 }, new[] { 2, 3 }, new[] { 4, 5, 7, 8 }, new[] { 6 } };
        static readonly string[] NavNames = { "Citire / scriere", "Grafic și logare", "Dispozitive", "Registre", "Trafic", "Terminal", "Slave", "Parser", "HEX" };

        Control WrapTabsWithNav()
        {
            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            nav = new WrapFlow { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 2, 0, 4) };
            var tip = new ToolTip { AutoPopDelay = 12000 };
            // fiecare grup e o casetă cu chenar: în stânga numele grupului, apoi tab-urile lui.
            // Tab-ul ales: fond albastru închis, text alb, aceeași grosime a literelor – nimic nu se mută.
            var groupFont = new Font(Font.FontFamily, 7.5f, FontStyle.Bold);
            int h = TextRenderer.MeasureText("Ag", Font).Height + 10;
            for (int g = 0; g < NavGroupNames.Length; g++)
            {
                var box = new FlowLayoutPanel
                {
                    AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Padding = new Padding(1),
                    Margin = new Padding(0, 2, 10, 2), BackColor = SystemColors.Window
                };
                var name = NavGroupNames[g].ToUpperInvariant();
                var gl = new Label
                {
                    Text = name, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Font = groupFont,
                    ForeColor = NavGroupText, BackColor = NavGroupBack, Margin = new Padding(0, 0, 1, 0),
                    Size = new Size(TextRenderer.MeasureText(name, groupFont).Width + 14, h)
                };
                tip.SetToolTip(gl, NavGroupTips[g]);
                box.Controls.Add(gl);
                foreach (int idx in NavGroupTabs[g])
                {
                    if (idx >= tabs.TabPages.Count) continue;
                    var b = new RadioButton
                    {
                        Text = NavNames[idx], Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, AutoSize = false, Tag = idx,
                        Margin = new Padding(0), Padding = new Padding(0), TextAlign = ContentAlignment.MiddleCenter, Cursor = Cursors.Hand,
                        UseVisualStyleBackColor = false, BackColor = SystemColors.Window, ForeColor = SystemColors.ControlText,
                        // lățimea se socotește pe textul îngroșat: chiar dacă fontul s-ar schimba, vecinii nu se mută
                        Size = new Size(TextRenderer.MeasureText(NavNames[idx], new Font(Font, FontStyle.Bold)).Width + 22, h)
                    };
                    b.FlatAppearance.BorderSize = 0;
                    b.FlatAppearance.CheckedBackColor = NavSelBack;
                    b.FlatAppearance.MouseOverBackColor = NavHoverBack;
                    b.FlatAppearance.MouseDownBackColor = NavHoverBack;
                    b.CheckedChanged += (s, e) =>
                    {
                        var rb = (RadioButton)s;
                        rb.ForeColor = rb.Checked ? Color.White : SystemColors.ControlText;
                        rb.BackColor = rb.Checked ? NavSelBack : SystemColors.Window;   // și unde CheckedBackColor nu e respectat
                        rb.FlatAppearance.MouseOverBackColor = rb.Checked ? NavSelBack : NavHoverBack;
                        rb.FlatAppearance.MouseDownBackColor = rb.FlatAppearance.MouseOverBackColor;
                        if (rb.Checked && !navSync) tabs.SelectedIndex = (int)rb.Tag;
                    };
                    tip.SetToolTip(b, NavGroupNames[g] + " › " + tabs.TabPages[idx].Text + "   (Ctrl+Tab = tabul următor)");
                    navButtons.Add(b);
                    box.Controls.Add(b);
                }
                // chenarul grupului și linia dintre numele grupului și tab-uri
                box.Paint += (s, e) =>
                {
                    var p = (Control)s;
                    using (var pen = new Pen(NavLine))
                    {
                        e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                        if (p.Controls.Count > 0) { int x = p.Controls[0].Right; e.Graphics.DrawLine(pen, x, 0, x, p.Height - 1); }
                    }
                };
                nav.Controls.Add(box);
            }
            // antetul TabControl-ului devine 1 pixel: navigarea de mai sus îl înlocuiește
            tabs.Appearance = TabAppearance.FlatButtons;
            tabs.SizeMode = TabSizeMode.Fixed;
            tabs.ItemSize = new Size(0, 1);
            tabs.SelectedIndexChanged += (s, e) => SyncNav();
            // tab-ul salvat se alege înainte ca fereastra să existe, când TabControl nu anunță schimbarea:
            // la afișare, navigarea și bara de sus se potrivesc cu tab-ul deschis
            Shown += (s, e) => { SyncNav(); UpdateConnBarMode(); };
            body.Controls.Add(nav, 0, 0);
            body.Controls.Add(tabs, 0, 1);
            SyncNav();
            return body;
        }

        // Ctrl+Tab / Ctrl+Shift+Tab: în ordinea din navigare (Slave e ultimul, la SIMULARE)
        void NavStep(int dir)
        {
            var order = new List<int>();
            foreach (var g in NavGroupTabs) foreach (int i in g) if (i < tabs.TabPages.Count) order.Add(i);
            if (order.Count == 0) return;
            int k = order.IndexOf(tabs.SelectedIndex);
            k = k < 0 ? 0 : (k + dir + order.Count) % order.Count;
            tabs.SelectedIndex = order[k];
        }

        void SyncNav()
        {
            navSync = true;
            try { foreach (var b in navButtons) { bool on = (int)b.Tag == tabs.SelectedIndex; if (b.Checked != on) b.Checked = on; } }
            finally { navSync = false; }
        }

        // ---------- A2: Folosește și conectează ----------

        void UseHitAndConnect()
        {
            if (gridScan.CurrentRow == null) { lblScan.Text = "Alege un dispozitiv găsit din listă."; return; }
            var hit = gridScan.CurrentRow.Tag as ScanHit;
            if (hit == null || hit.Settings == null) { lblScan.Text = "Rândul ales nu e un dispozitiv găsit."; return; }
            if (scanning)
            {
                // căutarea ține portul: o oprim și conectăm după ce l-a eliberat
                scanStop = true;
                lblScan.Text = "Opresc căutarea, apoi mă conectez…";
                var wait = new Timer { Interval = 100 };
                int ticks = 0;
                wait.Tick += (s, e) =>
                {
                    if (scanning && ++ticks < 100) return;
                    wait.Stop(); wait.Dispose();
                    if (!scanning) ConnectToHit(hit);
                    else lblScan.Text = "Căutarea nu s-a oprit – apasă Stop și încearcă din nou.";
                };
                wait.Start();
                return;
            }
            ConnectToHit(hit);
        }

        void ConnectToHit(ScanHit hit)
        {
            if (Connected) Disconnect();
            ApplyConnSettings(hit.Settings);
            if (hit.Id >= 0) lastSlave = hit.Id;
            lblScan.Text = "Mă conectez la " + hit.Settings.Describe() + "…";
            afterConnect = () =>
            {
                tabs.SelectedIndex = 0;
                Notify("Conectat la dispozitivul găsit: " + hit.Settings.Describe() + (hit.Id >= 0 ? " – slave ID " + hit.Id + " e propus la „+ Adaugă”." : "."));
                lblScan.Text = "Conectat la " + hit.Settings.Describe() + ".";
            };
            ToggleConnect();
        }
    }
}
