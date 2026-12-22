using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace ModbusScanner
{
    public enum SlaveMode { Tcp, RtuOverTcp, Rtu }

    // Memory of a simulated slave: 4 areas of 65536 items each.
    // “Defined” marks the addresses in the table – used when the slave must return exception 02 elsewhere.
    public class SlaveMemory
    {
        public readonly object Sync = new object();
        public readonly ushort[] HR = new ushort[65536], IR = new ushort[65536];
        public readonly bool[] CO = new bool[65536], DI = new bool[65536];
        public readonly bool[] DefHR = new bool[65536], DefIR = new bool[65536], DefCO = new bool[65536], DefDI = new bool[65536];

        public bool[] Def(Area a) { return a == Area.HoldingRegister ? DefHR : a == Area.InputRegister ? DefIR : a == Area.Coil ? DefCO : DefDI; }

        public void ClearDefined()
        {
            lock (Sync) { Array.Clear(DefHR, 0, 65536); Array.Clear(DefIR, 0, 65536); Array.Clear(DefCO, 0, 65536); Array.Clear(DefDI, 0, 65536); }
        }

        public void Define(Area a, int addr, int count)
        {
            var d = Def(a);
            lock (Sync) for (int i = 0; i < count; i++) if (addr + i >= 0 && addr + i < 65536) d[addr + i] = true;
        }

        public void SetRegs(Area a, int addr, ushort[] w)
        {
            var m = a == Area.InputRegister ? IR : HR;
            lock (Sync) for (int i = 0; i < w.Length && addr + i < 65536; i++) m[addr + i] = w[i];
        }

        public ushort[] GetRegs(Area a, int addr, int n)
        {
            var m = a == Area.InputRegister ? IR : HR;
            var r = new ushort[n];
            lock (Sync) for (int i = 0; i < n && addr + i < 65536; i++) r[i] = m[addr + i];
            return r;
        }

        public void SetBit(Area a, int addr, bool v) { lock (Sync) (a == Area.Coil ? CO : DI)[addr] = v; }
        public bool GetBit(Area a, int addr) { lock (Sync) return (a == Area.Coil ? CO : DI)[addr]; }
    }

    public class SlaveStats
    {
        public long Requests, Replies, Exceptions, Ignored, CrcErrors;
        public void Reset() { Requests = Replies = Exceptions = Ignored = CrcErrors = 0; }
    }

    // Modbus slave: answers requests over TCP, RTU over TCP or RTU on a serial port.
    public class ModbusSlave
    {
        public readonly SlaveMemory Mem;
        public readonly SlaveStats Stats = new SlaveStats();

        // settings that can be changed from the UI while running
        public readonly bool[] Units = new bool[256];
        public volatile bool AnyUnit;
        public volatile bool Strict;          // exception 02 for addresses not in the table
        public volatile int MaxRegs = 125, MaxBits = 2000;
        public volatile int DelayMs;
        public volatile bool Silent;          // does not respond (simulates a timeout)
        public volatile byte ForceException;  // 0 = normal

        public event Action<bool, string, byte[], string> Frame;   // tx?, client, bytes, note
        public event Action<Area, int, int> Written;                // area, address, count
        public event Action<Area, int, int> WasRead;                // 1.18: the same, for reads (only for display)
        public event Action<string, bool> Info;                     // message, error?
        public event Action ClientsChanged;

        SlaveMode mode;
        volatile bool running;
        TcpListener listener;
        SerialPort serial;
        readonly Dictionary<string, TcpClient> clients = new Dictionary<string, TcpClient>();
        readonly object sync = new object();

        public ModbusSlave(SlaveMemory mem) { Mem = mem; }

        public bool Running { get { return running; } }
        public SlaveMode Mode { get { return mode; } }

        public int ClientCount { get { lock (sync) return clients.Count; } }

        public void StartTcp(int port, bool rtuOverTcp)
        {
            mode = rtuOverTcp ? SlaveMode.RtuOverTcp : SlaveMode.Tcp;
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            running = true;
            Spawn(AcceptLoop, "SlaveAccept");
        }

        public void StartSerial(string port, int baud, Parity parity, int dataBits, StopBits stop)
        {
            mode = SlaveMode.Rtu;
            serial = new SerialPort(port, baud, parity, dataBits, stop) { Handshake = Handshake.None, ReadTimeout = 20, WriteTimeout = 2000 };
            serial.Open();
            running = true;
            int charUs = (int)Math.Ceiling(11 * 1000000.0 / baud);             // one character, in µs
            int gapMs = Math.Max(5, (int)Math.Ceiling(charUs * 3.5 / 1000.0) + 3); // 3.5 characters + margin for USB
            Spawn(() => SerialLoop(gapMs), "SlaveSerial");
        }

        public void Stop()
        {
            running = false;
            try { if (listener != null) listener.Stop(); } catch { }
            lock (sync) { foreach (var c in clients.Values) try { c.Close(); } catch { } clients.Clear(); }
            try { if (serial != null && serial.IsOpen) serial.Close(); } catch { }
            listener = null; serial = null;
            Changed();
        }

        static void Spawn(ThreadStart f, string name) { new Thread(f) { IsBackground = true, Name = name }.Start(); }
        void Changed() { var h = ClientsChanged; if (h != null) h(); }
        void Log(bool tx, string who, byte[] d, string note) { var h = Frame; if (h != null) h(tx, who, d, note); }
        void Say(string m, bool err) { var h = Info; if (h != null) h(m, err); }

        // ---------------- TCP ----------------

        void AcceptLoop()
        {
            while (running)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); }
                catch { break; }
                c.NoDelay = true;
                string name;
                try { name = c.Client.RemoteEndPoint.ToString(); } catch { name = "client"; }
                lock (sync) clients[name] = c;
                Say(Lang.T("Master connected: ") + name, false);
                Changed();
                var cc = c; var nn = name;
                Spawn(() => { if (mode == SlaveMode.Tcp) TcpClientLoop(nn, cc); else RtuStreamLoop(nn, cc); }, "Slave " + name);
            }
        }

        void ClientGone(string name, TcpClient c)
        {
            lock (sync) clients.Remove(name);
            try { c.Close(); } catch { }
            if (running) { Say(Lang.T("Master disconnected: ") + name, false); Changed(); }
        }

        static bool ReadExact(Stream s, byte[] b, int off, int n)
        {
            while (n > 0)
            {
                int r = s.Read(b, off, n);
                if (r <= 0) return false;
                off += r; n -= r;
            }
            return true;
        }

        void TcpClientLoop(string name, TcpClient c)
        {
            try
            {
                var s = c.GetStream();
                var head = new byte[7];
                while (running)
                {
                    if (!ReadExact(s, head, 0, 7)) break;
                    int len = (head[4] << 8) | head[5];
                    if (len < 2 || len > 260) { Log(false, name, head, Lang.T("invalid MBAP length – closing the connection")); break; }
                    var frame = new byte[6 + len];
                    Buffer.BlockCopy(head, 0, frame, 0, 7);
                    if (!ReadExact(s, frame, 7, len - 1)) break;
                    Log(false, name, frame, null);
                    var pdu = new byte[len - 1];
                    Buffer.BlockCopy(frame, 7, pdu, 0, pdu.Length);
                    var resp = Handle(head[6], pdu);
                    if (resp == null) continue;
                    var outF = new byte[7 + resp.Length];
                    outF[0] = head[0]; outF[1] = head[1]; outF[2] = head[2]; outF[3] = head[3];
                    outF[4] = (byte)((resp.Length + 1) >> 8); outF[5] = (byte)(resp.Length + 1); outF[6] = head[6];
                    Buffer.BlockCopy(resp, 0, outF, 7, resp.Length);
                    Delay();
                    s.Write(outF, 0, outF.Length);
                    Log(true, name, outF, null);
                }
            }
            catch { }
            ClientGone(name, c);
        }

        void RtuStreamLoop(string name, TcpClient c)
        {
            try
            {
                var s = c.GetStream();
                c.ReceiveTimeout = 100;
                var acc = new List<byte>();
                var buf = new byte[1024];
                long lastRx = Environment.TickCount;
                while (running)
                {
                    int n;
                    try { n = s.Read(buf, 0, buf.Length); }
                    catch (IOException ex)
                    {
                        if (TcpUtil.IsTimeout(ex))
                        {
                            // incomplete frame left for too long: dropped
                            if (acc.Count > 0 && Environment.TickCount - lastRx > 300) { Log(false, name, acc.ToArray(), Lang.T("incomplete frame – ignored")); acc.Clear(); }
                            continue;
                        }
                        throw;
                    }
                    if (n <= 0) break;
                    lastRx = Environment.TickCount;
                    for (int i = 0; i < n; i++) acc.Add(buf[i]);
                    ProcessRtu(acc, name, false, resp => { Delay(); s.Write(resp, 0, resp.Length); });
                }
            }
            catch { }
            ClientGone(name, c);
        }

        // ---------------- serial ----------------

        void SerialLoop(int gapMs)
        {
            var acc = new List<byte>();
            var buf = new byte[512];
            string name = serial.PortName;
            long lastRx = 0;
            Say(name + Lang.T(" open, waiting for requests"), false);
            while (running)
            {
                int n = 0;
                try { n = serial.Read(buf, 0, buf.Length); }
                catch (TimeoutException) { }
                catch (Exception ex)
                {
                    if (running) { Say(name + ": " + ex.Message, true); running = false; Changed(); }
                    break;
                }
                long now = Environment.TickCount;
                if (n > 0)
                {
                    // long pause before the new bytes = start of a new frame
                    if (acc.Count > 0 && now - lastRx > gapMs * 4) { Log(false, name, acc.ToArray(), Lang.T("incomplete frame – ignored")); acc.Clear(); }
                    for (int i = 0; i < n; i++) acc.Add(buf[i]);
                    lastRx = now;
                    ProcessRtu(acc, name, false, resp => { Delay(); serial.Write(resp, 0, resp.Length); });
                }
                else if (acc.Count > 0 && now - lastRx > gapMs)
                {
                    // silence: try what has been collected (frames of unknown length)
                    ProcessRtu(acc, name, true, resp => { Delay(); serial.Write(resp, 0, resp.Length); });
                    if (acc.Count > 0) { Log(false, name, acc.ToArray(), Lang.T("unrecognized frame / bad CRC – ignored")); Stats.CrcErrors++; acc.Clear(); }
                }
            }
        }

        // length of an RTU request (with CRC), from its first bytes; -1 = not known yet / unknown
        static int RequestLength(List<byte> b)
        {
            if (b.Count < 2) return -1;
            int fc = b[1];
            switch (fc)
            {
                case 1: case 2: case 3: case 4: case 5: case 6: case 8: return 8;
                case 15: case 16: return b.Count >= 7 ? 9 + b[6] : -1;
                case 22: return 10;
                case 23: return b.Count >= 11 ? 13 + b[10] : -1;
                case 7: case 11: case 12: case 17: return 4;
                default: return -2;   // unknown function: only on silence, with a CRC over everything
            }
        }

        void ProcessRtu(List<byte> acc, string who, bool silenceFlush, Action<byte[]> send)
        {
            while (acc.Count >= 4)
            {
                int len = RequestLength(acc);
                if (len == -1) return;
                if (len == -2)
                {
                    if (!silenceFlush) return;
                    len = acc.Count;
                }
                if (len > 256) len = acc.Count;   // absurd length byte
                if (acc.Count < len) return;
                var f = acc.GetRange(0, len).ToArray();
                ushort crc = Crc16.Compute(f, 0, len - 2);
                if (f[len - 2] != (byte)(crc & 0xFF) || f[len - 1] != (byte)(crc >> 8))
                {
                    // bad CRC: maybe the start was wrong – skip one byte and retry
                    if (silenceFlush || acc.Count == len) { Log(false, who, acc.ToArray(), Lang.T("bad CRC – ignored")); Stats.CrcErrors++; acc.Clear(); return; }
                    acc.RemoveAt(0);
                    continue;
                }
                acc.RemoveRange(0, len);
                Log(false, who, f, null);
                var pdu = new byte[len - 3];
                Buffer.BlockCopy(f, 1, pdu, 0, pdu.Length);
                var resp = Handle(f[0], pdu);
                if (resp == null) continue;
                var outF = new byte[resp.Length + 3];
                outF[0] = f[0];
                Buffer.BlockCopy(resp, 0, outF, 1, resp.Length);
                ushort c2 = Crc16.Compute(outF, 0, outF.Length - 2);
                outF[outF.Length - 2] = (byte)(c2 & 0xFF); outF[outF.Length - 1] = (byte)(c2 >> 8);
                try { send(outF); Log(true, who, outF, null); } catch (Exception ex) { Say(Lang.T("Sending failed: ") + ex.Message, true); }
            }
        }

        void Delay() { int d = DelayMs; if (d > 0) Thread.Sleep(Math.Min(d, 30000)); }

        // ---------------- Modbus logic ----------------

        // on Modbus TCP, ID 0 and 255 mean “this device” for many masters: always accepted
        bool Accept(byte unit) { return AnyUnit || Units[unit] || (mode == SlaveMode.Tcp && (unit == 0 || unit == 255)); }

        static byte[] Ex(int fc, byte code) { return new[] { (byte)(fc | 0x80), code }; }

        // returns the response PDU or null (no response)
        public byte[] Handle(byte unit, byte[] pdu)
        {
            Stats.Requests++;
            bool broadcast = unit == 0 && mode != SlaveMode.Tcp;   // on RTU, ID 0 = broadcast: executes writes, does not respond
            if (!broadcast && !Accept(unit)) { Stats.Ignored++; return null; }
            if (Silent) { Stats.Ignored++; return null; }
            if (pdu.Length < 1) { Stats.Ignored++; return null; }
            int fc = pdu[0];
            byte[] r;
            if (ForceException != 0) r = Ex(fc, ForceException);
            else
            {
                try { r = Execute(pdu); }
                catch (IndexOutOfRangeException) { r = Ex(fc, 3); }
                catch (ArgumentException) { r = Ex(fc, 3); }
            }
            if (broadcast) { Stats.Ignored++; return null; }
            if (r.Length >= 1 && (r[0] & 0x80) != 0) Stats.Exceptions++; else Stats.Replies++;
            return r;
        }

        static int U16(byte[] p, int i) { return (p[i] << 8) | p[i + 1]; }

        bool Defined(Area a, int start, int n)
        {
            if (!Strict) return true;
            var d = Mem.Def(a);
            lock (Mem.Sync) for (int i = 0; i < n; i++) if (!d[start + i]) return false;
            return true;
        }

        void Told(Area a, int addr, int n) { var h = WasRead; if (h != null) h(a, addr, n); }
        void Notify(Area a, int addr, int n) { var h = Written; if (h != null) h(a, addr, n); }

        byte[] Execute(byte[] p)
        {
            int fc = p[0];
            switch (fc)
            {
                case 1: case 2:
                {
                    if (p.Length < 5) return Ex(fc, 3);
                    int a = U16(p, 1), n = U16(p, 3);
                    if (n < 1 || n > Math.Min(2000, MaxBits)) return Ex(fc, 3);
                    if (a + n > 65536) return Ex(fc, 2);
                    var area = fc == 1 ? Area.Coil : Area.DiscreteInput;
                    if (!Defined(area, a, n)) return Ex(fc, 2);
                    Told(area, a, n);
                    var bytes = new byte[(n + 7) / 8];
                    var src = fc == 1 ? Mem.CO : Mem.DI;
                    lock (Mem.Sync) for (int i = 0; i < n; i++) if (src[a + i]) bytes[i / 8] |= (byte)(1 << (i % 8));
                    var r = new byte[2 + bytes.Length];
                    r[0] = (byte)fc; r[1] = (byte)bytes.Length;
                    Buffer.BlockCopy(bytes, 0, r, 2, bytes.Length);
                    return r;
                }
                case 3: case 4:
                {
                    if (p.Length < 5) return Ex(fc, 3);
                    int a = U16(p, 1), n = U16(p, 3);
                    if (n < 1 || n > Math.Min(125, MaxRegs)) return Ex(fc, 3);
                    if (a + n > 65536) return Ex(fc, 2);
                    var area = fc == 3 ? Area.HoldingRegister : Area.InputRegister;
                    if (!Defined(area, a, n)) return Ex(fc, 2);
                    Told(area, a, n);
                    return RegsReply(fc, Mem.GetRegs(area, a, n));
                }
                case 5:
                {
                    if (p.Length < 5) return Ex(fc, 3);
                    int a = U16(p, 1), v = U16(p, 3);
                    if (v != 0xFF00 && v != 0) return Ex(fc, 3);
                    if (!Defined(Area.Coil, a, 1)) return Ex(fc, 2);
                    Mem.SetBit(Area.Coil, a, v == 0xFF00);
                    Notify(Area.Coil, a, 1);
                    return Copy(p, 5);
                }
                case 6:
                {
                    if (p.Length < 5) return Ex(fc, 3);
                    int a = U16(p, 1);
                    if (!Defined(Area.HoldingRegister, a, 1)) return Ex(fc, 2);
                    Mem.SetRegs(Area.HoldingRegister, a, new[] { (ushort)U16(p, 3) });
                    Notify(Area.HoldingRegister, a, 1);
                    return Copy(p, 5);
                }
                case 15:
                {
                    if (p.Length < 6) return Ex(fc, 3);
                    int a = U16(p, 1), n = U16(p, 3), bc = p[5];
                    if (n < 1 || n > 1968 || bc != (n + 7) / 8 || p.Length < 6 + bc) return Ex(fc, 3);
                    if (a + n > 65536) return Ex(fc, 2);
                    if (!Defined(Area.Coil, a, n)) return Ex(fc, 2);
                    lock (Mem.Sync) for (int i = 0; i < n; i++) Mem.CO[a + i] = (p[6 + i / 8] & (1 << (i % 8))) != 0;
                    Notify(Area.Coil, a, n);
                    return Copy(p, 5);
                }
                case 16:
                {
                    if (p.Length < 6) return Ex(fc, 3);
                    int a = U16(p, 1), n = U16(p, 3), bc = p[5];
                    if (n < 1 || n > Math.Min(123, MaxRegs) || bc != n * 2 || p.Length < 6 + bc) return Ex(fc, 3);
                    if (a + n > 65536) return Ex(fc, 2);
                    if (!Defined(Area.HoldingRegister, a, n)) return Ex(fc, 2);
                    var w = new ushort[n];
                    for (int i = 0; i < n; i++) w[i] = (ushort)U16(p, 6 + 2 * i);
                    Mem.SetRegs(Area.HoldingRegister, a, w);
                    Notify(Area.HoldingRegister, a, n);
                    return Copy(p, 5);
                }
                case 22:
                {
                    if (p.Length < 7) return Ex(fc, 3);
                    int a = U16(p, 1), andMask = U16(p, 3), orMask = U16(p, 5);
                    if (!Defined(Area.HoldingRegister, a, 1)) return Ex(fc, 2);
                    lock (Mem.Sync) Mem.HR[a] = (ushort)((Mem.HR[a] & andMask) | (orMask & ~andMask));
                    Notify(Area.HoldingRegister, a, 1);
                    return Copy(p, 7);
                }
                case 23:
                {
                    if (p.Length < 10) return Ex(fc, 3);
                    int ra = U16(p, 1), rn = U16(p, 3), wa = U16(p, 5), wn = U16(p, 7), bc = p[9];
                    if (rn < 1 || rn > Math.Min(125, MaxRegs) || wn < 1 || wn > 121 || bc != wn * 2 || p.Length < 10 + bc) return Ex(fc, 3);
                    if (ra + rn > 65536 || wa + wn > 65536) return Ex(fc, 2);
                    if (!Defined(Area.HoldingRegister, ra, rn) || !Defined(Area.HoldingRegister, wa, wn)) return Ex(fc, 2);
                    var w = new ushort[wn];
                    for (int i = 0; i < wn; i++) w[i] = (ushort)U16(p, 10 + 2 * i);
                    Mem.SetRegs(Area.HoldingRegister, wa, w);
                    Notify(Area.HoldingRegister, wa, wn);
                    Told(Area.HoldingRegister, ra, rn);
                    return RegsReply(fc, Mem.GetRegs(Area.HoldingRegister, ra, rn));
                }
                case 8:
                {
                    // diagnostics: only subfunction 0 (echo)
                    if (p.Length >= 3 && U16(p, 1) == 0) return (byte[])p.Clone();
                    return Ex(fc, 1);
                }
                default:
                    return Ex(fc, 1);
            }
        }

        static byte[] Copy(byte[] p, int n) { var r = new byte[n]; Buffer.BlockCopy(p, 0, r, 0, n); return r; }

        static byte[] RegsReply(int fc, ushort[] w)
        {
            var r = new byte[2 + w.Length * 2];
            r[0] = (byte)fc; r[1] = (byte)(w.Length * 2);
            for (int i = 0; i < w.Length; i++) { r[2 + 2 * i] = (byte)(w[i] >> 8); r[3 + 2 * i] = (byte)w[i]; }
            return r;
        }

        // “1, 2, 5-7” → the IDs; “*” or “all” = any ID
        public static bool ParseUnits(string s, bool[] units, out bool any, out string error)
        {
            any = false; error = null;
            Array.Clear(units, 0, units.Length);
            s = (s ?? "").Trim();
            if (s == "*" || s.ToLowerInvariant() == "toate" || s.ToLowerInvariant() == "orice") { any = true; return true; }
            int count = 0;
            foreach (var part0 in s.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var part = part0.Trim();
                int a, b;
                int dash = part.IndexOf('-');
                if (dash > 0)
                {
                    if (!int.TryParse(part.Substring(0, dash), out a) || !int.TryParse(part.Substring(dash + 1), out b)) { error = Lang.T("Invalid ID: ") + part; return false; }
                }
                else if (!int.TryParse(part, out a)) { error = Lang.T("Invalid ID: ") + part; return false; }
                else b = a;
                if (a < 1 || b > 247 || a > b) { error = Lang.T("IDs are between 1 and 247: ") + part; return false; }
                for (int i = a; i <= b; i++) { units[i] = true; count++; }
            }
            if (count == 0) { error = Lang.T("Enter at least one ID (e.g. 1 or 1,2,5-7 or *)"); return false; }
            return true;
        }
    }
}
