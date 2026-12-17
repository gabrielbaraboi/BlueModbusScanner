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
            gridMenu.Items.Add("Copiază brut (HEX)", null, (s, e) => CopyTags(t => t.RawText));
            gridMenu.Items.Add("Copiază valoarea", null, (s, e) => CopyTags(t => t.HasValue ? t.ValueText : ""));
            gridMenu.Items.Add("Copiază rândul (nume, adresă, valoare, brut)", null, (s, e) => CopyTags(t =>
                t.Name + "\t" + t.Slave + "\t" + AreaInfo.Short(t.Area) + "\t" + t.Address + "\t" + Codec.Name(t.Type) + "\t" + (t.HasValue ? t.ValueText : "") + "\t" + t.RawText));
            gridMenu.Items.Add("Copiază tot tabelul", null, (s, e) => CopyAllTags());
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add("Trimite brutul la Convertor HEX", null, (s, e) =>
            {
                var sb = new StringBuilder();
                foreach (var t in SelectedTags()) if (t.RawText.Length > 0) sb.Append(t.RawText).Append(' ');
                if (sb.Length > 0) SendToHex(sb.ToString().Trim());
            });
            var miWrite = new ToolStripMenuItem("Scriere…", null, (s, e) => { var t = SelectedTag(); if (t != null && client != null) OpenWrite(t); }) { ShortcutKeyDisplayString = "Ctrl+Enter" };
            gridMenu.Items.Add(miWrite);
            gridMenu.Items.Add(new ToolStripSeparator());
            var miSet = BuildSelectionMenu();
            gridMenu.Items.Add(miSet);
            gridMenu.Items.Add(new ToolStripMenuItem("Duplică pentru alte slave ID-uri…", null, (s, e) => DuplicateSelected()) { ShortcutKeyDisplayString = "Ctrl+D" });
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add(new ToolStripMenuItem("Șterge rândurile selectate", null, (s, e) => DeleteSelected()) { ShortcutKeyDisplayString = "Del" });
            gridMenu.Opening += (s, e) =>
            {
                miWrite.Enabled = client != null;
                int n = grid.SelectedRows.Count;
                miSet.Text = n > 1 ? "Setează pe cele " + n + " rânduri selectate" : "Setează pe rândul selectat";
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

            // click dreapta pe antet: alegi coloanele
            headerMenu = new ContextMenuStrip();
            for (int c = 0; c < grid.Columns.Count; c++)
            {
                if (c == ColName || c == ColValue) continue;
                int col = c;
                var it = new ToolStripMenuItem(grid.Columns[c].HeaderText) { Checked = true, CheckOnClick = true };
                it.CheckedChanged += (s, e) => { grid.Columns[col].Visible = it.Checked; };
                it.Tag = col;
                headerMenu.Items.Add(it);
            }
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
            foreach (DataGridViewRow r in grid.SelectedRows) { var t = r.Tag as Tag; if (t != null) l.Add(t); }
            if (l.Count == 0) { var t = SelectedTag(); if (t != null) l.Add(t); }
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
            var sb = new StringBuilder("Nume\tSlave\tZonă\tAdresă\tTip\tOrdine\tScală\tValoare\tBrut (hex)\tStare\r\n");
            Tag[] arr;
            lock (tagsLock) arr = tags.ToArray();
            foreach (var t in arr)
                sb.Append(t.Name).Append('\t').Append(t.Slave).Append('\t').Append(AreaInfo.Short(t.Area)).Append('\t').Append(t.Address).Append('\t')
                  .Append(Codec.Name(t.Type)).Append('\t').Append(t.Order).Append('\t').Append(t.Scale).Append('\t')
                  .Append(t.HasValue ? t.ValueText : "").Append('\t').Append(t.RawText).Append('\t').Append(t.Status).Append("\r\n");
            try { Clipboard.SetText(sb.ToString()); } catch { }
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
            try { using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1f, g.DpiX / 96f); }
            catch { return 1f; }
        }

        int TextW(string sample, System.Drawing.Font f)
        {
            return TextRenderer.MeasureText(sample, f).Width + 16;
        }

        void DefaultGridWidths()
        {
            float k = DpiScale();
            int[] w = { 66, 180, 48, 92, 62, 86, 0, 52, 160, 110, 0, 150 };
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
            foreach (DataGridViewColumn c in grid.Columns) l.Add(c.Width.ToString());
            return string.Join(",", l.ToArray());
        }

        void ApplyGridWidths(string csv)
        {
            var p = csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != grid.Columns.Count) return;
            for (int c = 0; c < p.Length; c++) { int w; if (int.TryParse(p[c], out w) && w >= 20 && w <= 3000) grid.Columns[c].Width = Math.Max(grid.Columns[c].MinimumWidth, w); }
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
