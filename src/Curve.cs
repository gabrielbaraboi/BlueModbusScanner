using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ModbusScanner
{
    // 1.17.1: the chart line, rounded. Monotone cubic interpolation (Fritsch–Carlson): it passes through every value read
    // and never goes above the maximum or below the minimum, so it does not invent peaks that were not measured.
    static class Curve
    {
        const float MinSpacing = 3f;   // below this many pixels between points the rounding is not visible: straight lines, faster

        // the slope at each point, from the first n points
        static float[] Slopes(IList<PointF> p, int n)
        {
            var m = new float[n]; if (n < 2) return m;
            var d = new float[n - 1];
            for (int i = 0; i < n - 1; i++) { float h = p[i + 1].X - p[i].X; d[i] = h > 0.01f ? (p[i + 1].Y - p[i].Y) / h : 0; }
            m[0] = d[0]; m[n - 1] = d[n - 2];
            for (int i = 1; i < n - 1; i++)
            {
                if (d[i - 1] * d[i] <= 0) { m[i] = 0; continue; }   // peak or plateau: horizontal tangent
                float h0 = p[i].X - p[i - 1].X, h1 = p[i + 1].X - p[i].X, w1 = 2 * h1 + h0, w2 = h1 + 2 * h0;
                m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i]);
            }
            return m;
        }

        // the Bézier points (3·(n−1) + 1); grow < 1: the last segment is only partly visible and the previous one moves smoothly to its new shape
        internal static PointF[] Bezier(IList<PointF> p, double grow)
        {
            int n = p.Count; var m = Slopes(p, n); float g = (float)Math.Max(0, Math.Min(1, grow));
            if (g < 1 && n >= 3) { var old = Slopes(p, n - 1); m[n - 2] = old[n - 2] + (m[n - 2] - old[n - 2]) * g; }
            var b = new PointF[3 * (n - 1) + 1]; b[0] = p[0];
            for (int i = 0; i < n - 1; i++)
            {
                float h = (p[i + 1].X - p[i].X) / 3;
                b[3 * i + 1] = new PointF(p[i].X + h, p[i].Y + m[i] * h);
                b[3 * i + 2] = new PointF(p[i + 1].X - h, p[i + 1].Y - m[i + 1] * h);
                b[3 * i + 3] = p[i + 1];
            }
            if (g < 1)
            {
                int k = b.Length - 4;   // de Casteljau: keep only the 0…g part of the last segment
                var a01 = Mid(b[k], b[k + 1], g); var a12 = Mid(b[k + 1], b[k + 2], g); var a23 = Mid(b[k + 2], b[k + 3], g);
                var c0 = Mid(a01, a12, g); var c1 = Mid(a12, a23, g);
                b[k + 1] = a01; b[k + 2] = c0; b[k + 3] = Mid(c0, c1, g);
            }
            return b;
        }

        static PointF Mid(PointF a, PointF b, float t) { return new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t); }

        // smooth = false: straight lines (bits). Returns the end of the line; fill = fill under the line, down to bottom (1.18)
        public static PointF Draw(Graphics g, Pen pen, IList<PointF> p, double grow, bool smooth, Brush fill = null, float bottom = 0)
        {
            int n = p.Count; if (n < 2) return n == 1 ? p[0] : PointF.Empty;
            bool curve = smooth && n > 2 && (p[n - 1].X - p[0].X) / (n - 1) >= MinSpacing;
            PointF[] a;
            if (curve) a = Bezier(p, grow);
            else { a = new PointF[n]; p.CopyTo(a, 0); if (grow < 1) a[n - 1] = Mid(a[n - 2], a[n - 1], (float)grow); }
            var end = a[a.Length - 1];
            if (fill != null)
                using (var path = new GraphicsPath())
                {
                    if (curve) path.AddBeziers(a); else path.AddLines(a);
                    path.AddLine(end, new PointF(end.X, bottom)); path.AddLine(new PointF(end.X, bottom), new PointF(a[0].X, bottom)); path.CloseFigure();
                    g.FillPath(fill, path);
                }
            if (curve) g.DrawBeziers(pen, a); else g.DrawLines(pen, a);
            return end;
        }
    }
}
