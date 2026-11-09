using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace ModbusScanner
{
    public class Tag
    {
        public string Name = "";
        public byte Slave = 1;
        public Area Area = Area.HoldingRegister;
        public int Address;
        public DataType Type = DataType.Int16;
        public WordOrder Order = WordOrder.ABCD;
        public double Scale = 1;
        public bool Chart;

        // stare la rulare (scrisa de firul de citire)
        public string ValueText = "", RawText = "", Status = "";
        public double Value = double.NaN;
        public bool HasValue, Error;
        public DateTime Time;
        public bool Solo;           // citit separat (blocul cu el a dat exceptie)

        public int Words { get { return AreaInfo.IsBit(Area) ? 1 : Codec.Words(Type); } }
        public int End { get { return Address + Words - 1; } }
        public string Key { get { return Slave + "|" + (int)Area + "|" + Address; } }

        public string AutoName()
        {
            return AreaInfo.Short(Area).Split(new[] { ' ' })[0] + " " + Address + (Slave != 1 ? " @" + Slave : "");
        }

        public void ResetRuntime()
        {
            ValueText = ""; RawText = ""; Status = ""; Value = double.NaN; HasValue = false; Error = false; Solo = false;
        }
    }

    public static class TagIO
    {
        const string Header = "#ModbusScanner list v1";

        public static void Save(string path, IList<Tag> tags)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Header);
            sb.AppendLine("#Nume\tSlave\tZona\tAdresa\tTip\tOrdine\tScala\tGrafic");
            var ci = CultureInfo.InvariantCulture;
            foreach (var t in tags)
            {
                sb.Append(Clean(t.Name)).Append('\t').Append(t.Slave).Append('\t').Append((int)t.Area).Append('\t')
                  .Append(t.Address).Append('\t').Append(Codec.Name(t.Type)).Append('\t').Append(t.Order).Append('\t')
                  .Append(t.Scale.ToString("R", ci)).Append('\t').Append(t.Chart ? "1" : "0").AppendLine();
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        public static List<Tag> Load(string path)
        {
            var list = new List<Tag>();
            var ci = CultureInfo.InvariantCulture;
            foreach (var line in File.ReadAllLines(path))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split(new[] { '\t' });
                if (f.Length < 5) continue;
                var t = new Tag();
                t.Name = f[0];
                byte b; int i; double d; DataType dt;
                if (byte.TryParse(f[1], out b)) t.Slave = b;
                if (int.TryParse(f[2], out i) && Enum.IsDefined(typeof(Area), i)) t.Area = (Area)i;
                if (int.TryParse(f[3], out i) && i >= 0 && i <= 65535) t.Address = i; else continue;
                if (Codec.TryParseType(f[4], out dt)) t.Type = dt;
                if (f.Length > 5)
                    foreach (WordOrder o in Enum.GetValues(typeof(WordOrder))) if (o.ToString() == f[5]) t.Order = o;
                if (f.Length > 6 && double.TryParse(f[6], NumberStyles.Float, ci, out d) && d != 0) t.Scale = d;
                if (f.Length > 7) t.Chart = f[7] == "1";
                if (AreaInfo.IsBit(t.Area)) t.Type = DataType.Bool;
                else if (t.Type == DataType.Bool) t.Type = DataType.Int16;
                list.Add(t);
            }
            return list;
        }
    }

    // ---------------- citire ciclica ----------------

    public class Poller
    {
        public ModbusClient Client;
        public Func<Tag[]> GetTags;
        public volatile int IntervalMs = 1000;
        public volatile bool Group = true;
        public volatile int MaxRegs = 100;
        public volatile int MaxGap = 10;
        public const int MaxBits = 1000;

        public event Action<Tag[], DateTime, long> CycleDone; // tag-uri, momentul, durata ms
        public long Cycles;

        Thread thread;
        volatile bool running;
        readonly AutoResetEvent wake = new AutoResetEvent(false);

        public bool Running { get { return running; } }

        public void Start()
        {
            if (running) return;
            running = true;
            thread = new Thread(Loop) { IsBackground = true, Name = "Poller" };
            thread.Start();
        }

        public void Stop()
        {
            running = false;
            wake.Set();
            var t = thread;
            if (t != null && t != Thread.CurrentThread) t.Join(3000);
            thread = null;
        }

        void Loop()
        {
            while (running)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Tag[] tags = GetTags();
                try { RunCycle(tags); }
                catch (Exception ex)
                {
                    foreach (var t in tags) { t.Error = true; t.Status = ex.Message; }
                }
                long ms = sw.ElapsedMilliseconds;
                Cycles++;
                var h = CycleDone;
                if (h != null) h(tags, DateTime.Now, ms);
                int rest = IntervalMs - (int)sw.ElapsedMilliseconds;
                if (rest > 0) wake.WaitOne(rest);
            }
        }

        class Block { public byte Slave; public Area Area; public int Start, End; public List<Tag> Tags = new List<Tag>(); }

        List<Block> Plan(Tag[] tags)
        {
            var groups = new Dictionary<string, List<Tag>>();
            var order = new List<string>();
            foreach (var t in tags)
            {
                string k = t.Slave + "|" + (int)t.Area;
                List<Tag> g;
                if (!groups.TryGetValue(k, out g)) { g = new List<Tag>(); groups[k] = g; order.Add(k); }
                g.Add(t);
            }
            var blocks = new List<Block>();
            foreach (var k in order)
            {
                var g = groups[k];
                g.Sort((a, b) => a.Address != b.Address ? a.Address.CompareTo(b.Address) : b.Words.CompareTo(a.Words));
                bool bit = AreaInfo.IsBit(g[0].Area);
                int max = bit ? MaxBits : Math.Max(1, Math.Min(125, MaxRegs));
                Block cur = null;
                foreach (var t in g)
                {
                    bool join = Group && !t.Solo && cur != null && !cur.Tags[0].Solo
                        && t.Address <= cur.End + 1 + (bit ? MaxGap * 8 : MaxGap)
                        && Math.Max(cur.End, t.End) - cur.Start + 1 <= max;
                    if (join)
                    {
                        cur.Tags.Add(t);
                        if (t.End > cur.End) cur.End = t.End;
                    }
                    else
                    {
                        cur = new Block { Slave = t.Slave, Area = t.Area, Start = t.Address, End = t.End };
                        cur.Tags.Add(t);
                        blocks.Add(cur);
                    }
                }
            }
            return blocks;
        }

        public void RunCycle(Tag[] tags)
        {
            foreach (var b in Plan(tags))
            {
                if (!running && thread != null) return;
                ReadBlock(b, true);
            }
        }

        void ReadBlock(Block b, bool allowSplit)
        {
            int count = b.End - b.Start + 1;
            try
            {
                var now = DateTime.Now;
                if (AreaInfo.IsBit(b.Area))
                {
                    var bits = Client.ReadBits(b.Slave, b.Area, b.Start, count);
                    foreach (var t in b.Tags)
                    {
                        bool v = bits[t.Address - b.Start];
                        t.Value = v ? 1 : 0; t.ValueText = v ? "1  (ON)" : "0  (OFF)"; t.RawText = v ? "1" : "0";
                        t.HasValue = true; t.Error = false; t.Status = "OK"; t.Time = now;
                    }
                }
                else
                {
                    var regs = Client.ReadRegs(b.Slave, b.Area, b.Start, count);
                    foreach (var t in b.Tags)
                    {
                        int off = t.Address - b.Start;
                        string txt;
                        t.Value = Codec.Decode(regs, off, t.Type, t.Order, t.Scale, out txt);
                        t.ValueText = txt;
                        var sb = new StringBuilder();
                        for (int i = 0; i < t.Words; i++) { if (i > 0) sb.Append(' '); sb.Append(regs[off + i].ToString("X4")); }
                        t.RawText = sb.ToString();
                        t.HasValue = true; t.Error = false; t.Status = "OK"; t.Time = now;
                    }
                }
            }
            catch (ModbusException ex)
            {
                // blocul a cuprins o adresa nemapata: citim fiecare tag separat de acum incolo
                if (allowSplit && b.Tags.Count > 1 && (ex.Code == 2 || ex.Code == 3 || ex.Code == 4))
                {
                    foreach (var t in b.Tags)
                    {
                        t.Solo = true;
                        ReadBlock(new Block { Slave = t.Slave, Area = t.Area, Start = t.Address, End = t.End, Tags = new List<Tag> { t } }, false);
                    }
                    return;
                }
                MarkError(b, ex.Message);
            }
            catch (Exception ex) { MarkError(b, ex.Message); }
        }

        static void MarkError(Block b, string msg)
        {
            foreach (var t in b.Tags) { t.Error = true; t.Status = msg; }
        }
    }
}
