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
            Color.FromArgb(0, 102, 153), Color.FromArgb(214, 96, 0), Color.FromArgb(40, 150, 60), Color.FromArgb(190, 30, 45),
            Color.FromArgb(120, 70, 170), Color.FromArgb(140, 90, 60), Color.FromArgb(220, 60, 150), Color.FromArgb(90, 90, 90),
            Color.FromArgb(150, 160, 20), Color.FromArgb(20, 170, 180)
        };
        public static Color ColorFor(int i) { return Palette[i % Palette.Length]; }

        public ChartPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Font = new Font("Segoe UI", 9f);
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var ci = CultureInfo.InvariantCulture;
            var grid = new Pen(Color.FromArgb(232, 232, 232));
            var axis = new Pen(Color.FromArgb(170, 170, 170));
            var textBrush = new SolidBrush(Color.FromArgb(90, 90, 90));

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

            // marginea stanga dupa latimea etichetelor
            int left = 40;
            for (double y = min; y <= max + step / 2; y += step)
                left = Math.Max(left, (int)g.MeasureString(Fmt(y, step), Font).Width + 10);
            var plot = new Rectangle(left, 10, Math.Max(10, Width - left - 14), Math.Max(10, Height - 10 - 26));

            for (double y = min; y <= max + step / 2; y += step)
            {
                float py = plot.Bottom - (float)((y - min) / (max - min) * plot.Height);
                g.DrawLine(grid, plot.Left, py, plot.Right, py);
                var lbl = Fmt(y, step);
                var sz = g.MeasureString(lbl, Font);
                g.DrawString(lbl, Font, textBrush, plot.Left - sz.Width - 4, py - sz.Height / 2);
            }

            // axa timpului
            double secs = Window.TotalSeconds;
            double[] steps = { 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200 };
            double xs = steps[steps.Length - 1];
            foreach (var st in steps) if (secs / st <= Math.Max(3, plot.Width / 90)) { xs = st; break; }
            long stepTicks = (long)(xs * TimeSpan.TicksPerSecond);
            long first = (t0 / stepTicks + 1) * stepTicks;
            string fmt = xs < 60 ? "HH:mm:ss" : "HH:mm";
            for (long t = first; t <= t1; t += stepTicks)
            {
                float px = plot.Left + (float)((t - t0) / (double)(t1 - t0) * plot.Width);
                g.DrawLine(grid, px, plot.Top, px, plot.Bottom);
                var lbl = new DateTime(t).ToString(fmt, ci);
                var sz = g.MeasureString(lbl, Font);
                g.DrawString(lbl, Font, textBrush, px - sz.Width / 2, plot.Bottom + 4);
            }
            g.DrawRectangle(axis, plot);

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

            // cursor + legenda
            long cursorT = -1;
            if (mouseX >= plot.Left && mouseX <= plot.Right)
            {
                g.DrawLine(new Pen(Color.FromArgb(150, 0, 0, 0)) { DashStyle = DashStyle.Dash }, mouseX, plot.Top, mouseX, plot.Bottom);
                cursorT = t0 + (long)((mouseX - plot.Left) / (double)plot.Width * (t1 - t0));
            }
            float ly = plot.Top + 6;
            var legendFont = Font;
            if (cursorT > 0)
            {
                var ts = new DateTime(cursorT).ToString("HH:mm:ss", ci);
                g.DrawString(ts, legendFont, textBrush, plot.Left + 8, ly);
                ly += legendFont.Height + 2;
            }
            foreach (var s in Series)
            {
                string val = "";
                if (s.T.Count > 0)
                {
                    int idx = cursorT > 0 ? Math.Min(s.T.Count - 1, Math.Max(0, s.LowerBound(cursorT))) : s.T.Count - 1;
                    if (cursorT > 0 && idx > 0 && Math.Abs(s.T[idx - 1] - cursorT) < Math.Abs(s.T[idx] - cursorT)) idx--;
                    val = Codec.Fmt(s.V[idx]);
                }
                var lbl = s.Name + (val.Length > 0 ? ":  " + val : "");
                var sz = g.MeasureString(lbl, legendFont);
                using (var bg = new SolidBrush(Color.FromArgb(215, 255, 255, 255))) g.FillRectangle(bg, plot.Left + 6, ly - 1, sz.Width + 20, sz.Height + 1);
                using (var br = new SolidBrush(s.Color)) g.FillRectangle(br, plot.Left + 9, ly + sz.Height / 2 - 2, 10, 4);
                using (var br = new SolidBrush(s.Color)) g.DrawString(lbl, legendFont, br, plot.Left + 22, ly);
                ly += sz.Height + 1;
            }
            if (Series.Count == 0)
            {
                var msg = "Bifează „Grafic” la registrele din tab-ul Citire / scriere și pornește citirea.";
                var sz = g.MeasureString(msg, Font);
                g.DrawString(msg, Font, textBrush, plot.Left + (plot.Width - sz.Width) / 2, plot.Top + (plot.Height - sz.Height) / 2);
            }
            if (Paused) g.DrawString("PAUZĂ", new Font(Font, FontStyle.Bold), Brushes.IndianRed, plot.Right - 60, plot.Top + 6);
            grid.Dispose(); axis.Dispose(); textBrush.Dispose();
        }

        static void AddPoint(List<PointF> pts, Series s, int i, long t0, long t1, double min, double max, Rectangle plot)
        {
            float px = plot.Left + (float)((s.T[i] - t0) / (double)(t1 - t0) * plot.Width);
            float py = plot.Bottom - (float)((s.V[i] - min) / (max - min) * plot.Height);
            if (py < -10000) py = -10000; if (py > 10000) py = 10000;
            pts.Add(new PointF(px, py));
        }

        static void Flush(Graphics g, Series s, List<PointF> pts)
        {
            if (pts.Count >= 2) using (var p = new Pen(s.Color, 1.8f)) g.DrawLines(p, pts.ToArray());
            else if (pts.Count == 1) using (var b = new SolidBrush(s.Color)) g.FillEllipse(b, pts[0].X - 2, pts[0].Y - 2, 4, 4);
            pts.Clear();
        }

        static string Fmt(double v, double step)
        {
            int dec = step >= 1 ? 0 : (int)Math.Min(6, Math.Ceiling(-Math.Log10(step)));
            return v.ToString("F" + dec, CultureInfo.InvariantCulture);
        }
    }
}
