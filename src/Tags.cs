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
        public string Unit = "";     // unitatea de măsură (V, A, kWh…), doar pentru afișare / export
        public bool Paused;          // pe pauză: nu se citește
        public int Decimals = -1;    // zecimale afișate în tabel: -1 = automat (după tip), 0…6
        public double Offset;        // B7: valoare = brut × Scale + Offset
        public string Range = "";    // B7: domeniul din care vin Scale și Offset, „brutMin;brutMax;valMin;valMax” (gol = doar factor)
        public int IntervalMs;       // C1: cât de des se citește rândul; 0 = la fiecare ciclu (intervalul principal)
        public double LimLo = double.NaN, LimHi = double.NaN;   // 1.13: praguri (domeniul normal)
        public bool ChartRight;      // 1.14: pe grafic, pe axa din dreapta
        public string Group = "";    // 1.16: grupul pliabil din tabel
        public string Bits = "";     // 1.17: numele biților, „0=Pornit;3=Avarie”
        public DateTime LastPoll = DateTime.MinValue;   // C1: ultima dată când a intrat într-un ciclu (nu se salvează)


        // stare la rulare (scrisa de firul de citire)
        public string ValueText = "", RawText = "", Status = "";
        public double Value = double.NaN;
        public bool HasValue, Error;
        public DateTime Time;
        public bool Solo;           // citit separat (blocul cu el a dat exceptie)
        public ushort[] Raw;        // ultimele registre citite, în ordinea adreselor
        public double Min = double.NaN, Max = double.NaN;   // de la pornire / ultima resetare
        public DateTime Changed;    // când s-a schimbat ultima dată valoarea
        public int RespMs = -1;     // cât a durat cererea care l-a citit
        public int LimTold; public DateTime LimSince;       // 1.13: depășirea anunțată (−1 / 1) și de când
        public readonly List<double> Spark = new List<double>();   // 1.14: ultimele valori, pentru mini-grafic
        public const int SparkMax = 60;
        public DateTime ShownChange, PulseAt, FlashAt; public bool PulseLive, FlashLive, FlashOk; public int BarShown, BarNoted; public uint BitsSeen, BitsDiff; public bool BitsKnown, BitsLive; public DateTime BitsAt;   // 1.18: biții schimbați   // 1.17: animațiile rândului (doar firul interfeței)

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
            Raw = null; Min = Max = double.NaN; Changed = DateTime.MinValue; RespMs = -1; LastPoll = DateTime.MinValue;
            LimTold = 0; Spark.Clear(); BitsKnown = BitsLive = false; BitsDiff = 0;
        }

        public void ResetMinMax() { Min = Max = HasValue && !Error ? Value : double.NaN; }

        // doar definiția (fără valorile citite) – pentru Anulează / Refă
        public void CopyDefFrom(Tag o)
        {
            Name = o.Name; Slave = o.Slave; Area = o.Area; Address = o.Address; Type = o.Type; Order = o.Order;
            Scale = o.Scale; Chart = o.Chart; Unit = o.Unit; Paused = o.Paused; Decimals = o.Decimals; Offset = o.Offset; Range = o.Range; IntervalMs = o.IntervalMs;
            LimLo = o.LimLo; LimHi = o.LimHi; ChartRight = o.ChartRight; Group = o.Group; Bits = o.Bits;
        }

        public Tag CloneDef() { var t = new Tag(); t.CopyDefFrom(this); return t; }

        public bool SameLayout(Tag o)
        {
            return Slave == o.Slave && Area == o.Area && Address == o.Address && Type == o.Type && Order == o.Order && Scale == o.Scale && Offset == o.Offset;
        }

        public string DisplayName { get { return Name.Length > 0 ? Name : AutoName(); } }
    }

    public static class TagIO
    {
        const string Header = "#ModbusScanner list v1";

        public const string ConnPrefix = "#Conexiune\t";

        // B5: conn = conexiunea salvată odată cu lista (un rând de comentariu, ignorat de versiunile vechi); null = fără
        public static void Save(string path, IList<Tag> tags, string conn = null)
        {
            var text = Serialize(tags);
            if (!string.IsNullOrEmpty(conn))
            {
                int nl = text.IndexOf('\n');
                text = text.Substring(0, nl + 1) + ConnPrefix + Clean(conn) + Environment.NewLine + text.Substring(nl + 1);
            }
            SafeFile.WriteAllText(path, text, new UTF8Encoding(true));
        }

        public static string ReadConnection(string path)
        {
            try
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    if (line.StartsWith(ConnPrefix)) return line.Substring(ConnPrefix.Length).Trim();
                    if (line.Length > 0 && line[0] != '#') break;
                }
            }
            catch { }
            return null;
        }

        public static string Serialize(IList<Tag> tags)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Header);
            sb.AppendLine("#Nume\tSlave\tZona\tAdresa\tTip\tOrdine\tScala\tGrafic\tUnitate\tPauza\tZecimale\tDomeniu\tInterval\tPraguri\tAxa\tGrup\tBiti");
            var ci = CultureInfo.InvariantCulture;
            foreach (var t in tags)
            {
                sb.Append(t.Name.StartsWith("#") ? " " : "").Append(Clean(t.Name)).Append('\t').Append(t.Slave)   // un nume cu # în față nu e comentariu
                 .Append('\t').Append((int)t.Area).Append('\t')
                  .Append(t.Address).Append('\t').Append(Codec.Name(t.Type)).Append('\t').Append(t.Order).Append('\t')
                  .Append(t.Scale.ToString("R", ci)).Append('\t').Append(t.Chart ? "1" : "0").Append('\t')
                  .Append(Clean(t.Unit)).Append('\t').Append(t.Paused ? "1" : "0").Append('\t').Append(t.Decimals < 0 ? "" : t.Decimals.ToString(ci)).Append('\t').Append(Clean(t.Range)).Append('\t').Append(t.IntervalMs > 0 ? t.IntervalMs.ToString(ci) : "")
                  .Append('\t').Append(LimText(t.LimLo)).Append(Limits.Has(t) ? ";" : "").Append(LimText(t.LimHi)).Append('\t').Append(t.ChartRight ? "D" : "").Append('\t').Append(Clean(t.Group)).Append('\t').Append(Clean(t.Bits)).AppendLine();
            }
            return sb.ToString();
        }

        static string LimText(double v) { return double.IsNaN(v) ? "" : v.ToString("R", CultureInfo.InvariantCulture); }

        internal static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        public static List<Tag> Load(string path)
        {
            var list = new List<Tag>();
            foreach (var line in File.ReadAllLines(path)) { var t = ParseLine(line); if (t != null) list.Add(t); }
            return list;
        }

        // un rând din fișier; null = comentariu sau rând greșit
        internal static Tag ParseLine(string line)
        {
            var ci = CultureInfo.InvariantCulture;
            if (line.Length == 0 || line[0] == '#') return null;
            var f = line.Split(new[] { '\t' });
            if (f.Length < 5) return null;
            var t = new Tag();
            t.Name = f[0].StartsWith(" #") ? f[0].Substring(1) : f[0];
            byte b; int i; double d; DataType dt;
            if (byte.TryParse(f[1], out b)) t.Slave = b;
            if (int.TryParse(f[2], out i) && Enum.IsDefined(typeof(Area), i)) t.Area = (Area)i;
            if (int.TryParse(f[3], out i) && i >= 0 && i <= 65535) t.Address = i; else return null;
            if (Codec.TryParseType(f[4], out dt)) t.Type = dt;
            if (f.Length > 5)
                foreach (WordOrder o in Enum.GetValues(typeof(WordOrder))) if (o.ToString() == f[5]) t.Order = o;
            if (f.Length > 6 && double.TryParse(f[6], NumberStyles.Float, ci, out d) && d != 0) t.Scale = d;
            if (f.Length > 7) t.Chart = f[7] == "1";
            if (f.Length > 8) t.Unit = f[8].Trim();
            if (f.Length > 9) t.Paused = f[9] == "1";
            if (f.Length > 10 && int.TryParse(f[10], out i) && i >= 0 && i <= 6) t.Decimals = i;
            if (f.Length > 11 && f[11].Trim().Length > 0) Scaling.ApplyRange(t, f[11].Trim());
            if (f.Length > 12 && int.TryParse(f[12], out i) && i > 0) t.IntervalMs = i;
            if (f.Length > 13 && f[13].IndexOf(';') >= 0)
            {
                var p = f[13].Split(';');
                if (double.TryParse(p[0], NumberStyles.Float, ci, out d)) t.LimLo = d;
                if (double.TryParse(p[1], NumberStyles.Float, ci, out d)) t.LimHi = d;
            }
            if (f.Length > 14) t.ChartRight = f[14].Trim() == "D";
            if (f.Length > 15) t.Group = f[15].Trim();
            if (f.Length > 16) t.Bits = f[16].Trim();
            if (AreaInfo.IsBit(t.Area)) t.Type = DataType.Bool;
            else if (t.Type == DataType.Bool) t.Type = DataType.Int16;
            return t;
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
        // ID-urile care nu răspund se sar o vreme, ca un dispozitiv mort să nu încetinească tot ciclul
        public volatile bool SkipDead = true;
        public volatile int SkipSeconds = 10;
        // B6: de câte ori se repetă o cerere care a dat timeout, doar în citirea ciclică (0 = ca înainte)
        public volatile int Retries = 0;

        // B3: statistici pe slave ID, doar numărate (cererile nu se schimbă)
        public class SlaveStat
        {
            public byte Id; public long Requests, Ok, Timeouts, Crc, Exceptions, Other, Retries, TotalMs; public int MaxMs;
            public DateTime LastOk = DateTime.MinValue; public string LastError = "";
            public SlaveStat Copy() { return (SlaveStat)MemberwiseClone(); }
        }
        readonly Dictionary<byte, SlaveStat> stats = new Dictionary<byte, SlaveStat>();

        public List<SlaveStat> GetStats()
        {
            var l = new List<SlaveStat>();
            lock (stats) foreach (var kv in stats) l.Add(kv.Value.Copy());
            l.Sort((a, b) => a.Id.CompareTo(b.Id));
            return l;
        }

        public void ResetStats() { lock (stats) stats.Clear(); }

        void Count(byte slave, Action<SlaveStat> f)
        {
            lock (stats)
            {
                SlaveStat st;
                if (!stats.TryGetValue(slave, out st)) { st = new SlaveStat { Id = slave }; stats[slave] = st; }
                f(st);
            }
        }

        public event Action<Tag[], DateTime, long> CycleDone; // tag-uri, momentul, durata ms
        public long Cycles;

        Thread thread;
        volatile bool running;
        volatile bool oneShot;
        readonly AutoResetEvent wake = new AutoResetEvent(false);

        class SlaveState { public int Fails; public DateTime SkipUntil; }
        readonly Dictionary<byte, SlaveState> health = new Dictionary<byte, SlaveState>();

        public bool Running { get { return running; } }
        public bool Busy { get { return running || oneShot; } }

        public void Start()
        {
            if (running) return;
            running = true;
            ResetHealth();
            forceAll = true;   // C1: primul ciclu citește tot, inclusiv rândurile lente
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

        // un singur ciclu, fără citire continuă (butonul „Citește o dată”)
        public bool ReadOnce()
        {
            if (running) { forceAll = true; wake.Set(); return true; }   // „O dată” citește și rândurile lente
            if (oneShot || Client == null) return false;
            oneShot = true;
            ResetHealth();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { CycleOnce(); }
                finally { oneShot = false; }
            });
            return true;
        }

        // citește imediat câteva registre (ex. după o scriere, ca să vezi valoarea nouă)
        public void ReadTagsNow(IList<Tag> list)
        {
            var arr = new Tag[list.Count];
            list.CopyTo(arr, 0);
            foreach (var b in Plan(arr, true)) ReadBlock(b, true, 0);
        }

        void Loop()
        {
            while (running)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                CycleOnce();
                int rest = IntervalMs - (int)sw.ElapsedMilliseconds;
                if (rest > 0 && running) wake.WaitOne(rest);
            }
        }

        void CycleOnce()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Tag[] tags = GetTags();
            try { RunCycle(Due(tags)); }
            catch (Exception ex)
            {
                foreach (var t in tags) if (!t.Paused) { t.Error = true; t.Status = ex.Message; }
            }
            long ms = sw.ElapsedMilliseconds;
            Cycles++;
            var h = CycleDone;
            if (h != null) h(tags, DateTime.Now, ms);
        }

        void ResetHealth() { lock (health) health.Clear(); }

        volatile bool forceAll;

        // C1: rândurile cu interval propriu (ex. contoare la 60 s) intră doar când le vine rândul;
        // „O dată” (F6) și primul ciclu le citesc pe toate. Toleranță: jumătate din ciclul principal.
        Tag[] Due(Tag[] tags)
        {
            bool all = forceAll || oneShot;
            forceAll = false;
            var now = DateTime.Now;
            var due = new List<Tag>(tags.Length);
            foreach (var t in tags)
            {
                if (all || t.IntervalMs <= 0 || t.LastPoll == DateTime.MinValue || (now - t.LastPoll).TotalMilliseconds >= t.IntervalMs - IntervalMs / 2.0)
                {
                    t.LastPoll = now;
                    due.Add(t);
                }
            }
            return due.Count == tags.Length ? tags : due.ToArray();
        }

        SlaveState State(byte slave)
        {
            lock (health)
            {
                SlaveState st;
                if (!health.TryGetValue(slave, out st)) { st = new SlaveState(); health[slave] = st; }
                return st;
            }
        }

        // pentru bara de jos: ID-urile sărite acum
        public string DeadText()
        {
            var parts = new List<string>();
            var now = DateTime.Now;
            lock (health)
                foreach (var kv in health)
                    if (kv.Value.SkipUntil > now) parts.Add(kv.Key.ToString(CultureInfo.InvariantCulture));
            if (parts.Count == 0) return "";
            parts.Sort((a, b) => int.Parse(a).CompareTo(int.Parse(b)));
            return (parts.Count == 1 ? "ID " : "ID-urile ") + string.Join(", ", parts.ToArray()) + (parts.Count == 1 ? " nu răspunde" : " nu răspund") + " – reîncerc la " + SkipSeconds + " s";
        }

        // A13: „Reîncearcă acum” – ID-ul nu mai e sărit; se întreabă la ciclul următor, care pornește imediat
        public void RetryNow(byte slave)
        {
            lock (health) { SlaveState st; if (health.TryGetValue(slave, out st)) st.SkipUntil = DateTime.MinValue; }
            wake.Set();
        }

        // ID-urile care au dat timeout de cel puțin 2 ori la rând și n-au mai răspuns de atunci (pentru istoric)
        public List<byte> FailingIds()
        {
            var l = new List<byte>();
            lock (health) foreach (var kv in health) if (kv.Value.Fails >= 2) l.Add(kv.Key);
            return l;
        }

        class Block { public byte Slave; public Area Area; public int Start, End; public List<Tag> Tags = new List<Tag>(); }

        List<Block> Plan(Tag[] tags, bool includePaused = false)
        {
            var groups = new Dictionary<string, List<Tag>>();
            var order = new List<string>();
            foreach (var t in tags)
            {
                if (t.Paused && !includePaused) continue;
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

        enum Outcome { Ok, Timeout, Link, Other }

        public void RunCycle(Tag[] tags)
        {
            foreach (var b in Plan(tags))
            {
                if (!running && thread != null) return;
                var st = State(b.Slave);
                if (SkipDead && st.SkipUntil > DateTime.Now)
                {
                    string msg = "Nu răspunde – reîncerc la " + st.SkipUntil.ToString("HH:mm:ss");
                    foreach (var t in b.Tags) { t.Error = true; t.Status = msg; }
                    continue;
                }
                var r = ReadBlock(b, true, Retries);
                if (r == Outcome.Timeout)
                {
                    st.Fails++;
                    if (st.Fails >= 2) st.SkipUntil = DateTime.Now.AddSeconds(Math.Max(1, SkipSeconds));
                }
                else if (r != Outcome.Link) { st.Fails = 0; st.SkipUntil = DateTime.MinValue; }
            }
        }

        // retries: B6 – la timeout cererea se repetă de atâtea ori înainte ca rândurile să fie marcate cu eroare
        Outcome ReadBlock(Block b, bool allowSplit, int retries)
        {
            int count = b.End - b.Start + 1;
            for (int attempt = 0; ; attempt++)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    if (AreaInfo.IsBit(b.Area))
                    {
                        var bits = Client.ReadBits(b.Slave, b.Area, b.Start, count);
                        int ms = (int)sw.ElapsedMilliseconds;
                        CountOk(b.Slave, ms);
                        var now = DateTime.Now;
                        foreach (var t in b.Tags)
                        {
                            bool v = bits[t.Address - b.Start];
                            Store(t, v ? 1 : 0, v ? "1  (ON)" : "0  (OFF)", v ? "1" : "0", null, now, ms);
                        }
                    }
                    else
                    {
                        var regs = Client.ReadRegs(b.Slave, b.Area, b.Start, count);
                        int ms = (int)sw.ElapsedMilliseconds;
                        CountOk(b.Slave, ms);
                        var now = DateTime.Now;
                        foreach (var t in b.Tags)
                        {
                            int off = t.Address - b.Start;
                            string txt;
                            double v = Codec.Decode(regs, off, t.Type, t.Order, t.Scale, out txt);
                            // B7: scalare pe domeniu (brut 0…27648 → 0…10 bar) = factor + offset
                            if (t.Offset != 0 && t.Type != DataType.Hex16 && t.Type != DataType.Bin16) { v += t.Offset; txt = Codec.Fmt(v); }
                            var raw = new ushort[t.Words];
                            Array.Copy(regs, off, raw, 0, raw.Length);
                            var sb = new StringBuilder();
                            for (int i = 0; i < raw.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(raw[i].ToString("X4")); }
                            Store(t, v, txt, sb.ToString(), raw, now, ms);
                        }
                    }
                    return Outcome.Ok;
                }
                catch (ModbusException ex)
                {
                    Count(b.Slave, st => { st.Requests++; st.Exceptions++; st.LastError = ex.Message; });
                    // blocul a cuprins o adresa nemapata: citim fiecare tag separat de acum incolo
                    if (allowSplit && b.Tags.Count > 1 && (ex.Code == 2 || ex.Code == 3 || ex.Code == 4))
                    {
                        foreach (var t in b.Tags)
                        {
                            t.Solo = true;
                            ReadBlock(new Block { Slave = t.Slave, Area = t.Area, Start = t.Address, End = t.End, Tags = new List<Tag> { t } }, false, retries);
                        }
                        return Outcome.Ok;
                    }
                    MarkError(b, ex.Message);
                    return Outcome.Ok;   // a răspuns, chiar dacă cu excepție
                }
                catch (TimeoutException ex)
                {
                    Count(b.Slave, st => { st.Requests++; st.Timeouts++; st.LastError = ex.Message; });
                    if (attempt < retries && (running || oneShot)) { Count(b.Slave, st => st.Retries++); continue; }
                    MarkError(b, ex.Message); return Outcome.Timeout;
                }
                catch (CrcException ex) { Count(b.Slave, st => { st.Requests++; st.Crc++; st.LastError = ex.Message; }); MarkError(b, ex.Message); return Outcome.Other; }
                catch (IOException ex) { Count(b.Slave, st => { st.Requests++; st.Other++; st.LastError = ex.Message; }); MarkError(b, ex.Message); return Outcome.Link; }
                catch (Exception ex) { Count(b.Slave, st => { st.Requests++; st.Other++; st.LastError = ex.Message; }); MarkError(b, ex.Message); return Outcome.Link; }
            }
        }

        void CountOk(byte slave, int ms)
        {
            Count(slave, st => { st.Requests++; st.Ok++; st.TotalMs += ms; if (ms > st.MaxMs) st.MaxMs = ms; st.LastOk = DateTime.Now; });
        }

        static void Store(Tag t, double v, string txt, string rawText, ushort[] raw, DateTime now, int ms)
        {
            if (t.HasValue && !t.Error && t.ValueText != txt) t.Changed = now;
            t.Value = v; t.ValueText = txt; t.RawText = rawText; t.Raw = raw;
            if (!double.IsNaN(v) && !double.IsInfinity(v))
            {
                if (double.IsNaN(t.Min) || v < t.Min) t.Min = v;
                if (double.IsNaN(t.Max) || v > t.Max) t.Max = v;
            }
            t.HasValue = true; t.Error = false; t.Status = "OK"; t.Time = now; t.RespMs = ms;
        }

        static void MarkError(Block b, string msg)
        {
            foreach (var t in b.Tags) { t.Error = true; t.Status = msg; }
        }
    }
}
