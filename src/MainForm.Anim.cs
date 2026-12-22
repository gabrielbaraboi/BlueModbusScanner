using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Animations (1.17) – only where they show something:
    //  A1  pulse on the value that changed          A2  TX / RX next to the connection state
    //  A3  reading cycle bar                        A4  smoothly flowing chart (ChartPanel)
    //  A5  the row confirms the write: green / red  A6  ID map (IdMap.cs)
    // A single 40 ms timer, running only while something moves. Turned off from “Appearance” and automatically over Remote Desktop;
    // then the same information is shown without motion. Nothing here sends requests on the line.
    public partial class MainForm
    {
        internal static bool ForceRemote;   // only for tests
        bool animUser = true;
        bool AnimOn { get { return animUser && !ForceRemote && !SystemInformation.TerminalServerSession; } }

        System.Windows.Forms.Timer animTimer;
        const int PulseMs = 600, FlashHold = 600, FlashMs = 1500;
        static readonly Color PulseColor = Color.FromArgb(110, 213, 245), FlashOkColor = Color.FromArgb(186, 220, 104), FlashBadColor = Color.FromArgb(248, 150, 150);

        void SetupAnim()
        {
            animTimer = new System.Windows.Forms.Timer { Interval = 40 };
            animTimer.Tick += (s, e) => AnimTick();
            FormClosed += (s, e) => animTimer.Dispose();
        }

        void AnimKick() { if (animTimer != null && !animTimer.Enabled && AnimOn && WindowState != FormWindowState.Minimized) animTimer.Start(); }

        void SetAnimations(bool on)
        {
            animUser = on;
            if (!on) { animTimer.Stop(); lock (tagsLock) foreach (var t in tags) t.PulseLive = false; }
            chart.Smooth = false;
            grid.Invalidate();
            if (on && SystemInformation.TerminalServerSession) Notify(Lang.T("Over Remote Desktop the animations stay off, so they do not load the connection."), Lv.Info, false);
        }

        // every 250 ms, from the window timer
        void AnimUi()
        {
            if (AnimOn && (poller.Busy || scanning || leds.Pending(txN, rxN, rxBad) || scan != null || slaveReadPending)) AnimKick();
            if (!AnimOn) { var now = DateTime.Now; leds.Step(txN, rxN, rxBad, now, true); StepCycleBar(now); idMap.Step(now, false); rsMap.Step(); }
            else if (!animTimer.Enabled) StepCycleBar(DateTime.Now);
        }

        void AnimTick()
        {
            if (!AnimOn || WindowState == FormWindowState.Minimized) { animTimer.Stop(); chart.Smooth = false; return; }
            var now = DateTime.Now;
            bool busy = StepRows(now);
            if (leds.Step(txN, rxN, rxBad, now, false)) busy = true;
            StepCycleBar(now);
            if (idMap.Step(now, true)) busy = true;
            rsMap.Step(); if (StepSlaveRows(now)) busy = true;   // 1.18
            chart.Smooth = poller.Running;
            if (chart.Visible && chart.StepSmooth()) busy = true;
            if (!busy && !poller.Busy && !scanning && scan == null) { animTimer.Stop(); chart.Smooth = false; }
        }

        // ---------- A1 + A5: colour of the row / value ----------

        bool StepRows(DateTime now)
        {
            if (!grid.Visible || grid.Rows.Count == 0) return false;
            bool busy = false, bits = grid.Columns[ColBits].Visible;
            var dt = detailOn ? detail.Current : null;
            if (dt != null && dt.BitsLive) { detail.Invalidate(); if ((now - dt.BitsAt).TotalMilliseconds >= BitsMs) EndBits(dt); else busy = true; }
            int first = Math.Max(0, grid.FirstDisplayedScrollingRowIndex), want = grid.DisplayedRowCount(true) + 1;
            for (int i = first, shown = 0; i < grid.Rows.Count && shown < want; i++)
            {
                if (!grid.Rows[i].Visible) continue;
                shown++;
                var t = grid.Rows[i].Tag as Tag;
                if (t == null) continue;
                if (t.BitsLive) { if (bits) grid.InvalidateCell(ColBits, i); if ((now - t.BitsAt).TotalMilliseconds >= BitsMs) EndBits(t); else busy = true; }
                if (t.FlashLive) { grid.InvalidateRow(i); if ((now - t.FlashAt).TotalMilliseconds >= FlashMs) t.FlashLive = false; else busy = true; }
                // the last redraw happens after the pulse has faded, so no trace is left
                if (t.PulseLive) { grid.InvalidateCell(ColValue, i); if ((now - t.PulseAt).TotalMilliseconds >= PulseMs) t.PulseLive = false; else busy = true; }
            }
            return busy;
        }

        // called from RefreshGrid for the rows on screen
        void NoteChange(Tag t, DateTime now, int row)
        {
            // the coloured bar on the left is drawn with the whole row: when the state changes, redraw the row (otherwise the old one stayed)
            int bar = t.Paused || t.Error || Limits.State(t) != 0 ? RowStateColor(t).ToArgb() : 0;
            // BarShown is set by drawing; BarNoted covers the case when only one cell was redrawn
            if (t.BarShown != bar || t.BarNoted != bar) { t.BarNoted = bar; grid.InvalidateRow(row); }
            if (t.ShownChange != t.Changed)
            {
                t.ShownChange = t.Changed;
                if (highlightChanges && AnimOn && !t.Error && (now - t.Changed).TotalMilliseconds < 1200) { t.PulseAt = now; t.PulseLive = true; AnimKick(); }
            }
            NoteBits(t, now);
            if (t.FlashLive && !AnimOn && (now - t.FlashAt).TotalMilliseconds >= FlashMs) { t.FlashLive = false; grid.InvalidateRow(row); }
        }

        // M3: which bits changed since the last display
        const int BitsMs = 1200;
        internal double BitsLevel(Tag t) { if (!t.BitsLive) return 0; double ms = (DateTime.Now - t.BitsAt).TotalMilliseconds; return ms >= BitsMs ? 0 : !AnimOn || ms < 300 ? 1 : 1 - (ms - 300) / (BitsMs - 300); }

        void NoteBits(Tag t, DateTime now)
        {
            uint v;
            if (Bits.Value(t, out v))
            {
                if (t.BitsKnown && v != t.BitsSeen && highlightChanges) { t.BitsDiff = v ^ t.BitsSeen; t.BitsAt = now; t.BitsLive = true; AnimKick(); }
                t.BitsSeen = v; t.BitsKnown = true;
            }
            if (t.BitsLive && !AnimOn && (now - t.BitsAt).TotalMilliseconds >= BitsMs) EndBits(t);
        }

        void EndBits(Tag t)
        {
            t.BitsLive = false; t.BitsDiff = 0;
            int i = grid.Columns[ColBits].Visible ? IndexOfTag(t) : -1; if (i >= 0) grid.InvalidateCell(ColBits, i);
            if (detailOn && detail.Current == t) detail.Invalidate();
        }

        internal static Color Mix(Color a, Color b, double k)
        {
            k = Math.Max(0, Math.Min(1, k));
            return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
        }

        internal static double PulseLevel(double ms) { if (ms < 0 || ms >= PulseMs) return 0; double x = 1 - ms / PulseMs; return x * x; }
        internal static double FlashLevel(double ms, bool smooth) { return ms < 0 || ms >= FlashMs ? 0 : ms <= FlashHold || !smooth ? 1 : 1 - (ms - FlashHold) / (FlashMs - FlashHold); }

        // first in the cell drawing list: changes only the background colour, the rest draws as usual
        void TintCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var t = TagAt(e.RowIndex);
            if (t == null) return;
            if (t.PulseLive && e.ColumnIndex == ColValue) Tint(e, PulseColor, PulseLevel((DateTime.Now - t.PulseAt).TotalMilliseconds));
            if (t.FlashLive) Tint(e, t.FlashOk ? FlashOkColor : FlashBadColor, FlashLevel((DateTime.Now - t.FlashAt).TotalMilliseconds, AnimOn));
        }

        static void Tint(DataGridViewCellPaintingEventArgs e, Color c, double k)
        {
            if (k <= 0) return;
            e.CellStyle.BackColor = Mix(e.CellStyle.BackColor, c, k);
            e.CellStyle.SelectionBackColor = Mix(e.CellStyle.SelectionBackColor, c, k);
        }

        void Flash(Tag t, bool ok)
        {
            t.FlashAt = DateTime.Now; t.FlashOk = ok; t.FlashLive = true;
            int i = IndexOfTag(t); if (i >= 0) grid.InvalidateRow(i);
            AnimKick();
        }

        // ---------- A5: is the value read back the one written? ----------

        class PendingWrite { public Tag Tag; public ushort[] Words; public bool Coil, On; public string Shown; public DateTime At; }
        readonly List<PendingWrite> pendingWrites = new List<PendingWrite>();

        // on the UI thread, after the write succeeded. The check uses normal reading, without extra requests:
        // with reading stopped, the value has already been read back; with reading on, it comes in the next cycle.
        void ExpectWritten(IList<PendingWrite> l)
        {
            foreach (var w in l)
            {
                if (w.Tag.Slave == 0) continue;   // broadcast: nobody responds
                pendingWrites.RemoveAll(o => o.Tag == w.Tag);
                pendingWrites.Add(w);
                if (poller.Running) w.Tag.LastPoll = DateTime.MinValue;   // rows with a long interval also join the next cycle
            }
            CheckWrites();
        }

        internal static bool SameAsWritten(Tag t, ushort[] words, bool coil, bool on)
        {
            if (coil) return (t.Value != 0) == on;
            if (t.Raw == null || words == null || t.Raw.Length != words.Length) return false;
            for (int i = 0; i < words.Length; i++) if (t.Raw[i] != words[i]) return false;
            return true;
        }

        void CheckWrites()
        {
            for (int i = pendingWrites.Count - 1; i >= 0; i--)
            {
                var w = pendingWrites[i]; var t = w.Tag;
                if (t.HasValue && !t.Error && t.Time > w.At)
                {
                    pendingWrites.RemoveAt(i);
                    bool ok = SameAsWritten(t, w.Words, w.Coil, w.On);
                    Flash(t, ok);
                    if (!ok) Notify(t.DisplayName + " (ID " + t.Slave + Lang.T("): wrote “") + w.Shown + Lang.T("”, but the device shows ") + WithUnit(t) + ".", Lv.Warn);
                }
                else if ((DateTime.Now - w.At).TotalSeconds > 15) pendingWrites.RemoveAt(i);   // not read since: no conclusions
            }
        }

        // from the Write window, which reads back by itself
        void FlashWritten(byte slave, Area area, int addr, bool ok)
        {
            if (InvokeRequired) { try { BeginInvoke((Action)(() => FlashWritten(slave, area, addr, ok))); } catch { } return; }
            foreach (DataGridViewRow r in grid.Rows) { var t = r.Tag as Tag; if (t != null && t.Slave == slave && t.Area == area && t.Address == addr) Flash(t, ok); }
        }

        // ---------- A2: TX / RX ----------

        int txN, rxN, rxBad;   // frames counted from any thread
        TxRxLeds leds;

        void CountTraffic(bool tx, byte[] data, string note)
        {
            if (tx) Interlocked.Increment(ref txN);
            else if (data != null && data.Length > 0) { if (note != null) Interlocked.Increment(ref rxBad); else Interlocked.Increment(ref rxN); }
        }

        // ---------- M5: Slave – rows just read by the master ----------

        volatile bool slaveReadPending;
        const int ReadMs = 500;
        static readonly Color ReadColor = Color.FromArgb(150, 222, 245);

        void OnSlaveRead(Area area, int addr, int count)   // from the slave thread
        {
            lock (simLock) foreach (var p in simPoints) if (p.Area == area && p.Address < addr + count && p.Address + p.Words > addr) p.ReadNew = true;
            slaveReadPending = true;
        }

        bool StepSlaveRows(DateTime now)
        {
            slaveReadPending = false;
            if (tabs.SelectedTab != slavePage || !gridSlave.Visible || gridSlave.Rows.Count == 0) return false;
            bool busy = false; int first = Math.Max(0, gridSlave.FirstDisplayedScrollingRowIndex), want = gridSlave.DisplayedRowCount(true) + 1;
            for (int i = first, shown = 0; i < gridSlave.Rows.Count && shown < want; i++)
            {
                if (!gridSlave.Rows[i].Visible) continue; shown++;
                var p = gridSlave.Rows[i].Tag as SimPoint; if (p == null) continue;
                if (p.ReadNew) { p.ReadNew = false; p.ReadAt = now; }
                bool on = (now - p.ReadAt).TotalMilliseconds < ReadMs;
                if (on || p.ReadLit) { p.ReadLit = on; gridSlave.InvalidateRow(i); if (on) busy = true; }
            }
            return busy;
        }

        void TintSlaveCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || !AnimOn) return;
            var p = gridSlave.Rows[e.RowIndex].Tag as SimPoint; if (p == null || !p.ReadLit) return;
            double ms = (DateTime.Now - p.ReadAt).TotalMilliseconds; if (ms < ReadMs) Tint(e, ReadColor, 0.75 * (1 - ms / ReadMs));
        }

        // ---------- A3: cycle bar ----------

        CycleBar cycleBar;
        DateTime cycleStart = DateTime.MinValue;

        // 0…1 = how much has passed until the next read; −1 = not shown (stopped, or below one second, where it would flicker)
        internal static double CycleProgress(DateTime start, int interval, DateTime now)
        {
            if (interval < 1000 || start == DateTime.MinValue) return -1;
            return Math.Max(0, Math.Min(1, (now - start).TotalMilliseconds / interval));
        }

        void StepCycleBar(DateTime now) { cycleBar.Value = poller.Running ? CycleProgress(cycleStart, poller.IntervalMs, now) : -1; }

        class CycleBar : Control
        {
            double v = -1;
            public CycleBar()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                Theme.Skip(this);
            }
            public double Value
            {
                get { return v; }
                set { bool redraw = (int)(value * Math.Max(1, Width)) != (int)(v * Math.Max(1, Width)) || (value < 0) != (v < 0); v = value; if (redraw) Invalidate(); }
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Theme.Work);
                if (v < 0) return;
                int h = Math.Min(Height, Theme.S(2));
                using (var b = new SolidBrush(Theme.GridLine)) e.Graphics.FillRectangle(b, 0, 0, Width, h);
                using (var b = new SolidBrush(Theme.BrandCyan)) e.Graphics.FillRectangle(b, 0, 0, (int)(Width * v), h);
            }
        }

        // two small lights one above the other, as on an RS485 converter
        class TxRxLeds : Control
        {
            class Led { public int Seen; public DateTime Off, Next; public bool Lit; }
            readonly Led tx = new Led(), rx = new Led(), bad = new Led();
            const int OnMs = 90, GapMs = 70;

            public TxRxLeds()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                Font = new Font("Segoe UI", 7f, FontStyle.Bold);
                BackColor = Theme.Work;
            }

            public bool TxLit { get { return tx.Lit; } }
            public bool RxLit { get { return rx.Lit; } }
            public bool BadLit { get { return bad.Lit; } }
            public bool Pending(int t, int r, int b) { return tx.Lit || rx.Lit || bad.Lit || t != tx.Seen || r != rx.Seen || b != bad.Seen; }

            // a new frame lights it; after going out it stays off for a moment, so blinking is visible with continuous traffic too.
            // steady (no animations): lit while there has been traffic since the last check
            static bool One(Led l, int n, DateTime now, bool steady)
            {
                bool was = l.Lit;
                if (steady) { l.Lit = n != l.Seen; l.Seen = n; }
                else if (l.Lit) { if (now >= l.Off) { l.Lit = false; l.Next = now.AddMilliseconds(GapMs); } }
                else if (n != l.Seen && now >= l.Next) { l.Lit = true; l.Seen = n; l.Off = now.AddMilliseconds(OnMs); }
                return was != l.Lit;
            }

            public bool Step(int t, int r, int b, DateTime now, bool steady)
            {
                bool c = One(tx, t, now, steady); c |= One(rx, r, now, steady); c |= One(bad, b, now, steady);
                if (c) Invalidate();
                return Pending(t, r, b);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.Clear(BackColor);
                int h = Height / 2;
                Row(g, "TX", new Rectangle(0, 0, Width, h), tx.Lit ? Theme.BrandCyan : Color.Empty);
                Row(g, "RX", new Rectangle(0, h, Width, Height - h), bad.Lit ? Theme.BrandRed : rx.Lit ? Theme.BrandGreen : Color.Empty);
            }

            void Row(Graphics g, string s, Rectangle r, Color on)
            {
                r.Inflate(0, -1);
                using (var b = new SolidBrush(on.IsEmpty ? Color.FromArgb(238, 238, 238) : on)) g.FillRectangle(b, r);
                TextRenderer.DrawText(g, s, Font, r, on.IsEmpty ? Color.FromArgb(140, 140, 140) : on == Theme.BrandRed ? Color.White : Color.Black, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }
        }
    }
}
