using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Appearance (1.17):
    //  B1  compact / normal / spacious rows
    //  B2  details panel on the right of the table
    //  B3  range bar in the Value cell (for rows with limits)
    //  B4  the “Bits” column and bit names
    public partial class MainForm
    {
        // ---------- B1 ----------

        int density = 1;   // 0 compact, 1 normal, 2 spacious
        static readonly int[] DensityPad = { 2, 10, 20 };
        static readonly string[] DensityNames = { Lang.T("Compact rows"), Lang.T("Normal rows"), Lang.T("Spacious rows") };

        int GridRowHeight() { return (int)Math.Round(TextRenderer.MeasureText("Ag", grid.Columns[ColValue].DefaultCellStyle.Font).Height + DensityPad[density] * DpiScale()); }

        int normalRowH;

        void ApplyRowHeight()
        {
            if (normalRowH == 0) normalRowH = grid.RowTemplate.Height;   // the former height, at the normal text size
            int h = density == 1 && zoom == 1f ? normalRowH : GridRowHeight();
            grid.RowTemplate.Height = h;
            foreach (DataGridViewRow r in grid.Rows) r.Height = h;
        }

        void SetDensity(int d) { if (d < 0 || d > 2 || d == density) return; density = d; ApplyRowHeight(); }

        // ---------- the “Appearance” menu ----------

        ToolStripMenuItem BuildLookMenu()
        {
            var root = new ToolStripMenuItem(Lang.T("Appearance"));
            root.DropDownItems.Add("—");
            root.DropDownOpening += (s, e) =>
            {
                var it = root.DropDownItems; it.Clear();
                for (int i = 0; i < 3; i++) { int d = i; it.Add(new ToolStripMenuItem(DensityNames[i], null, (a, b) => SetDensity(d)) { Checked = density == i }); }
                it.Add(new ToolStripSeparator());
                it.Add(new ToolStripMenuItem(Lang.T("Details panel"), null, (a, b) => SetDetail(!detailOn)) { Checked = detailOn, ShortcutKeyDisplayString = "Ctrl+I" });
                it.Add(new ToolStripMenuItem(Lang.T("Range bar under the value (for rows with limits)"), null, (a, b) => SetRangeBar(!rangeBar)) { Checked = rangeBar });
                it.Add(new ToolStripMenuItem(Lang.T("Bits column"), null, (a, b) => SetColumnVisible(ColBits, !grid.Columns[ColBits].Visible)) { Checked = grid.Columns[ColBits].Visible });
                it.Add(new ToolStripSeparator());
                it.Add(new ToolStripMenuItem(Lang.T("Highlight values that change"), null, (a, b) => highlightChanges = !highlightChanges) { Checked = highlightChanges });
                it.Add(new ToolStripMenuItem(SystemInformation.TerminalServerSession ? Lang.T("Animations (off over Remote Desktop)") : Lang.T("Animations"), null, (a, b) => SetAnimations(!animUser)) { Checked = animUser });
            };
            return root;
        }

        void SaveDetailSettings(Dictionary<string, string> d)
        {
            d["ui.density"] = density.ToString(CultureInfo.InvariantCulture);
            d["ui.detail"] = detailOn ? "1" : "0"; d["ui.rangebar"] = rangeBar ? "1" : "0"; d["ui.anim"] = animUser ? "1" : "0";
            d["big.dials"] = bigDials ? "1" : "0"; d["chart.zones"] = chkZones.Checked ? "1" : "0";
        }

        void LoadDetailSettings(Dictionary<string, string> d)
        {
            string v; int n;
            if (d.TryGetValue("ui.density", out v) && int.TryParse(v, out n)) SetDensity(n);
            if (d.TryGetValue("ui.detail", out v)) SetDetail(v == "1");
            if (d.TryGetValue("ui.rangebar", out v)) rangeBar = v != "0";
            if (d.TryGetValue("ui.anim", out v)) animUser = v != "0";
            if (d.TryGetValue("big.dials", out v)) bigDials = v == "1";
            if (d.TryGetValue("chart.zones", out v)) chkZones.Checked = v != "0";
        }

        // ---------- B3: the range of a row ----------

        // min…max = the ends of the bar / gauge; normal is between lo and hi. Without a meaningful scale: false.
        internal static bool Domain(Tag t, bool useScaling, out double min, out double max, out double lo, out double hi)
        {
            lo = t.LimLo; hi = t.LimHi; min = max = double.NaN;
            bool l = !double.IsNaN(lo), h = !double.IsNaN(hi);
            double a, b, c, d;
            if (useScaling && t.Range.Length > 0 && Scaling.TryParseRange(t.Range, out a, out b, out c, out d)) { min = Math.Min(c, d); max = Math.Max(c, d); }
            else if (l && h && hi > lo) { double m = (hi - lo) * 0.2; min = lo - m; max = hi + m; }
            else if (h && hi > 0) { min = 0; max = hi * 1.2; }   // “max 16”: from 0
            else return false;
            if (!l) lo = min; if (!h) hi = max;
            return max > min;
        }

        bool rangeBar = true;
        void SetRangeBar(bool on) { rangeBar = on; grid.InvalidateColumn(ColValue); }

        internal static void DrawRange(Graphics g, RectangleF r, Tag t, double min, double max, double lo, double hi)
        {
            Func<double, float> X = v => r.Left + (float)(r.Width * Math.Max(0, Math.Min(1, (v - min) / (max - min))));
            using (var b = new SolidBrush(Color.FromArgb(244, 196, 160))) g.FillRectangle(b, r);   // outside the limits
            using (var b = new SolidBrush(Color.FromArgb(200, 224, 142))) g.FillRectangle(b, X(lo), r.Top, Math.Max(1, X(hi) - X(lo)), r.Height);
            if (!t.HasValue || t.Error || double.IsNaN(t.Value)) return;
            float w = Math.Max(3, r.Height * 0.9f), x = X(t.Value);
            using (var b = new SolidBrush(Limits.State(t) != 0 ? LimitColor : Color.Black)) g.FillRectangle(b, Math.Max(r.Left, Math.Min(r.Right - w, x - w / 2)), r.Top - Theme.S(2), w, r.Height + Theme.S(3));
        }

        void PaintRangeBar(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (!rangeBar || e.RowIndex < 0 || e.ColumnIndex != ColValue || e.Handled) return;
            var t = TagAt(e.RowIndex);
            double a, b, c, d;
            if (t == null || !Limits.Has(t) || !Domain(t, false, out a, out b, out c, out d)) return;
            e.Paint(e.ClipBounds, DataGridViewPaintParts.All);
            e.Handled = true;
            var r = new RectangleF(e.CellBounds.Left + Theme.S(6), e.CellBounds.Bottom - Theme.S(5), e.CellBounds.Width - Theme.S(13), Theme.S(2));
            if (r.Width > 20) DrawRange(e.Graphics, r, t, a, b, c, d);
        }

        // ---------- B4 ----------

        void PaintBitsCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != ColBits) return;
            var t = TagAt(e.RowIndex);
            if (t == null) return;
            uint v; int n = Bits.Count(t);
            if (n == 0) return;   // “—”, written as text
            e.PaintBackground(e.CellBounds, true); e.Handled = true;
            if (!Bits.Value(t, out v)) return;
            Bits.Draw(e.Graphics, v, n, new RectangleF(e.CellBounds.Left + Theme.S(5), e.CellBounds.Top + 2, e.CellBounds.Width - Theme.S(10), e.CellBounds.Height - 5), t.Paused ? Theme.StatusOff : Theme.BrandCyan, t.BitsDiff, BitsLevel(t));
        }

        void EditBitNames()
        {
            var sel = SelectedTags(); sel.RemoveAll(x => Bits.Count(x) == 0);
            if (sel.Count == 0) { Notify(Lang.T("Bits make sense for 16 or 32-bit integer types (INT16, UINT16, HEX16, BIN16, INT32, UINT32)."), Lv.Info, false); return; }
            var t = sel[0]; uint v; bool has = Bits.Value(t, out v);
            using (var f = new BitNamesForm(sel.Count == 1 ? t.DisplayName : Ui.Count(sel.Count, Lang.T("row"), Lang.T("rows")), Bits.Count(t), t.Bits, i => has ? Bits.On(v, i) : (bool?)null))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                SetBitNames(sel, f.Result);
            }
        }

        void SetBitNames(List<Tag> l, string names)
        {
            PushUndo(Lang.T("Bit names") + (l.Count == 1 ? " – " + l[0].DisplayName : ""));
            foreach (var t in l) t.Bits = names;
            if (names.Length > 0 && !detailOn && !grid.Columns[ColBits].Visible) SetColumnVisible(ColBits, true);
            ListChanged(); RefreshGrid();
        }

        // ---------- B2 ----------

        bool detailOn;
        TableLayoutPanel readLayout;
        Panel detailHost;
        DetailView detail;
        Button btnDetail;

        void BuildDetail(TableLayoutPanel t)
        {
            readLayout = t;
            detailHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Work, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(6, 3, 3, 3), Visible = false };
            detail = new DetailView(this);
            detailHost.Controls.Add(detail);
            Theme.Skip(detailHost); Theme.NoScale(detailHost);
            detailHost.Resize += (s, e) => detail.Fit();
            t.Controls.Add(detailHost, 1, 1);
            grid.SelectionChanged += (s, e) => { if (detailOn && !fillingGrid) detail.Show(SelectedTag()); };
            Shown += (s, e) => SetDetail(detailOn);   // the width, after the window scaling was applied
        }

        void SetDetail(bool on)
        {
            detailOn = on;
            readLayout.SuspendLayout();
            readLayout.ColumnStyles[1].Width = on ? Theme.S(300) : 0;
            detailHost.Visible = on;
            readLayout.ResumeLayout(true);
            if (btnDetail != null) btnDetail.Text = on ? Lang.T("Details ◂") : Lang.T("Details ▸");
            if (on) detail.Show(SelectedTag());
        }

        class DetailView : Control
        {
            readonly MainForm main;
            Tag t; string sig = "";
            readonly List<KeyValuePair<Rectangle, Action>> links = new List<KeyValuePair<Rectangle, Action>>();
            readonly Font small, bold, big, mono;

            public DetailView(MainForm m)
            {
                main = m;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                BackColor = Theme.Work; Font = new Font("Segoe UI", 9.5f);
                small = new Font("Segoe UI", 8.25f); bold = new Font("Segoe UI", 11f, FontStyle.Bold); big = new Font("Consolas", 22f, FontStyle.Bold); mono = new Font("Consolas", 9.75f);
                Location = Point.Empty; Height = 10;
            }

            public Tag Current { get { return t; } }
            public void Fit() { var h = Parent; if (h == null) return; int room = h.Height - 2; if (Height < room || need <= room) Height = room; int w = Math.Max(80, h.Width - 2 - (Height > room ? SystemInformation.VerticalScrollBarWidth : 0)); if (Width != w) Width = w; }
            int need;   // height of the content; the scroll bar appears only when it does not fit
            public void Show(Tag x) { if (t != x) { t = x; var p = Parent as Panel; if (p != null) p.AutoScrollPosition = Point.Empty; } sig = ""; Invalidate(); }

            // at every table refresh: redraws only if something changed
            public void Tick()
            {
                if (t == null) return;
                bool still; lock (main.tagsLock) still = main.tags.Contains(t);
                if (!still) { Show(main.SelectedTag()); return; }
                var s = t.RawText + "|" + t.Status + "|" + t.Time.Ticks + "|" + t.Spark.Count + "|" + t.Paused + t.Name + t.Unit + t.Bits + t.LimLo + t.LimHi + t.Decimals + t.Scale + t.Type + t.Order + t.Address + t.Slave + t.Min + t.Max;
                if (s != sig) { sig = s; Invalidate(); }
            }

            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); bool h = false; foreach (var l in links) if (l.Key.Contains(e.Location)) h = true; Cursor = h ? Cursors.Hand : Cursors.Default; }
            protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); foreach (var l in links) if (l.Key.Contains(e.Location)) { var a = l.Value; BeginInvoke(a); return; } }

            int Line(Graphics g, string s, Font f, Color c, int x, int y, int w, TextFormatFlags extra = TextFormatFlags.Left)
            {
                var fl = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | extra;
                TextRenderer.DrawText(g, s, f, new Rectangle(x, y, w, f.Height + 2), c, fl);
                return y + f.Height + Theme.S(3);
            }

            void Link(Graphics g, string s, int x, ref int y, Action a)
            {
                int w = TextRenderer.MeasureText(s, Font).Width;
                TextRenderer.DrawText(g, s, Font, new Point(x, y), Ui.Accent, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                links.Add(new KeyValuePair<Rectangle, Action>(new Rectangle(x - 2, y - 2, w + 4, Font.Height + 4), a));
                y += Font.Height + Theme.S(6);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.Clear(Theme.Work); links.Clear();
                int x = Theme.S(12), y = Theme.S(10), w = Width - 2 * x;
                // × closes the panel
                var close = new Rectangle(Width - Theme.S(26), Theme.S(6), Theme.S(20), Theme.S(20));
                TextRenderer.DrawText(g, "✕", Font, close, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                links.Add(new KeyValuePair<Rectangle, Action>(close, () => main.SetDetail(false)));
                if (t == null) { Line(g, Lang.T("Select a row in the table."), Font, Theme.Muted, x, y, w - Theme.S(20)); return; }
                y = Line(g, t.DisplayName, bold, Theme.Text, x, y, w - Theme.S(20));
                y = Line(g, "ID " + t.Slave + "  ·  " + AreaInfo.Short(t.Area) + " " + t.Address + "  ·  " + Ui.Modicon(t.Area, t.Address), small, Theme.Muted, x, y, w);
                y = Line(g, Codec.Name(t.Type) + (AreaInfo.IsBit(t.Area) ? "" : " " + Codec.OrderLabel(t.Type, t.Order) + Lang.T("  ·  scale ") + Scaling.Show(t)), small, Theme.Muted, x, y, w) + Theme.S(6);

                int lim = Limits.State(t); bool err = t.Error && !t.Paused;
                string val = !t.HasValue ? "—" : UsesDecimals(t) && !IsEnumUnit(t.Unit) ? NiceValue(t, t.Value) : DisplayValue(t), unit = IsEnumUnit(t.Unit) ? "" : t.Unit;
                int uw = unit.Length > 0 ? TextRenderer.MeasureText(unit, bold).Width : 0;
                var vf = big; int vw = TextRenderer.MeasureText(g, val, vf, Size.Empty, TextFormatFlags.NoPadding).Width;
                if (vw + uw > w) { vf = bold; vw = TextRenderer.MeasureText(g, val, vf, Size.Empty, TextFormatFlags.NoPadding).Width; }
                var vc = err || t.Paused || !t.HasValue ? Theme.PausedText : lim != 0 ? LimitColor : Ui.Accent;
                TextRenderer.DrawText(g, val, vf, new Rectangle(x, y, w, vf.Height + 2), vc, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                if (uw > 0) TextRenderer.DrawText(g, unit, bold, new Point(x + Math.Min(vw, w - uw) + Theme.S(6), y + vf.Height - bold.Height - Theme.S(2)), Theme.Muted, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                y += vf.Height + Theme.S(4);
                y = Line(g, t.Paused ? Lang.T("Paused, not read") : t.HasValue || t.Error ? main.StatusText(t) : Lang.T("Not read yet"), Font, err ? Ui.Err : lim != 0 ? LimitColor : Theme.Muted, x, y, w) + Theme.S(4);

                double a, b, lo, hi;
                if (Limits.Has(t) && Domain(t, false, out a, out b, out lo, out hi))
                {
                    var r = new RectangleF(x, y + Theme.S(4), w, Theme.S(5)); DrawRange(g, r, t, a, b, lo, hi);
                    y += Theme.S(14);
                }
                if (Limits.Has(t)) y = Line(g, Lang.T("Limits: ") + Limits.Show(t), small, Theme.Muted, x, y, w) + Theme.S(4);

                // the trend, with the lowest and highest of the visible values
                if (t.Spark.Count >= 2)
                {
                    double mn = double.MaxValue, mx = double.MinValue; foreach (var q in t.Spark) { mn = Math.Min(mn, q); mx = Math.Max(mx, q); }
                    var r = new Rectangle(x, y + Theme.S(4), w, Theme.S(80));
                    using (var p = new Pen(Theme.GridLine)) g.DrawRectangle(p, r);
                    var pts = SparkPoints(t.Spark, new RectangleF(r.Left + 3, r.Top + Theme.S(6), r.Width - Theme.S(9), r.Height - Theme.S(12)));
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    var col = lim != 0 ? LimitColor : Theme.CyanText;
                    using (var p = new Pen(col, 1.6f * Theme.Dpi)) Curve.Draw(g, p, pts, 1, !AreaInfo.IsBit(t.Area));
                    float dd = Theme.S(6); using (var br = new SolidBrush(col)) g.FillEllipse(br, pts[pts.Length - 1].X - dd / 2, pts[pts.Length - 1].Y - dd / 2, dd, dd);
                    g.SmoothingMode = SmoothingMode.Default;
                    y = r.Bottom + Theme.S(3);
                    Line(g, Ui.Count(t.Spark.Count, Lang.T("value"), Lang.T("values")), small, Theme.Muted, x, y, w);
                    y = Line(g, NiceValue(t, mn) + " … " + NiceValue(t, mx), small, Theme.Muted, x, y, w, TextFormatFlags.Right) + Theme.S(6);
                }

                // the small table
                Action<string, string, Font> row = null;
                row = (k, v, f) => { if (v.Length == 0) return; TextRenderer.DrawText(g, k, Font, new Point(x, y), Theme.Muted, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding); y = Line(g, v, f, Theme.Text, x + Theme.S(88), y, w - Theme.S(88)); };
                row("Min / max", double.IsNaN(t.Min) ? "" : NiceValue(t, t.Min) + " / " + NiceValue(t, t.Max), mono);
                row(Lang.T("Raw"), t.RawText, mono);
                row(Lang.T("Read at"), t.HasValue ? t.Time.ToString("HH:mm:ss") + (t.RespMs >= 0 ? Lang.T("  in ") + t.RespMs + " ms" : "") : "", Font);
                if (t.IntervalMs > 0) row("Interval", IntervalText(t.IntervalMs), Font);
                if (t.Group.Length > 0) row(Lang.T("Group"), t.Group, Font);
                y += Theme.S(6);

                int n = Bits.Count(t); uint bv;
                if (n > 0)
                {
                    y = Line(g, Lang.T("Bits"), new Font(Font, FontStyle.Bold), Theme.Text, x, y, w);
                    bool has = Bits.Value(t, out bv);
                    for (int part = n / 16 - 1; part >= 0; part--)
                    {
                        var r = new RectangleF(x, y, w, Theme.S(16)); uint pv = (bv >> (part * 16)) & 0xFFFF;
                        Bits.Draw(g, has ? pv : 0, 16, r, Theme.BrandCyan, (t.BitsDiff >> (part * 16)) & 0xFFFF, main.BitsLevel(t));
                        for (int i = 0; i < 16; i += 1)
                        {
                            var c = Bits.Cell(i, 16, r);
                            TextRenderer.DrawText(g, (i + part * 16).ToString(), small, new Rectangle((int)(c.Left + c.Width / 2) - Theme.S(12), y + Theme.S(16), Theme.S(24), small.Height), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
                        }
                        y += Theme.S(18) + small.Height + Theme.S(2);
                    }
                    foreach (var kv in Bits.Names(t.Bits))
                    {
                        if (kv.Key >= n) continue;
                        bool on = has && Bits.On(bv, kv.Key); int sq = Theme.S(11);
                        using (var br = new SolidBrush(on ? Theme.BrandCyan : Color.FromArgb(222, 222, 222))) g.FillRectangle(br, x, y + (Font.Height - sq) / 2 + 1, sq, sq);
                        y = Line(g, kv.Key + "  " + kv.Value, Font, on ? Theme.Text : Theme.Muted, x + Theme.S(18), y, w - Theme.S(18));
                    }
                    y += Theme.S(4);
                    Link(g, t.Bits.Length > 0 ? Lang.T("Change bit names…") : Lang.T("Name the bits…"), x, ref y, main.EditBitNames);
                }
                Link(g, Limits.Has(t) ? Lang.T("Change limits…") : Lang.T("Set limits…"), x, ref y, main.AskLimits);
                y += Theme.S(6);
                need = y; int want = Math.Max(y, Parent != null ? Parent.Height - 2 : y);
                if (Math.Abs(want - Height) > 1) BeginInvoke((Action)(() => { Height = want; Fit(); }));
            }
        }
    }
}
