using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO.Ports;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Stage 5 – Modbus:
    //  P7  “Always write with FC16 / FC15” (off by default)
    //  B6  retries on timeout in cyclic reading (0 by default)
    //  B3  communication indicator and statistics per slave ID
    //  B4  recent connections
    //  B5  the template also remembers the connection
    public partial class MainForm
    {
        CheckBox chkWriteMulti;
        NumericUpDown nRetries;

        // ---------- P7 + B6: in the “⚙ Reading” window ----------

        partial void ReadOptionsExtra(FlowLayoutPanel p)
        {
            var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(3, 8, 3, 2) };
            nRetries = new NumericUpDown { Minimum = 0, Maximum = 3, Value = 0, Width = 44 };
            nRetries.ValueChanged += (s, e) => { poller.Retries = (int)nRetries.Value; UpdateReadOptsSummary(); };
            r.Controls.Add(Lbl(Lang.T("Retries on timeout:"))); r.Controls.Add(nRetries);
            r.Controls.Add(new Label { Text = Lang.T("(0 = as before)"), AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(6, 6, 0, 0) });
            p.Controls.Add(r);
            var sep = new Label { AutoSize = false, Height = 1, Width = 300, BorderStyle = BorderStyle.Fixed3D, Margin = new Padding(3, 8, 3, 6) };
            p.Controls.Add(sep);
            p.Controls.Add(new Label { Text = Lang.T("Writing from the table"), AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 0, 3, 2) });
            chkWriteMulti = new CheckBox { Text = Lang.T("Always write with FC16 / FC15 (for a single register / coil too)"), AutoSize = true, Margin = new Padding(3, 3, 3, 3) };
            chkWriteMulti.CheckedChanged += (s, e) => UpdateReadOptsSummary();
            p.Controls.Add(chkWriteMulti);
            var tip = new ToolTip { AutoPopDelay = 15000 };
            tip.SetToolTip(nRetries, Lang.T("On long or noisy RS485, a lost frame no longer shows as an error: the request is repeated this many times.\nOnly for cyclic reading; an ID is skipped only after the retries are used up."));
            tip.SetToolTip(chkWriteMulti, Lang.T("Some devices accept only FC16 (write multiple registers) and answer FC06 with exception 01.\nWhen checked, writing from the table sends FC16 / FC15 for a single item too."));
        }

        partial void ReadOptionsSummaryExtra(List<string> parts)
        {
            if (nRetries != null && nRetries.Value > 0) parts.Add(nRetries.Value == 1 ? Lang.T("retries once") : Lang.T("retries ") + nRetries.Value + Lang.T(" times"));
            if (chkWriteMulti != null && chkWriteMulti.Checked) parts.Add(Lang.T("writes with FC16 / FC15"));
        }

        bool WriteMulti { get { return chkWriteMulti != null && chkWriteMulti.Checked; } }

        // P7: exception 01 to FC06 / FC05 → tells directly what to do
        static string WriteHint(Exception ex, bool multi)
        {
            var me = ex as ModbusException;
            if (me == null || me.Code != 1 || multi) return "";
            return Lang.T(" → the device does not accept FC06 / FC05: check “Always write with FC16 / FC15” in ⚙ Reading.");
        }

        // ---------- B3: communication indicator ----------

        Label lblLinkStats;
        SlaveStatsForm statsForm;

        void BuildLinkStats()
        {
            lblLinkStats = new Label { AutoSize = true, Margin = new Padding(10, 6, 0, 0), Visible = false, Cursor = Cursors.Hand };
            lblLinkStats.Click += (s, e) => ShowSlaveStats();
            new ToolTip().SetToolTip(lblLinkStats, Lang.T("Rows read successfully out of the active ones · average response time. Click: statistics for each slave ID."));
            connFlow.Controls.Add(lblLinkStats);
        }

        void UpdateLinkStats()
        {
            if (lblLinkStats == null) return;
            bool show = Connected && (poller.Cycles > 0 || poller.Busy);
            if (lblLinkStats.Visible != show) lblLinkStats.Visible = show;
            if (!show) return;
            int ok = 0, all = 0; long ms = 0; int n = 0;
            lock (tagsLock)
                foreach (var t in tags)
                {
                    if (t.Paused) continue;
                    all++;
                    if (t.HasValue && !t.Error) { ok++; if (t.RespMs >= 0) { ms += t.RespMs; n++; } }
                }
            string txt = "● " + ok + " / " + all + " OK" + (n > 0 ? "  ·  " + (ms / n) + " ms" : "");
            var col = all == 0 ? Ui.Muted : ok == all ? Ui.Ok : ok == 0 ? Ui.Err : Ui.Warn;
            if (lblLinkStats.Text != txt) lblLinkStats.Text = txt;
            if (lblLinkStats.ForeColor != col) lblLinkStats.ForeColor = col;
        }

        void ShowSlaveStats()
        {
            if (statsForm == null || statsForm.IsDisposed) { statsForm = new SlaveStatsForm(this); statsForm.Show(this); }
            else statsForm.Activate();
        }

        class SlaveStatsForm : AppForm
        {
            readonly MainForm main;
            readonly ListView list;
            readonly Timer timer;

            public SlaveStatsForm(MainForm main)
            {
                this.main = main;
                Text = Lang.T("Statistics by slave ID – cyclic reading");
                Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false;
                Size = new Size(1180, 380); MinimumSize = new Size(600, 220);
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.Controls.Add(new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 0, 0, 6), MaximumSize = new Size(940, 0),
                    Text = Lang.T("Every request of the cyclic reading, counted per ID. An ID with many timeouts or CRC errors shows where the problem is (cable, terminator, address), not the whole line. Counted since connecting or since Reset.") }, 0, 0);
                list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false };
                foreach (var c in new[] { "ID", Lang.T("Requests"), "OK", "Timeout", "% timeout", "CRC", Lang.T("Exceptions"), Lang.T("Other"), Lang.T("Retries"), Lang.T("Average time"), Lang.T("Maximum"), Lang.T("Last good response"), Lang.T("Last error") })
                    list.Columns.Add(c, c == Lang.T("Last error") ? 260 : c == Lang.T("Last good response") ? 140 : c == "ID" ? 44 : c.Length > 7 ? 92 : 70, c == "ID" || c.StartsWith(Lang.T("Last")) ? HorizontalAlignment.Left : HorizontalAlignment.Right);
                t.Controls.Add(list, 0, 1);
                var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
                var bReset = new Button { Text = Lang.T("Reset"), AutoSize = true };
                bReset.Click += (s, e) => { main.poller.ResetStats(); Fill(); };
                var bCopy = new Button { Text = Lang.T("Copy"), AutoSize = true };
                bCopy.Click += (s, e) => Copy();
                var bClose = new Button { Text = Lang.T("Close"), AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
                bClose.Click += (s, e) => Close();
                CancelButton = bClose;
                var bTest = new Button { Text = Lang.T("Line test…"), AutoSize = true };
                bTest.Click += (s, e) => main.ShowLineTest();
                var bMap = new Button { Text = Lang.T("Link diagram…"), AutoSize = true };
                bMap.Click += (s, e) => main.ShowLinkMap();
                bar.Controls.Add(bMap); bar.Controls.Add(bTest); bar.Controls.Add(bReset); bar.Controls.Add(bCopy); bar.Controls.Add(bClose);
                t.Controls.Add(bar, 0, 2);
                Controls.Add(t);
                timer = new Timer { Interval = 1000 };
                timer.Tick += (s, e) => Fill();
                Load += (s, e) => { Fill(); timer.Start(); };
                FormClosed += (s, e) => timer.Dispose();
            }

            public void Fill()
            {
                var st = main.poller.GetStats();
                list.BeginUpdate();
                list.Items.Clear();
                foreach (var x in st)
                {
                    double pct = x.Requests > 0 ? 100.0 * x.Timeouts / x.Requests : 0;
                    var it = new ListViewItem(new[] {
                        x.Id.ToString(CultureInfo.InvariantCulture), x.Requests.ToString(), x.Ok.ToString(), x.Timeouts.ToString(), pct.ToString("0.0", CultureInfo.InvariantCulture) + " %",
                        x.Crc.ToString(), x.Exceptions.ToString(), x.Other.ToString(), x.Retries.ToString(),
                        x.Ok > 0 ? (x.TotalMs / x.Ok) + " ms" : "—", x.Ok > 0 ? x.MaxMs + " ms" : "—",
                        x.LastOk == DateTime.MinValue ? Lang.T("never") : x.LastOk.ToString("HH:mm:ss"), x.LastError });
                    if (x.Ok == 0 && x.Requests > 0) it.ForeColor = Ui.Err;
                    else if (pct >= 10 || x.Crc > 0) it.ForeColor = Ui.Warn;
                    list.Items.Add(it);
                }
                if (st.Count == 0) list.Items.Add(new ListViewItem(new[] { "—", Lang.T("No requests yet – start reading.") }) { ForeColor = Ui.Muted });
                list.EndUpdate();
            }

            void Copy()
            {
                var sb = new StringBuilder();
                foreach (ColumnHeader c in list.Columns) sb.Append(c.Text).Append('\t');
                sb.Append("\r\n");
                foreach (ListViewItem it in list.Items) { foreach (ListViewItem.ListViewSubItem si in it.SubItems) sb.Append(si.Text).Append('\t'); sb.Append("\r\n"); }
                try { Clipboard.SetText(sb.ToString()); } catch { }
            }
        }

        // ---------- B4: recent connections ----------

        class Recent { public string Name = ""; public ConnSettings S; }
        readonly List<Recent> recents = new List<Recent>();
        const int RecentMax = 8;
        Button btnRecent;

        static string ConnKey(ConnSettings s)
        {
            return s.Type == Conn.Rtu ? "RTU|" + s.Port.ToUpperInvariant() + "|" + s.Baud + "|" + s.Parity + "|" + s.DataBits + "|" + s.StopBits
                                      : s.Type + "|" + s.Host.ToLowerInvariant() + "|" + s.TcpPort;
        }

        static string ConnSerialize(ConnSettings s)
        {
            var ci = CultureInfo.InvariantCulture;
            return s.Type + "|" + s.Port + "|" + s.Baud.ToString(ci) + "|" + s.Parity + "|" + s.DataBits.ToString(ci) + "|" + s.StopBits + "|" + s.Host + "|" + s.TcpPort.ToString(ci) + "|" + s.Timeout.ToString(ci) + "|" + s.Gap.ToString(ci);
        }

        static ConnSettings ConnParse(string v)
        {
            try
            {
                var p = (v ?? "").Split('|');
                if (p.Length < 8) return null;
                var s = new ConnSettings();
                s.Type = (Conn)Enum.Parse(typeof(Conn), p[0]);
                s.Port = p[1]; s.Baud = int.Parse(p[2], CultureInfo.InvariantCulture);
                s.Parity = (Parity)Enum.Parse(typeof(Parity), p[3]); s.DataBits = int.Parse(p[4], CultureInfo.InvariantCulture);
                s.StopBits = (StopBits)Enum.Parse(typeof(StopBits), p[5]);
                s.Host = p[6]; s.TcpPort = int.Parse(p[7], CultureInfo.InvariantCulture);
                if (p.Length > 9) { s.Timeout = int.Parse(p[8], CultureInfo.InvariantCulture); s.Gap = int.Parse(p[9], CultureInfo.InvariantCulture); }
                return s;
            }
            catch { return null; }
        }

        void BuildRecentButton()
        {
            btnRecent = new Button { Text = Lang.T("Recent ▾"), AutoSize = true, Margin = new Padding(4, 1, 3, 0) };
            btnRecent.Click += (s, e) => ShowRecentMenu();
            new ToolTip().SetToolTip(btnRecent, Lang.T("Last ") + RecentMax + Lang.T(" successful connections – one click applies the settings and connects. You can also name them (e.g. “Gateway TG1”)."));
            connFlow.Controls.Add(btnRecent);
            connFlow.Controls.SetChildIndex(btnRecent, connFlow.Controls.GetChildIndex(cbConn) + 1);
        }

        void AddRecent(ConnSettings s)
        {
            var key = ConnKey(s);
            string name = "";
            for (int i = recents.Count - 1; i >= 0; i--) if (ConnKey(recents[i].S) == key) { name = recents[i].Name; recents.RemoveAt(i); }
            recents.Insert(0, new Recent { Name = name, S = s });
            while (recents.Count > RecentMax) recents.RemoveAt(recents.Count - 1);
        }

        static string RecentText(Recent r) { return (r.Name.Length > 0 ? r.Name + "  –  " : "") + r.S.Describe(); }

        void ShowRecentMenu()
        {
            var m = new ContextMenuStrip();
            if (recents.Count == 0) m.Items.Add(new ToolStripMenuItem(Lang.T("No successful connection yet")) { Enabled = false });
            string cur = Connected && connSettings != null ? ConnKey(connSettings) : null;
            foreach (var r in recents)
            {
                var rr = r;
                var it = new ToolStripMenuItem(RecentText(r).Replace("&", "&&"), null, (s, e) => UseRecent(rr));
                if (ConnKey(r.S) == cur) { it.Checked = true; it.Font = new Font(m.Font, FontStyle.Bold); }
                m.Items.Add(it);
            }
            if (recents.Count > 0)
            {
                m.Items.Add(new ToolStripSeparator());
                var name = new ToolStripMenuItem(Lang.T("Rename"));
                var del = new ToolStripMenuItem(Lang.T("Remove from list"));
                foreach (var r in recents)
                {
                    var rr = r;
                    name.DropDownItems.Add(RecentText(r).Replace("&", "&&") + "…", null, (s, e) =>
                    {
                        var v = Ui.Prompt(this, Lang.T("Recent connection"), Lang.T("Name for ") + rr.S.Describe() + Lang.T(" (e.g. “Gateway TG1”, “Pump panel”):"), rr.Name);
                        if (v == null) return;
                        rr.Name = v.Replace("|", " ").Replace("\t", " ").Trim();
                        SaveSettings();
                    });
                    del.DropDownItems.Add(RecentText(r).Replace("&", "&&"), null, (s, e) => { recents.Remove(rr); SaveSettings(); });
                }
                m.Items.Add(name); m.Items.Add(del);
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.T("Connection assistant…"), null, (s, e) => ShowWizard());   // 1.15
            m.Closed += (s, e) => BeginInvoke((Action)(() => m.Dispose()));
            m.Show(btnRecent, new Point(0, btnRecent.Height));
        }

        void UseRecent(Recent r)
        {
            if (Connected)
            {
                if (connSettings != null && ConnKey(connSettings) == ConnKey(r.S)) { Notify(Lang.T("You are already connected to ") + RecentText(r) + ".", Lv.Info, false); return; }
                Disconnect();
            }
            ApplyConnSettings(r.S);
            nTimeout.Value = Math.Max(nTimeout.Minimum, Math.Min(nTimeout.Maximum, r.S.Timeout));
            nGap.Value = Math.Max(nGap.Minimum, Math.Min(nGap.Maximum, r.S.Gap));
            ToggleConnect();
        }

        void SaveRecentSettings(Dictionary<string, string> d)
        {
            for (int i = 0; i < recents.Count; i++) d["recent." + i] = recents[i].Name + "\t" + ConnSerialize(recents[i].S);
        }

        void LoadRecentSettings(Dictionary<string, string> d)
        {
            recents.Clear();
            for (int i = 0; i < RecentMax; i++)
            {
                string v;
                if (!d.TryGetValue("recent." + i, out v)) continue;
                int tab = v.IndexOf('\t');
                var s = ConnParse(tab >= 0 ? v.Substring(tab + 1) : v);
                if (s != null) recents.Add(new Recent { Name = tab > 0 ? v.Substring(0, tab) : "", S = s });
            }
        }

        void SaveLinkSettings(Dictionary<string, string> d)
        {
            d["read.retries"] = nRetries.Value.ToString(CultureInfo.InvariantCulture);
            d["write.multi"] = chkWriteMulti.Checked ? "1" : "0";
            SaveRecentSettings(d);
        }

        void LoadLinkSettings(Dictionary<string, string> d)
        {
            SetNum(nRetries, d, "read.retries");
            string v;
            if (d.TryGetValue("write.multi", out v)) chkWriteMulti.Checked = v == "1";
            LoadRecentSettings(d);
        }

        // ---------- B5: connection saved in the template ----------

        string currentListConn;   // the connection in the file of the open list (or null)

        // the connection to save: the one in use, otherwise the settings in the top bar
        string CurrentConnText()
        {
            if (Connected && connSettings != null) return ConnSerialize(connSettings);
            string err;
            var s = ReadConnSettings(out err);
            return s != null ? ConnSerialize(s) : null;
        }

        // after opening a list: if the file has a connection, asks whether to apply it
        void OfferListConnection(string path, string listName)
        {
            currentListConn = TagIO.ReadConnection(path);
            var s = ConnParse(currentListConn);
            if (s == null) return;
            if (Connected && connSettings != null && ConnKey(connSettings) == ConnKey(s)) return;
            string err;
            var bar = ReadConnSettings(out err);
            bool same = bar != null && ConnKey(bar) == ConnKey(s);
            if (same && Connected) return;
            int r = Ui.Ask(this, Lang.T("The list's connection"),
                Lang.T("The list “") + listName + Lang.T("” uses ") + s.Describe() + "." + (Connected ? Lang.T("\nYou are now connected to ") + connDescription + "." : "") + Lang.T("\nApply it?"),
                Connected ? Lang.T("“Apply and connect” disconnects the current connection.") : null,
                0, Lang.T("Apply and connect"), Lang.T("Only apply the settings"), "Nu");
            if (r == 2) return;
            if (Connected) Disconnect();
            ApplyConnSettings(s);
            nTimeout.Value = Math.Max(nTimeout.Minimum, Math.Min(nTimeout.Maximum, s.Timeout));
            nGap.Value = Math.Max(nGap.Minimum, Math.Min(nGap.Maximum, s.Gap));
            if (r == 0) ToggleConnect();
            else Notify(Lang.T("The connection settings from “") + listName + Lang.T("” were put in the Connection bar."), Lv.Info);
        }
    }
}
