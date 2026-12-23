using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Steps removed from the daily work (stage 3):
    //  A2  “Use and connect” in Find devices
    //  A4  Enter in the connection fields = Connect
    //  A5  the empty table shows the first steps
    //  A11 the COM port held by the main connection: asks “Disconnect?” instead of blocking
    public partial class MainForm
    {
        Action afterConnect;   // what to do after a successful connection (e.g. switching to Read / write)

        // ---------- A11 / A2: the COM port is open in the Connection bar ----------

        // true if the port is not held by the main connection or the user accepted the disconnection
        bool ReleaseMainPort(string port, string thenWhat)
        {
            port = PortName(port);
            if (!Connected || connSettings == null || connSettings.Type != Conn.Rtu) return true;
            if (!string.Equals(PortName(connSettings.Port), port, StringComparison.OrdinalIgnoreCase)) return true;
            string note = logWriter != null
                ? Lang.T("Note: file logging is running and will no longer receive values.")
                : poller.Running ? Lang.T("Reading in Read / write stops.") : null;
            int r = Ui.Ask(this, Lang.T("Port busy"),
                port + Lang.T(" is open in the Connection bar (") + connDescription + Lang.T(").\nIt will be disconnected there, to ") + thenWhat + "?",
                note, 0, Lang.T("Disconnect and continue"), Lang.T("Cancel"));
            if (r != 0) return false;
            Disconnect();
            Notify(port + Lang.T(" released from the Connection bar, to ") + thenWhat + ".", Lv.Info);
            return true;
        }

        // ---------- A4: Enter = Connect ----------

        void SetupEnterConnect()
        {
            foreach (var c in new Control[] { tbHost, nTcpPort, cbPort, cbBaud })
                c.KeyDown += (s, e) =>
                {
                    if (e.KeyCode != Keys.Enter || e.Modifiers != Keys.None) return;
                    e.Handled = e.SuppressKeyPress = true;   // no “ding”
                    if (!Connected && btnConnect.Enabled) ToggleConnect();
                };
        }

        // ---------- A5: empty table ----------

        Panel emptyPanel;

        void BuildEmptyState()
        {
            emptyPanel = new Panel { BackColor = SystemColors.Window, Size = new Size(560, 136), Visible = false };
            var title = new Label { Text = Lang.T("The list is empty"), AutoSize = true, Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Ui.Muted, Location = new Point(0, 0) };
            var sub = new Label { Text = Lang.T("Add the registers to read – choose where to start:"), AutoSize = true, ForeColor = Ui.Muted, Location = new Point(2, 34) };
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Location = new Point(0, 62), BackColor = SystemColors.Window };
            var bAdd = new Button { Text = Lang.T("+ Add registers…"), AutoSize = true, UseVisualStyleBackColor = true };
            bAdd.Click += (s, e) => AddTags();
            var bOpen = new Button { Text = Lang.T("Open a template ▾"), AutoSize = true, UseVisualStyleBackColor = true };
            bOpen.Click += (s, e) => ShowOpenMenu(bOpen);
            var bLib = new Button { Text = Lang.T("Device library…"), AutoSize = true, UseVisualStyleBackColor = true };
            bLib.Click += (s, e) => ShowDeviceLibrary();
            var bPaste = new Button { Text = Lang.T("Paste from Excel (Ctrl+V)"), AutoSize = true, UseVisualStyleBackColor = true };
            bPaste.Click += (s, e) => PasteFromClipboard();
            var bFind = new Button { Text = Lang.T("Find devices##2"), AutoSize = true, UseVisualStyleBackColor = true };
            bFind.Click += (s, e) => tabs.SelectedIndex = 2;
            var bWiz = new Button { Text = Lang.T("Connection assistant"), AutoSize = true, UseVisualStyleBackColor = true };
            bWiz.Click += (s, e) => ShowWizard();
            row.Controls.Add(bWiz); row.Controls.Add(bAdd); row.Controls.Add(bOpen); row.Controls.Add(bLib); row.Controls.Add(bPaste); row.Controls.Add(bFind);
            var hint = new Label { Text = Lang.T("The list is saved automatically; you will find it at the next start."), AutoSize = true, ForeColor = Ui.Muted, Location = new Point(2, 104) };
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

        // ---------- top bar: the connection of the open tab ----------
        // On top is always the connection bar the tab uses: Terminal and Slave have their own connection there,
        // all the others (including Parser and HEX, which do not communicate) the main Connection bar.
        // The zone has the same height on all tabs: the navigation and the work area do not move.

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

        // the connection row of Terminal / Slave moves from the tab to the top bar, with its title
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
                    if (tabs.SelectedTab == ownConnPages[0] && termConnRow != null && termConnRow.Parent == connHost) return termConnRow;
                    if (tabs.SelectedTab == ownConnPages[1] && slaveConnRow != null && slaveConnRow.Parent == connHost) return slaveConnRow;
                }
                return connFlow;
            }
        }

        void UpdateConnBarMode()
        {
            if (connHost == null) return;
            var active = ActiveConnBar;
            foreach (var b in connBars) if (b != active && b.Visible && b.Parent == connHost) b.Visible = false;
            if (!active.Visible) active.Visible = true;
            SyncConnHost();
        }

        void QueueConnSync()
        {
            if (connSyncQueued || !IsHandleCreated) return;
            connSyncQueued = true;
            BeginInvoke((Action)(() => { connSyncQueued = false; SyncConnHost(); }));
        }

        // zone height = the tallest of the bars at the current width. Hidden bars are measured too
        // (shown for a moment, without drawing), so the zone does not change when switching tabs.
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
                    if (b.Parent != connHost) continue;   // the bar of a tab moved to a separate window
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

        // height of a bar on a single line, before it has been displayed
        static int EstimateRowHeight(FlowLayoutPanel bar)
        {
            int h = 0;
            foreach (Control c in bar.Controls)
                if (!(c is Panel)) h = Math.Max(h, c.GetPreferredSize(Size.Empty).Height + c.Margin.Vertical);
            return h + bar.Padding.Vertical;
        }

        // ---------- A12: “Rows ▾” – the right-click menu, also for those who do not right-click ----------

        Button btnRows;

        void ShowRowsMenu(Control anchor)
        {
            if (grid.Rows.Count == 0) { Notify(Lang.T("The list is empty – add registers first."), Lv.Info, false); return; }
            if (SelectedTags().Count == 0 && grid.CurrentRow == null)
                foreach (DataGridViewRow r in grid.Rows) if (r.Visible && r.Tag is ModbusScanner.Tag) { grid.CurrentCell = r.Cells[ColName]; r.Selected = true; break; }
            gridMenu.Show(anchor, new Point(0, anchor.Height));
        }

        // ---------- A13: click on “⚠ ID 3 does not respond” ----------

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
                    m.Items.Add(new ToolStripMenuItem("ID " + x + Lang.T(" does not respond")) { Enabled = false });
                    m.Items.Add(Lang.T("Show only the rows of ID ") + x, null, (a, b) => { tabs.SelectedIndex = 0; chkOnlyErr.Checked = false; tbFilter.Text = "id:" + x; ApplyFilter(); });
                    m.Items.Add(Lang.T("Retry now"), null, (a, b) => { poller.RetryNow(x); Notify(Lang.T("Retrying now ID ") + x + ".", Lv.Info, false); });
                    m.Items.Add(Lang.T("Put on pause ID ") + x + Lang.T(" paused"), null, (a, b) => PauseSlave(x));
                }
                m.Closed += (a, b) => BeginInvoke((Action)(() => m.Dispose()));
                m.Show(lblCycle, new Point(0, lblCycle.Height));
            };
            var tip = new ToolTip();
            lblCycle.MouseEnter += (s, e) =>
            {
                bool dead = poller.Busy && poller.FailingIds().Count > 0;
                lblCycle.Cursor = dead ? Cursors.Hand : Cursors.Default;
                tip.SetToolTip(lblCycle, dead ? Lang.T("Click: show only this ID's rows, retry now or pause it") : "");
            };
        }

        void PauseSlave(byte id)
        {
            var l = new List<Tag>();
            lock (tagsLock) foreach (var t in tags) if (t.Slave == id && !t.Paused) l.Add(t);
            if (l.Count == 0) return;
            PushUndo(Lang.T("Pause on ID ") + id);
            foreach (var t in l) t.Paused = true;
            RebuildKeepSelection(SelectedTags());
            Notify("ID " + id + Lang.T(" paused: ") + Ui.Count(l.Count, Lang.T("row"), Lang.T("rows")) + Lang.T(" are no longer read (Ctrl+Z = undo)."));
        }

        // ---------- B9: the reading options in a menu ----------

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
            r.Controls.Add(Lbl("max")); r.Controls.Add(nMaxRegs); r.Controls.Add(Lbl(Lang.T("registers per request")));
            readOptsPanel.Controls.Add(r);
            var r2 = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(20, 0, 3, 6) };
            r2.Controls.Add(Lbl(Lang.T("gap ≤"))); r2.Controls.Add(nGapRegs); r2.Controls.Add(Lbl(Lang.T("unused addresses in a block")));
            readOptsPanel.Controls.Add(r2);
            chkSkipDead.Margin = new Padding(3, 3, 3, 3);
            readOptsPanel.Controls.Add(chkSkipDead);
            ReadOptionsExtra(readOptsPanel);
            // a small window, without a large title bar, that closes when you click elsewhere (or press Esc)
            readOptsForm = new AppForm
            {
                Text = Lang.T("Reading and writing options"), FormBorderStyle = FormBorderStyle.FixedToolWindow, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                MinimizeBox = false, MaximizeBox = false, KeyPreview = true, Font = Font, AutoScaleMode = AutoScaleMode.Dpi
            };
            readOptsForm.Controls.Add(readOptsPanel);
            // 1.12.1: not hidden inside Deactivate: Windows is in the middle of moving the focus and would give it to another application
            // (the main window went to the back). First the move ends, then it hides.
            readOptsForm.Deactivate += (s, e) => HideReadOptionsLater();
            readOptsForm.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) { e.Handled = true; CloseReadOptions(); } };
            readOptsForm.FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; CloseReadOptions(); } };
            EventHandler upd = (s, e) => UpdateReadOptsSummary();
            chkGroup.CheckedChanged += upd; nMaxRegs.ValueChanged += upd; nGapRegs.ValueChanged += upd; chkSkipDead.CheckedChanged += upd;
            UpdateReadOptsSummary();
        }

        int readOptsHidden;   // when it was last closed (TickCount)

        void HideReadOptionsLater()
        {
            if (!IsHandleCreated || IsDisposed) return;
            BeginInvoke((Action)(() =>
            {
                if (readOptsForm.IsDisposed || !readOptsForm.Visible || Form.ActiveForm == readOptsForm) return;
                readOptsForm.Hide();
                readOptsHidden = Environment.TickCount;
            }));
        }

        // Esc, Enter, X: the focus goes to the main window first, then it hides
        void CloseReadOptions()
        {
            Activate();
            HideReadOptionsLater();
        }

        partial void ReadOptionsExtra(FlowLayoutPanel p);   // stage 5: retries, FC16

        void ShowReadOptions()
        {
            if (readOptsForm.Visible) { CloseReadOptions(); return; }
            // the same click on “⚙ Reading” that closed it does not reopen it
            if (readOptsHidden != 0 && unchecked(Environment.TickCount - readOptsHidden) < 300) { readOptsHidden = 0; return; }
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
            parts.Add(chkGroup.Checked ? Lang.T("grouped, max ") + nMaxRegs.Value + Lang.T(" regs, gap ≤ ") + nGapRegs.Value : Lang.T("each register separately"));
            if (chkSkipDead.Checked) parts.Add(Lang.T("skips IDs that do not respond"));
            ReadOptionsSummaryExtra(parts);
            lblReadOpts.Text = string.Join("  ·  ", parts.ToArray());
        }

        partial void ReadOptionsSummaryExtra(List<string> parts);

        // ---------- B11: Slave – filter, sorting, Undo / Redo, as in Read / write ----------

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
            if (slaveUndo.Count == 0) { Notify(Lang.T("Slave: nothing left to undo."), Lv.Info, false); return; }
            gridSlave.EndEdit();
            slaveRedo.Add(SlaveSnapshot());
            var s = slaveUndo[slaveUndo.Count - 1]; slaveUndo.RemoveAt(slaveUndo.Count - 1);
            SlaveRestore(s);
            Notify(Lang.T("Slave: undone  (Ctrl+Y = redo)"), Lv.Ok, false);
        }

        void SlaveRedo()
        {
            if (slaveRedo.Count == 0) { Notify(Lang.T("Slave: nothing left to redo."), Lv.Info, false); return; }
            gridSlave.EndEdit();
            slaveUndo.Add(SlaveSnapshot());
            var s = slaveRedo[slaveRedo.Count - 1]; slaveRedo.RemoveAt(slaveRedo.Count - 1);
            SlaveRestore(s);
            Notify(Lang.T("Slave: redone"), Lv.Ok, false);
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
                default: cmp = (a, b) => a.Area != b.Area ? a.Area.CompareTo(b.Area) : a.Address.CompareTo(b.Address); break;   // Area, Address, Modicon, Order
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
            Notify(Lang.T("Slave: sorted by ") + gridSlave.Columns[col].HeaderText + Lang.T("  (Ctrl+Z = undo)"), Lv.Ok, false);
        }

        // ---------- A2: Use and connect ----------

        void UseHitAndConnect()
        {
            if (gridScan.CurrentRow == null) { lblScan.Text = Lang.T("Choose a found device from the list."); return; }
            var hit = gridScan.CurrentRow.Tag as ScanHit;
            if (hit == null || hit.Settings == null) { lblScan.Text = Lang.T("The selected row is not a device that was found."); return; }
            if (scanning)
            {
                // the search holds the port: stop it and connect after it released the port
                scanStop = true;
                lblScan.Text = Lang.T("Stopping the search, then connecting…");
                var wait = new Timer { Interval = 100 };
                int ticks = 0;
                wait.Tick += (s, e) =>
                {
                    if (scanning && ++ticks < 100) return;
                    wait.Stop(); wait.Dispose();
                    if (!scanning) ConnectToHit(hit);
                    else lblScan.Text = Lang.T("The search did not stop – press Stop and try again.");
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
            lblScan.Text = Lang.T("Connecting to ") + hit.Settings.Describe() + "…";
            afterConnect = () =>
            {
                tabs.SelectedIndex = 0;
                Notify(Lang.T("Connected to the device found: ") + hit.Settings.Describe() + (hit.Id >= 0 ? " – slave ID " + hit.Id + Lang.T(" is suggested in “+ Add”.") : "."));
                lblScan.Text = Lang.T("Connected to ") + hit.Settings.Describe() + ".";
            };
            ToggleConnect();
        }
    }
}
