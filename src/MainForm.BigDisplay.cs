using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace ModbusScanner
{
    // C3: “Large display” – 1…12 chosen values, with large digits, name and unit, in a separate window
    // (it can be moved to a second monitor, made full screen or kept on top). During commissioning
    // it is readable from a distance, without the table. The values come from normal reading; the window does not communicate.
    public partial class MainForm
    {
        BigDisplayForm bigForm;
        const int BigMax = 12;
        // what it remembers between openings / starts
        bool bigDark, bigTop;
        Rectangle bigBounds = Rectangle.Empty;

        void ShowBigDisplay()
        {
            var sel = SelectedTags();
            if (sel.Count == 0) { Notify(Lang.T("First select the rows (1…12) for the large display."), Lv.Info, false); return; }
            int asked = sel.Count;
            if (sel.Count > BigMax) sel = sel.GetRange(0, BigMax);
            if (bigForm == null || bigForm.IsDisposed)
            {
                bigForm = new BigDisplayForm(this);
                if (bigBounds != Rectangle.Empty && Screen.FromRectangle(bigBounds).WorkingArea.IntersectsWith(bigBounds))
                {
                    bigForm.StartPosition = FormStartPosition.Manual;
                    bigForm.Bounds = bigBounds;
                }
                bigForm.SetTags(sel);
                bigForm.Show();
            }
            else
            {
                bigForm.SetTags(sel);
                if (bigForm.WindowState == FormWindowState.Minimized) bigForm.WindowState = FormWindowState.Normal;
                bigForm.Activate();
            }
            if (asked > BigMax) Notify(Lang.T("The large display shows at most ") + BigMax + Lang.T(" values – the first ") + BigMax + Lang.T(" of the ") + asked + Lang.T(" selected are shown."), Lv.Warn, false);
            else Notify(Lang.T("Large display: ") + Ui.Count(sel.Count, Lang.T("value"), Lang.T("values")) + (poller.Running ? "." : Lang.T(" – start reading to keep it updated.")), poller.Running ? Lv.Ok : Lv.Info);
        }

        void SaveBigSettings(Dictionary<string, string> d)
        {
            d["big.dark"] = bigDark ? "1" : "0";
            d["big.top"] = bigTop ? "1" : "0";
            if (bigBounds != Rectangle.Empty)
                d["big.bounds"] = bigBounds.X + "," + bigBounds.Y + "," + bigBounds.Width + "," + bigBounds.Height;
        }

        void LoadBigSettings(Dictionary<string, string> d)
        {
            string v;
            if (d.TryGetValue("big.dark", out v)) bigDark = v == "1";
            if (d.TryGetValue("big.top", out v)) bigTop = v == "1";
            if (d.TryGetValue("big.bounds", out v))
            {
                var p = v.Split(',');
                int x, y, w, h;
                if (p.Length == 4 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out w) && int.TryParse(p[3], out h) && w >= 200 && h >= 150)
                    bigBounds = new Rectangle(x, y, w, h);
            }
        }

        // what a tile shows: the value, the unit and a short state
        void BigTileText(Tag t, out string value, out string unit, out string status, out bool err)
        {
            unit = t.Unit.Length > 0 && !IsEnumUnit(t.Unit) ? t.Unit : "";
            status = ""; err = false;
            if (t.Paused) { value = "—"; status = Lang.T("⏸ paused"); return; }
            if (t.Error) { value = "—"; status = "⚠ " + t.Status; err = true; return; }
            if (!t.HasValue) { value = "…"; status = poller.Running ? Lang.T("waiting for the first read") : Lang.T("reading is stopped"); return; }
            value = DisplayValue(t);
            if (t.Time != DateTime.MinValue && (DateTime.Now - t.Time).TotalSeconds > Math.Max(10, 3 * (double)nInterval.Value / 1000.0 + t.IntervalMs / 1000.0))
                status = Lang.T("read at ") + t.Time.ToString("HH:mm:ss");
        }

        partial class BigDisplayForm : AppForm
        {
            readonly MainForm main;
            readonly List<Tag> list = new List<Tag>();
            readonly Timer timer;
            bool full;
            FormWindowState beforeFull;
            FormBorderStyle borderBeforeFull;
            string lastSig = "";
            int hoverTile = -1;

            public BigDisplayForm(MainForm main)
            {
                OwnTheme = true;
                this.main = main;
                Text = Lang.T("Large display – ") + AboutForm.AppName;
                Font = new Font("Segoe UI", 9.5f);
                ShowInTaskbar = true;
                Icon = main.Icon;
                Size = new Size(900, 560);
                MinimumSize = new Size(260, 180);
                StartPosition = FormStartPosition.CenterScreen;
                DoubleBuffered = true;
                SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
                KeyPreview = true;
                TopMost = main.bigTop;
                KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.F11) { ToggleFull(); e.Handled = true; }
                    else if (e.KeyCode == Keys.Escape) { if (full) ToggleFull(); else Close(); e.Handled = true; }
                };
                MouseMove += (s, e) => hoverTile = TileAt(e.Location);
                MouseDoubleClick += (s, e) => ToggleFull();
                ContextMenuStrip = BuildMenu();
                SetupDials();   // 1.17
                timer = new Timer { Interval = 250 };
                timer.Tick += (s, e) => Tick();
                Shown += (s, e) => timer.Start();
                FormClosing += (s, e) => { if (!full && WindowState == FormWindowState.Normal) main.bigBounds = Bounds; };
                FormClosed += (s, e) => { timer.Dispose(); main.SaveSettings(); };
                ResizeEnd += (s, e) => { if (!full && WindowState == FormWindowState.Normal) main.bigBounds = Bounds; };
                Move += (s, e) => { if (!full && WindowState == FormWindowState.Normal && Visible) main.bigBounds = Bounds; };
            }

            public int Count { get { return list.Count; } }
            public bool Dark { get { return main.bigDark; } }

            public void SetTags(List<Tag> tags)
            {
                list.Clear();
                foreach (var t in tags) if (list.Count < BigMax) list.Add(t);
                lastSig = "";
                Invalidate();
            }

            ContextMenuStrip BuildMenu()
            {
                var m = new ContextMenuStrip();
                var dark = new ToolStripMenuItem(Lang.T("Dark theme (for a panel / screen in the plant)")) { CheckOnClick = true, Checked = main.bigDark };
                dark.CheckedChanged += (s, e) => { main.bigDark = dark.Checked; Invalidate(); };
                var top = new ToolStripMenuItem(Lang.T("Always on top")) { CheckOnClick = true, Checked = main.bigTop };
                top.CheckedChanged += (s, e) => { main.bigTop = top.Checked; TopMost = top.Checked; };
                var fs = new ToolStripMenuItem(Lang.T("Full screen"), null, (s, e) => ToggleFull()) { ShortcutKeyDisplayString = Lang.T("F11 / double-click") };
                var add = new ToolStripMenuItem(Lang.T("Put the rows selected in the table"), null, (s, e) =>
                {
                    var sel = main.SelectedTags();
                    if (sel.Count > 0) SetTags(sel.Count > BigMax ? sel.GetRange(0, BigMax) : sel);
                });
                var rem = new ToolStripMenuItem(Lang.T("Remove this value"), null, (s, e) => { if (hoverTile >= 0 && hoverTile < list.Count) { list.RemoveAt(hoverTile); lastSig = ""; Invalidate(); } });
                m.Opening += (s, e) => { rem.Enabled = hoverTile >= 0 && hoverTile < list.Count; rem.Text = rem.Enabled ? Lang.T("Remove “") + list[hoverTile].DisplayName + "”" : Lang.T("Remove this value"); };
                var dials = new ToolStripMenuItem(Lang.T("Gauges (for rows with limits or a range scale)")) { CheckOnClick = true, Checked = main.bigDials };
                dials.CheckedChanged += (s, e) => SetDials(dials.Checked);
                m.Items.Add(dials); m.Items.Add(dark); m.Items.Add(top); m.Items.Add(fs);
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(add); m.Items.Add(rem);
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(new ToolStripMenuItem(Lang.T("Close"), null, (s, e) => Close()) { ShortcutKeyDisplayString = "Esc" });
                return m;
            }

            public void ToggleFull()
            {
                if (!full)
                {
                    beforeFull = WindowState; borderBeforeFull = FormBorderStyle;
                    FormBorderStyle = FormBorderStyle.None;
                    WindowState = FormWindowState.Normal;
                    Bounds = Screen.FromControl(this).Bounds;
                    full = true;
                }
                else
                {
                    FormBorderStyle = borderBeforeFull;
                    full = false;
                    if (main.bigBounds != Rectangle.Empty) Bounds = main.bigBounds;
                    WindowState = beforeFull;
                }
            }

            public bool IsFull { get { return full; } }

            void Tick()
            {
                // removes the rows deleted meanwhile from the list
                for (int i = list.Count - 1; i >= 0; i--) { bool still; lock (main.tagsLock) still = main.tags.Contains(list[i]); if (!still) list.RemoveAt(i); }
                var sig = new System.Text.StringBuilder();
                foreach (var t in list) { string v, u, st; bool er; main.BigTileText(t, out v, out u, out st, out er); sig.Append(t.DisplayName).Append(v).Append(u).Append(st).Append('|'); }
                var s = sig.ToString();
                if (s != lastSig) { lastSig = s; Invalidate(); }
                if (main.bigDials) StepNeedles();
            }

            void GridShape(int n, out int cols, out int rows)
            {
                var c = ClientSize;
                bool wide = c.Width >= c.Height * 1.2;
                if (n <= 1) { cols = 1; rows = 1; return; }
                if (n == 2) { cols = wide ? 2 : 1; rows = wide ? 1 : 2; return; }
                if (n == 3) { cols = wide ? 3 : 1; rows = wide ? 1 : 3; return; }
                if (n == 4) { cols = 2; rows = 2; return; }
                if (n <= 6) { cols = wide ? 3 : 2; rows = wide ? 2 : 3; return; }
                if (n <= 9) { cols = 3; rows = 3; return; }
                cols = wide ? 4 : 3; rows = wide ? 3 : 4;
            }

            public Rectangle TileRect(int i)
            {
                int cols, rows; GridShape(list.Count, out cols, out rows);
                const int gap = 10;
                var c = ClientSize;
                int w = (c.Width - gap * (cols + 1)) / cols, h = (c.Height - gap * (rows + 1)) / rows;
                int col = i % cols, row = i / cols;
                return new Rectangle(gap + col * (w + gap), gap + row * (h + gap), Math.Max(10, w), Math.Max(10, h));
            }

            int TileAt(Point p) { for (int i = 0; i < list.Count; i++) if (TileRect(i).Contains(p)) return i; return -1; }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                bool dark = main.bigDark;
                var back = dark ? Color.FromArgb(17, 24, 39) : Color.FromArgb(236, 239, 243);
                var tile = dark ? Color.FromArgb(31, 41, 55) : Color.White;
                var ink = dark ? Color.FromArgb(249, 250, 251) : Color.FromArgb(31, 41, 55);
                var muted = dark ? Color.FromArgb(156, 163, 175) : Color.FromArgb(107, 114, 128);
                var errTile = dark ? Color.FromArgb(69, 26, 26) : Color.FromArgb(253, 236, 236);
                var errInk = dark ? Color.FromArgb(252, 165, 165) : Color.FromArgb(185, 28, 28);
                g.Clear(back);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                if (list.Count == 0)
                {
                    using (var f = new Font("Segoe UI", 14f))
                    using (var b = new SolidBrush(muted))
                        g.DrawString(Lang.T("No values. Select rows in Read / write and choose “Large display” (F11)."), f, b, new RectangleF(20, 20, ClientSize.Width - 40, ClientSize.Height - 40));
                    return;
                }
                // digits have the same size on all tiles (the one that fits all); long texts (states) fit by themselves
                float common = float.MaxValue;
                for (int i = 0; i < list.Count; i++)
                {
                    string v0, u0, s0; bool e0;
                    main.BigTileText(list[i], out v0, out u0, out s0, out e0);
                    if (v0.Length > 9) continue;
                    common = Math.Min(common, FitSize(g, v0, u0, ValueArea(TileRect(i))));
                }
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list[i];
                    var r = TileRect(i);
                    string v, u, st; bool err;
                    main.BigTileText(t, out v, out u, out st, out err);
                    using (var path = Rounded(r, Math.Min(14, r.Height / 8)))
                    using (var b = new SolidBrush(err ? errTile : tile))
                        g.FillPath(b, path);
                    int pad = Math.Max(8, r.Height / 14);
                    float nameSize = Math.Max(9f, Math.Min(26f, r.Height * 0.085f));
                    using (var f = new Font("Segoe UI", nameSize, GraphicsUnit.Pixel))
                    using (var b = new SolidBrush(muted))
                    {
                        var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                        g.DrawString(t.DisplayName, f, b, new RectangleF(r.X + pad, r.Y + pad, r.Width - 2 * pad, nameSize * 1.5f), sf);
                    }
                    if (main.bigDials && !err && HasDial(t)) DrawDial(g, r, t, v, u, err, ink, muted);
                    else
                    {
                    // the value: as large as fits in the width and in ~55 % of the height
                    var valArea = ValueArea(r);
                    float unitSize = Math.Max(9f, Math.Min(40f, valArea.Height * 0.28f));
                    float size = v.Length > 9 || common == float.MaxValue ? FitSize(g, v, u, valArea) : common;
                    using (var uf = new Font("Segoe UI", unitSize, GraphicsUnit.Pixel))
                    {
                        float uw = u.Length > 0 ? g.MeasureString(" " + u, uf).Width : 0;
                        Font vf = new Font("Segoe UI Semibold", size, FontStyle.Regular, GraphicsUnit.Pixel);
                        var vm = g.MeasureString(v, vf);
                        float total = vm.Width + uw;
                        float x = valArea.X + (valArea.Width - total) / 2, y = valArea.Y + (valArea.Height - vm.Height) / 2;
                        using (var b = new SolidBrush(err ? errInk : ink)) g.DrawString(v, vf, b, x, y);
                        if (uw > 0) using (var b = new SolidBrush(muted)) g.DrawString(" " + u, uf, b, x + vm.Width - uf.Size * 0.15f, y + vm.Height - uf.GetHeight(g) * 1.35f);
                        vf.Dispose();
                    }
                    }
                    if (st.Length > 0)
                        using (var f = new Font("Segoe UI", Math.Max(9f, nameSize * 0.85f), GraphicsUnit.Pixel))
                        using (var b = new SolidBrush(err ? errInk : muted))
                        {
                            var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, Alignment = StringAlignment.Far };
                            g.DrawString(st, f, b, new RectangleF(r.X + pad, r.Bottom - pad - nameSize * 1.3f, r.Width - 2 * pad, nameSize * 1.4f), sf);
                        }
                }
            }

            static RectangleF ValueArea(Rectangle r)
            {
                int pad = Math.Max(8, r.Height / 14);
                float nameSize = Math.Max(9f, Math.Min(26f, r.Height * 0.085f));
                return new RectangleF(r.X + pad, r.Y + pad + nameSize * 1.5f, r.Width - 2 * pad, r.Height - 2 * pad - nameSize * 3.2f);
            }

            // the largest size at which value + unit fit in the area
            static float FitSize(Graphics g, string v, string u, RectangleF area)
            {
                float unitSize = Math.Max(9f, Math.Min(40f, area.Height * 0.28f));
                float size = Math.Max(10f, area.Height * 0.78f);
                using (var uf = new Font("Segoe UI", unitSize, GraphicsUnit.Pixel))
                {
                    float uw = u.Length > 0 ? g.MeasureString(" " + u, uf).Width : 0;
                    for (int k = 0; k < 12; k++)
                    {
                        using (var vf = new Font("Segoe UI Semibold", size, FontStyle.Regular, GraphicsUnit.Pixel))
                        {
                            var m = g.MeasureString(v, vf);
                            if (m.Width + uw <= area.Width && m.Height <= area.Height * 1.25f) break;
                            size *= Math.Min(0.92f, (area.Width - uw) / Math.Max(1f, m.Width));
                        }
                        if (size < 10f) { size = 10f; break; }
                    }
                }
                return size;
            }

            static GraphicsPath Rounded(Rectangle r, int rad)
            {
                var p = new GraphicsPath();
                int d = Math.Max(2, rad * 2);
                p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
                return p;
            }
        }
    }
}
