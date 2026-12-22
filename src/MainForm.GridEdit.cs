using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Ergonomics of the Read / write tab: editing several rows, sorting, “Chart” check for all,
    // duplicating to other IDs, keyboard shortcuts, remembered window.
    public partial class MainForm
    {
        List<Tag> multiEdit;            // the rows selected when a cell edit started
        List<Tag> pendingMulti;         // the selection at mouse down
        int sortCol = -1; bool sortDesc;
        Button btnOpenList;

        void SetupGridEditing()
        {
            foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.Programmatic;
            // minimum widths: the 8-letter label of 64 bits and the header with a check mark must fit
            var f = grid.DefaultCellStyle.Font ?? grid.Font;
            grid.Columns[ColOrder].MinimumWidth = TextW("ABCDEFGH", f) + 26;
            grid.Columns[ColChart].MinimumWidth = TextW(Lang.T("☑ Chart"), grid.ColumnHeadersDefaultCellStyle.Font ?? f) + 12;
            grid.Columns[ColValue].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColRaw].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColTime].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColChart].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColMin].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColMax].SortMode = DataGridViewColumnSortMode.NotSortable;
            foreach (int c in new[] { ColLimits, ColDiff, ColSpark, ColBits }) grid.Columns[c].SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns[ColChart].ToolTipText = Lang.T("Click the header: check / uncheck all rows for the chart");
            foreach (int c in new[] { ColName, ColSlave, ColArea, ColAddr, ColType, ColStatus })
                grid.Columns[c].ToolTipText = Lang.T("Click: sort by ") + grid.Columns[c].HeaderText.ToLowerInvariant() + Lang.T(" · right-click: choose columns");
            grid.Columns[ColMin].ToolTipText = grid.Columns[ColMax].ToolTipText = Lang.T("The lowest / highest value since start. Right-click the row → Reset min / max.");

            // With several rows selected, a changed cell (Slave, Area, Type, Order, Scale, Chart)
            // applies to all. The selection is remembered at mouse down, before the click reduces it to one row.
            grid.CellMouseDown += (s, e) =>
            {
                pendingMulti = null;
                // only for columns edited in one click (lists, check); for text, the click selects a single row, as usual
                if (e.Button != MouseButtons.Left || e.RowIndex < 0 || !ClickEdits(e.ColumnIndex)) return;
                if (Control.ModifierKeys != Keys.None) return;
                if (grid.SelectedRows.Count < 2 || !grid.Rows[e.RowIndex].Selected) return;
                pendingMulti = SelectedTags();
            };
            grid.CellMouseUp += (s, e) =>
            {
                var keep = pendingMulti;
                if (keep == null) return;
                // keep the selection visible while the value is being chosen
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
                    Notify(Lang.T("Connect to write a value to the device."), Lv.Warn, false);
                    return;
                }
                if (!MultiEditable(e.ColumnIndex)) return;
                var t = grid.Rows[e.RowIndex].Tag as Tag;
                if (pm != null && pm.Contains(t)) { multiEdit = pm; return; }
                if (grid.SelectedRows.Count < 2 || !grid.Rows[e.RowIndex].Selected) return;
                multiEdit = SelectedTags();
            };
            // in Value: editing shows the clean value (without the state label), selected – type right over it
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
                if (n > 1) Notify(n + Lang.T(" rows selected – what you change (F2) in Slave / Area / Type / Order / Scale / Unit / Chart applies to all (or right-click → Set…)"), Lv.Info, false);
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

        // “Chart” in the header shows the state: ☑ all, ☐ none, ◪ some
        void UpdateChartHeader()
        {
            if (grid == null) return;
            int on = 0, n = 0;
            lock (tagsLock) foreach (var t in tags) { n++; if (t.Chart) on++; }
            string h = n == 0 || on == 0 ? Lang.T("☐ Chart") : on == n ? Lang.T("☑ Chart") : Lang.T("◪ Chart");
            if (grid.Columns[ColChart].HeaderText != h) grid.Columns[ColChart].HeaderText = h;
        }

        void ToggleChartAll()
        {
            grid.EndEdit();
            // with a filter: only the displayed rows
            var list = VisibleTags();
            if (list.Count == 0) return;
            bool all = true;
            foreach (var t in list) if (!t.Chart) all = false;
            PushUndo(all ? Lang.T("Remove from chart") : Lang.T("Add to chart"));
            foreach (var t in list) t.Chart = !all;
            RefreshChartCells();
            string scope = FilterActive ? Lang.T(" displayed") : "";
            Notify(all ? Lang.T("All registers") + scope + Lang.T(" were removed from the chart") : Lang.T("All registers##2") + scope + Lang.T(" are on the chart"));
        }

        void ToggleChartSelected()
        {
            var sel = SelectedTags(); if (sel.Count == 0) return;
            bool v = !sel[0].Chart;
            PushUndo(v ? Lang.T("Add to chart") : Lang.T("Remove from chart"));
            foreach (var t in sel) t.Chart = v;
            RefreshChartCells();
        }

        void SetChartSelected(bool v)
        {
            PushUndo(v ? Lang.T("Add to chart") : Lang.T("Remove from chart"));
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

        // ---------- sorting ----------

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
            PushUndo(Lang.T("Sorted by ") + ColumnTitle(col));
            lock (tagsLock)
            {
                // stable sort: ties keep the previous order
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

        // “Current L2” < “Current L10”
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

        // ---------- the “Set on the selection” menu ----------

        ToolStripMenuItem BuildSelectionMenu()
        {
            var root = new ToolStripMenuItem(Lang.T("Set on the selected rows"));
            root.DropDownItems.Add("Slave ID…", null, (s, e) =>
            {
                var sel = SelectedTags(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, "Slave ID", Lang.T("Slave ID for ") + sel.Count + Lang.T(" rows (1–247):"), sel[0].Slave.ToString(CultureInfo.InvariantCulture),
                    x => { byte bb; return byte.TryParse(x.Trim(), out bb) ? null : Lang.T("Slave ID: a number 1…247 (0 = broadcast, 248…255 reserved)."); });
                byte b; if (v == null || !byte.TryParse(v.Trim(), out b)) return;
                ApplyToSelection(ColSlave, b.ToString(CultureInfo.InvariantCulture));
            });
            var area = new ToolStripMenuItem(Lang.T("Area"));
            foreach (var a in AreaInfo.All) { var aa = a; area.DropDownItems.Add(AreaInfo.Short(a) + "  –  " + AreaInfo.Name(a), null, (s, e) => ApplyToSelection(ColArea, AreaInfo.Short(aa))); }
            root.DropDownItems.Add(area);
            var type = new ToolStripMenuItem(Lang.T("Data type"));
            foreach (var x in Codec.RegisterTypes) { var xx = x; type.DropDownItems.Add(Codec.Name(x), null, (s, e) => ApplyToSelection(ColType, Codec.Name(xx))); }
            root.DropDownItems.Add(type);
            var order = new ToolStripMenuItem(Lang.T("Byte order"));
            root.DropDownItems.Add(order);
            root.DropDownItems.Add(Lang.T("Scale…"), null, (s, e) =>
            {
                var sel = SelectedTags(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, Lang.T("Scale"), Lang.T("Scale for ") + sel.Count + Lang.T(" rows: a factor (0.1, /10) or a range raw → value (0…27648 → 0…10):"), Scaling.Show(sel[0]),
                    x => { double dd, oo; string rr; return Scaling.TryParse(x, out dd, out oo, out rr) ? null : Scaling.Help; });
                if (v != null) ApplyToSelection(ColScale, v);
            });
            root.DropDownItems.Add(Lang.T("Unit…"), null, (s, e) =>
            {
                var sel = SelectedTags(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, Lang.T("Unit"), Lang.T("Unit for ") + sel.Count + Lang.T(" rows (e.g. V, A, kWh, °C) or states (e.g. 0=Off, 1=On, 2=Fault):"), sel[0].Unit);
                if (v != null) ApplyToSelection(ColUnit, v.Trim());
            });
            root.DropDownItems.Add(Lang.T("Reading interval…"), null, (s, e) =>
            {
                var sel = SelectedTags(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, Lang.T("Reading interval"), Lang.T("How often to read the ") + sel.Count + Lang.T(" rows: auto (every cycle) or e.g. 10 s, 60 s, 5 min.\nUseful for meters and temperatures: the cycle stays fast for the rest."), IntervalText(sel[0].IntervalMs),
                    x => { int ms; return TryParseInterval(x, out ms) ? null : Lang.T("Interval: auto, or a time such as 500 ms, 10 s, 60 s, 5 min."); });
                if (v == null) return;
                SetColumnVisible(ColInterval, true);
                ApplyToSelection(ColInterval, v);
            });
            root.DropDownItems.Add(Lang.T("Limits…"), null, (s, e) => AskLimits());
            root.DropDownItems.Add(Lang.T("Group…"), null, (s, e) => AskGroup());
            root.DropDownItems.Add(Lang.T("Bit names…"), null, (s, e) => EditBitNames());   // 1.17
            root.DropDownItems.Add(new ToolStripSeparator());
            root.DropDownItems.Add(Lang.T("Add to chart"), null, (s, e) => SetChartSelected(true));
            root.DropDownItems.Add(Lang.T("Remove from chart"), null, (s, e) => SetChartSelected(false));
            root.DropDownItems.Add(new ToolStripSeparator());
            root.DropDownItems.Add(Lang.T("Name with prefix…"), null, (s, e) =>
            {
                var sel = SelectedTags(); if (sel.Count == 0) return;
                var v = Ui.Prompt(this, Lang.T("Name prefix"), Lang.T("Text placed before the name on ") + sel.Count + Lang.T(" rows (e.g. “TG1 ”):"), "");
                if (string.IsNullOrEmpty(v)) return;
                PushUndo(Lang.T("Name prefix"));
                foreach (var t in sel) t.Name = v + t.Name;
                RebuildKeepSelection(sel); SyncChartSeries();
            });

            // the order depends on the types in the selection: only 16 bits → AB / BA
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
                    order.DropDownItems.Add(new ToolStripMenuItem(Lang.T("(on 16-bit rows: CDAB = AB, DCBA = BA)")) { Enabled = false });
            };
            return root;
        }

        void ApplyToSelection(int col, string value)
        {
            grid.EndEdit();
            var sel = SelectedTags(); if (sel.Count == 0) return;
            int skipped = 0;
            var step = CaptureUndo(Lang.T("Change ") + ColumnTitle(col) + Lang.T(" on ") + sel.Count + Lang.T(" rows"));
            foreach (var t in sel) if (!ApplyCell(t, col, value, value)) skipped++;
            if (skipped < sel.Count) PushUndoStep(step);
            RebuildKeepSelection(sel);
            if (col == ColChart || col == ColName) SyncChartSeries();
            Notify(grid.Columns[col].HeaderText + Lang.T(" changed on ") + (sel.Count - skipped) + Lang.T(" rows") + (skipped > 0 ? " (" + skipped + Lang.T(" did not fit, e.g. a register type on a coil)") : ""), skipped > 0 ? Lv.Warn : Lv.Ok);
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

        // ---------- duplicating to other IDs / addresses ----------

        void DuplicateSelected()
        {
            var sel = SelectedTags(); if (sel.Count == 0) return;
            using (var f = new AppForm { Text = Lang.T("Duplicate rows"), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Font = new Font("Segoe UI", 9.5f), AutoScaleMode = AutoScaleMode.Dpi })
            {
                var t = Ui.Form2Col();
                var tbIds = new TextBox { Width = 160, Text = (sel[0].Slave + 1).ToString(CultureInfo.InvariantCulture) };
                var nOff = new NumericUpDown { Minimum = -65535, Maximum = 65535, Value = 0, Width = 90 };
                var chkSuffix = new CheckBox { Text = Lang.T("Add “(ID n)” to the name"), AutoSize = true, Checked = true };
                Ui.Row(t, Lang.T("Copies for slave IDs:"), tbIds);
                Ui.Row(t, Lang.T("Address offset / copy:"), nOff);
                t.Controls.Add(chkSuffix); t.SetColumnSpan(chkSuffix, 2);
                var hint = new Label
                {
                    AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(360, 0), Margin = new Padding(0, 6, 0, 0),
                    Text = sel.Count + Lang.T(" rows selected. IDs: 2   or   2-10   or   3,5,7 – one copy per ID.\nThe offset is added to the address for each copy (0 = same addresses, e.g. identical analyzers).")
                };
                t.Controls.Add(hint); t.SetColumnSpan(hint, 2);
                var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0) };
                var ok = new Button { Text = Lang.T("Duplicate"), AutoSize = true, DialogResult = DialogResult.OK };
                var no = new Button { Text = Lang.T("Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
                btns.Controls.Add(no); btns.Controls.Add(ok);
                t.Controls.Add(btns); t.SetColumnSpan(btns, 2);
                f.Controls.Add(t);
                f.AcceptButton = ok; f.CancelButton = no;
                Ui.Fit(f, t);
                if (f.ShowDialog(this) != DialogResult.OK) return;

                var units = new bool[256]; bool any; string err;
                if (!ModbusSlave.ParseUnits(tbIds.Text, units, out any, out err) || any) { MessageBox.Show(this, err ?? Lang.T("Enter actual IDs (e.g. 2-10)."), AboutForm.AppName); return; }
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
                        var c = o.CloneDef();   // 1.16: the whole definition (also range, decimals, interval, limits), not just a part
                        c.Slave = (byte)id; c.Address = addr; c.Chart = false; c.Paused = false;
                        if (chkSuffix.Checked) c.Name = StripIdSuffix(o.Name) + " (ID " + id + ")";
                        added.Add(c);
                    }
                }
                if (added.Count == 0) return;
                PushUndo(Lang.T("Duplicate ") + added.Count + Lang.T(" rows"));
                lock (tagsLock) tags.AddRange(added);
                RebuildKeepSelection(added);
                if (added.Count > 0) try { grid.FirstDisplayedScrollingRowIndex = Math.Max(0, grid.Rows.Count - added.Count); } catch { }
                Notify(Lang.T("Added ##2") + added.Count + Lang.T(" rows (") + k + Lang.T(" copies)"));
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
            var v = Ui.Prompt(this, Lang.T("Limits"), Lang.T("Normal range for ") + Ui.Count(sel.Count, Lang.T("row"), Lang.T("rows")) + Lang.T(": e.g. 210…240, “min 210” or “max 50”. Empty = no limits.\nA value outside it is coloured and goes to History, with the time."), Limits.Show(sel[0]),
                x => { double a, b; return Limits.TryParse(x, out a, out b) ? null : Limits.Help; });
            if (v == null) return;
            if (v.Trim().Length > 0) SetColumnVisible(ColLimits, true);
            ApplyToSelection(ColLimits, v.Trim());
        }

        void AskGroup()
        {
            var sel = SelectedTags(); if (sel.Count == 0) return;
            var v = Ui.Prompt(this, Lang.T("Group"), Lang.T("Group for ") + Ui.Count(sel.Count, Lang.T("row"), Lang.T("rows")) + Lang.T(" (e.g. TG1, Chiller 2). Empty = no group:"), sel[0].Group);
            if (v != null) SetGroupOnSelection(v.Trim());
        }

        // ---------- shortcuts ----------

        bool HandleShortcut(Keys k)
        {
            bool readTab = tabs.SelectedIndex == 0;
            var ctrl = k & ~Keys.KeyCode; var key = k & Keys.KeyCode;
            if (ctrl == Keys.Control && key >= Keys.D1 && key <= Keys.D9) return NavTo(key - Keys.D1);
            if (ctrl == Keys.Control && key >= Keys.NumPad1 && key <= Keys.NumPad9) return NavTo(key - Keys.NumPad1);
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
            // in text boxes (filter, interval…) Ctrl+Z / Ctrl+V / Ctrl+A stay with the box
            bool inText = ActiveControl is TextBoxBase || ActiveControl is NumericUpDown || (ActiveControl != null && ActiveControl.Parent is NumericUpDown);
            // B11: in Slave, the same shortcuts as in Read / write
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
            if (n > 1) Notify(n + Lang.T(" selected rows"), Lv.Info, false);
        }

        // ---------- text size in the table (Ctrl + wheel, Ctrl+plus / minus / 0) ----------

        float zoom = 1f;

        void Zoom(int dir)
        {
            float z = dir == 0 ? 1f : zoom * (dir > 0 ? 1.1f : 1 / 1.1f);
            z = Math.Max(0.7f, Math.Min(2.2f, z));
            if (Math.Abs(z - 1f) < 0.04f) z = 1f;
            ApplyZoom(z, true);
            Notify(Lang.T("Text size in the table: ") + (int)Math.Round(zoom * 100) + "%  (Ctrl+0 = normal)", Lv.Info, false);
        }

        // scaleWidths: with Ctrl+wheel the widths grow with the text; at start the saved widths are already right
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

        // ---------- remembered window ----------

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
