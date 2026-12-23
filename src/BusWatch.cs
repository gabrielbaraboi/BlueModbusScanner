using System;
using System.Collections.Generic;

namespace ModbusScanner
{
    // 1.21: summary of a line listened to from the Terminal – who the master asks, who answers, who does not, how fast.
    // Fed with the frames the Terminal has already decoded; sends nothing.
    class BusWatch
    {
        public class Block   // one kind of request: the same function, address and count
        {
            public byte Fc; public int Start, Count; public long Times; public DateTime First, Last;
            public double PeriodMs { get { return Times > 1 ? (Last - First).TotalMilliseconds / (Times - 1) : 0; } }
        }

        public class Unit
        {
            public byte Id; public long Requests, Ok, NoResponse, Exceptions, Timed; public double SumMs, MaxMs; public DateTime Last; public byte LastException;
            public readonly List<Block> Blocks = new List<Block>();
            public double AvgMs { get { return Timed > 0 ? SumMs / Timed : 0; } }
        }

        const int MaxBlocks = 200;       // a register search on the line would otherwise fill the list
        public const int SilentMs = 3000; // a request without an answer after this long is lost, even if the master stops
        readonly SortedDictionary<int, Unit> units = new SortedDictionary<int, Unit>();
        public long Bad, Good; public DateTime Started = DateTime.Now, LastFrame;
        bool open; byte pId, pFc; DateTime pTime; int pTid;

        public List<Unit> Units { get { return new List<Unit>(units.Values); } }
        public void Reset() { units.Clear(); Bad = Good = 0; open = false; Started = DateTime.Now; LastFrame = default(DateTime); }

        Unit Of(byte id) { Unit u; if (!units.TryGetValue(id, out u)) units[id] = u = new Unit { Id = id }; return u; }

        // frames of one packet; a packet = bytes that arrived without a pause, so frames in the same packet have no time between them
        public void Feed(List<MbFrame> frames, DateTime time)
        {
            foreach (var f in frames)
            {
                if (f.Valid) Good++; else { Bad++; continue; }
                LastFrame = time;
                bool tcp = f.Proto == "TCP"; int o = tcp ? 6 : 0, tid = tcp ? f.Raw[0] << 8 | f.Raw[1] : -1;
                if (f.IsRequest == true)
                {
                    Expire();
                    var u = Of(f.Unit); u.Requests++; u.Last = time;
                    AddBlock(u, f, o, time);
                    if (f.Unit == 0 && !tcp) continue;   // broadcast: nobody answers
                    open = true; pId = f.Unit; pFc = f.Fc; pTime = time; pTid = tid;
                }
                else if (f.IsRequest == false)
                {
                    var u = Of(f.Unit); u.Last = time;
                    if (!open || pId != f.Unit || (pFc & 0x7F) != (f.Fc & 0x7F) || pTid != tid) continue;   // listening started in the middle, or a late answer
                    open = false;
                    if (f.Raw.Length > o + 1 && (f.Raw[o + 1] & 0x80) != 0) { u.Exceptions++; if (f.Raw.Length > o + 2) u.LastException = f.Raw[o + 2]; }
                    else u.Ok++;
                    if (time > pTime) { double ms = (time - pTime).TotalMilliseconds; u.SumMs += ms; u.Timed++; if (ms > u.MaxMs) u.MaxMs = ms; }
                }
            }
        }

        void Expire() { if (!open) return; open = false; Of(pId).NoResponse++; }

        public void Tick(DateTime now) { if (open && (now - pTime).TotalMilliseconds > SilentMs) Expire(); }

        static void AddBlock(Unit u, MbFrame f, int o, DateTime time)
        {
            var r = f.Raw; if (r.Length < o + 6) return;
            byte fc = f.Fc; if (!(fc >= 1 && fc <= 6 || fc == 15 || fc == 16)) return;
            int start = r[o + 2] << 8 | r[o + 3], count = fc == 5 || fc == 6 ? 1 : r[o + 4] << 8 | r[o + 5];
            foreach (var b in u.Blocks) if (b.Fc == fc && b.Start == start && b.Count == count) { b.Times++; b.Last = time; return; }
            if (u.Blocks.Count < MaxBlocks) u.Blocks.Add(new Block { Fc = fc, Start = start, Count = count, Times = 1, First = time, Last = time });
        }

        public static Area AreaOf(byte fc) { return fc == 1 || fc == 5 || fc == 15 ? Area.Coil : fc == 2 ? Area.DiscreteInput : fc == 4 ? Area.InputRegister : Area.HoldingRegister; }

        // “FC03 40001–40010 · 1.0 s”
        public static string BlockText(Block b)
        {
            var a = AreaOf(b.Fc); string s = "FC" + b.Fc.ToString("00") + " " + Ui.Modicon(a, b.Start) + (b.Count > 1 ? "–" + Ui.Modicon(a, Math.Min(65535, b.Start + b.Count - 1)) : "");
            double p = b.PeriodMs;
            return p > 0 ? s + " · " + (p < 950 ? Math.Round(p / 10) * 10 + " ms" : (p / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s") : s;
        }

        // the conclusion; level: 0 = information, 1 = good, 2 = attention, 3 = bad
        public string Verdict(out int level)
        {
            long req = 0; var silent = new List<string>(); var weak = new List<string>(); var exc = new List<string>(); int asked = 0;
            foreach (var u in units.Values)
            {
                if (u.Requests == 0 || u.Id == 0) continue;
                asked++; req += u.Requests; string id = u.Id.ToString();
                if (u.Ok + u.Exceptions == 0) { if (u.NoResponse > 0) silent.Add(id); }
                else if (u.NoResponse * 50 >= u.Requests && u.NoResponse > 1) weak.Add(id);
                if (u.Exceptions > 0) exc.Add(id);
            }
            if (Good == 0)
            {
                level = Bad > 5 ? 3 : 0;
                return Bad > 5 ? Lang.T("Something arrives, but it cannot be understood: check the baud rate and parity.") : Lang.T("Nothing on the line yet.");
            }
            if (asked == 0) { level = 0; return Lang.T("Only answers are seen so far, no request from the master."); }
            var p = new List<string>(); level = 1;
            if (silent.Count > 0) { p.Add("ID " + string.Join(", ", silent.ToArray()) + (silent.Count == 1 ? Lang.T(" does not respond") : Lang.T(" do not respond"))); level = 3; }
            if (weak.Count > 0) { p.Add("ID " + string.Join(", ", weak.ToArray()) + (weak.Count == 1 ? Lang.T(" loses answers") : Lang.T(" lose answers"))); level = Math.Max(level, 2); }
            if (exc.Count > 0) { p.Add("ID " + string.Join(", ", exc.ToArray()) + (exc.Count == 1 ? Lang.T(" answers with exceptions") : Lang.T(" answer with exceptions"))); level = Math.Max(level, 2); }
            if (Bad * 100 > Good) { p.Add(Bad + Lang.T(" damaged packets")); level = Math.Max(level, 2); }
            string head = Lang.T("The master asks ") + Ui.Count(asked, Lang.T("device"), Lang.T("devices"));
            return head + (p.Count == 0 ? Lang.T(" and all respond.") : ": " + string.Join("; ", p.ToArray()) + ".");
        }
    }
}
