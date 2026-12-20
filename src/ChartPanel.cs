using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace ModbusScanner
{
    public class Series
    {
        public string Name;
        public Color Color;
        public readonly List<long> T = new List<long>();     // DateTime.Ticks
        public readonly List<double> V = new List<double>();
        public const int MaxPoints = 200000;

        public void Add(DateTime t, double v)
        {
            T.Add(t.Ticks); V.Add(v);
            if (T.Count > MaxPoints) { T.RemoveRange(0, T.Count - MaxPoints); V.RemoveRange(0, V.Count - MaxPoints); }
        }

        public void TrimBefore(long ticks)
        {
            int i = LowerBound(ticks);
            if (i > 0) { T.RemoveRange(0, i); V.RemoveRange(0, i); }
        }

        public int LowerBound(long ticks)
        {
            int lo = 0, hi = T.Count;
            while (lo < hi) { int mid = (lo + hi) / 2; if (T[mid] < ticks) lo = mid + 1; else hi = mid; }
            return lo;
        }
    }

    // grafic simplu, desenat manual (nu depinde de biblioteci externe)
    public class ChartPanel : Control
    {
        public readonly List<Series> Series = new List<Series>();
        public TimeSpan Window = TimeSpan.FromMinutes(1);
        public bool Paused;
        DateTime pausedAt;
        int mouseX = -1;

        static readonly Color[] Palette =
        {
            // primele patru: culorile BlueNote
            Color.FromArgb(0, 182, 237), Color.FromArgb(227, 4, 19), Color.FromArgb(149, 193, 30), Color.FromArgb(0, 0, 0),
            Color.FromArgb(214, 96, 0), Color.FromArgb(120, 70, 170), Color.FromArgb(140, 90, 60), Color.FromArgb(220, 60, 150),
            Color.FromArgb(0, 123, 163), Color.FromArgb(120, 120, 120)
        };
        public static Color ColorFor(int i) { return Palette[i % Palette.Length]; }

        public ChartPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Work;
            Font = new Font("Segoe UI", 9f);
            Theme.Skip(this);   // își desenează singur culorile temei
        }

        public void SetPaused(bool p) { Paused = p; pausedAt = DateTime.Now; Invalidate(); }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); mouseX = e.X; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); mouseX = -1; Invalidate(); }

        static double NiceStep(double range, int target)
        {
            if (range <= 0) return 1;
            double raw = range / target;
            double mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double n = raw / mag;
            double s = n < 1.5 ? 1 : n < 3 ? 2 : n < 7 ? 5 : 10;
            return s * mag;
        }

        // 1.10: grilă discretă, legenda în dreapta (nume + valoare), linie verticală care urmează mouse-ul,
        // cu un punct pe fiecare serie și ora jos; culorile urmează tema
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var back = Theme.Work;
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var ci = CultureInfo.InvariantCulture;
            var grid = new Pen(Theme.GridLine);
            var axis = new Pen(Theme.Line);
            var textBrush = new SolidBrush(Theme.Muted);
            float k = Theme.Dpi;

            DateTime end = Paused ? pausedAt : DateTime.Now;
            long t1 = end.Ticks, t0 = (end - Window).Ticks;

            // domeniul Y din punctele vizibile
            double min = double.MaxValue, max = double.MinValue;
            foreach (var s in Series)
            {
                int i0 = Math.Max(0, s.LowerBound(t0) - 1);
                for (int i = i0; i < s.T.Count; i++)
                {
                    if (s.T[i] > t1) break;
                    double v = s.V[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    if (v < min) min = v; if (v > max) max = v;
                }
            }
            bool any = min <= max;
            if (!any) { min = 0; max = 1; }
            if (max - min < 1e-9) { double c = min; min = c - Math.Max(1, Math.Abs(c) * 0.05); max = c + Math.Max(1, Math.Abs(c) * 0.05); }
            double pad = (max - min) * 0.06; min -= pad; max += pad;
            double step = NiceStep(max - min, Math.Max(2, Height / 50));
            min = Math.Floor(min / step) * step; max = Math.Ceiling(max / step) * step;

            // cursorul: ora de sub mouse și indicele fiecărei serii
            int left = (int)(40 * k);
            for (double y = min; y <= max + step / 2; y += step)
                left = Math.Max(left, (int)g.MeasureString(Fmt(y, step), Font).Width + (int)(10 * k));

            // legenda din dreapta: lățimea după cel mai lung nume + valoare
            var nameFont = Font;
            var valFont = new Font(Font, FontStyle.Bold);
            int rowH = (int)(nameFont.Height * 1.25f + 4 * k);
            int legendW = 0;
            if (Series.Count > 0)
            {
                foreach (var s in Series)
                    legendW = Math.Max(legendW, (int)Math.Max(g.MeasureString(s.Name, nameFont).Width, g.MeasureString(LastValue(s), valFont).Width + 40 * k));
                legendW = (int)Math.Min(Math.Max(legendW + 30 * k, 150 * k), 300 * k);
                if (Width - left - legendW < 260 * k) legendW = 0;   // fereastră îngustă: legenda peste grafic, ca înainte
            }
            var plot = new Rectangle(left, (int)(10 * k), Math.Max(10, Width - left - (int)(14 * k) - legendW), Math.Max(10, Height - (int)(10 * k) - (int)(26 * k)));

            for (double y = min; y <= max + step / 2; y += step)
            {
                float py = plot.Bottom - (float)((y - min) / (max - min) * plot.Height);
                g.DrawLine(grid, plot.Left, py, plot.Right, py);
                var lbl = Fmt(y, step);
                var sz = g.MeasureString(lbl, Font);
                g.DrawString(lbl, Font, textBrush, plot.Left - sz.Width - 4 * k, py - sz.Height / 2);
            }

            // axa timpului
            double secs = Window.TotalSeconds;
            double[] steps = { 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200 };
            double xs = steps[steps.Length - 1];
            foreach (var st in steps) if (secs / st <= Math.Max(3, plot.Width / (90 * k))) { xs = st; break; }
            long stepTicks = (long)(xs * TimeSpan.TicksPerSecond);
            long first = (t0 / stepTicks + 1) * stepTicks;
            string fmt = xs < 60 ? "HH:mm:ss" : "HH:mm";
            for (long t = first; t <= t1; t += stepTicks)
            {
                float px = plot.Left + (float)((t - t0) / (double)(t1 - t0) * plot.Width);
                g.DrawLine(grid, px, plot.Top, px, plot.Bottom);
                var lbl = new DateTime(t).ToString(fmt, ci);
                var sz = g.MeasureString(lbl, Font);
                g.DrawString(lbl, Font, textBrush, px - sz.Width / 2, plot.Bottom + 4 * k);
            }
            // doar axele din stânga și de jos, fără cadru
            g.DrawLine(axis, plot.Left, plot.Top, plot.Left, plot.Bottom);
            g.DrawLine(axis, plot.Left, plot.Bottom, plot.Right, plot.Bottom);

            // serii
            g.SetClip(plot);
            foreach (var s in Series)
            {
                int i0 = Math.Max(0, s.LowerBound(t0) - 1);
                var pts = new List<PointF>();
                int lastPx = int.MinValue;
                for (int i = i0; i < s.T.Count; i++)
                {
                    if (s.T[i] > t1 && pts.Count > 0) { AddPoint(pts, s, i, t0, t1, min, max, plot); break; }
                    double v = s.V[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) { Flush(g, s, pts); continue; }
                    float px = plot.Left + (float)((s.T[i] - t0) / (double)(t1 - t0) * plot.Width);
                    // decimare: maxim ~2 puncte pe pixel
                    if ((int)px == lastPx && pts.Count > 1 && i + 1 < s.T.Count) continue;
                    lastPx = (int)px;
                    AddPoint(pts, s, i, t0, t1, min, max, plot);
                }
                Flush(g, s, pts);
            }
            g.ResetClip();

            // linia care urmează mouse-ul: punct pe fiecare serie + ora jos, pe axă
            long cursorT = -1;
            if (mouseX >= plot.Left && mouseX <= plot.Right)
            {
                using (var cp = new Pen(Color.FromArgb(160, Theme.Dark ? Color.White : Color.FromArgb(30, 30, 30))))
                    g.DrawLine(cp, mouseX, plot.Top, mouseX, plot.Bottom);
                cursorT = t0 + (long)((mouseX - plot.Left) / (double)plot.Width * (t1 - t0));
                foreach (var s in Series)
                {
                    int idx = IndexAt(s, cursorT);
                    if (idx < 0) continue;
                    double v = s.V[idx];
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    float py = plot.Bottom - (float)((v - min) / (max - min) * plot.Height);
                    if (py < plot.Top || py > plot.Bottom) continue;
                    float r = 4 * k;
                    using (var b = new SolidBrush(SeriesColor(s))) g.FillEllipse(b, mouseX - r, py - r, 2 * r, 2 * r);
                    using (var p = new Pen(back, 1.5f)) g.DrawEllipse(p, mouseX - r, py - r, 2 * r, 2 * r);
                }
                var ts = new DateTime(cursorT).ToString("HH:mm:ss", ci);
                var tsz = g.MeasureString(ts, valFont);
                var tr = new RectangleF(mouseX - tsz.Width / 2 - 4 * k, plot.Bottom + 2 * k, tsz.Width + 8 * k, tsz.Height + 2 * k);
                using (var b = new SolidBrush(Theme.BrandBlack)) g.FillRectangle(b, tr);
                g.DrawString(ts, valFont, Brushes.White, tr.X + 4 * k, tr.Y + 1 * k);
            }

            if (legendW > 0)
            {
                // legenda în dreapta: punct colorat, nume, valoarea (la mouse sau ultima) îngroșată
                int lx = plot.Right + (int)(16 * k), ly = plot.Top;
                var head = cursorT > 0 ? "la " + new DateTime(cursorT).ToString("HH:mm:ss", ci) : "ultima valoare";
                g.DrawString(head, nameFont, textBrush, lx, ly);
                ly += rowH;
                foreach (var s in Series)
                {
                    if (ly + rowH * 2 > Height) break;
                    var col = SeriesColor(s);
                    float d = 9 * k;
                    using (var b = new SolidBrush(col)) g.FillEllipse(b, lx, ly + (nameFont.Height - d) / 2, d, d);
                    var nr = new RectangleF(lx + 14 * k, ly, legendW - 20 * k, nameFont.Height + 2);
                    using (var tb = new SolidBrush(Theme.Text))
                    using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                        g.DrawString(s.Name, nameFont, tb, nr, sf);
                    string val = cursorT > 0 ? ValueAt(s, cursorT) : LastValue(s);
                    using (var vb = new SolidBrush(Theme.Text)) g.DrawString(val, valFont, vb, lx + 14 * k, ly + nameFont.Height);   // 1.11: valoarea neagră (cyan / verde deschis nu se citesc pe alb); culoarea e în punct
                    ly += rowH + nameFont.Height;
                }
            }
            else
            {
                // fereastră îngustă: legenda peste grafic, în colțul din stânga sus
                float ly = plot.Top + 6 * k;
                foreach (var s in Series)
                {
                    string val = cursorT > 0 ? ValueAt(s, cursorT) : LastValue(s);
                    var lbl = s.Name + (val.Length > 0 ? ":  " + val : "");
                    var sz = g.MeasureString(lbl, nameFont);
                    using (var bg = new SolidBrush(Color.FromArgb(215, back))) g.FillRectangle(bg, plot.Left + 6 * k, ly - 1, sz.Width + 20 * k, sz.Height + 1);
                    using (var br = new SolidBrush(SeriesColor(s))) g.FillRectangle(br, plot.Left + 9 * k, ly + sz.Height / 2 - 2, 10 * k, 4);
                    using (var br = new SolidBrush(Theme.Text)) g.DrawString(lbl, nameFont, br, plot.Left + 22 * k, ly);
                    ly += sz.Height + 1;
                }
            }
            if (Series.Count == 0)
            {
                var msg = "Bifează „Grafic” la registrele din tab-ul Citire / scriere și pornește citirea.";
                var sz = g.MeasureString(msg, Font);
                g.DrawString(msg, Font, textBrush, plot.Left + (plot.Width - sz.Width) / 2, plot.Top + (plot.Height - sz.Height) / 2);
            }
            if (Paused) using (var pb = new SolidBrush(Theme.BrandRed)) g.DrawString("PAUZĂ", valFont, pb, plot.Right - 60 * k, plot.Top + 6 * k);
            grid.Dispose(); axis.Dispose(); textBrush.Dispose(); valFont.Dispose();
        }

        // pe tema închisă, culorile seriilor puțin mai deschise
        static Color SeriesColor(Series s) { return Theme.Fore(s.Color); }

        static int IndexAt(Series s, long t)
        {
            if (s.T.Count == 0) return -1;
            int idx = Math.Min(s.T.Count - 1, Math.Max(0, s.LowerBound(t)));
            if (idx > 0 && Math.Abs(s.T[idx - 1] - t) < Math.Abs(s.T[idx] - t)) idx--;
            return idx;
        }

        static string ValueAt(Series s, long t)
        {
            int i = IndexAt(s, t);
            return i < 0 ? "—" : Codec.Fmt(s.V[i]);
        }

        static string LastValue(Series s) { return s.T.Count == 0 ? "—" : Codec.Fmt(s.V[s.T.Count - 1]); }

        static void AddPoint(List<PointF> pts, Series s, int i, long t0, long t1, double min, double max, Rectangle plot)
        {
            float px = plot.Left + (float)((s.T[i] - t0) / (double)(t1 - t0) * plot.Width);
            float py = plot.Bottom - (float)((s.V[i] - min) / (max - min) * plot.Height);
            if (py < -10000) py = -10000; if (py > 10000) py = 10000;
            pts.Add(new PointF(px, py));
        }

        static void Flush(Graphics g, Series s, List<PointF> pts)
        {
            if (pts.Count >= 2) using (var p = new Pen(SeriesColor(s), 1.8f * Theme.Dpi)) g.DrawLines(p, pts.ToArray());
            else if (pts.Count == 1) using (var b = new SolidBrush(SeriesColor(s))) g.FillEllipse(b, pts[0].X - 2, pts[0].Y - 2, 4, 4);
            pts.Clear();
        }

        static string Fmt(double v, double step)
        {
            int dec = step >= 1 ? 0 : (int)Math.Min(6, Math.Ceiling(-Math.Log10(step)));
            return v.ToString("F" + dec, CultureInfo.InvariantCulture);
        }
    }
}
