using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ModbusScanner
{
    // D3 (1.16): grupuri pliabile în tabel – după slave ID sau după numele dat de utilizator.
    // Capetele de grup sunt rânduri doar de afișare (Row.Tag = GroupHead, nu Tag): lista de registre, citirea, exportul
    // și fișierele nu știu de ele. Fără grupare (implicit), tabelul se construiește exact ca înainte.
    public partial class MainForm
    {
        class GroupHead { public string Key, Title; public List<Tag> Tags = new List<Tag>(); }

        int groupMode;   // 0 = fără, 1 = după slave ID, 2 = după nume
        readonly Dictionary<string, bool> collapsed = new Dictionary<string, bool>();

        string GroupKey(Tag t) { return groupMode == 1 ? "#" + t.Slave.ToString(CultureInfo.InvariantCulture) : t.Group; }
        static string GroupTitle(string key) { return key.Length == 0 ? "Fără grup" : key[0] == '#' && key.Length > 1 && char.IsDigit(key[1]) ? "ID " + key.Substring(1) : key; }
        bool IsCollapsed(string key) { return groupMode > 0 && collapsed.ContainsKey(key); }

        // grupurile, în ordinea în care apar în listă; „Fără grup” la sfârșit
        List<GroupHead> BuildGroups(Tag[] arr)
        {
            var l = new List<GroupHead>(); var by = new Dictionary<string, GroupHead>();
            foreach (var t in arr)
            {
                var k = GroupKey(t); GroupHead g;
                if (!by.TryGetValue(k, out g)) { g = new GroupHead { Key = k, Title = GroupTitle(k) }; by[k] = g; if (k.Length > 0) l.Add(g); }
                g.Tags.Add(t);
            }
            GroupHead none; if (by.TryGetValue("", out none)) l.Add(none);
            return l;
        }

        DataGridViewRow[] BuildGridRows(Tag[] arr)
        {
            var rows = new List<DataGridViewRow>();
            Func<DataGridViewRow> make = () => { var r = new DataGridViewRow(); r.CreateCells(grid); r.Height = grid.RowTemplate.Height; return r; };   // înălțimea ține cont de mărirea textului
            if (groupMode == 0) { foreach (var t in arr) { var r = make(); FillRow(r, t); rows.Add(r); } return rows.ToArray(); }
            foreach (var g in BuildGroups(arr))
            {
                var h = make();
                h.Tag = g; h.Cells[ColName].Value = GroupSummary(g); h.Cells[ColChart].Value = false;
                h.ReadOnly = true;
                rows.Add(h);
                foreach (var t in g.Tags) { var r = make(); FillRow(r, t); rows.Add(r); }
            }
            return rows.ToArray();
        }

        static string GroupSummary(GroupHead g)
        {
            int err = 0, lim = 0, paused = 0;
            foreach (var t in g.Tags) { if (t.Paused) paused++; else if (t.Error) err++; else if (Limits.State(t) != 0) lim++; }
            var s = Ui.Count(g.Tags.Count, "rând", "rânduri");
            if (err > 0) s += "  ·  " + Ui.Count(err, "eroare", "erori");
            if (lim > 0) s += "  ·  " + lim + " în afara pragurilor";
            if (paused > 0) s += "  ·  " + paused + " pe pauză";
            return s;
        }

        GroupHead HeadAt(int row) { return row >= 0 && row < grid.Rows.Count ? grid.Rows[row].Tag as GroupHead : null; }

        void SetupGroups()
        {
            grid.RowPrePaint += PaintGroupHead;
            grid.CellMouseClick += (s, e) => { var h = HeadAt(e.RowIndex); if (h != null && e.Button == MouseButtons.Left && Control.ModifierKeys == Keys.None) ToggleGroup(h.Key); };
            grid.KeyDown += (s, e) =>
            {
                var h = grid.CurrentRow != null ? HeadAt(grid.CurrentRow.Index) : null;
                if (h == null || e.Modifiers != Keys.None) return;
                bool c = IsCollapsed(h.Key);
                if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || (e.KeyCode == Keys.Left && !c) || (e.KeyCode == Keys.Right && c)) { ToggleGroup(h.Key); e.Handled = true; }
            };
        }

        ToolStripMenuItem BuildGroupMenu()
        {
            var root = new ToolStripMenuItem("Grupează tabelul");
            root.DropDownItems.Add("—");   // altfel săgeata nu apare
            root.DropDownOpening += (s, e) =>
            {
                root.DropDownItems.Clear();
                var txt = new[] { "Fără grupuri", "După slave ID", "După numele grupului" };
                for (int i = 0; i < 3; i++) { int m = i; root.DropDownItems.Add(new ToolStripMenuItem(txt[i], null, (s2, e2) => SetGroupMode(m)) { Checked = groupMode == i }); }
                root.DropDownItems.Add(new ToolStripSeparator());
                root.DropDownItems.Add(new ToolStripMenuItem("Strânge toate grupurile", null, (s2, e2) => CollapseAll(true)) { Enabled = groupMode > 0 });
                root.DropDownItems.Add(new ToolStripMenuItem("Desfă toate grupurile", null, (s2, e2) => CollapseAll(false)) { Enabled = groupMode > 0 });
                var h = grid.CurrentRow != null ? HeadAt(grid.CurrentRow.Index) : null;
                if (h == null) return;
                root.DropDownItems.Add(new ToolStripSeparator());
                root.DropDownItems.Add("Selectează rândurile din „" + h.Title.Replace("&", "&&") + "”", null, (s2, e2) => SelectGroup(h));
                if (groupMode == 2) root.DropDownItems.Add("Redenumește grupul…", null, (s2, e2) => RenameGroup(h));
            };
            return root;
        }

        void SetGroupMode(int m)
        {
            if (m == groupMode) return;
            var sel = SelectedTags();
            groupMode = m; collapsed.Clear();
            RebuildKeepSelection(sel);
            bool named = false; lock (tagsLock) foreach (var t in tags) if (t.Group.Length > 0) named = true;
            if (m == 2 && !named) Notify("Niciun rând nu are grup încă. Selectează rândurile → click dreapta → Setează → Grup…", Lv.Info, false);
            else if (m > 0) Notify("Click pe capul unui grup îl strânge sau îl desface.", Lv.Info, false);
        }

        void SetGroupOnSelection(string g)
        {
            ApplyToSelection(ColGroup, g);
            if (g.Length > 0 && groupMode != 2) SetGroupMode(2);
        }

        void ToggleGroup(string key)
        {
            if (collapsed.ContainsKey(key)) collapsed.Remove(key); else collapsed[key] = true;
            ApplyFilter();
            foreach (DataGridViewRow r in grid.Rows) if (r.Tag is GroupHead) grid.InvalidateRow(r.Index);
        }

        void CollapseAll(bool on)
        {
            collapsed.Clear();
            if (on) foreach (DataGridViewRow r in grid.Rows) { var h = r.Tag as GroupHead; if (h != null) collapsed[h.Key] = true; }
            ApplyFilter(); grid.Invalidate();
        }

        void SelectGroup(GroupHead h)
        {
            if (collapsed.Remove(h.Key)) ApplyFilter();
            grid.ClearSelection();
            foreach (DataGridViewRow r in grid.Rows) r.Selected = r.Visible && h.Tags.Contains(r.Tag as Tag);
        }

        void RenameGroup(GroupHead h)
        {
            var v = Ui.Prompt(this, "Redenumește grupul", "Numele nou pentru „" + h.Title + "” (gol = fără grup):", h.Key);
            if (v == null) return;
            PushUndo("Redenumește grupul " + h.Title);
            foreach (var t in h.Tags) t.Group = TagIO.Clean(v).Trim();
            RebuildKeepSelection(new List<Tag>());
        }

        // un rând pe care tocmai lucrezi nu rămâne ascuns într-un grup strâns
        void ExpandFor(IList<Tag> l) { if (groupMode > 0) foreach (var t in l) collapsed.Remove(GroupKey(t)); }

        void PaintGroupHead(object sender, DataGridViewRowPrePaintEventArgs e)
        {
            var h = HeadAt(e.RowIndex);
            if (h == null) return;
            var g = e.Graphics;
            var r = new Rectangle(1, e.RowBounds.Top, Math.Max(1, grid.ClientSize.Width - 2), e.RowBounds.Height);
            bool sel = grid.Rows[e.RowIndex].Selected;
            using (var b = new SolidBrush(sel ? Theme.SelBack : Color.FromArgb(236, 236, 236))) g.FillRectangle(b, r);
            using (var p = new Pen(Theme.Line)) g.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
            int x = r.Left + Theme.S(12), cy = r.Top + r.Height / 2, d = Theme.S(4);
            var old = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var tri = IsCollapsed(h.Key) && !FilterActive ? new[] { new Point(x - d / 2, cy - d), new Point(x + d, cy), new Point(x - d / 2, cy + d) } : new[] { new Point(x - d, cy - d / 2), new Point(x + d, cy - d / 2), new Point(x, cy + d) };
            g.FillPolygon(Brushes.Black, tri);
            g.SmoothingMode = old;
            var f = grid.DefaultCellStyle.Font ?? grid.Font;
            x += Theme.S(12);
            using (var bold = new Font(f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, h.Title, bold, new Rectangle(x, r.Top, r.Right - x, r.Height), Color.Black, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                x += TextRenderer.MeasureText(h.Title, bold).Width + Theme.S(10);
            }
            bool err = false, lim = false; foreach (var t in h.Tags) if (!t.Paused) { if (t.Error) err = true; else if (Limits.State(t) != 0) lim = true; }
            TextRenderer.DrawText(g, GroupSummary(h), f, new Rectangle(x, r.Top, Math.Max(1, r.Right - x), r.Height), err ? Ui.Err : lim ? LimitColor : Color.FromArgb(90, 90, 90), TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            e.Handled = true;
        }

        void SaveGroupSettings(Dictionary<string, string> d)
        {
            d["grid.group"] = groupMode.ToString(CultureInfo.InvariantCulture);
            var l = new List<string>(); foreach (var k in collapsed.Keys) l.Add(k.Length == 0 ? "\u00A0" : k);
            d["grid.collapsed"] = string.Join("\t", l.ToArray());
        }

        void LoadGroupSettings(Dictionary<string, string> d)
        {
            string v; int m;
            if (d.TryGetValue("grid.group", out v) && int.TryParse(v, out m) && m >= 0 && m <= 2) groupMode = m;
            collapsed.Clear();
            if (d.TryGetValue("grid.collapsed", out v) && v.Length > 0) foreach (var k in v.Split('\t')) collapsed[k == "\u00A0" ? "" : k] = true;
        }
    }
}
