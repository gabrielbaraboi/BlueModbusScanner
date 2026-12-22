using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Appearance (1.10, BlueNote colours in 1.11): tables, buttons, separators, white background (the dark theme was removed in 1.10.2)
    public partial class MainForm
    {
        readonly List<Control> toolbarSeparators = new List<Control>();

        // called at the end of the window construction, after all tabs exist
        void SetupLook()
        {
            // 7: white work area (the top and bottom bars stay grey)
            foreach (TabPage p in tabs.TabPages) { p.UseVisualStyleBackColor = false; p.BackColor = Color.White; }

            // 1, 2, 3, 5: tables
            Theme.NoScale(grid);   // the column widths of Read / write already include the scaling
            grid.Columns[ColUnit].DefaultCellStyle.ForeColor = Color.FromArgb(105, 105, 105);   // 5: the unit in grey, next to the value
            foreach (var g in new[] { grid, gridSlave, gridRs, gridScan })
            {
                if (g == null) continue;
                Theme.StyleGrid(g);
                foreach (DataGridViewColumn c in g.Columns)
                {
                    var cc = c as DataGridViewComboBoxColumn;
                    if (cc == null) continue;
                    // the ▾ arrow only on the cell being edited, not on every row
                    cc.DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton;
                    cc.DisplayStyleForCurrentCellOnly = true;
                    cc.FlatStyle = FlatStyle.Flat;
                }
            }
            grid.RowHeadersWidth = Theme.S(18);
            grid.CellPainting += PaintStatusCell;
            grid.RowPostPaint += PaintRowBar;

            // 4: the main action is solid
            Theme.MarkPrimary(btnPoll, Theme.Go);
            Theme.MarkPrimary(btnConnect, Theme.Blue);
            Theme.MarkPrimary(btnTOpen, Theme.Blue);
            Theme.MarkPrimary(btnSStart, Theme.Go);
            Theme.MarkPrimary(btnLog, Theme.Go);
            Theme.MarkPrimary(btnScan, Theme.Go);
            Theme.MarkPrimary(btnIpScan, Theme.Go);
            Theme.MarkPrimary(btnRsStart, Theme.Go);

            // 6: button groups in the Read / write bar: reading | rows | list | import / export
            AddToolbarSeparator(btnReadOnce, true);
            AddToolbarSeparator(btnOpenList, false);
            foreach (Control c in btnOpenList.Parent.Controls)
                if (c is Button && c.Text.StartsWith("Import")) { AddToolbarSeparator(c, false); break; }
            btnAdd.Margin = new Padding(3, btnAdd.Margin.Top, 3, btnAdd.Margin.Bottom);
            btnOpenList.Margin = new Padding(3, btnOpenList.Margin.Top, 3, btnOpenList.Margin.Bottom);

            // the TabControl border (light, visible especially on the dark theme) is hidden: only the page remains
            tabs.Resize += (s, e) => ClipTabs();
            tabs.SelectedIndexChanged += (s, e) => ClipTabs();
            ClipTabs();

        }

        void ClipTabs()
        {
            try
            {
                var r = tabs.DisplayRectangle;
                if (r.Width <= 0 || r.Height <= 0) return;
                var old = tabs.Region;
                tabs.Region = new Region(r);
                if (old != null) old.Dispose();
            }
            catch { }
        }

        // a thin vertical line before or after a button in the bar
        void AddToolbarSeparator(Control near, bool after)
        {
            var bar = near.Parent;
            if (bar == null) return;
            var sep = new Panel { Width = 1, Height = Theme.S(22), Margin = new Padding(Theme.S(8), Theme.S(5), Theme.S(8), 0), BackColor = Theme.Line, Tag = "separator" };
            bar.Controls.Add(sep);
            int i = bar.Controls.GetChildIndex(near);
            bar.Controls.SetChildIndex(sep, after ? i + 1 : i);
            toolbarSeparators.Add(sep);
            Theme.NoScale(sep);
        }

        internal void SaveSettingsNow() { SaveSettings(); }

        void SaveLookSettings(Dictionary<string, string> d)
        {
            if (Theme.DpiAwareOff) d["ui.dpi"] = "0";
            d[Lang.Setting] = Lang.Chosen;
        }

        // ---------- 3: the state of each row ----------
        // instead of a whole pink row: a coloured bar on the left and a dot in the Status column

        Color RowStateColor(Tag t)
        {
            if (t == null) return Color.Empty;
            if (t.Paused) return Theme.StatusOff;
            if (t.Error) return Theme.StatusErr;
            if (Limits.State(t) != 0) return LimitColor;
            if (t.HasValue) return Theme.StatusOk;
            return Color.Empty;
        }

        void PaintRowBar(object sender, DataGridViewRowPostPaintEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count) return;
            var t = grid.Rows[e.RowIndex].Tag as Tag;
            if (t == null) return;
            int x = e.RowBounds.Left;
            bool on = t.Paused || t.Error || Limits.State(t) != 0;
            var col = on ? RowStateColor(t) : Color.Empty;
            if (e.Graphics.ClipBounds.Left <= x + 1) t.BarShown = on ? col.ToArgb() : 0;   // being drawn now, not just a cell of the row
            if (!on) return;
            using (var b = new SolidBrush(col)) e.Graphics.FillRectangle(b, x, e.RowBounds.Top, Theme.S(4), e.RowBounds.Height - 1);
        }

        void PaintStatusCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != ColStatus) return;
            var t = grid.Rows[e.RowIndex].Tag as Tag;
            var dot = RowStateColor(t);
            if (dot.IsEmpty) return;
            e.PaintBackground(e.CellBounds, true);
            int d = Theme.S(8);
            var g = e.Graphics;
            var old = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(dot)) g.FillEllipse(b, e.CellBounds.Left + Theme.S(6), e.CellBounds.Top + (e.CellBounds.Height - d) / 2, d, d);
            g.SmoothingMode = old;
            bool sel = (e.State & DataGridViewElementStates.Selected) != 0;
            var fore = sel ? e.CellStyle.SelectionForeColor : e.CellStyle.ForeColor;
            var r = new Rectangle(e.CellBounds.Left + Theme.S(19), e.CellBounds.Top, Math.Max(1, e.CellBounds.Width - Theme.S(21)), e.CellBounds.Height);
            TextRenderer.DrawText(g, Convert.ToString(e.FormattedValue), e.CellStyle.Font, r, fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            e.Handled = true;
        }
    }
}
