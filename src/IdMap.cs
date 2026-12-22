using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ModbusScanner
{
    // A6 (1.17): search map – a square for each ID, 50 per row. The search thread only writes the state in the array.
    class IdMap : Control
    {
        public enum St : byte { None, Silent, Now, Bad, Found, FoundEx }   // not tried, no response, current, damaged response, found, found (exception)

        const int Cols = 50, Rows = 5, Max = Cols * Rows, PopMs = 350;
        readonly St[] st = new St[Max + 1];
        readonly string[] info = new string[Max + 1];
        readonly DateTime[] at = new DateTime[Max + 1];
        volatile bool dirty;
        volatile int now;
        bool pop;
        readonly ToolTip tip = new ToolTip();
        int tipId = -1;
        public event Action<int> Picked;

        public IdMap()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Font = new Font("Segoe UI", 7.5f);
            Theme.Skip(this); Theme.NoScale(this);
            Height = Rows * Theme.S(15) + Theme.S(4);
        }

        public void Clear() { Array.Clear(st, 0, st.Length); Array.Clear(info, 0, info.Length); now = 0; dirty = true; }

        // at another speed / parity: what was found stays, the rest starts over
        public void NextPass() { for (int i = 0; i <= Max; i++) if (st[i] < St.Found) st[i] = St.None; now = 0; dirty = true; }

        public void Begin(int id) { now = id; dirty = true; }
        public void End() { now = 0; dirty = true; }

        public void Set(int id, St s, string text)
        {
            if (id < 1 || id > Max || st[id] >= St.Found) return;   // a found device does not disappear at the next setting
            info[id] = text; at[id] = DateTime.Now; st[id] = s; dirty = true;
        }

        public St Get(int id) { return id < 1 || id > Max ? St.None : st[id]; }
        public int Current { get { return now; } }

        // returns true while there is something to animate
        public bool Step(DateTime t, bool smooth)
        {
            pop = false;
            if (smooth) for (int i = 1; i <= Max; i++) if (st[i] >= St.Found && (t - at[i]).TotalMilliseconds < PopMs) pop = true;
            if ((dirty || pop || wasPop) && Visible) { dirty = false; Invalidate(); }
            wasPop = pop;
            return pop;
        }
        bool wasPop;

        int LabelW { get { return Theme.S(26); } }
        int Cell { get { return Math.Max(4, Math.Min(Theme.S(15), (Width - LabelW - 2) / Cols)); } }

        internal Rectangle CellRect(int id) { int c = Cell, i = id - 1, rh = Theme.S(15); return new Rectangle(LabelW + i % Cols * c, Theme.S(2) + i / Cols * rh + (rh - c) / 2, c - Math.Max(1, c / 7), c - Math.Max(1, c / 7)); }

        int Hit(Point p) { for (int i = 1; i <= Max; i++) { var r = CellRect(i); r.Inflate(1, 1); if (r.Contains(p)) return i; } return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int id = Hit(e.Location);
            if (id == tipId) return;
            tipId = id;
            Cursor = id > 0 && st[id] >= St.Found ? Cursors.Hand : Cursors.Default;
            tip.SetToolTip(this, id < 0 ? "" : "ID " + id + (info[id] != null ? "  –  " + info[id] : st[id] == St.None ? Lang.T("  –  not tried") : ""));
        }

        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); int id = Hit(e.Location); var h = Picked; if (id > 0 && st[id] >= St.Found && h != null) h(id); }

        public static Color ColorOf(St s)
        {
            switch (s)
            {
                case St.Silent: return Color.FromArgb(205, 205, 205);
                case St.Bad: return Color.FromArgb(240, 150, 60);
                case St.Found: return Theme.BrandGreen;
                case St.FoundEx: return Theme.BrandCyan;
                default: return Color.FromArgb(238, 238, 238);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Work);
            int rh = Theme.S(15);
            for (int r = 0; r < Rows; r++)
                TextRenderer.DrawText(g, (r * Cols + 1).ToString(), Font, new Rectangle(0, Theme.S(2) + r * rh, LabelW - Theme.S(4), rh), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            var t = DateTime.Now;
            for (int pass = 0; pass < 2; pass++)   // found ones on top: they are slightly larger when they appear
                for (int i = 1; i <= Max; i++)
                {
                    bool f = st[i] >= St.Found;
                    if (f != (pass == 1)) continue;
                    var c = CellRect(i);
                    if (f && pop) { double ms = (t - at[i]).TotalMilliseconds; if (ms < PopMs) { int k = (int)Math.Round(c.Width * 0.6 * (1 - ms / PopMs)); c.Inflate(k, k); } }
                    using (var b = new SolidBrush(ColorOf(st[i]))) g.FillRectangle(b, c);
                }
            int n = now;
            if (n >= 1 && n <= Max) using (var p = new Pen(Theme.CyanText, Math.Max(1, Theme.S(2)))) { var c = CellRect(n); g.DrawRectangle(p, c.X, c.Y, c.Width - 1, c.Height - 1); }
        }
    }
}
