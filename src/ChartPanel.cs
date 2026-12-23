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
        public string Unit = "";
        public bool Right;      // 1.14: on the right axis
        public object Owner;    // the table row
        public bool Bit;        // 1.17.1: 0 / 1, drawn with straight lines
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

    // simple hand-drawn chart (does not depend on external libraries)
    public class ChartPanel : Control
    {
        public readonly List<Series> Series = new List<Series>();
        public TimeSpan Window = TimeSpan.FromMinutes(1);
        public bool Paused;
        DateTime pausedAt;
        int mouseX = -1;

        static readonly Color[] Palette =
        {
            // the first four: BlueNote colours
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
            Theme.Skip(this);   // draws its own theme colours
        }

        public void SetPaused(bool p) { Paused = p; pausedAt = DateTime.Now; Invalidate(); }


        static double NiceStep(double range, int target)
        {
            if (range <= 0) return 1;
            double raw = range / target;
            double mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double n = raw / mag;
            double s = n < 1.5 ? 1 : n < 3 ? 2 : n < 7 ? 5 : 10;
            return s * mag;
        }

        // ---------- 1.14: zoom and scrolling in time ----------
        long viewEnd;            // 0 = live (the right edge is “now”)
        TimeSpan zoomWindow;     // the window chosen with the wheel; zero = the one from the list
        int dragX = -1; long dragEnd;
        readonly List<KeyValuePair<Rectangle, Series>> legendHits = new List<KeyValuePair<Rectangle, Series>>();
        Rectangle lastPlot;
        public event Action ViewChanged;
        public event Action<Series> AxisToggled;   // click on a series in the legend

        public bool Live { get { return viewEnd == 0 && zoomWindow == TimeSpan.Zero; } }
        long NowTicks { get { return (Paused ? pausedAt : DateTime.Now).Ticks; } }
        internal TimeSpan ViewWindow { get { return zoomWindow > TimeSpan.Zero ? zoomWindow : Window; } }
        internal long ViewEnd { get { return viewEnd > 0 ? viewEnd : NowTicks; } }

        // 1.17: smooth flow – while reading, the live chart is redrawn once it has moved by at least half a pixel,
        // and the new segment grows up to the last value. For long windows this means rarely; if drawing is slow, even less often.
        public bool Smooth;
        const int GrowMs = 280;
        DateTime grownAt = DateTime.MinValue; long drawnEnd; double drawMs; DateTime drawnAt;
        internal bool AtNow { get { return viewEnd == 0; } }
        internal bool Pulsing { get { return Smooth && viewEnd == 0 && !Paused && (DateTime.Now - grownAt).TotalMilliseconds < HaloMs; } }
        const int HaloMs = 700;
        internal bool Growing { get { return Smooth && viewEnd == 0 && !Paused && (DateTime.Now - grownAt).TotalMilliseconds < GrowMs; } }
        public void NewPoints() { grownAt = DateTime.Now; }

        internal bool StepSmooth()
        {
            if (!Smooth || Paused || viewEnd != 0 || lastPlot.Width <= 0 || Series.Count == 0) return false;
            if ((DateTime.Now - drawnAt).TotalMilliseconds < drawMs * 4) return true;
            double px = (NowTicks - drawnEnd) / (double)ViewWindow.Ticks * lastPlot.Width;
            if (Growing || Pulsing || easing || px >= 0.5) Invalidate();
            return true;
        }

        public void ResetView() { viewEnd = 0; zoomWindow = TimeSpan.Zero; Changed(); }
        void Changed() { Invalidate(); var h = ViewChanged; if (h != null) h(); }

        void SetView(long end, TimeSpan w)
        {
            zoomWindow = w == Window ? TimeSpan.Zero : w;
            long oldest = long.MaxValue;
            foreach (var s in Series) if (s.T.Count > 0) oldest = Math.Min(oldest, s.T[0]);
            if (oldest != long.MaxValue) end = Math.Max(end, Math.Min(NowTicks, oldest + w.Ticks / 4));   // do not get lost in the empty area, left of the first values
            viewEnd = end >= NowTicks ? 0 : end;
            Changed();
        }

        // the moment under the mouse stays in place
        internal void ZoomAt(int x, double factor)
        {
            long w = ViewWindow.Ticks, nw = Math.Max(TimeSpan.TicksPerSecond * 2, Math.Min(ChartHistory.Keep.Ticks, (long)(w * factor)));
            if (nw == w) return;
            var p = lastPlot.Width > 0 ? lastPlot : new Rectangle(0, 0, Math.Max(1, Width), Height);
            double f = Math.Max(0, Math.Min(1, (x - p.Left) / (double)p.Width));
            long t = ViewEnd - w + (long)(w * f);
            SetView(t + (long)(nw * (1 - f)), new TimeSpan(nw));
        }

        internal void PanTo(long end) { SetView(end, ViewWindow); }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); var f = FindForm(); if (f != null && Form.ActiveForm == f) Focus(); }   // the wheel goes to the focused control
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ZoomAt(e.X, e.Delta > 0 ? 0.8 : 1.25);
            var h = e as HandledMouseEventArgs; if (h != null) h.Handled = true;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            foreach (var kv in legendHits)
                if (kv.Key.Contains(e.Location)) { var h = AxisToggled; if (h != null) h(kv.Value); return; }
            if (lastPlot.Contains(e.Location)) { dragX = e.X; dragEnd = ViewEnd; Cursor = Cursors.SizeWE; }
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragX = -1; Cursor = Cursors.Default; }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (lastPlot.Contains(e.Location)) ResetView(); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); mouseX = e.X;
            if (dragX >= 0 && Math.Abs(e.X - dragX) > 2 && lastPlot.Width > 0)
                PanTo(dragEnd - (long)((e.X - dragX) / (double)lastPlot.Width * ViewWindow.Ticks));
            else if (dragX < 0)
            {
                bool leg = false; foreach (var kv in legendHits) if (kv.Key.Contains(e.Location)) leg = true;
                Cursor = leg ? Cursors.Hand : Cursors.Default;
            }
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); mouseX = -1; Invalidate(); }

        // one axis: the Y range of its series, from the visible points
        class Axis { public double Min, Max, Step; public string Unit = ""; }

        Axis MakeAxis(bool right, bool two, long t0, long t1, int height)
        {
            var ax = new Axis();
            double min = double.MaxValue, max = double.MinValue;
            var units = new List<string>();
            foreach (var s in Series)
            {
                if (two && s.Right != right) continue;
                if (!string.IsNullOrEmpty(s.Unit) && !units.Contains(s.Unit)) units.Add(s.Unit);
                for (int i = Math.Max(0, s.LowerBound(t0) - 1); i < s.T.Count; i++)
                {
                    if (s.T[i] > t1) break;
                    double v = s.V[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    if (v < min) min = v; if (v > max) max = v;
                }
            }
            if (min > max) { min = 0; max = 1; }
            if (max - min < 1e-9) { double c = min; min = c - Math.Max(1, Math.Abs(c) * 0.05); max = c + Math.Max(1, Math.Abs(c) * 0.05); }
            double pad = (max - min) * 0.06; min -= pad; max += pad;
            ax.Step = NiceStep(max - min, Math.Max(2, height / 50));
            ax.Min = Math.Floor(min / ax.Step) * ax.Step; ax.Max = Math.Ceiling(max / ax.Step) * ax.Step;
            ax.Unit = string.Join(", ", units.ToArray());
            return ax;
        }

        // ---------- M1 (1.18): the scale settles smoothly ----------
        Axis easeL, easeR; DateTime easedAt; bool easing, still;
        TimeSpan easedWindow; int easedSeries;

        static double First(Axis a) { return Math.Ceiling(a.Min / a.Step - 0.01) * a.Step; }

        Axis Ease(Axis to, ref Axis shown)
        {
            // directly: without animations, for images, in history, for another time window or other series
            if (still || !Smooth || viewEnd != 0 || shown == null || easedWindow != ViewWindow || easedSeries != Series.Count) { if (!still) { shown = to; easedWindow = ViewWindow; easedSeries = Series.Count; } return to; }
            double k = 1 - Math.Exp(-Math.Max(1, Math.Min(200, (DateTime.Now - easedAt).TotalMilliseconds)) / 90), span = to.Max - to.Min;
            double lo = shown.Min + (to.Min - shown.Min) * k, hi = shown.Max + (to.Max - shown.Max) * k;
            if (Math.Abs(lo - to.Min) + Math.Abs(hi - to.Max) < span * 0.004 || hi - lo > span * 40) { shown = to; return to; }
            easing = true;
            // the grid step belongs to the new scale; while the old scale is much larger, thin it out so labels do not overlap
            double step = to.Step; while ((hi - lo) / step > 30) step *= 5;
            return shown = new Axis { Min = lo, Max = hi, Step = step, Unit = to.Unit };
        }

        // ---------- S1 (1.18): limits on the chart ----------
        public bool Zones = true;

        // a single pair of limits per axis: green band; several: dashed lines in each series' colour
        void DrawZones(Graphics g, Rectangle plot, Axis axL, Axis axR, bool two)
        {
            if (!Zones) return;
            for (int side = 0; side < (two ? 2 : 1); side++)
            {
                var ax = side == 1 ? axR : axL; var with = new List<Series>(); bool same = true; Tag first = null;
                foreach (var s in Series)
                {
                    if (two && s.Right != (side == 1)) continue;
                    var t = s.Owner as Tag; if (t == null || !Limits.Has(t)) continue;
                    if (first == null) first = t; else if (!t.LimLo.Equals(first.LimLo) || !t.LimHi.Equals(first.LimHi)) same = false;
                    with.Add(s);
                }
                if (first == null) continue;
                Func<double, float> Y = v => Math.Max(plot.Top, Math.Min(plot.Bottom, plot.Bottom - (float)((v - ax.Min) / (ax.Max - ax.Min) * plot.Height)));
                if (same && !(two && side == 1))   // on the second axis, a second band would mix with the first: lines only
                {
                    float top = double.IsNaN(first.LimHi) ? plot.Top : Y(first.LimHi), bot = double.IsNaN(first.LimLo) ? plot.Bottom : Y(first.LimLo);
                    if (bot > top) using (var b = new SolidBrush(Color.FromArgb(38, Theme.BrandGreen))) g.FillRectangle(b, plot.Left, top, plot.Width, bot - top);
                }
                foreach (var s in with)
                {
                    var t = (Tag)s.Owner; bool band = same && !(two && side == 1);
                    foreach (var v in new[] { t.LimLo, t.LimHi })
                    {
                        if (double.IsNaN(v) || v < ax.Min || v > ax.Max) continue;
                        using (var p = new Pen(band ? Color.FromArgb(150, Theme.GreenText) : Color.FromArgb(150, SeriesColor(s)), 1)) { p.DashStyle = DashStyle.Dash; g.DrawLine(p, plot.Left, Y(v), plot.Right, Y(v)); }
                    }
                    if (band) break;
                }
            }
        }

        public bool TwoAxes { get { bool l = false, r = false; foreach (var s in Series) if (s.Right) r = true; else l = true; return l && r; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            growNow = Growing ? Math.Max(0, Math.Min(1, (DateTime.Now - grownAt).TotalMilliseconds / GrowMs)) : 1;
            growNow = 1 - (1 - growNow) * (1 - growNow);
            easing = false;
            Draw(e.Graphics, Width, Height, mouseX);
            growNow = 1; drawnEnd = ViewEnd; drawnAt = DateTime.Now; drawMs = sw.Elapsed.TotalMilliseconds;
        }
        double growNow = 1;   // how much of the last segment is visible (a saved image always has it whole)

        // F7: the chart as an image, with a title on top
        public Bitmap ToImage(string title)
        {
            int w = Math.Max(900, Width), h = Math.Max(420, Height), top = (int)(30 * Theme.Dpi);
            var bmp = new Bitmap(w, h + top);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using (var f = new Font(Font, FontStyle.Bold)) g.DrawString(title, f, Brushes.Black, 8 * Theme.Dpi, 7 * Theme.Dpi);
                g.TranslateTransform(0, top);
                var keepPlot = lastPlot; var keepHits = new List<KeyValuePair<Rectangle, Series>>(legendHits);
                still = true; try { Draw(g, w, h, -1); } finally { still = false; }
                lastPlot = keepPlot; legendHits.Clear(); legendHits.AddRange(keepHits);
            }
            return bmp;
        }

        // 1.10: subtle grid, legend on the right (name + value), vertical line that follows the mouse,
        // with a dot on each series and the time below; 1.14: second axis on the right, zoom and scrolling
        void Draw(Graphics g, int Width, int Height, int mouseX)
        {
            var back = Theme.Work;
            using (var bb = new SolidBrush(back)) g.FillRectangle(bb, 0, 0, Width, Height);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var ci = CultureInfo.InvariantCulture;
            var grid = new Pen(Theme.GridLine);
            var axis = new Pen(Theme.Line);
            var textBrush = new SolidBrush(Theme.Muted);
            float k = Theme.Dpi;

            var win = ViewWindow;
            long t1 = ViewEnd, t0 = t1 - win.Ticks;
            bool two = TwoAxes;
            var axL = Ease(MakeAxis(false, two, t0, t1, Height), ref easeL);
            var axR = two ? Ease(MakeAxis(true, true, t0, t1, Height), ref easeR) : null;
            easedAt = DateTime.Now;
            double min = axL.Min, max = axL.Max, step = axL.Step;

            // cursor: the time under the mouse and the index in each series
            int left = (int)(40 * k);
            for (double y = First(axL); y <= max + step * 0.01; y += step)
                left = Math.Max(left, (int)g.MeasureString(Fmt(y, step), Font).Width + (int)(10 * k));

            int rightW = 0;   // labels of the right axis
            if (two) for (double y = First(axR); y <= axR.Max + axR.Step * 0.01; y += axR.Step) rightW = Math.Max(rightW, (int)g.MeasureString(Fmt(y, axR.Step), Font).Width + (int)(8 * k));
            int unitH = two || axL.Unit.Length > 0 ? (int)(Font.Height + 2 * k) : 0;

            // legend on the right: width by the longest name + value
            var nameFont = Font;
            var valFont = new Font(Font, FontStyle.Bold);
            int rowH = (int)(nameFont.Height * 1.25f + 4 * k);
            int legendW = 0;
            if (Series.Count > 0)
            {
                foreach (var s in Series)
                    legendW = Math.Max(legendW, (int)Math.Max(g.MeasureString(s.Name, nameFont).Width, g.MeasureString(LastValue(s), valFont).Width + (two ? 80 : 40) * k));
                legendW = (int)Math.Min(Math.Max(legendW + 30 * k, 150 * k), 300 * k);
                if (Width - left - legendW - rightW < 260 * k) legendW = 0;   // narrow window: legend over the chart, as before
            }
            var plot = new Rectangle(left, (int)(10 * k) + unitH, Math.Max(10, Width - left - (int)(14 * k) - legendW - rightW), Math.Max(10, Height - unitH - (int)(10 * k) - (int)(26 * k)));
            lastPlot = plot; legendHits.Clear();
            // units sit above the axes
            if (axL.Unit.Length > 0) g.DrawString(axL.Unit, Font, textBrush, Math.Max(0, plot.Left - g.MeasureString(axL.Unit, Font).Width / 2), 6 * k);
            if (two && axR.Unit.Length > 0) { float uw = g.MeasureString(axR.Unit, Font).Width; g.DrawString(axR.Unit, Font, textBrush, Math.Min(Width - uw, plot.Right - uw / 2), 6 * k); }
            if (two)
                for (double y = First(axR); y <= axR.Max + axR.Step * 0.01; y += axR.Step)
                {
                    float py = plot.Bottom - (float)((y - axR.Min) / (axR.Max - axR.Min) * plot.Height);
                    g.DrawLine(axis, plot.Right, py, plot.Right + 3 * k, py);
                    var rl = Fmt(y, axR.Step);
                    g.DrawString(rl, Font, textBrush, plot.Right + 4 * k, py - g.MeasureString(rl, Font).Height / 2);
                }

            DrawZones(g, plot, axL, axR, two);   // 1.18
            for (double y = First(axL); y <= max + step * 0.01; y += step)
            {
                float py = plot.Bottom - (float)((y - min) / (max - min) * plot.Height);
                g.DrawLine(grid, plot.Left, py, plot.Right, py);
                var lbl = Fmt(y, step);
                var sz = g.MeasureString(lbl, Font);
                g.DrawString(lbl, Font, textBrush, plot.Left - sz.Width - 4 * k, py - sz.Height / 2);
            }

            // time axis
            double secs = win.TotalSeconds;
            double[] steps = { 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200, 14400, 21600, 43200, 86400 };
            double xs = steps[steps.Length - 1];
            foreach (var st in steps) if (secs / st <= Math.Max(3, plot.Width / (90 * k))) { xs = st; break; }
            long stepTicks = (long)(xs * TimeSpan.TicksPerSecond);
            long first = (t0 / stepTicks + 1) * stepTicks;
            string fmt = xs < 60 ? "HH:mm:ss" : "HH:mm";
            if (xs < 1) fmt = "HH:mm:ss.f";
            bool otherDay = new DateTime(t0).Date != DateTime.Today;   // 1.21: yesterday's values: the date too
            if (otherDay) fmt = xs >= 86400 ? "dd.MM" : "dd.MM " + fmt;
            for (long t = first; t <= t1; t += stepTicks)
            {
                float px = plot.Left + (float)((t - t0) / (double)(t1 - t0) * plot.Width);
                g.DrawLine(grid, px, plot.Top, px, plot.Bottom);
                var lbl = new DateTime(t).ToString(fmt, ci);
                var sz = g.MeasureString(lbl, Font);
                g.DrawString(lbl, Font, textBrush, px - sz.Width / 2, plot.Bottom + 4 * k);
            }
            // only the left and bottom axes, no frame
            g.DrawLine(axis, plot.Left, plot.Top, plot.Left, plot.Bottom);
            g.DrawLine(axis, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
            if (two) g.DrawLine(axis, plot.Right, plot.Top, plot.Right, plot.Bottom);

            // series
            var tips = new List<KeyValuePair<PointF, Series>>();
            g.SetClip(plot);
            foreach (var s in Series)
            {
                var ax = two && s.Right ? axR : axL; min = ax.Min; max = ax.Max;
                int i0 = Math.Max(0, s.LowerBound(t0) - 1);
                var pts = new List<PointF>();
                int lastPx = int.MinValue;
                for (int i = i0; i < s.T.Count; i++)
                {
                    if (s.T[i] > t1 && pts.Count > 0) { AddPoint(pts, s, i, t0, t1, min, max, plot); break; }
                    double v = s.V[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) { Flush(g, s, pts, 1, plot); continue; }
                    float px = plot.Left + (float)((s.T[i] - t0) / (double)(t1 - t0) * plot.Width);
                    // decimation: at most ~2 points per pixel
                    if ((int)px == lastPx && pts.Count > 1 && i + 1 < s.T.Count) continue;
                    lastPx = (int)px;
                    AddPoint(pts, s, i, t0, t1, min, max, plot);
                }
                // the last point has just arrived: its segment grows
                bool fresh = growNow < 1 && pts.Count > 1 && s.T.Count > 1 && s.T[s.T.Count - 1] <= t1 && !double.IsNaN(s.V[s.T.Count - 1]) && !double.IsNaN(s.V[s.T.Count - 2]);
                bool live = !still && viewEnd == 0 && pts.Count > 0 && s.T.Count > 0 && s.T[s.T.Count - 1] <= t1 && !double.IsNaN(s.V[s.T.Count - 1]);
                var end = Flush(g, s, pts, fresh ? growNow : 1, plot);
                if (live) tips.Add(new KeyValuePair<PointF, Series>(end, s));
            }
            g.ResetClip();
            // M2 (1.18): the live end of each line; at every new value, a circle that widens and fades
            double halo = Pulsing ? (DateTime.Now - grownAt).TotalMilliseconds / HaloMs : 1;
            foreach (var kv in tips)
            {
                if (kv.Key.X < plot.Left || kv.Key.Y < plot.Top - 1 || kv.Key.Y > plot.Bottom + 1) continue;
                var c = SeriesColor(kv.Value); float r = 3.2f * k, hr = (float)(r + 9 * k * halo);
                if (halo < 1) using (var b = new SolidBrush(Color.FromArgb((int)(110 * (1 - halo)), c))) g.FillEllipse(b, kv.Key.X - hr, kv.Key.Y - hr, 2 * hr, 2 * hr);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, kv.Key.X - r, kv.Key.Y - r, 2 * r, 2 * r);
            }

            // the line that follows the mouse: dot on each series + time below, on the axis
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
                    var ax = two && s.Right ? axR : axL;
                    float py = plot.Bottom - (float)((v - ax.Min) / (ax.Max - ax.Min) * plot.Height);
                    if (py < plot.Top || py > plot.Bottom) continue;
                    float r = 4 * k;
                    using (var b = new SolidBrush(SeriesColor(s))) g.FillEllipse(b, mouseX - r, py - r, 2 * r, 2 * r);
                    using (var p = new Pen(back, 1.5f)) g.DrawEllipse(p, mouseX - r, py - r, 2 * r, 2 * r);
                }
                var ts = new DateTime(cursorT).ToString(otherDay ? "dd.MM HH:mm:ss" : "HH:mm:ss", ci);
                var tsz = g.MeasureString(ts, valFont);
                var tr = new RectangleF(mouseX - tsz.Width / 2 - 4 * k, plot.Bottom + 2 * k, tsz.Width + 8 * k, tsz.Height + 2 * k);
                using (var b = new SolidBrush(Theme.BrandBlack)) g.FillRectangle(b, tr);
                g.DrawString(ts, valFont, Brushes.White, tr.X + 4 * k, tr.Y + 1 * k);
            }

            if (legendW > 0)
            {
                // legend on the right: coloured dot, name, value (at the mouse or the last one) in bold
                int lx = plot.Right + rightW + (int)(16 * k), ly = (int)(10 * k);
                var head = cursorT > 0 ? Lang.T("at ") + new DateTime(cursorT).ToString("HH:mm:ss", ci) : Lang.T("last value");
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
                    legendHits.Add(new KeyValuePair<Rectangle, Series>(new Rectangle(lx, ly, legendW - (int)(18 * k), rowH + nameFont.Height), s));
                    string val = cursorT > 0 ? ValueAt(s, cursorT) : LastValue(s);
                    if (two && s.Right) { float vw = g.MeasureString(val, valFont).Width; g.DrawString(Lang.T("(right)"), nameFont, textBrush, lx + 14 * k + vw + 4 * k, ly + nameFont.Height); }
                    using (var vb = new SolidBrush(Theme.Text)) g.DrawString(val, valFont, vb, lx + 14 * k, ly + nameFont.Height);   // 1.11: the value in black (cyan / light green are not readable on white); the colour is in the dot
                    ly += rowH + nameFont.Height;
                }
            }
            else
            {
                // narrow window: legend over the chart, in the top left corner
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
                var msg = Lang.T("Check “Chart” for the registers in the Read / write tab and start reading.");
                var sz = g.MeasureString(msg, Font);
                g.DrawString(msg, Font, textBrush, plot.Left + (plot.Width - sz.Width) / 2, plot.Top + (plot.Height - sz.Height) / 2);
            }
            string mark = Paused ? Lang.T("PAUSED") : viewEnd > 0 ? Lang.T("HISTORY") : null;
            if (mark != null) using (var pb = new SolidBrush(Theme.BrandRed)) g.DrawString(mark, valFont, pb, plot.Right - g.MeasureString(mark, valFont).Width - 6 * k, plot.Top + 6 * k);
            grid.Dispose(); axis.Dispose(); textBrush.Dispose(); valFont.Dispose();
        }

        // on the dark theme, slightly lighter series colours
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
            return i < 0 ? "—" : Show(s, s.V[i]);
        }

        static string LastValue(Series s) { return s.T.Count == 0 ? "—" : Show(s, s.V[s.T.Count - 1]); }

        static string Show(Series s, double v) { var t = s.Owner as Tag; return t != null ? MainForm.NiceValue(t, v) : Codec.Nice(v); }

        static void AddPoint(List<PointF> pts, Series s, int i, long t0, long t1, double min, double max, Rectangle plot)
        {
            float px = plot.Left + (float)((s.T[i] - t0) / (double)(t1 - t0) * plot.Width);
            float py = plot.Bottom - (float)((s.V[i] - min) / (max - min) * plot.Height);
            if (py < -10000) py = -10000; if (py > 10000) py = 10000;
            pts.Add(new PointF(px, py));
        }

        PointF Flush(Graphics g, Series s, List<PointF> pts, double grow, Rectangle plot)
        {
            var end = pts.Count > 0 ? pts[pts.Count - 1] : PointF.Empty; var col = SeriesColor(s);
            if (pts.Count >= 2)
                using (var p = new Pen(col, 1.8f * Theme.Dpi))
                using (var fill = Series.Count == 1 ? new LinearGradientBrush(new Rectangle(plot.X, plot.Y - 1, plot.Width, plot.Height + 2), Color.FromArgb(60, col), Color.FromArgb(4, col), LinearGradientMode.Vertical) : null)   // S2: a single series
                    end = Curve.Draw(g, p, pts, grow, !s.Bit, fill, plot.Bottom);
            else if (pts.Count == 1) using (var b = new SolidBrush(col)) g.FillEllipse(b, pts[0].X - 2, pts[0].Y - 2, 4, 4);
            pts.Clear();
            return end;
        }

        static string Fmt(double v, double step)
        {
            int dec = step >= 1 ? 0 : (int)Math.Min(6, Math.Ceiling(-Math.Log10(step)));
            return v.ToString("F" + dec, CultureInfo.InvariantCulture);
        }
    }
}
