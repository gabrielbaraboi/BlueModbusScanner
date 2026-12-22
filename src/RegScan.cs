using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace ModbusScanner
{
    // finds which addresses exist on a device: reads in blocks and, where it gets
    // "illegal address", splits the block until it finds exactly the valid registers
    public class RegScanner
    {
        public ModbusClient Client;
        public byte Slave = 1;
        public Area Area = Area.HoldingRegister;
        public int From, To;
        public int Block = 100;
        public int SampleStep = 1;      // 1 = complete; >1 = fast (sampling)
        public int Retries = 1;
        public int DelayMs;
        public int MaxTimeouts = 20;    // consecutive timeouts after which it stops

        public volatile bool Stop;
        public Action<int, int, bool> Mark;   // 1.18: for the map – address, count, exists?
        void Tell(int a, int n, bool ok) { var h = Mark; if (h != null) h(a, n, ok); }
        public long Requests, Done, Total;
        public string Current = "";
        public string Result;           // final message
        public bool Aborted;

        public readonly SortedDictionary<int, ushort> Regs = new SortedDictionary<int, ushort>();
        public readonly SortedDictionary<int, bool> Bits = new SortedDictionary<int, bool>();
        public readonly Dictionary<int, bool> NoAnswer = new Dictionary<int, bool>();
        public readonly object Sync = new object();

        int consecutiveTimeouts;
        const int LinearBelow = 8;

        bool IsBit { get { return AreaInfo.IsBit(Area); } }

        enum R { Ok, Invalid, NoReply }

        R Read(int start, int count)
        {
            for (int attempt = 0; ; attempt++)
            {
                if (Stop) return R.NoReply;
                if (DelayMs > 0) Thread.Sleep(DelayMs);
                Interlocked.Increment(ref Requests);
                Current = start + (count > 1 ? "…" + (start + count - 1) : "");
                try
                {
                    if (IsBit)
                    {
                        var b = Client.ReadBits(Slave, Area, start, count);
                        lock (Sync) for (int i = 0; i < count; i++) Bits[start + i] = b[i];
                    }
                    else
                    {
                        var r = Client.ReadRegs(Slave, Area, start, count);
                        lock (Sync) for (int i = 0; i < count; i++) Regs[start + i] = r[i];
                    }
                    consecutiveTimeouts = 0;
                    return R.Ok;
                }
                catch (ModbusException ex)
                {
                    consecutiveTimeouts = 0;
                    if (ex.Code == 1) throw new InvalidOperationException(Lang.T("The device does not support function ") + ((int)Area).ToString("X2") + Lang.T(" (exception 01). Choose another area."));
                    if (ex.Code == 10 || ex.Code == 11) throw new InvalidOperationException(Lang.T("The gateway says that device ") + Slave + Lang.T(" does not respond (exception ") + ex.Code.ToString("X2") + ").");
                    return R.Invalid; // 02 / 03 / 04: the block contains addresses that do not exist
                }
                catch (TimeoutException)
                {
                    if (attempt < Retries) continue;
                    if (++consecutiveTimeouts >= MaxTimeouts)
                        throw new InvalidOperationException(MaxTimeouts + Lang.T(" requests in a row without a response – the device does not respond (or ignores addresses that do not exist; raise the timeout limit)."));
                    return R.NoReply;
                }
                catch (CrcException)
                {
                    if (attempt < Retries) continue;
                    return R.NoReply;
                }
                catch (IOException)
                {
                    if (attempt < Retries) { Thread.Sleep(100); continue; }
                    throw;
                }
            }
        }

        // splits the block down to single addresses
        void Probe(int start, int count)
        {
            if (Stop || count <= 0) return;
            var r = Read(start, count);
            if (r == R.Ok) { Interlocked.Add(ref Done, count); Tell(start, count, true); return; }
            if (count == 1)
            {
                if (r == R.NoReply) lock (Sync) NoAnswer[start] = true;
                Interlocked.Increment(ref Done);
                Tell(start, 1, false);
                return;
            }
            if (count <= LinearBelow)
            {
                for (int a = start; a < start + count && !Stop; a++) Probe(a, 1);
                return;
            }
            int half = count / 2;
            Probe(start, half);
            Probe(start + half, count - half);
        }

        void ProbeRange(int from, int to)
        {
            int max = IsBit ? Math.Min(Block, 2000) : Math.Min(Block, 125);
            for (int a = from; a <= to && !Stop; a += max) Probe(a, Math.Min(max, to - a + 1));
        }

        public void Run()
        {
            try
            {
                Total = To - From + 1;
                if (SampleStep <= 1) ProbeRange(From, To);
                else
                {
                    // fast: read one address in SampleStep; search fully only the intervals next to addresses found
                    var samples = new List<int>();
                    for (long a = From; a <= To; a += SampleStep) samples.Add((int)a);
                    if (samples[samples.Count - 1] != To) samples.Add(To);
                    var hit = new bool[samples.Count];
                    Total = samples.Count;
                    for (int i = 0; i < samples.Count && !Stop; i++)
                    {
                        hit[i] = Read(samples[i], 1) == R.Ok;
                        if (!hit[i]) Tell(samples[i], 1, false);
                        Interlocked.Increment(ref Done);
                    }
                    var todo = new List<KeyValuePair<int, int>>();
                    for (int i = 0; i + 1 < samples.Count; i++)
                        if (hit[i] || hit[i + 1]) todo.Add(new KeyValuePair<int, int>(samples[i], samples[i + 1]));
                    long extra = 0;
                    foreach (var kv in todo) extra += kv.Value - kv.Key + 1;
                    Total += extra;
                    foreach (var kv in todo) { if (Stop) break; ProbeRange(kv.Key, kv.Value); }
                }
                Result = Stop ? Lang.T("Stopped.") : Lang.T("Done.");
                Aborted = Stop;
            }
            catch (Exception ex)
            {
                Result = ex.Message;
                Aborted = true;
            }
        }

        // continuous ranges of found addresses
        public List<KeyValuePair<int, int>> Ranges()
        {
            var l = new List<KeyValuePair<int, int>>();
            IEnumerable<int> keys;
            lock (Sync) keys = IsBit ? new List<int>(Bits.Keys) : new List<int>(Regs.Keys);
            int s = -1, p = -2;
            foreach (int a in keys)
            {
                if (a != p + 1) { if (s >= 0) l.Add(new KeyValuePair<int, int>(s, p)); s = a; }
                p = a;
            }
            if (s >= 0) l.Add(new KeyValuePair<int, int>(s, p));
            return l;
        }
    }
}
