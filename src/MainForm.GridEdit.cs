using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Ergonomie în tab-ul Citire / scriere: editare pe mai multe rânduri, sortare, bifă „Grafic” pentru tot,
    // duplicare pe alte ID-uri, scurtături de tastatură, fereastra ținută minte.
    public partial class MainForm
    {
        List<Tag> multiEdit;            // rândurile selectate când a început editarea unei celule
        List<Tag> pendingMulti;         // selecția de la apăsarea mouse-ului
        int sortCol = -1; bool sortDesc;
        Button btnOpenList;

        void SetupGridEditing()
        {
            foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.Programmatic;
            // lățimi minime: eticheta de 8 litere la 64 biți și antetul cu bifă trebuie să încapă
            var f = grid.DefaultCellStyle.Font ?? grid.Font;
            grid.Columns[ColOrder].MinimumWidth = TextW("ABCDEFGH", f) + 26;
            grid.Columns[ColChart].MinimumWidth = TextW("☑ Grafic", grid.ColumnHeadersDefaultCellStyle.Font ?? f) + 12;
            grid.Columns[ColValue].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColRaw].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColTime].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColChart].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColMin].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColMax].SortMode = DataGridViewColumnSortMode.NotSortable;
            foreach (int c in new[] { ColLimits, ColDiff, ColSpark, ColBits }) grid.Columns[c].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColChart].ToolTipText = "Click pe antet: bifează / debifează toate rândurile pentru grafic";
            foreach (int c in new[] { ColName, ColSlave, ColArea, ColAddr, ColType, ColStatus })
                grid.Columns[c].ToolTipText = "Click: sortează după " + grid.Columns[c].HeaderText.ToLowerInvariant() + " · click dreapta: alegi coloanele";
            grid.Columns[ColMin].ToolTipText = grid.Columns[ColMax].ToolTipText = "Cea mai mică / mare valoare de la pornire. Click dreapta pe rând → Resetează min / max.";

            // Cu mai multe rânduri selectate, o celulă schimbată (Slave, Zonă, Tip, Ordine, Scală, Grafic)
            // se aplică pe toate. Selecția se reține la apăsarea mouse-ului, înainte ca click-ul s-o strângă la un rând.
            grid.CellMouseDown += (s, e) =>
            {
                pendingMulti = null;
                // doar la coloanele care se editează dintr-un click (liste, bifă); la text, click-ul alege un singur rând, ca de obicei
                if (e.Button != MouseButtons.Left || e.RowIndex < 0 || !ClickEdits(e.ColumnIndex)) return;
                if (Control.ModifierKeys != Keys.None) return;
                if (grid.SelectedRows.Count < 2 || !grid.Rows[e.RowIndex].Selected) return;
                pendingMulti = SelectedTags();
            };
            grid.CellMouseUp += (s, e) =>
            {
                var keep = pendingMulti;
                if (keep == null) return;
                // păstrăm vizual selecția cât timp se alege valoarea
                BeginInvoke((Action)(() =>
                {
                    if (pendingMulti != keep && multiEdit != keep) return;
                    foreach (DataGridViewRow r in grid.Rows) if (keep.Contains(r.Tag as Tag)) r.Selected = true;
                }));
            };
            grid.CellBeginEdit += (s, e) =>
            {
                var pm = pendingMulti; pendingMulti = null;
                multiEdit = null;
                if (e.ColumnIndex == ColValue && client == null)
                {
                    e.Cancel = true;
                    Notify("Conectează-te ca să scrii o valoare în echipament.", Lv.Warn, false);
                    return;
                }
                if (!MultiEditable(e.ColumnIndex)) return;
                var t = grid.Rows[e.RowIndex].Tag as Tag;
                if (pm != null && pm.Contains(t)) { multiEdit = pm; return; }
                if (grid.SelectedRows.Count < 2 || !grid.Rows[e.RowIndex].Selected) return;
                multiEdit = SelectedTags();
            };
            // în Valoare: la editare apare valoarea curată (fără eticheta de stare), selectată – scrii direct peste ea
            grid.EditingControlShowing += (s, e) =>
            {
                if (grid.CurrentCell == null || grid.CurrentCell.ColumnIndex != ColValue || grid.CurrentRow == null) return;
                var tb = e.Control as TextBox; var t = grid.CurrentRow.Tag as Tag;
                if (tb == null || t == null) return;
                tb.Text = !t.HasValue ? "" : AreaInfo.IsBit(t.Area) ? (t.Value != 0 ? "1" : "0") : t.ValueText;
                tb.SelectAll();
            };
            grid.SelectionChanged += (s, e) =>
            {
                if (grid.IsCurrentCellInEditMode || fillingGrid) return;
                int n = grid.SelectedRows.Count;
                if (n > 1) Notify(n + " rânduri selectate – ce schimbi (F2) la Slave / Zonă / Tip / Ordine / Scală / Unitate / Grafic se aplică la toate (sau click dreapta → Setează…)", Lv.Info, false);
            };
            grid.CellEndEdit += (s, e) => { if (!grid.IsCurrentCellDirty) BeginInvoke((Action)(() => multiEdit = null)); };

            grid.ColumnHeaderMouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (e.ColumnIndex == ColChart) { ToggleChartAll(); return; }
                if (grid.Columns[e.ColumnIndex].SortMode == DataGridViewColumnSortMode.Programmatic) SortBy(e.ColumnIndex);
            };
        }

        static bool ClickEdits(int col) { return col == ColArea || col == ColType || col == ColOrder || col == ColChart; }

        // „Grafic” în antet arată starea: ☑ toate, ☐ niciunul, ◪ unele
        void UpdateChartHeader()
        {
            if (grid == null) return;
            int on = 0, n = 0;
            lock (tagsLock) foreach (var t in tags) { n++; if (t.Chart) on++; }
            string h = n == 0 || on == 0 ? "☐ Grafic" : on == n ? "☑ Grafic" : "◪ Grafic";
            if (grid.Columns[ColChart].HeaderText != h) grid.Columns[ColChart].HeaderText = h;
        }

        void ToggleChartAll()
        {
            grid.EndEdit();
            // cu filtru: doar rândurile afișate
            var list = VisibleTags();
            if (list.Count == 0) return;
            bool all = true;
            foreach (var t in list) if (!t.Chart) all = false;
            PushUndo(all ? "Scoate de pe grafic" : "Pune pe grafic");
            foreach (var t in list) t.Chart = !all;
            RefreshChartCells();
            string scope = FilterActive ? " afișate" : "";
            Notify(all ? "Am scos toate registrele" + scope + " de pe grafic" : "Toate registrele" + scope + " sunt pe grafic");
        }

        void ToggleChartSelected()
        {
            var sel = SelectedTags(); if (sel.Count == 0) return;
            bool v = !sel[0].Chart;
            PushUndo(v ? "Pune pe grafic" : "Scoate de pe grafic");
            foreach (var t in sel) t.Chart = v;
            RefreshChartCells();
        }

        void SetChartSelected(bool v)
        {
            PushUndo(v ? "Pune pe grafic" : "Scoate de pe grafic");
            foreach (var t in SelectedTags()) t.Chart = v;
            RefreshChartCells();
        }

        void RefreshChartCells()
        {
            fillingGrid = true;
            foreach (DataGridViewRow r in grid.Rows) { var t = r.Tag as Tag; if (t != null) r.Cells[ColChart].Value = t.Chart; }
            fillingGrid = false;
            SyncChartSeries();
            UpdateChartHeader();
        }

        // ---------- sortare ----------

        void SortBy(int col)
        {
            grid.EndEdit();
            if (sortCol == col) sortDesc = !sortDesc; else { sortCol = col; sortDesc = false; }
            Comparison<Tag> cmp;
            switch (col)
            {
                case ColName: cmp = (a, b) => NaturalCompare(a.Name, b.Name); break;
                case ColSlave: cmp = (a, b) => a.Slave.CompareTo(b.Slave) != 0 ? a.Slave.CompareTo(b.Slave) : AddrKey(a).CompareTo(AddrKey(b)); break;
                case ColArea: case ColAddr: cmp = (a, b) => AddrKey(a).CompareTo(AddrKey(b)) != 0 ? AddrKey(a).CompareTo(AddrKey(b)) : a.Slave.CompareTo(b.Slave); break;
                case ColType: cmp = (a, b) => string.CompareOrdinal(Codec.Name(a.Type), Codec.Name(b.Type)); break;
                case ColOrder: cmp = (a, b) => a.Order.CompareTo(b.Order); break;
                case ColScale: cmp = (a, b) => a.Scale.CompareTo(b.Scale); break;
                case ColStatus: cmp = (a, b) => a.Error.CompareTo(b.Error) != 0 ? b.Error.CompareTo(a.Error) : string.CompareOrdinal(a.Status ?? "", b.Status ?? ""); break;
                case ColModicon: case ColPlc: cmp = (a, b) => AddrKey(a).CompareTo(AddrKey(b)) != 0 ? AddrKey(a).CompareTo(AddrKey(b)) : a.Slave.CompareTo(b.Slave); break;
                case ColUnit: cmp = (a, b) => NaturalCompare(a.Unit, b.Unit); break;
                case ColGroup: cmp = (a, b) => NaturalCompare(a.Group, b.Group); break;
                default: return;
            }
            PushUndo("Sortare după " + ColumnTitle(col));
            lock (tagsLock)
            {
                // sortare stabilă: la egalitate rămâne ordinea de dinainte
                var idx = new Dictionary<Tag, int>();
                for (int i = 0; i < tags.Count; i++) idx[tags[i]] = i;
                bool desc = sortDesc;
                tags.Sort((a, b) => { int c = cmp(a, b); if (desc) c = -c; return c != 0 ? c : idx[a].CompareTo(idx[b]); });
            }
            var sel = SelectedTags();
            RebuildGrid();
            foreach (DataGridViewColumn c in grid.Columns) c.HeaderCell.SortGlyphDirection = SortOrder.None;
            grid.Columns[col].HeaderCell.SortGlyphDirection = sortDesc ? SortOrder.Descending : SortOrder.Ascending;
            foreach (DataGridViewRow r in grid.Rows) r.Selected = sel.Contains(r.Tag as Tag);
            UpdateChartHeader();
        }

        static long AddrKey(Tag t) { return ((long)(int)t.Area << 20) | (uint)t.Address; }

        // „Curent L2” < „Curent L10”
        static int NaturalCompare(string a, string b)
        {
            a = a ?? ""; b = b ?? "";
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    string na = a.Substring(si, i - si).TrimStart('0'), nb = b.Substring(sj, j - sj).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                    int c = string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                }
                else
                {
                    int c = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                    if (c != 0) return c;
                    i++; j++;
                }
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }

        // ---------- meniul „Setează pe selecție” ----------

        ToolStripMenuItem BuildSelectionMenu()
        {
            var root = new ToolStripMenuItem("Setează pe rândurile selectate");
            root.DropDownItems.Add("Slave ID…", null, (s, e) =>
            {
                var sel = SelectedTags(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, "Slave ID", "Slave ID pentru " + sel.Count + " rânduri (1–247):", sel[0].Slave.ToString(CultureInfo.InvariantCulture),
                    x => { byte bb; return byte.TryParse(x.Trim(), out bb) ? null : "Slave ID: un număr 1…247 (0 = broadcast, 248…255 rezervate)."; });
                byte b; if (v == null || !byte.TryParse(v.Trim(), out b)) return;
                ApplyToSelection(ColSlave, b.ToString(CultureInfo.InvariantCulture));
            });
            var area = new ToolStripMenuItem("Zonă");
            foreach (var a in AreaInfo.All) { var aa = a; area.DropDownItems.Add(AreaInfo.Short(a) + "  –  " + AreaInfo.Name(a), null, (s, e) => ApplyToSelection(ColArea, AreaInfo.Short(aa))); }
            root.DropDownItems.Add(area);
            var type = new ToolStripMenuItem("Tip de date");
            foreach (var x in Codec.RegisterTypes) { var xx = x; type.DropDownItems.Add(Codec.Name(x), null, (s, e) => ApplyToSelection(ColType, Codec.Name(xx))); }
            root.DropDownItems.Add(type);
            var order = new ToolStripMenuItem("Ordine octeți");
            root.DropDownItems.Add(order);
            root.DropDownItems.Add("Scală…", null, (s, e) =>
            {
                var sel = SelectedTags(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, "Scală", "Scală pentru " + sel.Count + " rânduri: un factor (0.1, /10) sau un domeniu brut → valoare (0…27648 → 0…10):", Scaling.Show(sel[0]),
                    x => { double dd, oo; string rr; return Scaling.TryParse(x, out dd, out oo, out rr) ? null : Scaling.Help; });
                if (v != null) ApplyToSelection(ColScale, v);
            });
            root.DropDownItems.Add("Unitate…", null, (s, e) =>
            {
                var sel = SelectedTags(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, "Unitate", "Unitatea pentru " + sel.Count + " rânduri (ex. V, A, kWh, °C) sau stări (ex. 0=Oprit, 1=Pornit, 2=Avarie):", sel[0].Unit);
                if (v != null) ApplyToSelection(ColUnit, v.Trim());
            });
            root.DropDownItems.Add("Interval de citire…", null, (s, e) =>
            {
                var sel = SelectedTags(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, "Interval de citire", "Cât de des se citesc cele " + sel.Count + " rânduri: auto (la fiecare ciclu) sau ex. 10 s, 60 s, 5 min.\nUtil pentru contoare și temperaturi: ciclul rămâne rapid pentru restul.", IntervalText(sel[0].IntervalMs),
                    x => { int ms; return TryParseInterval(x, out ms) ? null : "Interval: auto, sau un timp ca 500 ms, 10 s, 60 s, 5 min."; });
                if (v == null) return;
                SetColumnVisible(ColInterval, true);
                ApplyToSelection(ColInterval, v);
            });
            root.DropDownItems.Add("Praguri…", null, (s, e) => AskLimits());
            root.DropDownItems.Add("Grup…", null, (s, e) => AskGroup());
            root.DropDownItems.Add("Numele biților…", null, (s, e) => EditBitNames());   // 1.17
            root.DropDownItems.Add(new ToolStripSeparator());
            root.DropDownItems.Add("Pune pe grafic", null, (s, e) => SetChartSelected(true));
            root.DropDownItems.Add("Scoate de pe grafic", null, (s, e) => SetChartSelected(false));
            root.DropDownItems.Add(new ToolStripSeparator());
            root.DropDownItems.Add("Nume cu prefix…", null, (s, e) =>
            {
                var sel = SelectedTags(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, "Prefix la nume", "Text pus în fața numelui la " + sel.Count + " rânduri (ex. „TG1 ”):", "");
                if (string.IsNullOrEmpty(v)) return;
                PushUndo("Prefix la nume");
                foreach (var t in sel) t.Name = v + t.Name;
                RebuildKeepSelection(sel); SyncChartSeries();
            });

            // ordinea depinde de tipurile din selecție: doar 16 biți → AB / BA
            root.DropDownOpening += (s, e) =>
            {
                order.DropDownItems.Clear();
                var sel = SelectedTags();
                DataType rep = DataType.Float32; bool any = false, all16 = true, all64 = true;
                foreach (var t in sel)
                {
                    if (AreaInfo.IsBit(t.Area)) continue;
                    any = true;
                    if (!Codec.Is16(t.Type)) all16 = false;
                    if (Codec.Words(t.Type) != 4) all64 = false;
                }
                order.Enabled = any;
                if (!any) return;
                rep = all16 ? DataType.Int16 : all64 ? DataType.Float64 : DataType.Float32;
                foreach (var o in Codec.OrdersFor(rep))
                {
                    var oo = o;
                    order.DropDownItems.Add(Codec.OrderDescription(rep, o), null, (s2, e2) => ApplyToSelection(ColOrder, oo.ToString()));
                }
                if (!all16 && !all64)
                    order.DropDownItems.Add(new ToolStripMenuItem("(la rândurile de 16 biți: CDAB = AB, DCBA = BA)") { Enabled = false });
            };
            return root;
        }

        void ApplyToSelection(int col, string value)
        {
            grid.EndEdit();
            var sel = SelectedTags(); if (sel.Count == 0) return;
            int skipped = 0;
            var step = CaptureUndo("Schimbă " + ColumnTitle(col) + " pe " + sel.Count + " rânduri");
            foreach (var t in sel) if (!ApplyCell(t, col, value, value)) skipped++;
            if (skipped < sel.Count) PushUndoStep(step);
            RebuildKeepSelection(sel);
            if (col == ColChart || col == ColName) SyncChartSeries();
            Notify(grid.Columns[col].HeaderText + " schimbat pe " + (sel.Count - skipped) + " rânduri" + (skipped > 0 ? " (" + skipped + " nu se potriveau, ex. tip de registru pe un coil)" : ""), skipped > 0 ? Lv.Warn : Lv.Ok);
        }

        void RebuildKeepSelection(List<Tag> sel)
        {
            int first = grid.FirstDisplayedScrollingRowIndex;
            ExpandFor(sel);
            RebuildGrid();
            foreach (DataGridViewRow r in grid.Rows) r.Selected = r.Visible && sel.Contains(r.Tag as Tag);
            if (first >= 0 && first < grid.Rows.Count && grid.Rows[first].Visible) try { grid.FirstDisplayedScrollingRowIndex = first; } catch { }
            UpdateChartHeader();
        }

        // ---------- duplicare pe alte ID-uri / adrese ----------

        void DuplicateSelected()
        {
            var sel = SelectedTags(); if (sel.Count == 0) return;
            using (var f = new AppForm { Text = "Duplică rândurile", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Font = new Font("Segoe UI", 9.5f), AutoScaleMode = AutoScaleMode.Dpi })
            {
                var t = Ui.Form2Col();
                var tbIds = new TextBox { Width = 160, Text = (sel[0].Slave + 1).ToString(CultureInfo.InvariantCulture) };
                var nOff = new NumericUpDown { Minimum = -65535, Maximum = 65535, Value = 0, Width = 90 };
                var chkSuffix = new CheckBox { Text = "Adaugă „(ID n)” la nume", AutoSize = true, Checked = true };
                Ui.Row(t, "Copii pentru slave ID:", tbIds);
                Ui.Row(t, "Decalaj adresă / copie:", nOff);
                t.Controls.Add(chkSuffix); t.SetColumnSpan(chkSuffix, 2);
                var hint = new Label
                {
                    AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(360, 0), Margin = new Padding(0, 6, 0, 0),
                    Text = sel.Count + " rânduri selectate. ID-uri: 2   sau   2-10   sau   3,5,7 – câte o copie pe ID.\nDecalajul se adună la adresă la fiecare copie (0 = aceleași adrese, ex. analizoare identice)."
                };
                t.Controls.Add(hint); t.SetColumnSpan(hint, 2);
                var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0) };
                var ok = new Button { Text = "Duplică", AutoSize = true, DialogResult = DialogResult.OK };
                var no = new Button { Text = "Anulează", AutoSize = true, DialogResult = DialogResult.Cancel };
                btns.Controls.Add(no); btns.Controls.Add(ok);
                t.Controls.Add(btns); t.SetColumnSpan(btns, 2);
                f.Controls.Add(t);
                f.AcceptButton = ok; f.CancelButton = no;
                Ui.Fit(f, t);
                if (f.ShowDialog(this) != DialogResult.OK) return;

                var units = new bool[256]; bool any; string err;
                if (!ModbusSlave.ParseUnits(tbIds.Text, units, out any, out err) || any) { MessageBox.Show(this, err ?? "Scrie ID-uri concrete (ex. 2-10).", AboutForm.AppName); return; }
                var added = new List<Tag>();
                int k = 0;
                for (int id = 1; id <= 247; id++)
                {
                    if (!units[id]) continue;
                    k++;
                    foreach (var o in sel)
                    {
                        int addr = o.Address + (int)nOff.Value * k;
                        if (addr < 0 || addr > 65535) continue;
                        var c = o.CloneDef();   // 1.16: toată definiția (și domeniul, zecimalele, intervalul, pragurile), nu doar o parte
                        c.Slave = (byte)id; c.Address = addr; c.Chart = false; c.Paused = false;
                        if (chkSuffix.Checked) c.Name = StripIdSuffix(o.Name) + " (ID " + id + ")";
                        added.Add(c);
                    }
                }
                if (added.Count == 0) return;
                PushUndo("Duplică " + added.Count + " rânduri");
                lock (tagsLock) tags.AddRange(added);
                RebuildKeepSelection(added);
                if (added.Count > 0) try { grid.FirstDisplayedScrollingRowIndex = Math.Max(0, grid.Rows.Count - added.Count); } catch { }
                Notify("Am adăugat " + added.Count + " rânduri (" + k + " copii)");
            }
        }

        static string StripIdSuffix(string n)
        {
            n = n ?? "";
            int i = n.LastIndexOf(" (ID ", StringComparison.Ordinal);
            return i > 0 && n.EndsWith(")") ? n.Substring(0, i) : n;
        }

        void AskLimits()
        {
            var sel = SelectedTags(); if (sel.Count == 0) return;
            var v = Ui.Prompt(this, "Praguri", "Domeniul normal pentru " + Ui.Count(sel.Count, "rând", "rânduri") + ": ex. 210…240, „min 210” sau „max 50”. Gol = fără praguri.\nO valoare în afara lui se colorează și intră în Istoric, cu ora.", Limits.Show(sel[0]),
                x => { double a, b; return Limits.TryParse(x, out a, out b) ? null : Limits.Help; });
            if (v == null) return;
            if (v.Trim().Length > 0) SetColumnVisible(ColLimits, true);
            ApplyToSelection(ColLimits, v.Trim());
        }

        void AskGroup()
        {
            var sel = SelectedTags(); if (sel.Count == 0) return;
            var v = Ui.Prompt(this, "Grup", "Grupul pentru " + Ui.Count(sel.Count, "rând", "rânduri") + " (ex. TG1, Chiller 2). Gol = fără grup:", sel[0].Group);
            if (v != null) SetGroupOnSelection(v.Trim());
        }

        // ---------- scurtături ----------

        bool HandleShortcut(Keys k)
        {
            bool readTab = tabs.SelectedIndex == 0;
            switch (k)
            {
                case Keys.F5: if (btnPoll.Enabled) { if (poller.Running) StopPolling(); else StartPolling(); } return true;
                case Keys.F6: if (readTab || !poller.Running) { ReadOnce(); return true; } return false;
                case Keys.Control | Keys.S: SaveCurrent(); return true;
                case Keys.F11: ShowBigDisplay(); return true;
                case Keys.Control | Keys.K: ShowPalette(); return true;   // 1.17
                case Keys.Control | Keys.I: if (!readTab) return false; SetDetail(!detailOn); return true;
                case Keys.Control | Keys.Tab: NavStep(+1); return true;
                case Keys.Control | Keys.Shift | Keys.Tab: NavStep(-1); return true;
                case Keys.Control | Keys.Shift | Keys.S: SaveTemplate(); return true;
                case Keys.Control | Keys.O: tabs.SelectedIndex = 0; ShowOpenMenu(btnOpenList); return true;
                case Keys.Control | Keys.F:
                    if (tabs.SelectedTab == slavePage && tbSFilter != null) { tbSFilter.Focus(); tbSFilter.SelectAll(); return true; }
                    tabs.SelectedIndex = 0; tbFilter.Focus(); tbFilter.SelectAll(); return true;
            }
            // în casetele de text (filtru, interval…) Ctrl+Z / Ctrl+V / Ctrl+A rămân ale casetei
            bool inText = ActiveControl is TextBoxBase || ActiveControl is NumericUpDown || (ActiveControl != null && ActiveControl.Parent is NumericUpDown);
            // B11: în Slave, aceleași scurtături ca în Citire / scriere
            if (tabs.SelectedTab == slavePage && gridSlave != null && !gridSlave.IsCurrentCellInEditMode)
                switch (k)
                {
                    case Keys.Control | Keys.Z: if (inText) return false; SlaveUndo(); return true;
                    case Keys.Control | Keys.Y: case Keys.Control | Keys.Shift | Keys.Z: if (inText) return false; SlaveRedo(); return true;
                    case Keys.Control | Keys.N: SlaveAdd(); return true;
                }
            if (!readTab || grid.IsCurrentCellInEditMode) return false;
            switch (k)
            {
                case Keys.Control | Keys.N: AddTags(); return true;
                case Keys.Control | Keys.Z: if (inText) return false; Undo(); return true;
                case Keys.Control | Keys.Y: case Keys.Control | Keys.Shift | Keys.Z: if (inText) return false; Redo(); return true;
                case Keys.Control | Keys.Oemplus: case Keys.Control | Keys.Add: Zoom(+1); return true;
                case Keys.Control | Keys.OemMinus: case Keys.Control | Keys.Subtract: Zoom(-1); return true;
                case Keys.Control | Keys.D0: case Keys.Control | Keys.NumPad0: Zoom(0); return true;
            }
            if (!grid.ContainsFocus) return false;
            switch (k)
            {
                case Keys.Insert: AddTags(); return true;
                case Keys.Control | Keys.D: DuplicateSelected(); return true;
                case Keys.Control | Keys.A: SelectAllVisible(); return true;
                case Keys.Control | Keys.V: PasteFromClipboard(); return true;
            }
            return false;
        }

        void SelectAllVisible()
        {
            fillingGrid = true;
            foreach (DataGridViewRow r in grid.Rows) r.Selected = r.Visible && r.Tag is ModbusScanner.Tag;
            fillingGrid = false;
            int n = grid.SelectedRows.Count;
            if (n > 1) Notify(n + " rânduri selectate", Lv.Info, false);
        }

        // ---------- mărime text în tabel (Ctrl + rotița, Ctrl+plus / minus / 0) ----------

        float zoom = 1f;

        void Zoom(int dir)
        {
            float z = dir == 0 ? 1f : zoom * (dir > 0 ? 1.1f : 1 / 1.1f);
            z = Math.Max(0.7f, Math.Min(2.2f, z));
            if (Math.Abs(z - 1f) < 0.04f) z = 1f;
            ApplyZoom(z, true);
            Notify("Mărime text în tabel: " + (int)Math.Round(zoom * 100) + "%  (Ctrl+0 = normal)", Lv.Info, false);
        }

        // scaleWidths: la Ctrl+rotița lățimile cresc odată cu textul; la pornire lățimile salvate sunt deja cele bune
        void ApplyZoom(float z, bool scaleWidths = false)
        {
            float k = z / zoom;
            zoom = z;
            if (scaleWidths && Math.Abs(k - 1f) > 0.001f)
                foreach (DataGridViewColumn c in grid.Columns) c.Width = Math.Max(c.MinimumWidth, (int)Math.Round(c.Width * k));
            grid.DefaultCellStyle.Font = new Font("Segoe UI", 9.5f * z);
            grid.Columns[ColValue].DefaultCellStyle.Font = new Font("Consolas", 11f * z, FontStyle.Bold);
            foreach (int c in new[] { ColRaw, ColMin, ColMax }) grid.Columns[c].DefaultCellStyle.Font = new Font("Consolas", 9.75f * z);
            ApplyRowHeight();
        }

        // ---------- fereastra ținută minte ----------

        void SaveWindowSettings(Dictionary<string, string> d)
        {
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            var ci = CultureInfo.InvariantCulture;
            d["win"] = b.X.ToString(ci) + "," + b.Y.ToString(ci) + "," + b.Width.ToString(ci) + "," + b.Height.ToString(ci) + "," + (WindowState == FormWindowState.Maximized ? "1" : "0");
            d["tab"] = tabs.SelectedIndex.ToString(ci);
            d["grid.zoom"] = zoom.ToString("R", ci);
            d["plc.model"] = AddrSync.PlcIndex.ToString(ci);
            d["skipdead"] = chkSkipDead.Checked ? "1" : "0";
            d["highlight"] = highlightChanges ? "1" : "0";
        }

        void LoadWindowSettings(Dictionary<string, string> d)
        {
            string v;
            if (d.TryGetValue("win", out v))
            {
                var p = v.Split(',');
                int x, y, w, h;
                if (p.Length >= 5 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out w) && int.TryParse(p[3], out h) && w >= 600 && h >= 400)
                {
                    var r = new Rectangle(x, y, w, h);
                    bool visible = false;
                    foreach (var sc in Screen.AllScreens) if (sc.WorkingArea.IntersectsWith(new Rectangle(x + 40, y + 10, 200, 40))) visible = true;
                    if (visible) { StartPosition = FormStartPosition.Manual; Bounds = r; }
                    if (p[4] == "1") WindowState = FormWindowState.Maximized;
                }
            }
            int ti;
            if (d.TryGetValue("tab", out v) && int.TryParse(v, out ti) && ti >= 0 && ti < tabs.TabCount) tabs.SelectedIndex = ti;
            float z;
            if (d.TryGetValue("grid.zoom", out v) && float.TryParse(v, System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out z) && z >= 0.7f && z <= 2.2f && Math.Abs(z - 1f) > 0.01f) ApplyZoom(z);
            if (d.TryGetValue("plc.model", out v) && int.TryParse(v, out ti) && Plc.Get(ti) != null) AddrSync.PlcIndex = ti;
            if (d.TryGetValue("skipdead", out v)) chkSkipDead.Checked = v != "0";
            if (d.TryGetValue("highlight", out v)) highlightChanges = v != "0";
        }
    }
}
