using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace ModbusScanner
{
    // S4 (1.18): link diagram – PC → adapter / gateway → devices, with the state of each. Everything comes from normal reading:
    // the window sends nothing on the line.
    public partial class MainForm
    {
        internal enum Health { Unknown, Good, Weak, Bad, Off }

        internal class MapDevice { public byte Id; public int Rows, Errors, Paused, OutOfLimits; public long Requests, Ok, Timeouts, Crc; public long AvgMs; public string LastError = ""; public Health State; public string Info; }

        internal class LinkMapData { public bool Connected; public Health Line = Health.Unknown; public string PcText = "", MidTitle = "", MidText = "", Verdict = ""; public bool Direct; public List<MapDevice> Devices = new List<MapDevice>(); }

        // state of a device, from its rows and the cyclic reading statistics
        internal static void Judge(MapDevice d, bool reading)
        {
            double pct = d.Requests > 0 ? 100.0 * d.Timeouts / d.Requests : 0;
            if (d.Rows > 0 && d.Paused == d.Rows) { d.State = Health.Off; d.Info = Lang.T("paused##2"); }
            else if (!reading && d.Requests == 0) { d.State = Health.Unknown; d.Info = Lang.T("not read yet"); }
            else if (d.Requests == 0) { d.State = Health.Unknown; d.Info = Lang.T("waiting for a response"); }
            else if (d.Ok == 0 && d.Timeouts > 0) { d.State = Health.Bad; d.Info = Lang.T("no response"); }
            else if (d.Rows > 0 && d.Errors >= d.Rows - d.Paused) { d.State = Health.Bad; d.Info = d.LastError.Length > 0 ? d.LastError : Lang.T("error on all rows"); }
            else if (pct >= 10) { d.State = Health.Weak; d.Info = "timeout " + pct.ToString("0", CultureInfo.InvariantCulture) + " %"; }
            else if (d.Crc > 0 && d.Crc * 100 >= d.Requests) { d.State = Health.Weak; d.Info = d.Crc + Lang.T(" CRC errors"); }
            else if (d.Errors > 0) { d.State = Health.Weak; d.Info = Ui.Count(d.Errors, Lang.T("row with an error"), Lang.T("rows with an error")); }
            else { d.State = Health.Good; d.Info = d.AvgMs + " ms"; }
        }

        LinkMapData BuildLinkMap()
        {
            var m = new LinkMapData { Connected = Connected };
            var s = connSettings; if (!Connected || s == null) { string err; s = ReadConnSettings(out err); }
            var by = new SortedDictionary<byte, MapDevice>();
            lock (tagsLock)
                foreach (var t in tags)
                {
                    MapDevice d; if (!by.TryGetValue(t.Slave, out d)) by[t.Slave] = d = new MapDevice { Id = t.Slave };
                    d.Rows++; if (t.Paused) d.Paused++; else if (t.Error) { d.Errors++; d.LastError = t.Status; } else if (Limits.State(t) != 0) d.OutOfLimits++;
                }
            if (Connected) foreach (var st in poller.GetStats()) { MapDevice d; if (!by.TryGetValue(st.Id, out d)) continue; d.Requests = st.Requests; d.Ok = st.Ok + st.Exceptions; d.Timeouts = st.Timeouts; d.Crc = st.Crc; d.AvgMs = st.Ok > 0 ? st.TotalMs / st.Ok : 0; if (d.LastError.Length == 0) d.LastError = st.LastError; }
            foreach (var d in by.Values) { Judge(d, poller.Busy); m.Devices.Add(d); }

            m.PcText = Environment.MachineName;
            bool rtu = s != null && s.Type == Conn.Rtu;
            m.Direct = s != null && !rtu && m.Devices.Count <= 1;
            m.MidTitle = s == null ? Lang.T("Connection") : rtu ? s.Port : s.Host + ":" + s.TcpPort;
            m.MidText = s == null ? Lang.T("not selected") : rtu ? "RS485 / RS232, " + s.Baud + " " + s.DataBits + s.Parity.ToString()[0] + (s.StopBits == System.IO.Ports.StopBits.Two ? "2" : "1") : m.Direct ? (s.Type == Conn.Tcp ? "Modbus TCP" : "RTU over TCP") : (s.Type == Conn.Tcp ? Lang.T("Gateway or TCP server") : Lang.T("RTU over TCP gateway"));
            m.Line = !Connected ? Health.Off : link == Link.Lost ? Health.Bad : link == Link.Silent ? Health.Weak : link == Link.Talking ? Health.Good : Health.Unknown;
            m.Verdict = LinkVerdict(m, poller.Busy);
            return m;
        }

        internal static string LinkVerdict(LinkMapData m, bool reading)
        {
            if (!m.Connected) return Lang.T("Not connected. The diagram shows what should be on the line, according to your list.");
            if (m.Line == Health.Bad) return Lang.T("The link between the PC and ") + m.MidTitle + Lang.T(" was interrupted.");
            if (m.Devices.Count == 0) return Lang.T("The list is empty: add registers and the devices will appear.");
            var bad = new List<string>(); int good = 0, weak = 0;
            foreach (var d in m.Devices) if (d.State == Health.Bad) bad.Add(d.Id.ToString(CultureInfo.InvariantCulture)); else if (d.State == Health.Good) good++; else if (d.State == Health.Weak) weak++;
            if (!reading && good + weak + bad.Count == 0) return Lang.T("Connected. Start reading to see the state of the devices.");
            if (bad.Count > 0 && good + weak == 0) return Lang.T("Up to ") + m.MidTitle + Lang.T(" the link is open, but no device responds: check what they share (cable, speed, parity).");
            if (bad.Count > 0) return Lang.T("The line is good, but ") + (bad.Count == 1 ? "ID " + bad[0] + Lang.T(" does not respond") : Lang.T("IDs ") + string.Join(", ", bad.ToArray()) + Lang.T(" do not respond")) + Lang.T(": the problem is with ") + (bad.Count == 1 ? Lang.T("it") : Lang.T("them")) + Lang.T(", not on the line.");
            if (weak > 0) return Ui.Count(weak, Lang.T("device responds"), Lang.T("devices respond")) + Lang.T(" with errors. The line test tells the probable cause.");
            return good == 0 ? Lang.T("Connected, waiting for responses.") : Lang.T("Everything responds.");
        }

        LinkMapForm linkMapForm;
        void ShowLinkMap()
        {
            if (linkMapForm == null || linkMapForm.IsDisposed) { linkMapForm = new LinkMapForm(this); linkMapForm.Show(this); }
            else linkMapForm.Activate();
        }

        class LinkMapForm : AppForm
        {
            readonly MainForm main; readonly MapView view; readonly Label verdict; readonly Timer data, anim;

            public LinkMapForm(MainForm m)
            {
                main = m; Text = Lang.T("Link diagram"); Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false; ClientSize = new Size(940, 330); MinimumSize = new Size(640, 300);
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                verdict = new Label { AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 0, 0, 8), MaximumSize = new Size(1200, 0) };
                t.Controls.Add(verdict, 0, 0);
                view = new MapView { Dock = DockStyle.Fill };
                view.Picked += id => { main.tabs.SelectedIndex = 0; main.chkOnlyErr.Checked = false; main.tbFilter.Text = "id:" + id; main.ApplyFilter(); main.Activate(); };
                t.Controls.Add(view, 0, 1);
                var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
                var b1 = new Button { Text = Lang.T("Line test…"), AutoSize = true }; b1.Click += (s, e) => main.ShowLineTest();
                var b2 = new Button { Text = Lang.T("Statistics by ID…"), AutoSize = true }; b2.Click += (s, e) => main.ShowSlaveStats();
                var b3 = new Button { Text = Lang.T("Close"), AutoSize = true }; b3.Click += (s, e) => Close();
                bar.Controls.Add(b1); bar.Controls.Add(b2); bar.Controls.Add(b3);
                bar.Controls.Add(new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(12, 8, 0, 0), Text = Lang.T("Click a device = only its rows in the table.") });
                t.Controls.Add(bar, 0, 2); Controls.Add(t); CancelButton = b3;
                data = new Timer { Interval = 400 }; data.Tick += (s, e) => Reload();
                anim = new Timer { Interval = 40 }; anim.Tick += (s, e) => { if (main.AnimOn && WindowState != FormWindowState.Minimized) view.Step(main.txN, main.rxN + main.rxBad); };
                Load += (s, e) => { Reload(); data.Start(); anim.Start(); };
                FormClosed += (s, e) => { data.Dispose(); anim.Dispose(); };
            }

            internal MapView View { get { return view; } }
            internal void Reload() { var m = main.BuildLinkMap(); if (verdict.Text != m.Verdict) verdict.Text = m.Verdict; view.Set(m); }
        }

        internal class MapView : ScrollableControl
        {
            LinkMapData m = new LinkMapData(); string sig = "";
            readonly List<KeyValuePair<Rectangle, byte>> hits = new List<KeyValuePair<Rectangle, byte>>();
            int seenTx = -1, seenRx = -1; DateTime txAt, rxAt;
            const int MoveMs = 350;
            public event Action<byte> Picked;
            readonly Font bold, small;

            public MapView()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                AutoScroll = true; BackColor = Theme.Work; bold = new Font("Segoe UI", 10f, FontStyle.Bold); small = new Font("Segoe UI", 8.5f);
                Theme.Skip(this);
            }

            public void Set(LinkMapData d)
            {
                m = d; var sb = new System.Text.StringBuilder(); sb.Append(d.Line).Append(d.MidTitle).Append(d.MidText).Append(d.Direct);
                foreach (var x in d.Devices) sb.Append('|').Append(x.Id).Append(x.State).Append(x.Info).Append(x.Rows).Append(x.OutOfLimits);
                var s = sb.ToString(); if (s == sig) return; sig = s; Relayout(); Invalidate();
            }

            // a dot leaves at every request and one comes back with the response
            public void Step(int tx, int rx)
            {
                var now = DateTime.Now; bool moving = (now - txAt).TotalMilliseconds < MoveMs + 60 || (now - rxAt).TotalMilliseconds < MoveMs + 60;
                if (seenTx < 0) { seenTx = tx; seenRx = rx; }
                if (tx != seenTx && (now - txAt).TotalMilliseconds > MoveMs) { seenTx = tx; txAt = now; moving = true; }
                if (rx != seenRx && (now - rxAt).TotalMilliseconds > MoveMs) { seenRx = rx; rxAt = now; moving = true; }
                if (moving) Invalidate(new Rectangle(0, 0, Width, Math.Max(1, Height)));
            }

            static Color ColorOf(Health h) { return h == Health.Good ? Theme.BrandGreen : h == Health.Weak ? LimitColor : h == Health.Bad ? Theme.BrandRed : Theme.StatusOff; }

            int BoxW { get { return Theme.S(132); } } int BoxH { get { return Theme.S(62); } } int BusX { get { return Theme.S(400); } }
            int PerRow { get { return Math.Max(1, (ClientSize.Width - BusX - Theme.S(26)) / (BoxW + Theme.S(14))); } }
            internal Rectangle DeviceRect(int i) { int n = PerRow; return new Rectangle(BusX + Theme.S(26) + i % n * (BoxW + Theme.S(14)), BusY(i / n) + Theme.S(20), BoxW, BoxH); }
            // the devices hang from the bus in parallel, as on RS485: one that is silent does not cut off the others
            internal int BusY(int row) { return Theme.S(16) + BoxH / 2 + row * (BoxH + Theme.S(36)); }
            void Relayout() { int rows = m.Direct ? 1 : (m.Devices.Count + PerRow - 1) / PerRow; AutoScrollMinSize = new Size(0, m.Direct || rows == 0 ? Theme.S(32) + BoxH : BusY(rows - 1) + Theme.S(30) + BoxH); }
            protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); bool h = false; foreach (var kv in hits) if (kv.Key.Contains(e.Location)) h = true; Cursor = h ? Cursors.Hand : Cursors.Default; }
            protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); foreach (var kv in hits) if (kv.Key.Contains(e.Location)) { var p = Picked; if (p != null) p(kv.Value); return; } }

            void Box(Graphics g, Rectangle r, string title, string text, Color line, bool strong)
            {
                using (var b = new SolidBrush(Theme.Work)) g.FillRectangle(b, r);
                using (var p = new Pen(line, strong ? Theme.S(2) : 1)) g.DrawRectangle(p, r);
                using (var b = new SolidBrush(line)) g.FillRectangle(b, r.X, r.Y, Theme.S(5), r.Height + 1);
                var f = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                int x = r.X + Theme.S(13), w = r.Width - Theme.S(18), th = bold.Height + small.Height + Theme.S(2), y = r.Y + (r.Height - th) / 2;
                TextRenderer.DrawText(g, title, bold, new Rectangle(x, y, w, bold.Height + 1), Theme.Text, f);
                TextRenderer.DrawText(g, text, small, new Rectangle(x, y + bold.Height + Theme.S(2), w, small.Height + 1), Theme.Muted, f);
            }

            void Wire(Graphics g, Point a, Point b, Health h)
            {
                using (var p = new Pen(ColorOf(h), Theme.S(3))) { if (h == Health.Bad || h == Health.Off || h == Health.Unknown) p.DashStyle = DashStyle.Dash; g.DrawLine(p, a, b); }
                if (h != Health.Bad) return;
                int cx = (a.X + b.X) / 2, cy = (a.Y + b.Y) / 2, d = Theme.S(7);
                using (var w = new SolidBrush(Theme.Work)) g.FillEllipse(w, cx - d * 1.5f, cy - d * 1.5f, d * 3, d * 3);
                using (var p = new Pen(Theme.BrandRed, Theme.S(3))) { g.DrawLine(p, cx - d, cy - d, cx + d, cy + d); g.DrawLine(p, cx - d, cy + d, cx + d, cy - d); }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.Clear(Theme.Work); hits.Clear();
                int off = AutoScrollPosition.Y; g.SmoothingMode = SmoothingMode.AntiAlias;
                int bh = Theme.S(62), y = Theme.S(16) + off;
                var pc = new Rectangle(Theme.S(6), y, Theme.S(130), bh); var mid = new Rectangle(Theme.S(206), y, Theme.S(166), bh); int cy = y + bh / 2;
                Wire(g, new Point(pc.Right, cy), new Point(mid.Left, cy), m.Line);
                if (!m.Direct && m.Devices.Count > 0)
                {
                    var busCol = m.Line == Health.Good ? Theme.BrandGreen : Theme.StatusOff; int n = PerRow, rows = (m.Devices.Count + n - 1) / n;
                    using (var p = new Pen(busCol, Theme.S(3)))
                    {
                        g.DrawLine(p, mid.Right, cy, BusX, cy);
                        if (rows > 1) g.DrawLine(p, BusX, cy, BusX, BusY(rows - 1) + off);
                        for (int r = 0; r < rows; r++) { var end = DeviceRect(Math.Min(m.Devices.Count, (r + 1) * n) - 1); g.DrawLine(p, BusX, BusY(r) + off, end.X + end.Width / 2, BusY(r) + off); }
                    }
                    for (int i = 0; i < m.Devices.Count; i++)
                    {
                        var r = DeviceRect(i); int x = r.X + r.Width / 2, top = BusY(i / n) + off, k = Theme.S(9); var h = m.Line == Health.Bad || m.Line == Health.Off ? Health.Off : m.Devices[i].State;
                        using (var p = new Pen(ColorOf(h), Theme.S(3))) { if (h == Health.Bad || h == Health.Off || h == Health.Unknown) p.DashPattern = new[] { 1.6f, 1.2f }; g.DrawLine(p, x, top, x, r.Y + off); }
                        using (var br = new SolidBrush(busCol)) g.FillEllipse(br, x - k / 2f, top - k / 2f, k, k);
                    }
                }
                // frames: request to the right (cyan), response back (green)
                var now = DateTime.Now; double a = (now - txAt).TotalMilliseconds / MoveMs, b = (now - rxAt).TotalMilliseconds / MoveMs; int span = mid.Left - pc.Right, d = Theme.S(9);
                if (a >= 0 && a < 1) using (var br = new SolidBrush(Theme.BrandCyan)) g.FillEllipse(br, pc.Right + (float)(span * a) - d / 2f, cy - Theme.S(9) - d / 2f, d, d);
                if (b >= 0 && b < 1) using (var br = new SolidBrush(Theme.GreenText)) g.FillEllipse(br, mid.Left - (float)(span * b) - d / 2f, cy + Theme.S(9) - d / 2f, d, d);
                g.SmoothingMode = SmoothingMode.Default;
                Box(g, pc, "PC", m.PcText, Theme.BrandBlack, false);
                Box(g, mid, m.MidTitle, m.Direct && m.Devices.Count == 1 ? "ID " + m.Devices[0].Id + "  ·  " + m.Devices[0].Info : m.MidText, ColorOf(m.Direct && m.Devices.Count == 1 && m.Line != Health.Bad && m.Line != Health.Off ? m.Devices[0].State : m.Line), true);
                if (m.Direct) { if (m.Devices.Count == 1) hits.Add(new KeyValuePair<Rectangle, byte>(mid, m.Devices[0].Id)); return; }
                for (int i = 0; i < m.Devices.Count; i++)
                {
                    var v = m.Devices[i]; var r = DeviceRect(i); r.Y += off; if (r.Bottom < 0 || r.Top > Height) continue;
                    Box(g, r, "ID " + v.Id, v.OutOfLimits > 0 && v.State == Health.Good ? v.Info + "  ·  " + v.OutOfLimits + Lang.T(" outside the limits##2") : v.Info, ColorOf(m.Line == Health.Bad || m.Line == Health.Off ? Health.Off : v.State), v.State == Health.Bad);
                    hits.Add(new KeyValuePair<Rectangle, byte>(r, v.Id));
                }
            }
        }
    }
}
