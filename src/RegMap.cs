using System;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScanner
{
    // M4 (1.18): register map – the searched range, split into squares; they get coloured as addresses respond.
    class RegMap : Control
    {
        const int Cols = 80, Rows = 5, N = Cols * Rows;
        int from, to = -1, per = 1;
        readonly int[] ok = new int[N], bad = new int[N];
        volatile bool dirty; volatile int cur = -1;
        readonly ToolTip tip = new ToolTip(); int tipCell = -1;
        public event Action<int, int> Picked;

        public RegMap()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Font = new Font("Segoe UI", 7.5f);
            Theme.Skip(this); Theme.NoScale(this);
            Height = Rows * Theme.S(12) + Theme.S(4);
        }

        public bool Empty { get { return to < from; } }
        public int PerCell { get { return per; } }
        public void Reset(int a, int b) { from = a; to = b; per = Math.Max(1, (b - a + N) / N); Array.Clear(ok, 0, N); Array.Clear(bad, 0, N); cur = -1; dirty = true; }

        // from the search thread: count addresses from start exist / do not exist
        public void Mark(int start, int count, bool found)
        {
            for (int a = Math.Max(from, start); a < start + count && a <= to; ) { int c = (a - from) / per, end = Math.Min(start + count, from + (c + 1) * per); if (found) ok[c] = Math.Min(per, ok[c] + end - a); else bad[c] += end - a; a = end; }
            cur = start; dirty = true;
        }
        public void End() { cur = -1; dirty = true; }
        public void Step() { if (dirty && Visible) { dirty = false; Invalidate(); } }

        public int Found(int cell) { return ok[cell]; }
        public int CellOf(int addr) { return addr < from || addr > to ? -1 : (addr - from) / per; }
        void Range(int c, out int a, out int b) { a = from + c * per; b = Math.Min(to, a + per - 1); }

        int LabelW { get { return Theme.S(40); } }
        internal RectangleF CellRect(int i) { float w = Math.Min(Theme.S(14), Math.Max(3f, (Width - LabelW - 2f) / Cols)); int rh = Theme.S(12); float gap = w > 6 ? 1.5f : 0.8f; return new RectangleF(LabelW + i % Cols * w, Theme.S(2) + i / Cols * rh, w - gap, rh - 2); }
        int Hit(Point p) { for (int i = 0; i < N; i++) { var r = CellRect(i); r.Inflate(1, 1); if (r.Contains(p)) return i; } return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int c = Hit(e.Location); if (c == tipCell) return; tipCell = c;
            int a = 0, b = -1; if (c >= 0 && !Empty) Range(c, out a, out b);
            Cursor = b >= a && ok[Math.Max(0, c)] > 0 ? Cursors.Hand : Cursors.Default;
            tip.SetToolTip(this, b < a ? "" : (a == b ? Lang.T("Address ") + a : a + "–" + b) + "  –  " + (ok[c] > 0 ? (a == b ? Lang.T("found") : ok[c] + Lang.T(" found")) : bad[c] > 0 ? Lang.T("nothing") : Lang.T("not checked")));
        }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); int c = Hit(e.Location); var h = Picked; int a, b; if (c < 0 || Empty || ok[c] == 0 || h == null) return; Range(c, out a, out b); h(a, b); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Work);
            int used = Empty ? N : (to - from) / per + 1;
            var none = Color.FromArgb(238, 238, 238);
            for (int r = 0; r < Rows; r++)
                if (!Empty && r * Cols < used) TextRenderer.DrawText(g, (from + r * Cols * per).ToString(), Font, new Rectangle(0, Theme.S(1) + r * Theme.S(12), LabelW - Theme.S(4), Theme.S(12)), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            for (int i = 0; i < used; i++)
            {
                int size = Empty ? 1 : Math.Min(per, to - from - i * per + 1);
                var c = ok[i] > 0 ? MainForm.Mix(Color.FromArgb(214, 232, 170), Theme.BrandGreen, (double)ok[i] / size) : bad[i] > 0 ? Color.FromArgb(205, 205, 205) : none;
                using (var b = new SolidBrush(c)) g.FillRectangle(b, CellRect(i));
            }
            int now = cur, k = now >= 0 ? CellOf(now) : -1;
            if (k >= 0) using (var p = new Pen(Theme.CyanText, Math.Max(1, Theme.S(2)))) { var c = CellRect(k); g.DrawRectangle(p, c.X, c.Y, c.Width, c.Height); }
        }
    }
}
