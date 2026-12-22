using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // B4 (1.17): bits of a status register. The names are kept on the row (“0=Running;3=Fault”) and saved in the list.
    static class Bits
    {
        // how many bits the row has: 16 or 32 for integer types; 0 = meaningless (float, 64 bits, coil)
        public static int Count(Tag t)
        {
            if (AreaInfo.IsBit(t.Area)) return 0;
            switch (t.Type)
            {
                case DataType.Int16: case DataType.UInt16: case DataType.Hex16: case DataType.Bin16: return 16;
                case DataType.Int32: case DataType.UInt32: return 32;
            }
            return 0;
        }

        // the raw value, with the byte order applied, without scale
        public static bool Value(Tag t, out uint v)
        {
            v = 0; int n = Count(t); var w = t.Raw; string s;
            if (n == 0 || !t.HasValue || t.Error || w == null || w.Length != n / 16) return false;
            v = (uint)Codec.Decode(w, 0, n == 16 ? DataType.UInt16 : DataType.UInt32, t.Order, 1, out s);
            return true;
        }

        public static bool On(uint v, int bit) { return ((v >> bit) & 1) != 0; }

        public static SortedDictionary<int, string> Names(string s)
        {
            var d = new SortedDictionary<int, string>();
            foreach (var p in (s ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = p.IndexOf('='), b;
                if (eq <= 0 || !int.TryParse(p.Substring(0, eq).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out b) || b > 31) continue;
                var name = p.Substring(eq + 1).Trim();
                if (name.Length > 0) d[b] = name;
            }
            return d;
        }

        public static string Serialize(SortedDictionary<int, string> d)
        {
            var sb = new StringBuilder();
            foreach (var kv in d)
            {
                var n = TagIO.Clean(kv.Value).Replace(';', ',').Trim();
                if (n.Length == 0) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(kv.Key.ToString(CultureInfo.InvariantCulture)).Append('=').Append(n);
            }
            return sb.ToString();
        }

        // for the tooltip: what is 1
        public static string Describe(Tag t)
        {
            uint v; if (!Value(t, out v)) return "";
            var names = Names(t.Bits); var l = new List<string>();
            for (int i = 0; i < Count(t); i++) if (On(v, i)) { string n; l.Add(names.TryGetValue(i, out n) ? i + " " + n : i.ToString(CultureInfo.InvariantCulture)); }
            return l.Count == 0 ? Lang.T("All bits are 0.") : Lang.T("At 1: ") + string.Join(", ", l.ToArray());
        }

        // the squares, highest bit on the left, with a gap every 4; returns the rectangle of a bit
        public static RectangleF Cell(int bit, int count, RectangleF r)
        {
            float gap = Math.Max(1.5f, r.Width / count * 0.35f), w = (r.Width - gap * (count / 4 - 1)) / count;
            int i = count - 1 - bit;
            float side = Math.Min(w - Math.Max(1f, w * 0.14f), r.Height);
            return new RectangleF(r.Left + i * w + i / 4 * gap, r.Top + (r.Height - side) / 2, side, side);
        }

        public static void Draw(Graphics g, uint v, int count, RectangleF r, Color on, uint diff = 0, double level = 0)
        {
            using (var b1 = new SolidBrush(on)) using (var b0 = new SolidBrush(Color.FromArgb(222, 222, 222)))
                for (int i = 0; i < count; i++) g.FillRectangle(On(v, i) ? b1 : b0, Cell(i, count, r));
            // 1.18: bits that just changed have a black border that fades out
            if (diff != 0 && level > 0)
                using (var p = new Pen(Color.FromArgb((int)(255 * Math.Min(1, level)), 0, 0, 0), 2))
                    for (int i = 0; i < count; i++) if (On(diff, i)) { var c = Cell(i, count, r); g.DrawRectangle(p, c.X - 0.5f, c.Y - 0.5f, c.Width + 1, c.Height + 1); }
        }
    }

    // bit names, one per row
    class BitNamesForm : AppForm
    {
        readonly DataGridView g;
        public string Result = "";

        public BitNamesForm(string title, int count, string names, Func<int, bool?> now)
        {
            Text = Lang.T("Bit names – ") + title;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false;
            ClientSize = new Size(420, 500); MinimumSize = new Size(320, 300);
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(new Label { Text = Lang.T("Write what each bit means (e.g. Running, Fault). Empty = no name.\nCtrl+V pastes a column from Excel, from the selected row down."), AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 0, 0, 6) });
            g = new DataGridView { Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.CellSelect, MultiSelect = false, EditMode = DataGridViewEditMode.EditOnEnter };
            g.Columns.Add("b", "Bit"); g.Columns.Add("n", Lang.T("Name")); g.Columns.Add("v", Lang.T("Now"));
            g.Columns[0].Width = 44; g.Columns[0].ReadOnly = true; g.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; g.Columns[2].Width = 54; g.Columns[2].ReadOnly = true;
            foreach (DataGridViewColumn c in g.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            var d = Bits.Names(names);
            for (int i = 0; i < count; i++) { string n; var v = now(i); g.Rows.Add(i, d.TryGetValue(i, out n) ? n : "", v == null ? "" : v.Value ? "1" : "0"); }
            t.Controls.Add(g);
            var row = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
            var no = new Button { Text = Lang.T("Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
            var ok = new Button { Text = "OK", AutoSize = true, MinimumSize = new Size(80, 0) };
            ok.Click += (s, e) => { Accept(); DialogResult = DialogResult.OK; };
            row.Controls.Add(no); row.Controls.Add(ok); t.Controls.Add(row);
            Controls.Add(t); CancelButton = no;
            Shown += (s, e) => { g.Focus(); g.CurrentCell = g.Rows[0].Cells[1]; };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            if (k == (Keys.Control | Keys.V) && g.ContainsFocus) { string s = ""; try { s = Clipboard.GetText(); } catch { } if (s.IndexOf('\n') >= 0) { Paste(s); return true; } }
            return base.ProcessCmdKey(ref msg, k);
        }

        internal void Paste(string s)
        {
            int r = g.CurrentCell != null ? g.CurrentCell.RowIndex : 0;
            g.CancelEdit(); g.EndEdit();
            foreach (var line in s.Replace("\r", "").TrimEnd('\n').Split('\n')) { if (r >= g.Rows.Count) break; var f = line.Split('\t'); g.Rows[r++].Cells[1].Value = f[f.Length - 1].Trim(); }
        }

        internal void SetName(int bit, string n) { g.Rows[bit].Cells[1].Value = n; }

        internal void Accept()
        {
            g.EndEdit();
            var d = new SortedDictionary<int, string>();
            foreach (DataGridViewRow r in g.Rows) d[r.Index] = Convert.ToString(r.Cells[1].Value) ?? "";
            Result = Bits.Serialize(d);
        }
    }
}
