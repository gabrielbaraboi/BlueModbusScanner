using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    public partial class MainForm
    {
        ContextMenuStrip gridMenu, headerMenu;

        void SetupGridMenus()
        {
            gridMenu = new ContextMenuStrip();
            var miUndo = new ToolStripMenuItem(Lang.T("Undo"), null, (s, e) => Undo()) { ShortcutKeyDisplayString = "Ctrl+Z" };
            var miRedo = new ToolStripMenuItem(Lang.T("Redo"), null, (s, e) => Redo()) { ShortcutKeyDisplayString = "Ctrl+Y" };
            gridMenu.Items.Add(miUndo); gridMenu.Items.Add(miRedo);
            gridMenu.Items.Add(new ToolStripSeparator());
            var miDecode = new ToolStripMenuItem(Lang.T("Interpret the value read"));
            gridMenu.Items.Add(miDecode);
            var miFind = new ToolStripMenuItem(Lang.T("Find the type from the value…"), null, (s, e) => ShowTypeFinder());
            gridMenu.Items.Add(miFind);
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add(Lang.T("Copy raw (HEX)"), null, (s, e) => CopyTags(t => t.RawText));
            gridMenu.Items.Add(Lang.T("Copy value"), null, (s, e) => CopyTags(t => t.HasValue ? t.ValueText : ""));
            gridMenu.Items.Add(Lang.T("Copy row (name, address, value, unit, raw)"), null, (s, e) => CopyTags(t =>
                t.Name + "\t" + t.Slave + "\t" + AreaInfo.Short(t.Area) + "\t" + t.Address + "\t" + Ui.Modicon(t.Area, t.Address) + "\t" + Codec.Name(t.Type) + "\t" + (t.HasValue ? t.ValueText : "") + "\t" + t.Unit + "\t" + t.RawText));
            gridMenu.Items.Add(Lang.T("Copy the whole table"), null, (s, e) => CopyAllTags());
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add(Lang.T("Send the raw data to the HEX converter"), null, (s, e) =>
            {
                var sb = new StringBuilder();
                foreach (var t in SelectedTags()) if (t.RawText.Length > 0) sb.Append(t.RawText).Append(' ');
                if (sb.Length > 0) SendToHex(sb.ToString().Trim());
            });
            var miWhy = new ToolStripMenuItem(Lang.T("Why doesn't it work?…"), null, (s, e) => ShowWhy(null));
            gridMenu.Items.Insert(0, miWhy);
            var miWrite = new ToolStripMenuItem(Lang.T("Write…"), null, (s, e) => { var t = SelectedTag(); if (t != null && client != null) OpenWrite(t); }) { ShortcutKeyDisplayString = "Ctrl+Enter" };
            gridMenu.Items.Add(miWrite);
            var miRecipe = new ToolStripMenuItem(Lang.T("Write list with the selected rows…"), null, (s, e) => ShowRecipe(SelectedTags()));
            gridMenu.Items.Add(miRecipe);
            var miToggle = new ToolStripMenuItem(Lang.T("Toggle coil (ON ↔ OFF)"), null, (s, e) => ToggleCoils());
            gridMenu.Items.Add(miToggle);
            var miReadNow = new ToolStripMenuItem(Lang.T("Read the selected rows now"), null, (s, e) => ReadSelectedNow());
            gridMenu.Items.Add(miReadNow);
            var miIdent = new ToolStripMenuItem(Lang.T("Identify the device (FC43)…"), null, (s, e) => IdentifySelected());
            gridMenu.Items.Add(miIdent);
            var miPause = new ToolStripMenuItem(Lang.T("Pause reading"), null, (s, e) => SetPaused(true));
            var miResume = new ToolStripMenuItem(Lang.T("Resume reading"), null, (s, e) => SetPaused(false));
            gridMenu.Items.Add(miPause); gridMenu.Items.Add(miResume);
            gridMenu.Items.Add(Lang.T("Reset min / max"), null, (s, e) => { foreach (var t in SelectedTags()) t.ResetMinMax(); Notify(Lang.T("Min / max reset")); });
            gridMenu.Items.Add(new ToolStripSeparator());
            var miSet = BuildSelectionMenu();
            gridMenu.Items.Add(miSet);
            gridMenu.Items.Add(new ToolStripMenuItem(Lang.T("Duplicate for other slave IDs…"), null, (s, e) => DuplicateSelected()) { ShortcutKeyDisplayString = "Ctrl+D" });
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add(new ToolStripMenuItem(Lang.T("Delete the selected rows"), null, (s, e) => DeleteSelected()) { ShortcutKeyDisplayString = "Del" });
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add(BuildGroupMenu());   // 1.16
            // C3: the chosen values, in large digits, in a separate window
            gridMenu.Items.Add(new ToolStripMenuItem(Lang.T("Large display (selected rows)…"), null, (s, e) => ShowBigDisplay()) { ShortcutKeyDisplayString = "F11" });
            gridMenu.Items.Add(BuildLookMenu());   // 1.17
            // A12: choosing columns, reachable without right-clicking the header
            gridMenu.Items.Add(Lang.T("Columns…"), null, (s, e) => BeginInvoke((Action)(() => headerMenu.Show(Cursor.Position))));
            gridMenu.Opening += (s, e) =>
            {
                var sel = SelectedTags();
                int n = sel.Count;
                miWrite.Enabled = client != null;
                miSet.Text = n > 1 ? Lang.T("Set on the ") + n + Lang.T(" selected rows") : Lang.T("Set on the selected row");
                miUndo.Text = UndoText != null ? Lang.T("Undo: ") + UndoText : Lang.T("Undo");
                miUndo.Enabled = UndoText != null;
                miRedo.Text = RedoText != null ? Lang.T("Redo: ") + RedoText : Lang.T("Redo");
                miRedo.Enabled = RedoText != null;
                bool anyCoil = false, anyPaused = false, anyActive = false;
                foreach (var t in sel) { if (t.Area == Area.Coil) anyCoil = true; if (t.Paused) anyPaused = true; else anyActive = true; }
                miToggle.Visible = anyCoil;
                miToggle.Enabled = client != null;
                miIdent.Enabled = client != null && n > 0;
                miReadNow.Enabled = client != null && n > 0;
                miPause.Visible = anyActive; miResume.Visible = anyPaused;
                miWhy.Visible = n >= 1 && sel[0].Error && !sel[0].Paused;
                miFind.Enabled = n == 1 && !AreaInfo.IsBit(sel[0].Area);
                FillDecodeMenu(miDecode, n == 1 ? sel[0] : null);
            };
            grid.ContextMenuStrip = gridMenu;

            // right-click on an unselected row selects it (as in Explorer)
            grid.CellMouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
                var r = grid.Rows[e.RowIndex];
                if (!r.Selected)
                {
                    grid.ClearSelection();
                    r.Selected = true;
                    if (e.ColumnIndex >= 0) grid.CurrentCell = r.Cells[e.ColumnIndex];
                }
            };

            // right-click on the header: choose the columns (in screen order)
            headerMenu = new ContextMenuStrip();
            var cols = new List<DataGridViewColumn>();
            foreach (DataGridViewColumn c in grid.Columns) cols.Add(c);
            cols.Sort((a, b) => a.DisplayIndex.CompareTo(b.DisplayIndex));
            foreach (var dc in cols)
            {
                int c = dc.Index;
                if (c == ColName || c == ColValue || c == ColDiff) continue;   // “Since snapshot” appears by itself
                int col = c;
                var it = new ToolStripMenuItem(c == ColChart ? Lang.T("Chart") : grid.Columns[c].HeaderText) { Checked = grid.Columns[c].Visible, CheckOnClick = true };
                it.CheckedChanged += (s, e) => { grid.Columns[col].Visible = it.Checked; };
                it.Tag = col;
                headerMenu.Items.Add(it);
            }
            headerMenu.Items.Add(new ToolStripSeparator());
            var miModel = new ToolStripMenuItem(Lang.T("PLC model for “PLC address”"));
            headerMenu.Items.Add(miModel);
            headerMenu.Items.Add(BuildLookMenu());   // 1.17: and “Highlight values that change”
            headerMenu.Opening += (s, e) =>
            {
                miModel.DropDownItems.Clear();
                for (int i = -1; i < Plc.Models.Count; i++)
                {
                    int idx = i;
                    var m = new ToolStripMenuItem(i < 0 ? Lang.T("— no PLC —") : Plc.Models[i].Name) { Checked = AddrSync.PlcIndex == i };
                    m.Click += (s2, e2) =>
                    {
                        AddrSync.PlcIndex = idx;
                        if (idx >= 0 && !grid.Columns[ColPlc].Visible) SetColumnVisible(ColPlc, true);
                        RebuildKeepSelection(SelectedTags());
                        Notify(idx < 0 ? Lang.T("No PLC model") : Lang.T("The “PLC address” column shows addresses for ") + Plc.Models[idx].Short);
                    };
                    miModel.DropDownItems.Add(m);
                }
            };
            headerMenu.Items.Add(new ToolStripSeparator());
            headerMenu.Items.Add(Lang.T("Show all columns"), null, (s, e) => { foreach (ToolStripItem i in headerMenu.Items) { var m = i as ToolStripMenuItem; if (m != null && m.Tag is int) m.Checked = true; } });
            headerMenu.Items.Add(new ToolStripSeparator());
            headerMenu.Items.Add(Lang.T("Fit widths to contents"), null, (s, e) => FitGridWidths());
            headerMenu.Items.Add(Lang.T("Default widths"), null, (s, e) => DefaultGridWidths());
            grid.ColumnHeaderMouseClick += (s, e) => { if (e.Button == MouseButtons.Right) headerMenu.Show(Cursor.Position); };
        }

        List<Tag> SelectedTags()
        {
            var l = new List<Tag>();
            foreach (DataGridViewRow r in grid.SelectedRows) { var t = r.Tag as Tag; if (t != null && r.Visible) l.Add(t); }
            if (l.Count == 0 && grid.CurrentRow != null && grid.CurrentRow.Visible) { var t = SelectedTag(); if (t != null) l.Add(t); }
            // in table order
            l.Sort((a, b) => IndexOfTag(a).CompareTo(IndexOfTag(b)));
            return l;
        }

        int IndexOfTag(Tag t)
        {
            foreach (DataGridViewRow r in grid.Rows) if (r.Tag == t) return r.Index;
            return -1;
        }

        void CopyTags(Func<Tag, string> f)
        {
            var sel = SelectedTags();
            if (sel.Count == 0) return;
            var parts = new List<string>();
            foreach (var t in sel) parts.Add(f(t));
            var text = string.Join("\r\n", parts.ToArray());
            if (text.Length == 0) return;
            try { Clipboard.SetText(text); } catch { }
        }

        void CopyAllTags()
        {
            var sb = new StringBuilder(Lang.T("Name\tSlave\tArea\tAddress\tModicon\tType\tOrder\tScale\tValue\tUnit\tRaw (hex)\tStatus\r\n"));
            var arr = VisibleTags();   // with a filter: only what is visible
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var t in arr)
                sb.Append(t.Name).Append('\t').Append(t.Slave).Append('\t').Append(AreaInfo.Short(t.Area)).Append('\t').Append(t.Address).Append('\t')
                  .Append(Ui.Modicon(t.Area, t.Address)).Append('\t').Append(Codec.Name(t.Type)).Append('\t').Append(Codec.OrderLabel(t.Type, t.Order)).Append('\t')
                  .Append(t.Scale.ToString("R", ci)).Append('\t').Append(t.HasValue ? t.ValueText : "").Append('\t').Append(t.Unit).Append('\t')
                  .Append(t.RawText).Append('\t').Append(t.Status).Append("\r\n");
            try { Clipboard.SetText(sb.ToString()); Notify(Lang.T("Copied: ") + arr.Count + Lang.T(" rows (they paste directly into Excel)")); } catch { }
        }

        string HiddenGridColumns()
        {
            var l = new List<string>();
            for (int c = 0; c < grid.Columns.Count; c++) if (!grid.Columns[c].Visible) l.Add(c.ToString());
            return string.Join(",", l.ToArray());
        }

        // Widths are in pixels; on screens with 125% / 150% scaling the font grows, so they are multiplied by the DPI factor.
        static float DpiScale()
        {
            return Theme.Dpi;   // the same scaling as the rest of the window (set at start)
        }

        int TextW(string sample, System.Drawing.Font f)
        {
            return TextRenderer.MeasureText(sample, f).Width + 16;
        }

        void DefaultGridWidths()
        {
            float k = DpiScale();
            int[] w = { 66, 180, 48, 92, 62, 70, 90, 86, 0, 52, 70, 64, 160, 64, 90, 90, 110, 0, 150, 90, 170, 110, 90, 168 };
            for (int c = 0; c < w.Length && c < grid.Columns.Count; c++) if (w[c] > 0) grid.Columns[c].Width = Math.Max(grid.Columns[c].MinimumWidth, (int)(w[c] * k));
            var f = grid.DefaultCellStyle.Font ?? grid.Font;
            grid.Columns[ColTime].Width = Math.Max((int)(72 * k), TextW("00:00:00", f));
            grid.Columns[ColOrder].Width = Math.Max((int)(66 * k), TextW("ABCDEFGH", f) + (int)(26 * k));
            grid.Columns[ColValue].Width = Math.Max(grid.Columns[ColValue].Width, TextW("-1234567.890", grid.Columns[ColValue].DefaultCellStyle.Font ?? f));
        }

        void FitGridWidths()
        {
            grid.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.AllCells);
            float k = DpiScale();
            foreach (DataGridViewColumn c in grid.Columns)
            {
                if (c is DataGridViewComboBoxColumn) c.Width += (int)(18 * k);   // room for the list arrow
                if (c.Width > 400 * k) c.Width = (int)(400 * k);
            }
        }

        string GridWidths()
        {
            var l = new List<string>();
            // widths “at 100 %”: the same columns on a screen with another scaling
            foreach (DataGridViewColumn c in grid.Columns) l.Add(((int)Math.Round(c.Width / Theme.Dpi)).ToString());
            return string.Join(",", l.ToArray());
        }

        // fromV17: widths come from the old settings (12 columns, another order); fromV18: 17 columns, no Decimals
        void ApplyGridWidths(string csv, bool fromV17 = false, bool fromV18 = false, bool fromV184 = false)
        {
            var p = csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != (fromV17 ? ColFromV17.Length : fromV18 ? ColCount5 - 2 : fromV184 ? ColCount5 - 1 : p.Length >= ColCount5 && p.Length < grid.Columns.Count ? p.Length : grid.Columns.Count)) return;   // new columns are at the end
            for (int i = 0; i < p.Length; i++)
            {
                int w, c = fromV17 ? ColFromV17[i] : fromV18 ? ColFromV18(i) : fromV184 ? ColFromV184(i) : i;
                if (int.TryParse(p[i], out w) && w >= 20 && w <= 3000) grid.Columns[c].Width = Math.Max(grid.Columns[c].MinimumWidth, (int)Math.Round(w * Theme.Dpi));
            }
        }

        void SetColumnVisible(int col, bool on)
        {
            foreach (ToolStripItem i in headerMenu.Items)
            {
                var m = i as ToolStripMenuItem;
                if (m != null && m.Tag is int && (int)m.Tag == col) { m.Checked = on; return; }
            }
            grid.Columns[col].Visible = on;
        }

        void ApplyHiddenGridColumns(string csv)
        {
            var hidden = new List<string>(csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            foreach (ToolStripItem i in headerMenu.Items)
            {
                var m = i as ToolStripMenuItem;
                if (m != null && m.Tag is int) m.Checked = !hidden.Contains(((int)m.Tag).ToString());
            }
        }
    }
}
