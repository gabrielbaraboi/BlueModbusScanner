using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ModbusScanner
{
    // B5 (1.17): gauges on the Large display (F11), for rows with limits or a range scale; the rest stay as digits.
    public partial class MainForm
    {
        bool bigDials;

        partial class BigDisplayForm
        {
            const float DStart = 150, DSweep = 240;
            readonly Dictionary<Tag, double> needle = new Dictionary<Tag, double>();
            Timer needleTimer;

            static bool HasDial(Tag t) { double a, b, c, d; return !AreaInfo.IsBit(t.Area) && !IsEnumUnit(t.Unit) && UsesDecimals(t) && Domain(t, true, out a, out b, out c, out d); }

            void SetDials(bool on)
            {
                main.bigDials = on; needle.Clear(); lastSig = ""; Invalidate();
                if (!on) return;
                int n = 0; foreach (var t in list) if (HasDial(t)) n++;
                if (n < list.Count) main.Notify((n == 0 ? Lang.T("No row on the display has limits") : Ui.Count(list.Count - n, Lang.T("row does not have"), Lang.T("rows do not have")) + Lang.T(" limits")) + Lang.T(" or a range scale, so it stays with digits. Limits: right-click in the table → Set → Limits…"), Lv.Info, false);
            }

            // the needle moves smoothly to the value; without animations, directly
            void StepNeedles()
            {
                bool busy = false;
                foreach (var t in list)
                {
                    double a, b, c, d, cur;
                    if (!main.bigDials || !t.HasValue || t.Error || double.IsNaN(t.Value) || !Domain(t, true, out a, out b, out c, out d)) continue;
                    double to = Math.Max(a, Math.Min(b, t.Value));
                    if (!needle.TryGetValue(t, out cur) || !main.AnimOn) { needle[t] = to; continue; }
                    if (Math.Abs(to - cur) < (b - a) * 0.002) { needle[t] = to; continue; }
                    needle[t] = cur + (to - cur) * 0.25; busy = true;
                }
                if (busy) Invalidate();
                if (busy && !needleTimer.Enabled) needleTimer.Start(); else if (!busy && needleTimer.Enabled) { needleTimer.Stop(); Invalidate(); }
            }

            void SetupDials()
            {
                needleTimer = new Timer { Interval = 40 };
                needleTimer.Tick += (s, e) => StepNeedles();
                FormClosed += (s, e) => needleTimer.Dispose();
            }

            // the value and unit sit in the middle of the gauge
            void DrawDial(Graphics g, Rectangle r, Tag t, string v, string u, bool err, Color ink, Color muted)
            {
                double min, max, lo, hi; Domain(t, true, out min, out max, out lo, out hi);
                var area = ValueArea(r); area.Height += r.Height * 0.06f;
                float th = Math.Max(4f, Math.Min(area.Width, area.Height) * 0.075f);
                // 240°: the height used is 3/4 of the diameter
                float dia = Math.Max(20f, Math.Min(area.Width, area.Height / 0.78f) - th - 2);
                var box = new RectangleF(area.X + (area.Width - dia) / 2, area.Y + th / 2 + 1, dia, dia);
                Func<double, float> A = x => (float)(DSweep * Math.Max(0, Math.Min(1, (x - min) / (max - min))));
                bool dark = main.bigDark; bool lim = Limits.Has(t);
                Action<float, float, Color, float, RectangleF> arc = (from, sweep, c, w, b) => { if (sweep > 0.3f) using (var p = new Pen(c, w)) g.DrawArc(p, b, DStart + from, sweep); };
                arc(0, DSweep, dark ? Color.FromArgb(55, 65, 81) : Color.FromArgb(226, 229, 234), th, box);
                var inner = RectangleF.Inflate(box, -th * 0.95f, -th * 0.95f);
                if (lim)
                {
                    arc(0, A(lo), Color.FromArgb(240, 150, 60), th * 0.3f, inner);
                    arc(A(lo), A(hi) - A(lo), Theme.BrandGreen, th * 0.3f, inner);
                    arc(A(hi), DSweep - A(hi), Color.FromArgb(240, 150, 60), th * 0.3f, inner);
                }
                bool ok = t.HasValue && !t.Error && !t.Paused; double cur;
                var vc = Limits.State(t) != 0 ? LimitColor : Theme.BrandCyan;
                if (ok && needle.TryGetValue(t, out cur))
                {
                    arc(0, A(cur), vc, th, box);
                    double an = (DStart + A(cur)) * Math.PI / 180; float cx = box.X + dia / 2, cy = box.Y + dia / 2, r1 = dia / 2 + th * 0.5f, r0 = dia / 2 - th * 1.5f;
                    using (var p = new Pen(ink, Math.Max(2f, th * 0.3f))) g.DrawLine(p, cx + (float)Math.Cos(an) * r0, cy + (float)Math.Sin(an) * r0, cx + (float)Math.Cos(an) * r1, cy + (float)Math.Sin(an) * r1);
                }
                var mid = new RectangleF(box.X + dia * 0.17f, box.Y + dia * 0.30f, dia * 0.66f, dia * 0.34f);
                float size = Math.Min(FitSize(g, v, "", mid), dia * 0.26f);
                using (var f = new Font("Segoe UI Semibold", size, FontStyle.Regular, GraphicsUnit.Pixel)) using (var b = new SolidBrush(ink))
                { var m = g.MeasureString(v, f); g.DrawString(v, f, b, mid.X + (mid.Width - m.Width) / 2, mid.Y + (mid.Height - m.Height) / 2); }
                using (var f = new Font("Segoe UI", Math.Max(9f, dia * 0.085f), GraphicsUnit.Pixel)) using (var b = new SolidBrush(muted))
                {
                    if (u.Length > 0) { var m = g.MeasureString(u, f); g.DrawString(u, f, b, box.X + (dia - m.Width) / 2, box.Y + dia * 0.63f); }
                    // ends of the scale, under the two ends of the arc
                    string s0 = Codec.Fmt(Math.Round(min, 3)), s1 = Codec.Fmt(Math.Round(max, 3)); float ey = box.Y + dia * 0.77f, ex = dia * 0.09f; var m1 = g.MeasureString(s1, f);
                    g.DrawString(s0, f, b, box.X + ex, ey); g.DrawString(s1, f, b, box.Right - ex - m1.Width, ey);
                }
            }
        }
    }
}
