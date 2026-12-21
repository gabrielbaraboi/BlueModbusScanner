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
            var miUndo = new ToolStripMenuItem("Anulează", null, (s, e) => Undo()) { ShortcutKeyDisplayString = "Ctrl+Z" };
            var miRedo = new ToolStripMenuItem("Refă", null, (s, e) => Redo()) { ShortcutKeyDisplayString = "Ctrl+Y" };
            gridMenu.Items.Add(miUndo); gridMenu.Items.Add(miRedo);
            gridMenu.Items.Add(new ToolStripSeparator());
            var miDecode = new ToolStripMenuItem("Interpretează valoarea citită");
            gridMenu.Items.Add(miDecode);
            var miFind = new ToolStripMenuItem("Găsește tipul după valoare…", null, (s, e) => ShowTypeFinder());
            gridMenu.Items.Add(miFind);
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add("Copiază brut (HEX)", null, (s, e) => CopyTags(t => t.RawText));
            gridMenu.Items.Add("Copiază valoarea", null, (s, e) => CopyTags(t => t.HasValue ? t.ValueText : ""));
            gridMenu.Items.Add("Copiază rândul (nume, adresă, valoare, unitate, brut)", null, (s, e) => CopyTags(t =>
                t.Name + "\t" + t.Slave + "\t" + AreaInfo.Short(t.Area) + "\t" + t.Address + "\t" + Ui.Modicon(t.Area, t.Address) + "\t" + Codec.Name(t.Type) + "\t" + (t.HasValue ? t.ValueText : "") + "\t" + t.Unit + "\t" + t.RawText));
            gridMenu.Items.Add("Copiază tot tabelul", null, (s, e) => CopyAllTags());
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add("Trimite brutul la Convertor HEX", null, (s, e) =>
            {
                var sb = new StringBuilder();
                foreach (var t in SelectedTags()) if (t.RawText.Length > 0) sb.Append(t.RawText).Append(' ');
                if (sb.Length > 0) SendToHex(sb.ToString().Trim());
            });
            var miWhy = new ToolStripMenuItem("De ce nu merge?…", null, (s, e) => ShowWhy(null));
            gridMenu.Items.Insert(0, miWhy);
            var miWrite = new ToolStripMenuItem("Scriere…", null, (s, e) => { var t = SelectedTag(); if (t != null && client != null) OpenWrite(t); }) { ShortcutKeyDisplayString = "Ctrl+Enter" };
            gridMenu.Items.Add(miWrite);
            var miRecipe = new ToolStripMenuItem("Listă de scrieri cu rândurile selectate…", null, (s, e) => ShowRecipe(SelectedTags()));
            gridMenu.Items.Add(miRecipe);
            var miToggle = new ToolStripMenuItem("Comută coil (ON ↔ OFF)", null, (s, e) => ToggleCoils());
            gridMenu.Items.Add(miToggle);
            var miReadNow = new ToolStripMenuItem("Citește acum rândurile selectate", null, (s, e) => ReadSelectedNow());
            gridMenu.Items.Add(miReadNow);
            var miIdent = new ToolStripMenuItem("Identifică aparatul (FC43)…", null, (s, e) => IdentifySelected());
            gridMenu.Items.Add(miIdent);
            var miPause = new ToolStripMenuItem("Pune pe pauză citirea", null, (s, e) => SetPaused(true));
            var miResume = new ToolStripMenuItem("Reia citirea", null, (s, e) => SetPaused(false));
            gridMenu.Items.Add(miPause); gridMenu.Items.Add(miResume);
            gridMenu.Items.Add("Resetează min / max", null, (s, e) => { foreach (var t in SelectedTags()) t.ResetMinMax(); Notify("Min / max resetat"); });
            gridMenu.Items.Add(new ToolStripSeparator());
            var miSet = BuildSelectionMenu();
            gridMenu.Items.Add(miSet);
            gridMenu.Items.Add(new ToolStripMenuItem("Duplică pentru alte slave ID-uri…", null, (s, e) => DuplicateSelected()) { ShortcutKeyDisplayString = "Ctrl+D" });
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add(new ToolStripMenuItem("Șterge rândurile selectate", null, (s, e) => DeleteSelected()) { ShortcutKeyDisplayString = "Del" });
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add(BuildGroupMenu());   // 1.16
            // C3: valorile alese, cu cifre mari, într-o fereastră separată
            gridMenu.Items.Add(new ToolStripMenuItem("Afișaj mare (rândurile selectate)…", null, (s, e) => ShowBigDisplay()) { ShortcutKeyDisplayString = "F11" });
            // A12: alegerea coloanelor, găsită și fără click dreapta pe antet
            gridMenu.Items.Add("Coloane…", null, (s, e) => BeginInvoke((Action)(() => headerMenu.Show(Cursor.Position))));
            gridMenu.Opening += (s, e) =>
            {
                var sel = SelectedTags();
                int n = sel.Count;
                miWrite.Enabled = client != null;
                miSet.Text = n > 1 ? "Setează pe cele " + n + " rânduri selectate" : "Setează pe rândul selectat";
                miUndo.Text = UndoText != null ? "Anulează: " + UndoText : "Anulează";
                miUndo.Enabled = UndoText != null;
                miRedo.Text = RedoText != null ? "Refă: " + RedoText : "Refă";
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

            // click dreapta pe un rand nesel. il selecteaza (ca in Explorer)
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

            // click dreapta pe antet: alegi coloanele (în ordinea de pe ecran)
            headerMenu = new ContextMenuStrip();
            var cols = new List<DataGridViewColumn>();
            foreach (DataGridViewColumn c in grid.Columns) cols.Add(c);
            cols.Sort((a, b) => a.DisplayIndex.CompareTo(b.DisplayIndex));
            foreach (var dc in cols)
            {
                int c = dc.Index;
                if (c == ColName || c == ColValue || c == ColDiff) continue;   // „Față de instantaneu” apare singură
                int col = c;
                var it = new ToolStripMenuItem(c == ColChart ? "Grafic" : grid.Columns[c].HeaderText) { Checked = grid.Columns[c].Visible, CheckOnClick = true };
                it.CheckedChanged += (s, e) => { grid.Columns[col].Visible = it.Checked; };
                it.Tag = col;
                headerMenu.Items.Add(it);
            }
            headerMenu.Items.Add(new ToolStripSeparator());
            var miModel = new ToolStripMenuItem("Model PLC pentru „Adresă PLC”");
            headerMenu.Items.Add(miModel);
            var miHl = new ToolStripMenuItem("Evidențiază valorile care se schimbă") { CheckOnClick = true };
            miHl.CheckedChanged += (s, e) => highlightChanges = miHl.Checked;
            headerMenu.Items.Add(miHl);
            headerMenu.Opening += (s, e) =>
            {
                miHl.Checked = highlightChanges;
                miModel.DropDownItems.Clear();
                for (int i = -1; i < Plc.Models.Count; i++)
                {
                    int idx = i;
                    var m = new ToolStripMenuItem(i < 0 ? "— fără PLC —" : Plc.Models[i].Name) { Checked = AddrSync.PlcIndex == i };
                    m.Click += (s2, e2) =>
                    {
                        AddrSync.PlcIndex = idx;
                        if (idx >= 0 && !grid.Columns[ColPlc].Visible) SetColumnVisible(ColPlc, true);
                        RebuildKeepSelection(SelectedTags());
                        Notify(idx < 0 ? "Fără model de PLC" : "Coloana „Adresă PLC” arată adresele pentru " + Plc.Models[idx].Short);
                    };
                    miModel.DropDownItems.Add(m);
                }
            };
            headerMenu.Items.Add(new ToolStripSeparator());
            headerMenu.Items.Add("Arată toate coloanele", null, (s, e) => { foreach (ToolStripItem i in headerMenu.Items) { var m = i as ToolStripMenuItem; if (m != null && m.Tag is int) m.Checked = true; } });
            headerMenu.Items.Add(new ToolStripSeparator());
            headerMenu.Items.Add("Potrivește lățimea după conținut", null, (s, e) => FitGridWidths());
            headerMenu.Items.Add("Lățimi implicite", null, (s, e) => DefaultGridWidths());
            grid.ColumnHeaderMouseClick += (s, e) => { if (e.Button == MouseButtons.Right) headerMenu.Show(Cursor.Position); };
        }

        List<Tag> SelectedTags()
        {
            var l = new List<Tag>();
            foreach (DataGridViewRow r in grid.SelectedRows) { var t = r.Tag as Tag; if (t != null && r.Visible) l.Add(t); }
            if (l.Count == 0 && grid.CurrentRow != null && grid.CurrentRow.Visible) { var t = SelectedTag(); if (t != null) l.Add(t); }
            // in ordinea din tabel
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
            var sb = new StringBuilder("Nume\tSlave\tZonă\tAdresă\tModicon\tTip\tOrdine\tScală\tValoare\tUnitate\tBrut (hex)\tStare\r\n");
            var arr = VisibleTags();   // cu filtru: doar ce se vede
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var t in arr)
                sb.Append(t.Name).Append('\t').Append(t.Slave).Append('\t').Append(AreaInfo.Short(t.Area)).Append('\t').Append(t.Address).Append('\t')
                  .Append(Ui.Modicon(t.Area, t.Address)).Append('\t').Append(Codec.Name(t.Type)).Append('\t').Append(Codec.OrderLabel(t.Type, t.Order)).Append('\t')
                  .Append(t.Scale.ToString("R", ci)).Append('\t').Append(t.HasValue ? t.ValueText : "").Append('\t').Append(t.Unit).Append('\t')
                  .Append(t.RawText).Append('\t').Append(t.Status).Append("\r\n");
            try { Clipboard.SetText(sb.ToString()); Notify("Copiat: " + arr.Count + " rânduri (se lipesc direct în Excel)"); } catch { }
        }

        string HiddenGridColumns()
        {
            var l = new List<string>();
            for (int c = 0; c < grid.Columns.Count; c++) if (!grid.Columns[c].Visible) l.Add(c.ToString());
            return string.Join(",", l.ToArray());
        }

        // Lățimile sunt în pixeli; pe ecrane cu scalare 125% / 150% fontul crește, deci le înmulțim cu factorul DPI.
        static float DpiScale()
        {
            return Theme.Dpi;   // aceeași scalare ca restul ferestrei (setată la pornire)
        }

        int TextW(string sample, System.Drawing.Font f)
        {
            return TextRenderer.MeasureText(sample, f).Width + 16;
        }

        void DefaultGridWidths()
        {
            float k = DpiScale();
            int[] w = { 66, 180, 48, 92, 62, 70, 90, 86, 0, 52, 70, 64, 160, 64, 90, 90, 110, 0, 150, 90, 170, 110, 90 };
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
                if (c is DataGridViewComboBoxColumn) c.Width += (int)(18 * k);   // loc pentru săgeata listei
                if (c.Width > 400 * k) c.Width = (int)(400 * k);
            }
        }

        string GridWidths()
        {
            var l = new List<string>();
            // lățimi „la 100 %”: aceleași coloane și pe un ecran cu altă scalare
            foreach (DataGridViewColumn c in grid.Columns) l.Add(((int)Math.Round(c.Width / Theme.Dpi)).ToString());
            return string.Join(",", l.ToArray());
        }

        // fromV17: lățimile vin din setările vechi (12 coloane, altă ordine); fromV18: 17 coloane, fără Zecimale
        void ApplyGridWidths(string csv, bool fromV17 = false, bool fromV18 = false, bool fromV184 = false)
        {
            var p = csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != (fromV17 ? ColFromV17.Length : fromV18 ? ColCount5 - 2 : fromV184 ? ColCount5 - 1 : p.Length == ColCount5 ? ColCount5 : grid.Columns.Count)) return;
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
