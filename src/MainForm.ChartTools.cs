using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace ModbusScanner
{
    // 1.14:
    //  D4  second axis, zoom and scrolling on the chart
    //  F7  the chart as an image
    //  D2  mini chart in the table (the Trend column)
    public partial class MainForm
    {
        Button btnLive;
        FlowLayoutPanel chartButtons;   // 1.17.1: Copy + Clear chart; next to “Save image…”, with the Windows font, “Copy” was cut off

        void BuildChartTools(FlowLayoutPanel fc)
        {
            btnLive = new Button { Text = Lang.T("Back to live"), AutoSize = true, Enabled = false };
            btnLive.Click += (s, e) => chart.ResetView();
            var row0 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            row0.Controls.Add(btnLive);
            chart.ViewChanged += () => btnLive.Enabled = !chart.Live;
            chart.AxisToggled += s => { var t = s.Owner as Tag; if (t == null) return; PushUndo(Lang.T("Chart axis – ") + t.DisplayName); t.ChartRight = !t.ChartRight; SyncChartSeries(); };
            var bAxes = new Button { Text = Lang.T("Axes by unit"), AutoSize = true };
            new ToolTip().SetToolTip(bAxes, Lang.T("The first unit (e.g. V) on the left axis, the others (e.g. A) on the right one. One more click: a single axis."));
            bAxes.Click += (s, e) => AxesByUnit();
            row0.Controls.Add(bAxes); fc.Controls.Add(row0);
            var bSave = new Button { Text = Lang.T("Save image…"), AutoSize = true };
            bSave.Click += (s, e) => SaveChartImage();
            var bCopy = new Button { Text = Lang.T("Copy"), AutoSize = true };
            new ToolTip().SetToolTip(bCopy, Lang.T("Puts the chart in the clipboard as an image: paste it directly into Word or an email."));
            bCopy.Click += (s, e) => CopyChartImage();
            fc.Controls.Add(bSave);
            chartButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            chartButtons.Controls.Add(bCopy);
            fc.Controls.Add(chartButtons);
        }

        // the unit of the first series stays on the left; if the axes are already so (or there is a single unit), back to one axis
        internal void AxesByUnit()
        {
            var list = new List<Tag>();
            lock (tagsLock) foreach (var t in tags) if (t.Chart) list.Add(t);
            if (list.Count == 0) { Notify(Lang.T("There is nothing on the chart."), Lv.Info, false); return; }
            string first = IsEnumUnit(list[0].Unit) ? "" : list[0].Unit;
            bool any = false, same = true;
            foreach (var t in list)
            {
                bool right = (IsEnumUnit(t.Unit) ? "" : t.Unit) != first;
                if (right) any = true;
                if (t.ChartRight != right) same = false;
            }
            PushUndo(Lang.T("Chart axes"));
            foreach (var t in list) t.ChartRight = !(same && any) && (IsEnumUnit(t.Unit) ? "" : t.Unit) != first;
            SyncChartSeries();
            Notify(!any ? Lang.T("All series have the same unit. For two axes, click a series in the legend.") : same ? Lang.T("A single axis.") : Lang.T("On the left ") + (first.Length > 0 ? first : Lang.T("(no unit)")) + Lang.T(", the rest on the right."), Lv.Info, false);
        }

        string ChartTitle()
        {
            long end = chart.ViewEnd; var a = new DateTime(end - chart.ViewWindow.Ticks); var b = new DateTime(end);
            return a.ToString("dd.MM.yyyy HH:mm:ss") + " – " + b.ToString(a.Date == b.Date ? "HH:mm:ss" : "dd.MM.yyyy HH:mm:ss")
                + (currentTemplate.Length > 0 ? "   ·   " + currentTemplate : "") + (connDescription.Length > 0 ? "   ·   " + connDescription : "");
        }

        void SaveChartImage()
        {
            if (chart.Series.Count == 0) { Notify(Lang.T("There is nothing on the chart."), Lv.Info, false); return; }
            // the image is made now, not after choosing the name: the chart keeps moving
            using (var bmp = chart.ToImage(ChartTitle()))
            using (var d = new SaveFileDialog { Filter = Lang.T("PNG image (*.png)|*.png"), FileName = Lang.T("Chart ") + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".png" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { bmp.Save(d.FileName, ImageFormat.Png); Notify(Lang.T("Chart saved: ") + Path.GetFileName(d.FileName)); }
                catch (Exception ex) { Notify(Lang.T("Cannot save the image: ") + ex.Message, Lv.Error); }
            }
        }

        void CopyChartImage()
        {
            if (chart.Series.Count == 0) { Notify(Lang.T("There is nothing on the chart."), Lv.Info, false); return; }
            try { using (var bmp = chart.ToImage(ChartTitle())) Clipboard.SetImage(bmp); Notify(Lang.T("The chart is in the clipboard as an image (Ctrl+V in Word or an email)."), Lv.Ok, false); }
            catch (Exception ex) { Notify(Lang.T("Cannot copy the image: ") + ex.Message, Lv.Warn, false); }
        }

        // ---------- D2: mini chart ----------

        internal static PointF[] SparkPoints(IList<double> v, RectangleF r)
        {
            if (v.Count < 2) return new PointF[0];
            double min = double.MaxValue, max = double.MinValue;
            foreach (var x in v) { min = Math.Min(min, x); max = Math.Max(max, x); }
            var p = new PointF[v.Count];
            for (int i = 0; i < v.Count; i++)
                p[i] = new PointF(r.Left + r.Width * i / (v.Count - 1), max - min < 1e-12 ? r.Top + r.Height / 2 : r.Bottom - (float)((v[i] - min) / (max - min)) * r.Height);
            return p;
        }

        void PaintSparkCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != ColSpark) return;
            var t = TagAt(e.RowIndex);
            if (t == null) return;
            e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
            e.Handled = true;
            var r = new RectangleF(e.CellBounds.Left + Theme.S(5), e.CellBounds.Top + Theme.S(5), e.CellBounds.Width - Theme.S(12), e.CellBounds.Height - Theme.S(11));
            if (r.Width < 8 || r.Height < 4) return;
            var p = SparkPoints(t.Spark, r);
            if (p.Length < 2) return;
            var g = e.Graphics; var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            var col = Limits.State(t) != 0 ? LimitColor : t.Error || t.Paused ? Theme.StatusOff : Theme.CyanText;
            using (var pen = new Pen(col, 1.3f * Theme.Dpi)) Curve.Draw(g, pen, p, 1, !AreaInfo.IsBit(t.Area));
            float d = Theme.S(4); var last = p[p.Length - 1];
            using (var b = new SolidBrush(col)) g.FillEllipse(b, last.X - d / 2, last.Y - d / 2, d, d);
            g.SmoothingMode = old;
        }
    }
}
