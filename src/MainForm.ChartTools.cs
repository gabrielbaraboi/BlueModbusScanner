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
    //  D4  a doua axă, zoom și derulare pe grafic
    //  F7  graficul ca imagine
    //  D2  mini-grafic în tabel (coloana Evoluție)
    public partial class MainForm
    {
        Button btnLive;
        FlowLayoutPanel chartButtons;   // 1.17.1: Copiază + Golește graficul; lângă „Salvează imaginea…”, la fontul din Windows, „Copiază” era tăiat

        void BuildChartTools(FlowLayoutPanel fc)
        {
            btnLive = new Button { Text = "Înapoi la live", AutoSize = true, Enabled = false };
            btnLive.Click += (s, e) => chart.ResetView();
            var row0 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            row0.Controls.Add(btnLive);
            chart.ViewChanged += () => btnLive.Enabled = !chart.Live;
            chart.AxisToggled += s => { var t = s.Owner as Tag; if (t == null) return; PushUndo("Axa pe grafic – " + t.DisplayName); t.ChartRight = !t.ChartRight; SyncChartSeries(); };
            var bAxes = new Button { Text = "Axe după unitate", AutoSize = true };
            new ToolTip().SetToolTip(bAxes, "Prima unitate (ex. V) pe axa din stânga, celelalte (ex. A) pe cea din dreapta. Încă un click: o singură axă.");
            bAxes.Click += (s, e) => AxesByUnit();
            row0.Controls.Add(bAxes); fc.Controls.Add(row0);
            var bSave = new Button { Text = "Salvează imaginea…", AutoSize = true };
            bSave.Click += (s, e) => SaveChartImage();
            var bCopy = new Button { Text = "Copiază", AutoSize = true };
            new ToolTip().SetToolTip(bCopy, "Pune graficul ca imagine în clipboard: îl lipești direct în Word sau în email.");
            bCopy.Click += (s, e) => CopyChartImage();
            fc.Controls.Add(bSave);
            chartButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            chartButtons.Controls.Add(bCopy);
            fc.Controls.Add(chartButtons);
        }

        // unitatea primei serii rămâne în stânga; dacă axele sunt deja așa (sau e o singură unitate), revine la o axă
        internal void AxesByUnit()
        {
            var list = new List<Tag>();
            lock (tagsLock) foreach (var t in tags) if (t.Chart) list.Add(t);
            if (list.Count == 0) { Notify("Nu e nimic pe grafic.", Lv.Info, false); return; }
            string first = IsEnumUnit(list[0].Unit) ? "" : list[0].Unit;
            bool any = false, same = true;
            foreach (var t in list)
            {
                bool right = (IsEnumUnit(t.Unit) ? "" : t.Unit) != first;
                if (right) any = true;
                if (t.ChartRight != right) same = false;
            }
            PushUndo("Axele graficului");
            foreach (var t in list) t.ChartRight = !(same && any) && (IsEnumUnit(t.Unit) ? "" : t.Unit) != first;
            SyncChartSeries();
            Notify(!any ? "Toate seriile au aceeași unitate. Pentru două axe, dă click pe o serie din legendă." : same ? "O singură axă." : "În stânga " + (first.Length > 0 ? first : "(fără unitate)") + ", în dreapta restul.", Lv.Info, false);
        }

        string ChartTitle()
        {
            long end = chart.ViewEnd; var a = new DateTime(end - chart.ViewWindow.Ticks); var b = new DateTime(end);
            return a.ToString("dd.MM.yyyy HH:mm:ss") + " – " + b.ToString(a.Date == b.Date ? "HH:mm:ss" : "dd.MM.yyyy HH:mm:ss")
                + (currentTemplate.Length > 0 ? "   ·   " + currentTemplate : "") + (connDescription.Length > 0 ? "   ·   " + connDescription : "");
        }

        void SaveChartImage()
        {
            if (chart.Series.Count == 0) { Notify("Nu e nimic pe grafic.", Lv.Info, false); return; }
            // imaginea se face acum, nu după ce alegi numele: graficul merge mai departe
            using (var bmp = chart.ToImage(ChartTitle()))
            using (var d = new SaveFileDialog { Filter = "Imagine PNG (*.png)|*.png", FileName = "Grafic " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".png" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { bmp.Save(d.FileName, ImageFormat.Png); Notify("Grafic salvat: " + Path.GetFileName(d.FileName)); }
                catch (Exception ex) { Notify("Nu pot salva imaginea: " + ex.Message, Lv.Error); }
            }
        }

        void CopyChartImage()
        {
            if (chart.Series.Count == 0) { Notify("Nu e nimic pe grafic.", Lv.Info, false); return; }
            try { using (var bmp = chart.ToImage(ChartTitle())) Clipboard.SetImage(bmp); Notify("Graficul e în clipboard, ca imagine (Ctrl+V în Word sau email).", Lv.Ok, false); }
            catch (Exception ex) { Notify("Nu pot copia imaginea: " + ex.Message, Lv.Warn, false); }
        }

        // ---------- D2: mini-graficul ----------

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
