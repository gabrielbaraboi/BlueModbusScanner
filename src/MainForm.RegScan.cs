using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    public partial class MainForm
    {
        NumericUpDown nRsSlave, nRsBlock, nRsStep, nRsRetries, nRsDelay, nRsMaxTo;
        ComboBox cbRsArea, cbRsMode, cbRsAddType, cbRsAddOrder;
        TextBox tbRsFrom, tbRsTo, tbRsRanges;
        Button btnRsStart, btnRsRefresh;
        ProgressBar pbRs;
        Label lblRs, lblRsRows;
        CheckBox chkRsNonZero;
        FlowLayoutPanel pRsCols;
        DataGridView gridRs;
        RegScanner scan;
        RegMap rsMap;   // 1.18
        int[] rsAddrs = new int[0];
        Dictionary<int, ushort> rsRegs = new Dictionary<int, ushort>();
        Dictionary<int, bool> rsBits = new Dictionary<int, bool>();
        Area rsArea = Area.HoldingRegister;
        int rsLastCount = -1;

        class RsCol { public string Key, Title; public bool On; public DataType Type; public WordOrder Order; public RsCol(string k, string t, bool on, DataType ty, WordOrder o) { Key = k; Title = t; On = on; Type = ty; Order = o; } }
        readonly List<RsCol> rsCols = new List<RsCol>
        {
            new RsCol("hex", "HEX", true, DataType.Hex16, WordOrder.ABCD),
            new RsCol("u16", "UINT16", true, DataType.UInt16, WordOrder.ABCD),
            new RsCol("i16", "INT16", true, DataType.Int16, WordOrder.ABCD),
            new RsCol("bin", "BIN16", false, DataType.Bin16, WordOrder.ABCD),
            new RsCol("fABCD", "FLOAT ABCD", true, DataType.Float32, WordOrder.ABCD),
            new RsCol("fCDAB", "FLOAT CDAB", true, DataType.Float32, WordOrder.CDAB),
            new RsCol("fBADC", "FLOAT BADC", false, DataType.Float32, WordOrder.BADC),
            new RsCol("fDCBA", "FLOAT DCBA", false, DataType.Float32, WordOrder.DCBA),
            new RsCol("i32ABCD", "INT32 ABCD", false, DataType.Int32, WordOrder.ABCD),
            new RsCol("i32CDAB", "INT32 CDAB", false, DataType.Int32, WordOrder.CDAB),
            new RsCol("u32ABCD", "UINT32 ABCD", false, DataType.UInt32, WordOrder.ABCD),
            new RsCol("u32CDAB", "UINT32 CDAB", false, DataType.UInt32, WordOrder.CDAB),
        };
        const int RsFixedCols = 2;

        TabPage BuildRegScanTab()
        {
            var page = new TabPage("Căutare registre") { Padding = new Padding(6), UseVisualStyleBackColor = true };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 356));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.Controls.Add(t);

            // ---- stanga: parametri ----
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 0, 8, 0) };
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // 1.17.1: conținutul nu mai iese din panou
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.Controls.Add(left, 0, 0);

            var f = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top };
            f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            f.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            nRsSlave = new NumericUpDown { Minimum = 0, Maximum = 255, Value = 1, Width = 60 };
            cbRsArea = Ui.AreaCombo(false);
            tbRsFrom = new TextBox { Width = 80, Text = "0" };
            tbRsTo = new TextBox { Width = 80, Text = "9999" };
            nRsBlock = new NumericUpDown { Minimum = 1, Maximum = 2000, Value = 100, Width = 60 };
            cbRsMode = Ui.Combo(190);
            cbRsMode.Items.Add("Complet (fiecare adresă)"); cbRsMode.Items.Add("Rapid (eșantionare)");
            cbRsMode.SelectedIndex = 0;
            nRsStep = new NumericUpDown { Minimum = 2, Maximum = 1000, Value = 16, Width = 60, Enabled = false };
            cbRsMode.SelectedIndexChanged += (s, e) => nRsStep.Enabled = cbRsMode.SelectedIndex == 1;
            nRsRetries = new NumericUpDown { Minimum = 0, Maximum = 5, Value = 1, Width = 60 };
            nRsDelay = new NumericUpDown { Minimum = 0, Maximum = 5000, Value = 0, Width = 60 };
            nRsMaxTo = new NumericUpDown { Minimum = 1, Maximum = 10000, Value = 20, Width = 60 };
            Ui.Row(f, "Slave ID:", nRsSlave);
            Ui.Row(f, "Zonă:", cbRsArea);
            Ui.Row(f, "De la adresa:", tbRsFrom);
            Ui.Row(f, "Până la adresa:", tbRsTo);
            Ui.Row(f, "Bloc (max/cerere):", nRsBlock);
            Ui.Row(f, "Mod:", cbRsMode);
            Ui.Row(f, "Pas eșantionare:", nRsStep);
            Ui.Row(f, "Reîncercări:", nRsRetries);
            Ui.Row(f, "Pauză între cereri ms:", nRsDelay);
            Ui.Row(f, "Stop după timeout-uri:", nRsMaxTo);
            var tip = new ToolTip();
            tip.SetToolTip(cbRsMode, "Complet: găsește orice adresă, dar pe zone goale mari face câte o cerere pe adresă.\nRapid: verifică o adresă din N și cercetează complet doar în jurul celor găsite.\nPoate rata zone mai scurte decât pasul.");
            tip.SetToolTip(nRsBlock, "Câte adrese cere o dată. Unele dispozitive acceptă mai puțin de 125 – dacă primești doar excepții, micșorează.");
            tip.SetToolTip(nRsMaxTo, "Unele dispozitive nu răspund deloc la adrese inexistente. Mărește valoarea pentru ele.");

            var bf = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 8, 0, 0) };
            btnRsStart = new Button { Text = "🔍  Caută registre", AutoSize = true };
            btnRsStart.Click += (s, e) => { if (scan != null) scan.Stop = true; else StartRegScan(false); };
            btnRsRefresh = new Button { Text = "Recitește valorile", AutoSize = true, Enabled = false };
            btnRsRefresh.Click += (s, e) => StartRegScan(true);
            bf.Controls.Add(btnRsStart); bf.Controls.Add(btnRsRefresh);
            f.Controls.Add(bf); f.SetColumnSpan(bf, 2);
            pbRs = new ProgressBar { Width = 330, Height = 16, Margin = new Padding(0, 6, 0, 0) };
            f.Controls.Add(pbRs); f.SetColumnSpan(pbRs, 2);
            lblRs = new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(335, 0), Text = "Folosește conexiunea de sus (trebuie să fii conectat)." };
            f.Controls.Add(lblRs); f.SetColumnSpan(lblRs, 2);
            left.Controls.Add(f, 0, 0);
            left.Controls.Add(new Label { Text = "Zone găsite:", AutoSize = true, Margin = new Padding(3, 8, 3, 2) }, 0, 1);
            tbRsRanges = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font("Consolas", 9.5f) };
            left.Controls.Add(tbRsRanges, 0, 2);

            // ---- dreapta: rezultate ----
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(right, 1, 0);

            pRsCols = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
            pRsCols.Controls.Add(new Label { Text = "Coloane:", AutoSize = true, Margin = new Padding(0, 4, 4, 0) });
            foreach (var c in rsCols)
            {
                var col = c;
                var cb = new CheckBox { Text = c.Title, AutoSize = true, Checked = c.On, Tag = c, Margin = new Padding(2, 3, 6, 0) };
                cb.CheckedChanged += (s, e) => { col.On = cb.Checked; ApplyRsColumns(); };
                pRsCols.Controls.Add(cb);
            }
            chkRsNonZero = new CheckBox { Text = "Doar valori ≠ 0", AutoSize = true, Margin = new Padding(14, 3, 3, 0) };
            chkRsNonZero.CheckedChanged += (s, e) => RebuildRsRows(true);
            pRsCols.Controls.Add(chkRsNonZero);
            right.Controls.Add(pRsCols, 0, 0);
            rsMap = new RegMap { Dock = DockStyle.Top, Margin = new Padding(3, 2, 3, 4) };
            rsMap.Picked += (a, b) => { for (int i = 0; i < rsAddrs.Length; i++) if (rsAddrs[i] >= a && rsAddrs[i] <= b) { gridRs.ClearSelection(); gridRs.CurrentCell = gridRs.Rows[i].Cells[0]; gridRs.Rows[i].Selected = true; gridRs.FirstDisplayedScrollingRowIndex = i; break; } };
            right.Controls.Add(rsMap, 0, 1);

            gridRs = new DataGridView
            {
                Dock = DockStyle.Fill, VirtualMode = true, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, RowHeadersVisible = false, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
            };
            gridRs.DefaultCellStyle.Font = new Font("Consolas", 10f);
            gridRs.Columns.Add("a", "Adresă"); gridRs.Columns[0].Width = 70;
            gridRs.Columns.Add("m", "Modicon"); gridRs.Columns[1].Width = 75;
            foreach (var c in rsCols) { gridRs.Columns.Add(c.Key, c.Title); gridRs.Columns[gridRs.Columns.Count - 1].Width = c.Key == "bin" ? 150 : c.Key.StartsWith("f", StringComparison.Ordinal) ? 115 : 85; }
            foreach (DataGridViewColumn c in gridRs.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            gridRs.CellValueNeeded += RsCellValue;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Copiază rândurile selectate", null, (s, e) => CopyGrid(gridRs, false));
            menu.Items.Add("Copiază tot", null, (s, e) => CopyGrid(gridRs, true));
            menu.Items.Add("Trimite HEX-ul selecției la Convertor", null, (s, e) => RsToHex());
            gridRs.ContextMenuStrip = menu;
            foreach (DataGridViewColumn c in gridRs.Columns) { c.MinimumWidth = c.Width; c.FillWeight = c.Width; c.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; }   // 1.18: umple lățimea
            right.Controls.Add(gridRs, 0, 2);

            var bottom = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 4, 0, 0) };
            cbRsAddType = Ui.Combo(95);
            foreach (var x in new[] { DataType.Int16, DataType.UInt16, DataType.Hex16, DataType.Float32, DataType.Int32, DataType.UInt32 }) cbRsAddType.Items.Add(new Item<DataType>(x, Codec.Name(x)));
            cbRsAddType.SelectedIndex = 0;
            cbRsAddOrder = Ui.Combo(110);
            cbRsAddOrder.DropDownWidth = 240;
            foreach (WordOrder o in Enum.GetValues(typeof(WordOrder))) cbRsAddOrder.Items.Add(new Item<WordOrder>(o, o.ToString()));
            cbRsAddOrder.SelectedIndex = 1;
            Ui.FillOrders(cbRsAddOrder, Ui.Get<DataType>(cbRsAddType));
            cbRsAddType.SelectedIndexChanged += (s, e) => Ui.FillOrders(cbRsAddOrder, Ui.Get<DataType>(cbRsAddType));
            var bAdd = new Button { Text = "Adaugă selecția în Citire / scriere", AutoSize = true };
            bAdd.Click += (s, e) => RsAddToList();
            var bCsv = new Button { Text = "Export CSV…", AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            bCsv.Click += (s, e) => RsExport();
            lblRsRows = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(12, 7, 0, 0) };
            bottom.Controls.Add(Lbl("ca")); bottom.Controls.Add(cbRsAddType); bottom.Controls.Add(Lbl("ordine")); bottom.Controls.Add(cbRsAddOrder);
            bottom.Controls.Add(bAdd); bottom.Controls.Add(bCsv); bottom.Controls.Add(lblRsRows);
            right.Controls.Add(bottom, 0, 3);

            var tm = new System.Windows.Forms.Timer { Interval = 400 };
            tm.Tick += (s, e) => RsTick();
            tm.Start();
            ApplyRsColumns();
            return page;
        }

        void ApplyRsColumns()
        {
            bool bit = AreaInfo.IsBit(rsArea);
            for (int i = 0; i < rsCols.Count; i++)
            {
                var col = gridRs.Columns[RsFixedCols + i];
                col.Visible = bit ? i == 1 : rsCols[i].On;
                col.HeaderText = bit && i == 1 ? "Valoare" : rsCols[i].Title;
            }
            pRsCols.Enabled = !bit;
            gridRs.Invalidate();
        }

        void StartRegScan(bool refresh)
        {
            if (client == null) { lblRs.Text = "Conectează-te întâi (bara Conexiune de sus)."; lblRs.ForeColor = Ui.Err; return; }
            int from, to;
            if (!Ui.ParseAddr(tbRsFrom.Text, out from) || !Ui.ParseAddr(tbRsTo.Text, out to)) { lblRs.Text = "„De la” și „Până la”: adrese 0…65535 (sau hex 0x…)."; lblRs.ForeColor = Ui.Err; return; }
            if (to < from) { lblRs.Text = "„Până la” e mai mic decât „De la”."; lblRs.ForeColor = Ui.Err; return; }
            List<KeyValuePair<int, int>> ranges = null;
            if (refresh)
            {
                if (scan != null || rsAddrs.Length == 0) return;
                ranges = RangesOf(rsArea);
            }
            if (poller.Running)
                lblRs.Text = "Atenție: citirea ciclică merge în paralel și încetinește căutarea.";
            var sc = new RegScanner
            {
                Client = client, Slave = (byte)nRsSlave.Value, Area = refresh ? rsArea : Ui.Get<Area>(cbRsArea), From = from, To = to,
                Block = (int)nRsBlock.Value, SampleStep = cbRsMode.SelectedIndex == 1 ? (int)nRsStep.Value : 1,
                Retries = (int)nRsRetries.Value, DelayMs = (int)nRsDelay.Value, MaxTimeouts = (int)nRsMaxTo.Value
            };
            if (!refresh)
            {
                rsArea = sc.Area;
                rsAddrs = new int[0]; rsRegs = new Dictionary<int, ushort>(); rsBits = new Dictionary<int, bool>();
                gridRs.RowCount = 0; tbRsRanges.Clear();
                rsMap.Reset(from, to); sc.Mark = rsMap.Mark;
                ApplyRsColumns();
            }
            scan = sc;
            rsLastCount = -1;
            btnRsStart.Text = "■  Oprește";
            btnRsRefresh.Enabled = false;
            lblRs.ForeColor = Ui.Muted;
            var th = new Thread(() =>
            {
                if (ranges == null) sc.Run();
                else
                {
                    // recitire: doar zonele gasite
                    sc.SampleStep = 1;
                    long tot = 0; foreach (var r in ranges) tot += r.Value - r.Key + 1;
                    sc.Total = tot;
                    try
                    {
                        foreach (var r in ranges)
                        {
                            if (sc.Stop) break;
                            sc.From = r.Key; sc.To = r.Value;
                            var one = new RegScanner { Client = sc.Client, Slave = sc.Slave, Area = sc.Area, From = r.Key, To = r.Value, Block = sc.Block, Retries = sc.Retries, DelayMs = sc.DelayMs, MaxTimeouts = sc.MaxTimeouts };
                            one.Run();
                            lock (sc.Sync)
                            {
                                foreach (var kv in one.Regs) sc.Regs[kv.Key] = kv.Value;
                                foreach (var kv in one.Bits) sc.Bits[kv.Key] = kv.Value;
                            }
                            Interlocked.Add(ref sc.Requests, one.Requests);
                            Interlocked.Add(ref sc.Done, r.Value - r.Key + 1);
                            if (one.Aborted && !sc.Stop) { sc.Result = one.Result; sc.Aborted = true; break; }
                        }
                        if (sc.Result == null) sc.Result = sc.Stop ? "Oprit." : "Valori recitite.";
                    }
                    catch (Exception ex) { sc.Result = ex.Message; sc.Aborted = true; }
                }
                try { BeginInvoke(new Action(() => FinishRegScan(sc))); } catch { }
            }) { IsBackground = true, Name = "RegScan" };
            th.Start();
        }

        List<KeyValuePair<int, int>> RangesOf(Area a)
        {
            var l = new List<KeyValuePair<int, int>>();
            var keys = new List<int>(AreaInfo.IsBit(a) ? (ICollection<int>)rsBits.Keys : rsRegs.Keys);
            keys.Sort();
            int s = -1, p = -2;
            foreach (int k in keys)
            {
                if (k != p + 1) { if (s >= 0) l.Add(new KeyValuePair<int, int>(s, p)); s = k; }
                p = k;
            }
            if (s >= 0) l.Add(new KeyValuePair<int, int>(s, p));
            return l;
        }

        void RsTick()
        {
            var sc = scan;
            if (sc == null) return;
            pbRs.Maximum = (int)Math.Max(1, Math.Min(int.MaxValue, sc.Total));
            pbRs.Value = (int)Math.Min(pbRs.Maximum, sc.Done);
            int found;
            lock (sc.Sync) found = AreaInfo.IsBit(sc.Area) ? sc.Bits.Count : sc.Regs.Count;
            lblRs.Text = "Caut " + sc.Current + "  •  găsite: " + found + "  •  cereri: " + sc.Requests;
            if (found != rsLastCount) { rsLastCount = found; CopyFromScan(sc); RebuildRsRows(false); }
        }

        void CopyFromScan(RegScanner sc)
        {
            lock (sc.Sync)
            {
                foreach (var kv in sc.Regs) rsRegs[kv.Key] = kv.Value;
                foreach (var kv in sc.Bits) rsBits[kv.Key] = kv.Value;
            }
        }

        void FinishRegScan(RegScanner sc)
        {
            CopyFromScan(sc);
            scan = null; rsMap.End(); rsMap.Step();
            btnRsStart.Text = "🔍  Caută registre";
            pbRs.Value = pbRs.Maximum;
            RebuildRsRows(true);
            var ranges = RangesOf(rsArea);
            var sb = new StringBuilder();
            string pre = AreaInfo.Short(rsArea).Split(new[] { ' ' })[0];
            foreach (var r in ranges)
            {
                int n = r.Value - r.Key + 1;
                sb.Append(r.Key == r.Value ? r.Key.ToString(CultureInfo.InvariantCulture) : r.Key + " – " + r.Value).Append("  (").Append(n).Append(")   ")
                  .Append(MbDecoder.Modicon((byte)rsArea, r.Key)).Append("\r\n");
            }
            if (sc.NoAnswer.Count > 0) sb.Append("\r\nFără răspuns (timeout) la ").Append(sc.NoAnswer.Count).Append(" adrese.\r\n");
            tbRsRanges.Text = sb.Length > 0 ? pre + ":\r\n" + sb : "Nu s-a găsit nicio adresă în interval.";
            btnRsRefresh.Enabled = rsAddrs.Length > 0 || rsRegs.Count > 0 || rsBits.Count > 0;
            int found = AreaInfo.IsBit(rsArea) ? rsBits.Count : rsRegs.Count;
            lblRs.Text = sc.Result + "  " + found + (found == 1 ? " adresă" : " adrese") + " în " + ranges.Count + (ranges.Count == 1 ? " zonă" : " zone") + ", " + sc.Requests + " cereri.";
            lblRs.ForeColor = sc.Aborted && sc.Result != "Oprit." ? Ui.Err : Ui.Ok;
            Notify("Căutare registre: " + lblRs.Text, sc.Aborted && sc.Result != "Oprit." ? Lv.Warn : Lv.Ok);
        }

        void RebuildRsRows(bool force)
        {
            bool bit = AreaInfo.IsBit(rsArea);
            var keys = new List<int>(bit ? (ICollection<int>)rsBits.Keys : rsRegs.Keys);
            keys.Sort();
            if (chkRsNonZero.Checked)
                keys = keys.FindAll(a => bit ? rsBits[a] : (rsRegs[a] != 0 || (rsRegs.ContainsKey(a + 1) && rsRegs[a + 1] != 0)));
            rsAddrs = keys.ToArray();
            gridRs.RowCount = 0;
            gridRs.RowCount = rsAddrs.Length;
            gridRs.Invalidate();
            lblRsRows.Text = rsAddrs.Length + " rânduri";
        }

        void RsCellValue(object sender, DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= rsAddrs.Length) return;
            int a = rsAddrs[e.RowIndex];
            if (e.ColumnIndex == 0) { e.Value = a.ToString(CultureInfo.InvariantCulture); return; }
            byte fc = rsArea == Area.Coil ? (byte)1 : rsArea == Area.DiscreteInput ? (byte)2 : rsArea == Area.InputRegister ? (byte)4 : (byte)3;
            if (e.ColumnIndex == 1) { e.Value = MbDecoder.Modicon(fc, a); return; }
            if (AreaInfo.IsBit(rsArea))
            {
                bool b;
                if (e.ColumnIndex == RsFixedCols + 1 && rsBits.TryGetValue(a, out b)) e.Value = b ? "1 (ON)" : "0";
                return;
            }
            var c = rsCols[e.ColumnIndex - RsFixedCols];
            int n = Codec.Words(c.Type);
            var w = new ushort[n];
            for (int i = 0; i < n; i++)
            {
                ushort v;
                if (!rsRegs.TryGetValue(a + i, out v)) { e.Value = ""; return; }
                w[i] = v;
            }
            string txt;
            Codec.Decode(w, 0, c.Type, c.Order, 1, out txt);
            e.Value = txt;
        }

        List<int> RsSelected()
        {
            var l = new List<int>();
            foreach (DataGridViewRow r in gridRs.SelectedRows) if (r.Index >= 0 && r.Index < rsAddrs.Length) l.Add(rsAddrs[r.Index]);
            if (l.Count == 0 && gridRs.CurrentCell != null && gridRs.CurrentCell.RowIndex < rsAddrs.Length) l.Add(rsAddrs[gridRs.CurrentCell.RowIndex]);
            l.Sort();
            return l;
        }

        void RsAddToList()
        {
            var sel = RsSelected();
            if (sel.Count == 0) { lblRs.Text = "Selectează rânduri în tabel (Shift/Ctrl + click)."; lblRs.ForeColor = Ui.Err; return; }
            bool bit = AreaInfo.IsBit(rsArea);
            var type = bit ? DataType.Bool : Ui.Get<DataType>(cbRsAddType);
            var order = Ui.Get<WordOrder>(cbRsAddOrder);
            int words = bit ? 1 : Codec.Words(type);
            var added = new List<Tag>();
            int nextFree = int.MinValue;
            foreach (int a in sel)
            {
                if (a < nextFree) continue; // al doilea cuvant al valorii precedente
                var tg = new Tag { Slave = (byte)scanSlaveOrDefault(), Area = rsArea, Address = a, Type = type, Order = order };
                tg.Name = tg.AutoName();
                added.Add(tg);
                nextFree = a + words;
            }
            PushUndo("Adaugă " + added.Count + " registre din Căutare registre");
            lock (tagsLock) tags.AddRange(added);
            RebuildGrid();
            lblRs.Text = added.Count + (added.Count == 1 ? " registru adăugat" : " registre adăugate") + " în Citire / scriere.";
            Notify(lblRs.Text + "  (din Căutare registre)");
            lblRs.ForeColor = Ui.Ok;
        }

        int scanSlaveOrDefault() { return (int)nRsSlave.Value; }

        void RsToHex()
        {
            var sel = RsSelected();
            if (sel.Count == 0 || AreaInfo.IsBit(rsArea)) return;
            var sb = new StringBuilder();
            foreach (int a in sel) { ushort v; if (rsRegs.TryGetValue(a, out v)) sb.Append(v.ToString("X4")).Append(' '); }
            SendToHex(sb.ToString().Trim());
        }

        void RsExport()
        {
            if (rsAddrs.Length == 0) return;
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "registre_" + AreaInfo.Short(rsArea).Split(new[] { ' ' })[0] + "_slave" + nRsSlave.Value + ".csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    char sep = chkComma.Checked ? ';' : ',';
                    var sb = new StringBuilder();
                    var cols = new List<int>();
                    for (int c = 0; c < gridRs.Columns.Count; c++) if (gridRs.Columns[c].Visible) cols.Add(c);
                    for (int i = 0; i < cols.Count; i++) { if (i > 0) sb.Append(sep); sb.Append(gridRs.Columns[cols[i]].HeaderText); }
                    sb.Append("\r\n");
                    for (int r = 0; r < rsAddrs.Length; r++)
                    {
                        for (int i = 0; i < cols.Count; i++)
                        {
                            if (i > 0) sb.Append(sep);
                            var ev = new DataGridViewCellValueEventArgs(cols[i], r);
                            RsCellValue(null, ev);
                            var v = Convert.ToString(ev.Value, CultureInfo.InvariantCulture) ?? "";
                            if (chkComma.Checked && cols[i] >= RsFixedCols && rsCols[cols[i] - RsFixedCols].Type == DataType.Float32) v = v.Replace('.', ',');
                            sb.Append(v);
                        }
                        sb.Append("\r\n");
                    }
                    File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true));
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Eroare la salvare", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        static void AddNewHidden(List<string> l) { foreach (int c in new[] { ColLimits, ColSpark, ColGroup, ColBits }) l.Add(c.ToString(CultureInfo.InvariantCulture)); }

        void SaveRegScanSettings(Dictionary<string, string> d)
        {
            var ci = CultureInfo.InvariantCulture;
            d["rs.slave"] = nRsSlave.Value.ToString(ci); d["rs.area"] = Ui.Get<Area>(cbRsArea).ToString();
            d["rs.from"] = tbRsFrom.Text; d["rs.to"] = tbRsTo.Text; d["rs.block"] = nRsBlock.Value.ToString(ci);
            d["rs.mode"] = cbRsMode.SelectedIndex.ToString(ci); d["rs.step"] = nRsStep.Value.ToString(ci);
            d["rs.retries"] = nRsRetries.Value.ToString(ci); d["rs.delay"] = nRsDelay.Value.ToString(ci); d["rs.maxto"] = nRsMaxTo.Value.ToString(ci);
            var on = new List<string>(); foreach (var c in rsCols) if (c.On) on.Add(c.Key);
            d["rs.cols"] = string.Join(",", on.ToArray());
            d["rs.addtype"] = cbRsAddType.SelectedIndex.ToString(ci); d["rs.addorder"] = cbRsAddOrder.SelectedIndex.ToString(ci);
            d["hex.step"] = cbHexStep.SelectedIndex.ToString(ci);
            d["hex.groups"] = (chkHFloat.Checked ? "f" : "") + (chkHU32.Checked ? "u" : "") + (chkHI32.Checked ? "i" : "") + (chkH16.Checked ? "w" : "") + (chkH64.Checked ? "l" : "") + (chkHText.Checked ? "t" : "") + (chkHFull.Checked ? "p" : "");
            d["grid.hidden7"] = HiddenGridColumns();
            d["grid.widths7"] = GridWidths();
        }

        void LoadRegScanSettings(Dictionary<string, string> d)
        {
            string v;
            SetNum(nRsSlave, d, "rs.slave");
            if (d.TryGetValue("rs.area", out v)) foreach (Area a in AreaInfo.All) if (a.ToString() == v) Ui.Select(cbRsArea, a);
            if (d.TryGetValue("rs.from", out v) && v.Length > 0) tbRsFrom.Text = v;
            if (d.TryGetValue("rs.to", out v) && v.Length > 0) tbRsTo.Text = v;
            SetNum(nRsBlock, d, "rs.block"); SetIdx(cbRsMode, d, "rs.mode"); SetNum(nRsStep, d, "rs.step");
            SetNum(nRsRetries, d, "rs.retries"); SetNum(nRsDelay, d, "rs.delay"); SetNum(nRsMaxTo, d, "rs.maxto");
            if (d.TryGetValue("rs.cols", out v))
            {
                var on = new List<string>(v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                foreach (Control c in pRsCols.Controls) { var cb = c as CheckBox; if (cb != null && cb.Tag is RsCol) cb.Checked = on.Contains(((RsCol)cb.Tag).Key); }
            }
            SetIdx(cbRsAddType, d, "rs.addtype"); SetIdx(cbRsAddOrder, d, "rs.addorder");
            SetIdx(cbHexStep, d, "hex.step");
            if (d.TryGetValue("hex.groups", out v))
            {
                chkHFloat.Checked = v.IndexOf('f') >= 0; chkHU32.Checked = v.IndexOf('u') >= 0; chkHI32.Checked = v.IndexOf('i') >= 0;
                chkH16.Checked = v.IndexOf('w') >= 0; chkH64.Checked = v.IndexOf('l') >= 0; chkHText.Checked = v.IndexOf('t') >= 0; chkHFull.Checked = v.IndexOf('p') >= 0;
            }
            if (d.TryGetValue("grid.hidden7", out v)) ApplyHiddenGridColumns(v);
            else if (d.TryGetValue("grid.hidden6", out v)) ApplyHiddenGridColumns(v + "," + ColBits);   // 1.16: fără coloana Biți
            else if (d.TryGetValue("grid.hidden5", out v)) ApplyHiddenGridColumns(v + "," + ColLimits + "," + ColSpark + "," + ColGroup + "," + ColBits);   // coloanele noi din 1.13 – 1.16 pornesc ascunse
            else if (d.TryGetValue("grid.hidden4", out v))
            {
                // 1.8.4 – 1.8.5: fără coloana Interval, care pornește ascunsă
                var l = new List<string>();
                foreach (var x in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) { int old; if (int.TryParse(x, out old)) l.Add(ColFromV184(old).ToString(CultureInfo.InvariantCulture)); }
                l.Add(ColInterval.ToString(CultureInfo.InvariantCulture)); AddNewHidden(l);
                ApplyHiddenGridColumns(string.Join(",", l.ToArray()));
            }
            else if (d.TryGetValue("grid.hidden3", out v))
            {
                // 1.8.0 – 1.8.3: fără coloana Zecimale, care pornește ascunsă
                var l = new List<string>();
                foreach (var x in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) { int old; if (int.TryParse(x, out old)) l.Add(ColFromV18(old).ToString(CultureInfo.InvariantCulture)); }
                l.Add(ColDecimals.ToString(CultureInfo.InvariantCulture)); l.Add(ColInterval.ToString(CultureInfo.InvariantCulture)); AddNewHidden(l);
                ApplyHiddenGridColumns(string.Join(",", l.ToArray()));
            }
            else if (d.TryGetValue("grid.hidden2", out v))
            {
                // setări din 1.7 sau mai vechi: alte numere de coloană; coloanele noi (Adresă PLC, Min, Max) pornesc ascunse
                var l = new List<string>();
                foreach (var x in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int old;
                    if (int.TryParse(x, out old) && old >= 0 && old < ColFromV17.Length) l.Add(ColFromV17[old].ToString(CultureInfo.InvariantCulture));
                }
                foreach (int c in ColHiddenByDefault) l.Add(c.ToString(CultureInfo.InvariantCulture));
                ApplyHiddenGridColumns(string.Join(",", l.ToArray()));
            }
            if (d.TryGetValue("grid.widths7", out v) || d.TryGetValue("grid.widths6", out v) || d.TryGetValue("grid.widths5", out v)) ApplyGridWidths(v);
            else if (d.TryGetValue("grid.widths4", out v)) ApplyGridWidths(v, false, false, true);
            else if (d.TryGetValue("grid.widths3", out v)) ApplyGridWidths(v, false, true);
            else if (d.TryGetValue("grid.widths", out v)) ApplyGridWidths(v, true);
        }
    }
}
