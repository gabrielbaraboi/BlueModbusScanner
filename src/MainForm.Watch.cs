using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // 1.13:
    //  F2  limits per row – announced in History when crossed and when back to normal
    //  F1  snapshot – the values at a given moment and what changed since
    public partial class MainForm
    {
        // new columns have indices at the end (so older settings stay valid), but on screen they sit next to related ones
        void PlaceNewColumns()
        {
            var order = new List<int>();
            for (int c = 0; c < ColCount5; c++)
            {
                order.Add(c);
                if (c == ColName) order.Add(ColGroup);
                if (c == ColUnit) { order.Add(ColDiff); order.Add(ColSpark); order.Add(ColBits); order.Add(ColLimits); }
            }
            // one pass is enough on Windows; repeat until the order is the requested one
            for (int pass = 0; pass < 30; pass++)
            {
                bool ok = true;
                for (int i = 0; i < order.Count; i++) if (grid.Columns[order[i]].DisplayIndex != i) { ok = false; grid.Columns[order[i]].DisplayIndex = i; }
                if (ok) break;
            }
        }

        // ---------- F2: limits ----------

        static readonly Color LimitColor = Color.FromArgb(196, 98, 0);
        static readonly Color LimitBack = Color.FromArgb(255, 232, 214);
        int limitsOut;   // how many rows are outside the limits now

        // after every reading cycle, on the UI thread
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
                if (!t.HasValue || t.Error || t.Paused) continue;   // no conclusions without a good value
                int s = Limits.State(t);
                if (s != 0 && s != t.LimTold)
                {
                    t.LimTold = s; t.LimSince = time;
                    Notify(t.DisplayName + " (ID " + t.Slave + "): " + WithUnit(t) + ", " + Limits.StateText(t) + "  (normal " + Limits.Show(t) + ")", Lv.Warn);
                }
                else if (s == 0 && t.LimTold != 0 && Limits.ClearlyInside(t))
                {
                    t.LimTold = 0;
                    Notify(t.DisplayName + " (ID " + t.Slave + Lang.T(") is back to normal: ") + WithUnit(t) + Lang.T(", after ") + DurText(time - t.LimSince) + ".");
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

        // ---------- F1: snapshot ----------

        class SnapVal { public Tag Def; public double V; public string Text; public string Raw; }
        Dictionary<Tag, SnapVal> snap;
        DateTime snapTime;
        double snapTol;            // smaller (relative) changes are ignored
        bool snapOnlyChanged;
        Button btnSnap;

        void BuildSnapshotButton(Control bar)
        {
            btnSnap = new Button { Text = Lang.T("Snapshot"), AutoSize = true, Margin = new Padding(10, 3, 3, 3) };
            new ToolTip { AutoPopDelay = 15000 }.SetToolTip(btnSnap, Lang.T("Remembers the current values and then shows what changed since.\nE.g.: change a parameter on the device and see which register moved."));
            btnSnap.Click += (s, e) => { if (snap == null) TakeSnapshot(); else ShowSnapshotMenu(); };
            bar.Controls.Add(btnSnap);
        }

        void TakeSnapshot()
        {
            var d = new Dictionary<Tag, SnapVal>();
            lock (tagsLock)
                foreach (var t in tags)
                    if (t.HasValue && !t.Error) d[t] = new SnapVal { Def = t.CloneDef(), V = t.Value, Text = DisplayValue(t), Raw = t.RawText };
            if (d.Count == 0) { Notify(Lang.T("There are no values to remember. Read the list first (F6)."), Lv.Warn, false); return; }
            snap = d; snapTime = DateTime.Now;
            grid.Columns[ColDiff].Visible = true;
            UpdateSnapButton();
            if (snapOnlyChanged) ApplyFilter();
            Notify(Lang.T("Snapshot with ") + Ui.Count(d.Count, Lang.T("value"), Lang.T("values")) + Lang.T(". The “Since snapshot” column shows what changes from now on."), Lv.Info);
        }

        void DropSnapshot()
        {
            if (snap == null) return;
            snap = null; snapOnlyChanged = false;
            grid.Columns[ColDiff].Visible = false;
            UpdateSnapButton();
            ApplyFilter();
        }

        void UpdateSnapButton() { btnSnap.Text = snap == null ? Lang.T("Snapshot") : Lang.T("Since ") + snapTime.ToString("HH:mm:ss") + " ▾"; }

        // 0 = unchanged or not comparable, 1 = changed; text = what the column shows
        internal static bool SnapCompare(Tag t, object snapVal, double tol, out string text)
        {
            var o = (SnapVal)snapVal;
            text = "";
            if (o == null || !t.HasValue || t.Error) return false;
            if (!t.SameLayout(o.Def)) { text = Lang.T("row changed"); return false; }
            if (string.Equals(t.RawText, o.Raw)) return false;
            bool num = UsesDecimals(t) && !IsEnumUnit(t.Unit) && !double.IsNaN(o.V) && !double.IsNaN(t.Value) && !double.IsInfinity(o.V) && !double.IsInfinity(t.Value);
            if (num && tol > 0 && Math.Abs(t.Value - o.V) <= tol * Math.Abs(o.V)) return false;
            text = Lang.T("was ") + o.Text;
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
            if (!snap.TryGetValue(t, out o)) return Lang.T("was not read");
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
            m.Items.Add(new ToolStripMenuItem(n == 0 ? Lang.T("Nothing changed since ") + snapTime.ToString("HH:mm:ss") : Ui.Count(n, Lang.T("value changed"), Lang.T("values changed")) + Lang.T(" since ") + snapTime.ToString("HH:mm:ss")) { Enabled = false });
            m.Items.Add(new ToolStripMenuItem(Lang.T("Show only what changed"), null, (s, e) => { snapOnlyChanged = !snapOnlyChanged; ApplyFilter(); }) { Checked = snapOnlyChanged });
            var tol = new ToolStripMenuItem(Lang.T("Ignore small changes"));
            foreach (var x in new[] { 0, 0.005, 0.02, 0.1 })
            {
                double v = x;
                tol.DropDownItems.Add(new ToolStripMenuItem(x == 0 ? Lang.T("No, show any change") : Lang.T("Below ") + (x * 100).ToString("0.#", CultureInfo.CurrentCulture) + " %", null, (s, e) => { snapTol = v; ApplyFilter(); }) { Checked = snapTol == x });
            }
            m.Items.Add(tol);
            m.Items.Add(Lang.T("Copy what changed"), null, (s, e) => CopySnapshotDiff());
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.T("New snapshot, with the current values"), null, (s, e) => TakeSnapshot());
            m.Items.Add(Lang.T("Discard the snapshot"), null, (s, e) => DropSnapshot());
            Glyphs.ApplyTo(m.Items);
            m.Closed += (s, e) => BeginInvoke((Action)(() => m.Dispose()));
            m.Show(btnSnap, new Point(0, btnSnap.Height));
        }

        string SnapshotDiffText()
        {
            var sb = new StringBuilder(Lang.T("Name\tSlave\tArea\tAddress\tModicon\tAt ") + snapTime.ToString("HH:mm:ss") + Lang.T("\tNow\tUnit\r\n"));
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
            if (s == null) { Notify(Lang.T("Nothing changed since the snapshot."), Lv.Info, false); return; }
            try { Clipboard.SetText(s); Notify(Lang.T("Copied what changed (it pastes directly into Excel)."), Lv.Ok, false); } catch { }
        }
    }
}
