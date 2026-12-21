using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO.Ports;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Etapa 5 – Modbus:
    //  P7  „Scrie mereu cu FC16 / FC15” (implicit oprit)
    //  B6  reîncercări la timeout în citirea ciclică (implicit 0)
    //  B3  indicatorul de comunicație și statisticile pe slave ID
    //  B4  conexiuni recente
    //  B5  șablonul ține minte și conexiunea
    public partial class MainForm
    {
        CheckBox chkWriteMulti;
        NumericUpDown nRetries;

        // ---------- P7 + B6: în fereastra „⚙ Citire” ----------

        partial void ReadOptionsExtra(FlowLayoutPanel p)
        {
            var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(3, 8, 3, 2) };
            nRetries = new NumericUpDown { Minimum = 0, Maximum = 3, Value = 0, Width = 44 };
            nRetries.ValueChanged += (s, e) => { poller.Retries = (int)nRetries.Value; UpdateReadOptsSummary(); };
            r.Controls.Add(Lbl("Reîncercări la timeout:")); r.Controls.Add(nRetries);
            r.Controls.Add(new Label { Text = "(0 = ca înainte)", AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(6, 6, 0, 0) });
            p.Controls.Add(r);
            var sep = new Label { AutoSize = false, Height = 1, Width = 300, BorderStyle = BorderStyle.Fixed3D, Margin = new Padding(3, 8, 3, 6) };
            p.Controls.Add(sep);
            p.Controls.Add(new Label { Text = "Scriere din tabel", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 0, 3, 2) });
            chkWriteMulti = new CheckBox { Text = "Scrie mereu cu FC16 / FC15 (și pentru un singur registru / coil)", AutoSize = true, Margin = new Padding(3, 3, 3, 3) };
            chkWriteMulti.CheckedChanged += (s, e) => UpdateReadOptsSummary();
            p.Controls.Add(chkWriteMulti);
            var tip = new ToolTip { AutoPopDelay = 15000 };
            tip.SetToolTip(nRetries, "Pe RS485 lung sau zgomotos, un cadru pierdut nu mai apare ca eroare: cererea se repetă de atâtea ori.\nDoar citirea ciclică; un ID e sărit abia după ce s-au terminat reîncercările.");
            tip.SetToolTip(chkWriteMulti, "Unele aparate acceptă doar FC16 (scriere mai multe registre) și răspund la FC06 cu excepția 01.\nCu bifa, scrierea din tabel trimite FC16 / FC15 și pentru un singur element.");
        }

        partial void ReadOptionsSummaryExtra(List<string> parts)
        {
            if (nRetries != null && nRetries.Value > 0) parts.Add(nRetries.Value == 1 ? "reîncearcă o dată" : "reîncearcă de " + nRetries.Value + " ori");
            if (chkWriteMulti != null && chkWriteMulti.Checked) parts.Add("scrie cu FC16 / FC15");
        }

        bool WriteMulti { get { return chkWriteMulti != null && chkWriteMulti.Checked; } }

        // P7: excepția 01 la FC06 / FC05 → spune direct ce să faci
        static string WriteHint(Exception ex, bool multi)
        {
            var me = ex as ModbusException;
            if (me == null || me.Code != 1 || multi) return "";
            return " → aparatul nu acceptă FC06 / FC05: bifează „Scrie mereu cu FC16 / FC15” în ⚙ Citire.";
        }

        // ---------- B3: indicatorul de comunicație ----------

        Label lblLinkStats;
        SlaveStatsForm statsForm;

        void BuildLinkStats()
        {
            lblLinkStats = new Label { AutoSize = true, Margin = new Padding(10, 6, 0, 0), Visible = false, Cursor = Cursors.Hand };
            lblLinkStats.Click += (s, e) => ShowSlaveStats();
            new ToolTip().SetToolTip(lblLinkStats, "Rânduri citite bine din cele active · timpul mediu de răspuns. Click: statistici pe fiecare slave ID.");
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
                Text = "Statistici pe slave ID – citirea ciclică";
                Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false;
                Size = new Size(1180, 380); MinimumSize = new Size(600, 220);
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.Controls.Add(new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 0, 0, 6), MaximumSize = new Size(940, 0),
                    Text = "Fiecare cerere a citirii ciclice, numărată pe ID. Un ID cu multe timeout-uri sau erori CRC arată unde e problema (cablu, terminator, adresă), nu toată linia. Se numără de la conectare sau de la Resetează." }, 0, 0);
                list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false };
                foreach (var c in new[] { "ID", "Cereri", "OK", "Timeout", "% timeout", "CRC", "Excepții", "Alte", "Reîncercări", "Timp mediu", "Maxim", "Ultimul răspuns bun", "Ultima eroare" })
                    list.Columns.Add(c, c == "Ultima eroare" ? 260 : c == "Ultimul răspuns bun" ? 140 : c == "ID" ? 44 : c.Length > 7 ? 92 : 70, c == "ID" || c.StartsWith("Ultim") ? HorizontalAlignment.Left : HorizontalAlignment.Right);
                t.Controls.Add(list, 0, 1);
                var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
                var bReset = new Button { Text = "Resetează", AutoSize = true };
                bReset.Click += (s, e) => { main.poller.ResetStats(); Fill(); };
                var bCopy = new Button { Text = "Copiază", AutoSize = true };
                bCopy.Click += (s, e) => Copy();
                var bClose = new Button { Text = "Închide", AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
                bClose.Click += (s, e) => Close();
                CancelButton = bClose;
                var bTest = new Button { Text = "Test de linie…", AutoSize = true };
                bTest.Click += (s, e) => main.ShowLineTest();
                var bMap = new Button { Text = "Schema legăturii…", AutoSize = true };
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
                        x.LastOk == DateTime.MinValue ? "niciodată" : x.LastOk.ToString("HH:mm:ss"), x.LastError });
                    if (x.Ok == 0 && x.Requests > 0) it.ForeColor = Ui.Err;
                    else if (pct >= 10 || x.Crc > 0) it.ForeColor = Ui.Warn;
                    list.Items.Add(it);
                }
                if (st.Count == 0) list.Items.Add(new ListViewItem(new[] { "—", "Nicio cerere încă – pornește citirea." }) { ForeColor = Ui.Muted });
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

        // ---------- B4: conexiuni recente ----------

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
            btnRecent = new Button { Text = "Recente ▾", AutoSize = true, Margin = new Padding(4, 1, 3, 0) };
            btnRecent.Click += (s, e) => ShowRecentMenu();
            new ToolTip().SetToolTip(btnRecent, "Ultimele " + RecentMax + " conexiuni reușite – un click aplică setările și conectează. Le poți da și un nume (ex. „Gateway TG1”).");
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
            if (recents.Count == 0) m.Items.Add(new ToolStripMenuItem("Nicio conexiune reușită încă") { Enabled = false });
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
                var name = new ToolStripMenuItem("Denumește");
                var del = new ToolStripMenuItem("Scoate din listă");
                foreach (var r in recents)
                {
                    var rr = r;
                    name.DropDownItems.Add(RecentText(r).Replace("&", "&&") + "…", null, (s, e) =>
                    {
                        var v = Ui.Prompt(this, "Conexiune recentă", "Nume pentru " + rr.S.Describe() + " (ex. „Gateway TG1”, „Tablou pompe”):", rr.Name);
                        if (v == null) return;
                        rr.Name = v.Replace("|", " ").Replace("\t", " ").Trim();
                        SaveSettings();
                    });
                    del.DropDownItems.Add(RecentText(r).Replace("&", "&&"), null, (s, e) => { recents.Remove(rr); SaveSettings(); });
                }
                m.Items.Add(name); m.Items.Add(del);
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Asistent de conectare…", null, (s, e) => ShowWizard());   // 1.15
            m.Closed += (s, e) => BeginInvoke((Action)(() => m.Dispose()));
            m.Show(btnRecent, new Point(0, btnRecent.Height));
        }

        void UseRecent(Recent r)
        {
            if (Connected)
            {
                if (connSettings != null && ConnKey(connSettings) == ConnKey(r.S)) { Notify("Ești deja conectat la " + RecentText(r) + ".", Lv.Info, false); return; }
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

        // ---------- B5: conexiunea salvată în șablon ----------

        string currentListConn;   // conexiunea din fișierul listei deschise (sau null)

        // conexiunea care se salvează: cea folosită acum, altfel setările din bara de sus
        string CurrentConnText()
        {
            if (Connected && connSettings != null) return ConnSerialize(connSettings);
            string err;
            var s = ReadConnSettings(out err);
            return s != null ? ConnSerialize(s) : null;
        }

        // după deschiderea unei liste: dacă fișierul are o conexiune, întreabă dacă o aplic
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
            int r = Ui.Ask(this, "Conexiunea listei",
                "Lista „" + listName + "” folosește " + s.Describe() + "." + (Connected ? "\nAcum ești conectat la " + connDescription + "." : "") + "\nO aplic?",
                Connected ? "„Aplică și conectează” deconectează conexiunea de acum." : null,
                0, "Aplică și conectează", "Doar aplică setările", "Nu");
            if (r == 2) return;
            if (Connected) Disconnect();
            ApplyConnSettings(s);
            nTimeout.Value = Math.Max(nTimeout.Minimum, Math.Min(nTimeout.Maximum, s.Timeout));
            nGap.Value = Math.Max(nGap.Minimum, Math.Min(nGap.Maximum, s.Gap));
            if (r == 0) ToggleConnect();
            else Notify("Setările conexiunii din „" + listName + "” au fost puse în bara Conexiune.", Lv.Info);
        }
    }
}
