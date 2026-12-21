using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // 1.13:
    //  F2  praguri pe rând – anunțate în Istoric la ieșire și la revenire
    //  F1  instantaneu – valorile de la un moment dat și ce s-a schimbat de atunci
    public partial class MainForm
    {
        // coloanele noi au indici la sfârșit (ca setările vechi să rămână bune), dar pe ecran stau lângă ce le e aproape
        void PlaceNewColumns()
        {
            var order = new List<int>();
            for (int c = 0; c < ColCount5; c++)
            {
                order.Add(c);
                if (c == ColName) order.Add(ColGroup);
                if (c == ColUnit) { order.Add(ColDiff); order.Add(ColSpark); order.Add(ColBits); order.Add(ColLimits); }
            }
            // o trecere ajunge pe Windows; repetăm până când ordinea e cea cerută
            for (int pass = 0; pass < 30; pass++)
            {
                bool ok = true;
                for (int i = 0; i < order.Count; i++) if (grid.Columns[order[i]].DisplayIndex != i) { ok = false; grid.Columns[order[i]].DisplayIndex = i; }
                if (ok) break;
            }
        }

        // ---------- F2: praguri ----------

        static readonly Color LimitColor = Color.FromArgb(196, 98, 0);
        static readonly Color LimitBack = Color.FromArgb(255, 232, 214);
        int limitsOut;   // câte rânduri sunt acum în afara pragurilor

        // după fiecare ciclu de citire, pe firul interfeței
        void TrackLimits(Tag[] snapshot, DateTime time)
        {
            foreach (var t in snapshot)
            {
                if (t.HasValue && !t.Error && !double.IsNaN(t.Value) && !double.IsInfinity(t.Value))
                {
                    t.Spark.Add(t.Value);
                    if (t.Spark.Count > ModbusScanner.Tag.SparkMax) t.Spark.RemoveAt(0);
                }
                if (!Limits.Has(t)) { t.LimTold = 0; continue; }
                if (!t.HasValue || t.Error || t.Paused) continue;   // fără valoare bună nu tragem concluzii
                int s = Limits.State(t);
                if (s != 0 && s != t.LimTold)
                {
                    t.LimTold = s; t.LimSince = time;
                    Notify(t.DisplayName + " (ID " + t.Slave + "): " + WithUnit(t) + ", " + Limits.StateText(t) + "  (normal " + Limits.Show(t) + ")", Lv.Warn);
                }
                else if (s == 0 && t.LimTold != 0 && Limits.ClearlyInside(t))
                {
                    t.LimTold = 0;
                    Notify(t.DisplayName + " (ID " + t.Slave + ") a revenit la normal: " + WithUnit(t) + ", după " + DurText(time - t.LimSince) + ".");
                }
            }
            CountLimits();
        }

        void CountLimits()
        {
            int n = 0;
            lock (tagsLock) foreach (var t in tags) if (Limits.State(t) != 0) n++;
            limitsOut = n;
        }

        static string WithUnit(Tag t) { return DisplayValue(t) + (t.Unit.Length > 0 && !IsEnumUnit(t.Unit) ? " " + t.Unit : ""); }

        internal static string DurText(TimeSpan d)
        {
            if (d.TotalSeconds < 60) return Math.Max(1, (int)d.TotalSeconds) + " s";
            if (d.TotalMinutes < 60) return (int)d.TotalMinutes + " min " + d.Seconds + " s";
            return (int)d.TotalHours + " h " + d.Minutes + " min";
        }

        // ---------- F1: instantaneu ----------

        class SnapVal { public Tag Def; public double V; public string Text; public string Raw; }
        Dictionary<Tag, SnapVal> snap;
        DateTime snapTime;
        double snapTol;            // schimbările mai mici (relativ) se ignoră
        bool snapOnlyChanged;
        Button btnSnap;

        void BuildSnapshotButton(Control bar)
        {
            btnSnap = new Button { Text = "Instantaneu", AutoSize = true, Margin = new Padding(10, 3, 3, 3) };
            new ToolTip { AutoPopDelay = 15000 }.SetToolTip(btnSnap, "Ține minte valorile de acum și arată apoi ce s-a schimbat față de ele.\nEx.: modifici un parametru pe aparat și vezi ce registru s-a mișcat.");
            btnSnap.Click += (s, e) => { if (snap == null) TakeSnapshot(); else ShowSnapshotMenu(); };
            bar.Controls.Add(btnSnap);
        }

        void TakeSnapshot()
        {
            var d = new Dictionary<Tag, SnapVal>();
            lock (tagsLock)
                foreach (var t in tags)
                    if (t.HasValue && !t.Error) d[t] = new SnapVal { Def = t.CloneDef(), V = t.Value, Text = DisplayValue(t), Raw = t.RawText };
            if (d.Count == 0) { Notify("Nu am valori de ținut minte. Citește întâi lista (F6).", Lv.Warn, false); return; }
            snap = d; snapTime = DateTime.Now;
            grid.Columns[ColDiff].Visible = true;
            UpdateSnapButton();
            if (snapOnlyChanged) ApplyFilter();
            Notify("Instantaneu cu " + Ui.Count(d.Count, "valoare", "valori") + ". Coloana „Față de instantaneu” arată ce se schimbă de acum.", Lv.Info);
        }

        void DropSnapshot()
        {
            if (snap == null) return;
            snap = null; snapOnlyChanged = false;
            grid.Columns[ColDiff].Visible = false;
            UpdateSnapButton();
            ApplyFilter();
        }

        void UpdateSnapButton() { btnSnap.Text = snap == null ? "Instantaneu" : "Față de " + snapTime.ToString("HH:mm:ss") + " ▾"; }

        // 0 = neschimbat sau necomparabil, 1 = schimbat; text = ce arată coloana
        internal static bool SnapCompare(Tag t, object snapVal, double tol, out string text)
        {
            var o = (SnapVal)snapVal;
            text = "";
            if (o == null || !t.HasValue || t.Error) return false;
            if (!t.SameLayout(o.Def)) { text = "rând modificat"; return false; }
            if (string.Equals(t.RawText, o.Raw)) return false;
            bool num = UsesDecimals(t) && !IsEnumUnit(t.Unit) && !double.IsNaN(o.V) && !double.IsNaN(t.Value) && !double.IsInfinity(o.V) && !double.IsInfinity(t.Value);
            if (num && tol > 0 && Math.Abs(t.Value - o.V) <= tol * Math.Abs(o.V)) return false;
            text = "era " + o.Text;
            if (num)
            {
                double delta = t.Value - o.V;
                text += "  (" + (delta >= 0 ? "+" : "−") + Codec.Fmt(Math.Abs(delta)) + ")";
            }
            return true;
        }

        bool SnapChanged(Tag t)
        {
            SnapVal o; string s;
            return snap != null && snap.TryGetValue(t, out o) && SnapCompare(t, o, snapTol, out s);
        }

        string SnapText(Tag t)
        {
            SnapVal o; string s;
            if (snap == null) return "";
            if (!snap.TryGetValue(t, out o)) return "nu era citit";
            SnapCompare(t, o, snapTol, out s);
            return s;
        }

        int SnapChangedCount()
        {
            int n = 0;
            lock (tagsLock) foreach (var t in tags) if (SnapChanged(t)) n++;
            return n;
        }

        void ShowSnapshotMenu()
        {
            var m = new ContextMenuStrip();
            int n = SnapChangedCount();
            m.Items.Add(new ToolStripMenuItem(n == 0 ? "Nimic schimbat față de " + snapTime.ToString("HH:mm:ss") : Ui.Count(n, "valoare schimbată", "valori schimbate") + " față de " + snapTime.ToString("HH:mm:ss")) { Enabled = false });
            m.Items.Add(new ToolStripMenuItem("Arată doar ce s-a schimbat", null, (s, e) => { snapOnlyChanged = !snapOnlyChanged; ApplyFilter(); }) { Checked = snapOnlyChanged });
            var tol = new ToolStripMenuItem("Ignoră schimbările mici");
            foreach (var x in new[] { 0, 0.005, 0.02, 0.1 })
            {
                double v = x;
                tol.DropDownItems.Add(new ToolStripMenuItem(x == 0 ? "Nu, arată orice schimbare" : "Sub " + (x * 100).ToString("0.#", CultureInfo.CurrentCulture) + " %", null, (s, e) => { snapTol = v; ApplyFilter(); }) { Checked = snapTol == x });
            }
            m.Items.Add(tol);
            m.Items.Add("Copiază ce s-a schimbat", null, (s, e) => CopySnapshotDiff());
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Instantaneu nou, cu valorile de acum", null, (s, e) => TakeSnapshot());
            m.Items.Add("Renunță la instantaneu", null, (s, e) => DropSnapshot());
            Glyphs.ApplyTo(m.Items);
            m.Closed += (s, e) => BeginInvoke((Action)(() => m.Dispose()));
            m.Show(btnSnap, new Point(0, btnSnap.Height));
        }

        string SnapshotDiffText()
        {
            var sb = new StringBuilder("Nume\tSlave\tZonă\tAdresă\tModicon\tLa " + snapTime.ToString("HH:mm:ss") + "\tAcum\tUnitate\r\n");
            int n = 0;
            lock (tagsLock)
                foreach (var t in tags)
                {
                    if (!SnapChanged(t)) continue;
                    n++;
                    sb.Append(t.DisplayName).Append('\t').Append(t.Slave).Append('\t').Append(AreaInfo.Short(t.Area)).Append('\t').Append(t.Address).Append('\t').Append(Ui.Modicon(t.Area, t.Address))
                      .Append('\t').Append(snap[t].Text).Append('\t').Append(DisplayValue(t)).Append('\t').Append(t.Unit).Append("\r\n");
                }
            return n == 0 ? null : sb.ToString();
        }

        void CopySnapshotDiff()
        {
            var s = SnapshotDiffText();
            if (s == null) { Notify("Nimic schimbat față de instantaneu.", Lv.Info, false); return; }
            try { Clipboard.SetText(s); Notify("Copiat ce s-a schimbat (se lipește direct în Excel).", Lv.Ok, false); } catch { }
        }
    }
}
