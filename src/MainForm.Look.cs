using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Aspectul (1.10): tabele, butoane, separatoare, fundal alb, temă închisă
    public partial class MainForm
    {
        readonly List<Control> toolbarSeparators = new List<Control>();

        // se cheamă la sfârșitul construcției ferestrei, după ce există toate tab-urile
        void SetupLook()
        {
            // 7: zona de lucru albă (barele de sus și de jos rămân gri)
            foreach (TabPage p in tabs.TabPages) { p.UseVisualStyleBackColor = false; p.BackColor = Color.White; }

            // 1, 2, 3, 5: tabelele
            Theme.NoScale(grid);   // lățimile coloanelor din Citire / scriere țin deja cont de scalare
            grid.Columns[ColUnit].DefaultCellStyle.ForeColor = Color.FromArgb(105, 105, 105);   // 5: unitatea în gri, lângă valoare
            foreach (var g in new[] { grid, gridSlave, gridRs, gridScan })
            {
                if (g == null) continue;
                Theme.StyleGrid(g);
                foreach (DataGridViewColumn c in g.Columns)
                {
                    var cc = c as DataGridViewComboBoxColumn;
                    if (cc == null) continue;
                    // săgeata ▾ doar pe celula în care lucrezi, nu pe fiecare rând
                    cc.DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton;
                    cc.DisplayStyleForCurrentCellOnly = true;
                    cc.FlatStyle = FlatStyle.Flat;
                }
            }
            grid.RowHeadersWidth = Theme.S(18);
            grid.CellPainting += PaintStatusCell;
            grid.RowPostPaint += PaintRowBar;

            // 4: acțiunea principală plină
            Theme.MarkPrimary(btnPoll, Theme.Go);
            Theme.MarkPrimary(btnConnect, Theme.Blue);
            Theme.MarkPrimary(btnTOpen, Theme.Blue);
            Theme.MarkPrimary(btnSStart, Theme.Go);
            Theme.MarkPrimary(btnLog, Theme.Go);
            Theme.MarkPrimary(btnScan, Theme.Go);
            Theme.MarkPrimary(btnIpScan, Theme.Go);
            Theme.MarkPrimary(btnRsStart, Theme.Go);

            // 6: grupuri de butoane în bara Citire / scriere: citire | rânduri | listă | import / export
            AddToolbarSeparator(btnReadOnce, true);
            AddToolbarSeparator(btnRows, true);
            AddToolbarSeparator(btnOpenList, false);
            foreach (Control c in btnOpenList.Parent.Controls)
                if (c is Button && c.Text.StartsWith("Import")) { AddToolbarSeparator(c, false); break; }
            btnAdd.Margin = new Padding(3, btnAdd.Margin.Top, 3, btnAdd.Margin.Bottom);
            btnOpenList.Margin = new Padding(3, btnOpenList.Margin.Top, 3, btnOpenList.Margin.Bottom);

            // chenarul TabControl-ului (deschis la culoare, mai ales pe tema închisă) nu se mai vede: rămâne doar pagina
            tabs.Resize += (s, e) => ClipTabs();
            tabs.SelectedIndexChanged += (s, e) => ClipTabs();
            ClipTabs();

            Theme.Changed += OnThemeChanged;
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

        // o linie verticală subțire înainte sau după un buton din bară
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

        void OnThemeChanged()
        {
            foreach (var s in toolbarSeparators) s.BackColor = Theme.Line;
            ApplyNavTheme();
            if (chart != null) chart.Invalidate();
            RebuildKeepSelection(SelectedTags());
            UpdateTitle();
        }

        internal void ToggleTheme()
        {
            var forms = new List<Form>();
            foreach (Form f in Application.OpenForms) if (!(f is AppForm) || !((AppForm)f).OwnTheme) forms.Add(f);
            Theme.SetDark(!Theme.Dark, forms);
            Notify(Theme.Dark ? "Temă închisă. Click pe ◐ (dreapta sus) ca să revii la cea deschisă." : "Temă deschisă.", Lv.Info, false);
            SaveSettings();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);   // scalare + culorile temei deschise, ținute minte ca „originale”
            if (Theme.StartDark) Theme.SetDark(true, new Form[] { this });
        }

        internal void SaveSettingsNow() { SaveSettings(); }

        void SaveLookSettings(Dictionary<string, string> d)
        {
            d["ui.dark"] = Theme.Dark ? "1" : "0";
            if (Theme.DpiAwareOff) d["ui.dpi"] = "0";
        }

        // ---------- 3: starea fiecărui rând ----------
        // în loc de tot rândul roz: o bară colorată în stânga și un punct în coloana Stare

        Color RowStateColor(Tag t)
        {
            if (t == null) return Color.Empty;
            if (t.Paused) return Theme.StatusOff;
            if (t.Error) return Theme.StatusErr;
            if (t.HasValue) return Theme.StatusOk;
            return Color.Empty;
        }

        void PaintRowBar(object sender, DataGridViewRowPostPaintEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count) return;
            var t = grid.Rows[e.RowIndex].Tag as Tag;
            if (t == null || !(t.Paused || t.Error)) return;
            var col = t.Paused ? Theme.StatusOff : Theme.StatusErr;
            int x = e.RowBounds.Left;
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
