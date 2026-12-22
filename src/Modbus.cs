using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace ModbusScanner
{
    // the value = the read function code
    public enum Area { Coil = 1, DiscreteInput = 2, HoldingRegister = 3, InputRegister = 4 }

    public enum Conn { Rtu, Tcp, RtuOverTcp }

    public static class AreaInfo
    {
        public static bool IsBit(Area a) { return a == Area.Coil || a == Area.DiscreteInput; }
        public static bool Writable(Area a) { return a == Area.Coil || a == Area.HoldingRegister; }
        public static string Name(Area a)
        {
            switch (a)
            {
                case Area.Coil: return "Coil (0x)";
                case Area.DiscreteInput: return "Discrete input (1x)";
                case Area.InputRegister: return "Input register (3x)";
                default: return "Holding register (4x)";
            }
        }
        public static string Short(Area a)
        {
            switch (a)
            {
                case Area.Coil: return "0x Coil";
                case Area.DiscreteInput: return "1x DI";
                case Area.InputRegister: return "3x IR";
                default: return "4x HR";
            }
        }
        public static readonly Area[] All = { Area.HoldingRegister, Area.InputRegister, Area.Coil, Area.DiscreteInput };
    }

    public class ModbusException : Exception
    {
        public readonly byte Code;
        public ModbusException(byte code) : base(Describe(code)) { Code = code; }
        public static string Describe(byte c)
        {
            switch (c)
            {
                case 1: return Lang.T("Exception 01: illegal function");
                case 2: return Lang.T("Exception 02: illegal data address");
                case 3: return Lang.T("Exception 03: illegal data value");
                case 4: return Lang.T("Exception 04: device failure");
                case 5: return Lang.T("Exception 05: acknowledge, still processing");
                case 6: return Lang.T("Exception 06: device busy");
                case 10: return Lang.T("Exception 0A: gateway path unavailable");
                case 11: return Lang.T("Exception 0B: gateway – device does not respond");
                default: return Lang.T("Exception ") + c.ToString("X2");
            }
        }
    }

    public class CrcException : IOException { public CrcException(string m) : base(m) { } }

    public delegate void TrafficHandler(bool tx, byte[] data, string note);

    public class ConnSettings
    {
        public Conn Type = Conn.Rtu;
        public string Port = "COM1";
        public int Baud = 19200;
        public Parity Parity = Parity.Even;
        public int DataBits = 8;
        public StopBits StopBits = StopBits.One;
        public string Host = "192.168.1.10";
        public int TcpPort = 502;
        public int Timeout = 1000;
        public int Gap = 10;          // minimum pause between RTU requests (ms)

        public ConnSettings Clone() { return (ConnSettings)MemberwiseClone(); }

        public static string ParityText(Parity p)
        {
            switch (p) { case Parity.Even: return "E"; case Parity.Odd: return "O"; case Parity.Mark: return "M"; case Parity.Space: return "S"; default: return "N"; }
        }
        public static string StopText(StopBits s) { return s == StopBits.Two ? "2" : s == StopBits.OnePointFive ? "1.5" : "1"; }

        public string Describe()
        {
            if (Type == Conn.Tcp) return "TCP " + Host + ":" + TcpPort;
            if (Type == Conn.RtuOverTcp) return "RTU/TCP " + Host + ":" + TcpPort;
            return Port + " " + Baud + " " + DataBits + ParityText(Parity) + StopText(StopBits);
        }
    }

    // ---------------- transports ----------------

    public abstract class Transport
    {
        public int Timeout = 1000;
        public event TrafficHandler Traffic;
        // connection lost (adapter unplugged, network cable, device off); retried automatically at the next request
        public volatile string LinkProblem;
        public volatile bool Restored;      // back after a problem (the UI reads and clears it)
        public abstract bool IsOpen { get; }
        public abstract void Open();
        public abstract void Close();
        // sends a PDU (function + data), returns the response PDU (function + data)
        public abstract byte[] Transact(byte unit, byte[] pdu);

        // reopens the connection if it closed meanwhile (automatic reconnection)
        protected void EnsureOpen()
        {
            if (IsOpen) return;
            try
            {
                Open();
                if (LinkProblem != null) { LinkProblem = null; Restored = true; }
            }
            catch (Exception ex)
            {
                if (LinkProblem == null) LinkProblem = Lang.T("Connection lost (") + ex.Message + Lang.T(") – retrying automatically…");
                throw;
            }
        }

        protected void OnTraffic(bool tx, byte[] data, int len, string note)
        {
            var h = Traffic;
            if (h == null) return;
            var copy = new byte[len];
            Buffer.BlockCopy(data, 0, copy, 0, len);
            h(tx, copy, note);
        }

        public static Transport Create(ConnSettings s)
        {
            Transport t;
            if (s.Type == Conn.Tcp) t = new TcpTransport(s.Host, s.TcpPort);
            else if (s.Type == Conn.RtuOverTcp) t = new RtuOverTcpTransport(s.Host, s.TcpPort, s.Gap);
            else t = new SerialRtuTransport(s.Port, s.Baud, s.Parity, s.DataBits, s.StopBits, s.Gap);
            t.Timeout = s.Timeout;
            return t;
        }
    }

    public static class Crc16
    {
        static readonly ushort[] Table = BuildTable();
        static ushort[] BuildTable()
        {
            var t = new ushort[256];
            for (int i = 0; i < 256; i++)
            {
                ushort c = (ushort)i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (ushort)((c >> 1) ^ 0xA001) : (ushort)(c >> 1);
                t[i] = c;
            }
            return t;
        }
        public static ushort Compute(byte[] b, int off, int len)
        {
            ushort crc = 0xFFFF;
            for (int i = off; i < off + len; i++) crc = (ushort)((crc >> 8) ^ Table[(crc ^ b[i]) & 0xFF]);
            return crc;
        }
    }

    // RTU framing shared by the serial port and RTU over TCP
    public abstract class RtuTransportBase : Transport
    {
        protected int GapMs;
        readonly Stopwatch sinceLast = Stopwatch.StartNew();

        protected abstract void WriteRaw(byte[] b, int len);
        protected abstract int ReadRaw(byte[] b, int off, int len); // blocks for at most Timeout; throws TimeoutException
        protected abstract void DiscardInput();

        void ReadExact(byte[] b, int off, int n, int already)
        {
            int got = 0;
            while (got < n)
            {
                int r;
                try { r = ReadRaw(b, off + got, n - got); }
                catch (TimeoutException)
                {
                    if (already + got > 0) OnTraffic(false, b, already + got, "incomplet");
                    throw new TimeoutException(already + got == 0 ? Lang.T("Timeout – no response") : Lang.T("Timeout – incomplete response (") + (already + got) + Lang.T(" bytes)"));
                }
                if (r <= 0) throw new IOException(Lang.T("Connection closed"));
                got += r;
            }
        }

        // FC43 / 0E response: 6-byte header, then objects (id, length, text); returns the frame length including CRC
        int ReadMei(byte[] resp)
        {
            ReadExact(resp, 2, 6, 2);
            int pos = 8;
            for (int i = 0; i < resp[7]; i++)
            {
                if (pos + 4 > resp.Length) throw new IOException(Lang.T("Identification response too long"));
                ReadExact(resp, pos, 2, pos);
                int len = resp[pos + 1];
                if (pos + 2 + len + 2 > resp.Length) throw new IOException(Lang.T("Identification response too long"));
                ReadExact(resp, pos + 2, len, pos + 2);
                pos += 2 + len;
            }
            return pos + 2;
        }

        public override byte[] Transact(byte unit, byte[] pdu)
        {
            EnsureOpen();
            var frame = new byte[pdu.Length + 3];
            frame[0] = unit;
            Buffer.BlockCopy(pdu, 0, frame, 1, pdu.Length);
            ushort crc = Crc16.Compute(frame, 0, frame.Length - 2);
            frame[frame.Length - 2] = (byte)(crc & 0xFF);
            frame[frame.Length - 1] = (byte)(crc >> 8);

            long wait = GapMs - sinceLast.ElapsedMilliseconds;
            if (wait > 0) Thread.Sleep((int)wait);
            DiscardInput();
            WriteRaw(frame, frame.Length);
            OnTraffic(true, frame, frame.Length, null);

            try
            {
                if (unit == 0) return null; // broadcast: no response
                var resp = new byte[260];
                ReadExact(resp, 0, 2, 0);
                byte fc = resp[1];
                int total;
                if ((fc & 0x80) != 0) total = 5;
                else if (fc >= 1 && fc <= 4)
                {
                    ReadExact(resp, 2, 1, 2);
                    total = 3 + resp[2] + 2;
                }
                else if (fc == 5 || fc == 6 || fc == 15 || fc == 16) total = 8;
                else if (fc == 0x2B) total = ReadMei(resp);   // 1.15: identification – the length becomes known while it arrives
                else
                {
                    OnTraffic(false, resp, 2, Lang.T("unknown function"));
                    throw new IOException(Lang.T("Response with unknown function ") + fc.ToString("X2"));
                }
                int have = (fc >= 1 && fc <= 4 && (fc & 0x80) == 0) ? 3 : fc == 0x2B ? total - 2 : 2;
                ReadExact(resp, have, total - have, have);

                ushort rc = Crc16.Compute(resp, 0, total - 2);
                bool crcOk = resp[total - 2] == (byte)(rc & 0xFF) && resp[total - 1] == (byte)(rc >> 8);
                OnTraffic(false, resp, total, crcOk ? null : Lang.T("Bad CRC"));
                if (!crcOk) throw new CrcException(Lang.T("Bad CRC – line noise or wrong baud rate / parity"));
                if (resp[0] != unit) throw new IOException(Lang.T("Response from ID ") + resp[0] + Lang.T(" instead of ") + unit);

                var outPdu = new byte[total - 3];
                Buffer.BlockCopy(resp, 1, outPdu, 0, outPdu.Length);
                return outPdu;
            }
            finally { sinceLast.Reset(); sinceLast.Start(); }
        }
    }

    public class SerialRtuTransport : RtuTransportBase
    {
        SerialPort port;
        readonly string name; readonly int baud; readonly Parity parity; readonly int dataBits; readonly StopBits stop;
        bool everOpened;
        DateTime lastFail = DateTime.MinValue;

        public SerialRtuTransport(string name, int baud, Parity parity, int dataBits, StopBits stop, int gapMs)
        {
            this.name = name; this.baud = baud; this.parity = parity; this.dataBits = dataBits; this.stop = stop;
            GapMs = gapMs;
        }

        public override bool IsOpen { get { try { return port != null && port.IsOpen; } catch { return false; } } }

        public override void Open()
        {
            if (everOpened)
            {
                // reconnecting after the USB adapter was unplugged: at most one attempt per second
                if ((DateTime.Now - lastFail).TotalMilliseconds < 1000)
                    throw new IOException(LinkProblem ?? (name + Lang.T(" is not available – retrying automatically…")));
                bool present = true;
                try
                {
                    present = false;
                    foreach (var p in SerialPort.GetPortNames()) if (string.Equals(p, name, StringComparison.OrdinalIgnoreCase)) present = true;
                }
                catch { present = true; }
                if (!present)
                {
                    lastFail = DateTime.Now;
                    LinkProblem = name + Lang.T(" no longer exists (adapter unplugged?) – retrying automatically…");
                    throw new IOException(LinkProblem);
                }
            }
            ClosePort();
            try
            {
                var sp = new SerialPort(name, baud, parity, dataBits, stop) { Handshake = Handshake.None };
                sp.ReadTimeout = Math.Max(20, Timeout);
                sp.WriteTimeout = Math.Max(200, Timeout);
                sp.Open();
                // if the adapter is unplugged while the port is open, the SerialStream finalizer may throw exceptions that stop the application
                try { GC.SuppressFinalize(sp.BaseStream); } catch { }
                port = sp;
                everOpened = true;
            }
            catch (Exception ex)
            {
                lastFail = DateTime.Now;
                if (everOpened) LinkProblem = name + ": " + ex.Message + Lang.T(" – retrying automatically…");
                throw;
            }
        }

        void ClosePort()
        {
            var p = port; port = null;
            if (p == null) return;
            try { if (p.IsOpen) p.Close(); } catch { }
            try { p.Dispose(); } catch { }
        }

        public override void Close() { ClosePort(); }

        Exception Broken(Exception ex)
        {
            lastFail = DateTime.Now;
            LinkProblem = name + Lang.T(" got disconnected (") + ex.Message + Lang.T(") – retrying automatically…");
            ClosePort();
            return new IOException(LinkProblem, ex);
        }

        protected override void WriteRaw(byte[] b, int len)
        {
            try { port.Write(b, 0, len); }
            catch (TimeoutException) { throw; }
            catch (Exception ex) { throw Broken(ex); }
        }

        protected override int ReadRaw(byte[] b, int off, int len)
        {
            try { return port.Read(b, off, len); }
            catch (TimeoutException) { throw; }
            catch (Exception ex) { throw Broken(ex); }
        }

        protected override void DiscardInput() { try { port.DiscardInBuffer(); } catch { } }
    }

    public static class TcpUtil
    {
        public static bool IsTimeout(IOException ex)
        {
            var se = ex.InnerException as SocketException;
            return se != null && (se.SocketErrorCode == SocketError.TimedOut || se.SocketErrorCode == SocketError.WouldBlock);
        }

        public static TcpClient Connect(string host, int port, int timeout)
        {
            var c = new TcpClient();
            try
            {
                var ar = c.BeginConnect(host, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(Math.Max(100, timeout)))
                    throw new TimeoutException(Lang.T("Cannot connect to ") + host + ":" + port + " (timeout)");
                c.EndConnect(ar);
                c.NoDelay = true;
                return c;
            }
            catch { try { c.Close(); } catch { } throw; }
        }
    }

    public class RtuOverTcpTransport : RtuTransportBase
    {
        readonly string host; readonly int tcpPort;
        TcpClient client; NetworkStream stream;
        public RtuOverTcpTransport(string host, int port, int gapMs) { this.host = host; tcpPort = port; GapMs = gapMs; }
        public override bool IsOpen { get { return client != null && client.Connected; } }
        public override void Open()
        {
            Close();
            client = TcpUtil.Connect(host, tcpPort, Timeout);
            stream = client.GetStream();
            stream.ReadTimeout = Math.Max(20, Timeout);
            stream.WriteTimeout = Math.Max(200, Timeout);
        }
        public override void Close()
        {
            try { if (client != null) client.Close(); } catch { }
            client = null; stream = null;
        }
        protected override void WriteRaw(byte[] b, int len)
        {
            try { stream.Write(b, 0, len); } catch { Close(); throw; }
        }
        protected override int ReadRaw(byte[] b, int off, int len)
        {
            try { return stream.Read(b, off, len); }
            catch (IOException ex)
            {
                if (TcpUtil.IsTimeout(ex)) throw new TimeoutException();
                Close(); throw;
            }
        }
        protected override void DiscardInput()
        {
            try { while (stream != null && stream.DataAvailable) { var junk = new byte[256]; stream.Read(junk, 0, junk.Length); } } catch { }
        }
    }

    public class TcpTransport : Transport
    {
        readonly string host; readonly int tcpPort;
        TcpClient client; NetworkStream stream;
        ushort tid;
        public TcpTransport(string host, int port) { this.host = host; tcpPort = port; }
        public override bool IsOpen { get { return client != null && client.Connected; } }
        public override void Open()
        {
            Close();
            client = TcpUtil.Connect(host, tcpPort, Timeout);
            stream = client.GetStream();
            stream.ReadTimeout = Math.Max(20, Timeout);
            stream.WriteTimeout = Math.Max(200, Timeout);
        }
        public override void Close()
        {
            try { if (client != null) client.Close(); } catch { }
            client = null; stream = null;
        }

        void ReadExact(byte[] b, int off, int n)
        {
            int got = 0;
            while (got < n)
            {
                int r;
                try { r = stream.Read(b, off + got, n - got); }
                catch (IOException ex)
                {
                    if (TcpUtil.IsTimeout(ex))
                    {
                        if (off + got > 0) OnTraffic(false, b, off + got, "incomplet");
                        throw new TimeoutException(off + got == 0 ? Lang.T("Timeout – no response") : Lang.T("Timeout – incomplete response"));
                    }
                    Close(); throw;
                }
                if (r <= 0) { Close(); throw new IOException(Lang.T("The device closed the TCP connection")); }
                got += r;
            }
        }

        public override byte[] Transact(byte unit, byte[] pdu)
        {
            EnsureOpen();
            tid++;
            var frame = new byte[7 + pdu.Length];
            frame[0] = (byte)(tid >> 8); frame[1] = (byte)tid;
            frame[2] = 0; frame[3] = 0;
            int len = pdu.Length + 1;
            frame[4] = (byte)(len >> 8); frame[5] = (byte)len;
            frame[6] = unit;
            Buffer.BlockCopy(pdu, 0, frame, 7, pdu.Length);
            try { stream.Write(frame, 0, frame.Length); }
            catch { Close(); throw; }
            OnTraffic(true, frame, frame.Length, null);

            var sw = Stopwatch.StartNew();
            while (true)
            {
                var head = new byte[7];
                ReadExact(head, 0, 7);
                int plen = (head[4] << 8) | head[5];
                if (plen < 2 || plen > 254)
                {
                    OnTraffic(false, head, 7, Lang.T("invalid MBAP header"));
                    Close();
                    throw new IOException(Lang.T("Invalid Modbus TCP header (length ") + plen + Lang.T(") – maybe it is RTU over TCP?"));
                }
                var resp = new byte[7 + plen - 1];
                Buffer.BlockCopy(head, 0, resp, 0, 7);
                ReadExact(resp, 7, plen - 1);
                ushort rtid = (ushort)((resp[0] << 8) | resp[1]);
                if (rtid != tid)
                {
                    OnTraffic(false, resp, resp.Length, Lang.T("old response ignored"));
                    if (sw.ElapsedMilliseconds > Timeout) throw new TimeoutException(Lang.T("Timeout – no response"));
                    continue;
                }
                OnTraffic(false, resp, resp.Length, null);
                var outPdu = new byte[plen - 1];
                Buffer.BlockCopy(resp, 7, outPdu, 0, outPdu.Length);
                return outPdu;
            }
        }
    }

    // ---------------- client ----------------

    public class Stats
    {
        public long Requests, Ok, Timeouts, CrcErrors, Exceptions, Other;
        public void Reset() { Requests = Ok = Timeouts = CrcErrors = Exceptions = Other = 0; }
    }

    public class ModbusClient
    {
        public readonly object Sync = new object();
        public readonly Transport T;
        public readonly Stats Stats = new Stats();

        public ModbusClient(Transport t) { T = t; }

        byte[] Do(byte unit, byte[] pdu)
        {
            lock (Sync)
            {
                Stats.Requests++;
                try
                {
                    var r = T.Transact(unit, pdu);
                    if (r == null) { Stats.Ok++; return null; }
                    if (r.Length == 0) throw new IOException(Lang.T("Empty response"));
                    if (r[0] == (pdu[0] | 0x80))
                    {
                        Stats.Exceptions++;
                        throw new ModbusException(r.Length > 1 ? r[1] : (byte)0);
                    }
                    if (r[0] != pdu[0]) throw new IOException(Lang.T("The response has another function (") + r[0].ToString("X2") + ")");
                    Stats.Ok++;
                    return r;
                }
                catch (ModbusException) { throw; }
                catch (TimeoutException) { Stats.Timeouts++; throw; }
                catch (CrcException) { Stats.CrcErrors++; throw; }
                catch (Exception) { Stats.Other++; throw; }
            }
        }

        static byte[] Req(byte fc, int addr, int val)
        {
            return new byte[] { fc, (byte)(addr >> 8), (byte)addr, (byte)(val >> 8), (byte)val };
        }

        public bool[] ReadBits(byte unit, Area area, int addr, int count)
        {
            var r = Do(unit, Req((byte)area, addr, count));
            int bytes = (count + 7) / 8;
            if (r.Length < 2 || r[1] < bytes || r.Length < 2 + bytes) throw new IOException(Lang.T("Response too short"));
            var res = new bool[count];
            for (int i = 0; i < count; i++) res[i] = (r[2 + i / 8] & (1 << (i % 8))) != 0;
            return res;
        }

        public ushort[] ReadRegs(byte unit, Area area, int addr, int count)
        {
            var r = Do(unit, Req((byte)area, addr, count));
            if (r.Length < 2 || r[1] != count * 2 || r.Length < 2 + count * 2) throw new IOException(Lang.T("Response with a wrong byte count"));
            var res = new ushort[count];
            for (int i = 0; i < count; i++) res[i] = (ushort)((r[2 + 2 * i] << 8) | r[3 + 2 * i]);
            return res;
        }

        // 1.15: FC43 / 14 “Read Device Identification”: 0 = vendor, 1 = code, 2 = version, 3 = site, 4 = product, 5 = model, 6 = application
        public SortedDictionary<int, string> ReadDeviceId(byte unit)
        {
            try { return ReadDeviceId(unit, 2); }
            catch (ModbusException ex) { if (ex.Code != 3 && ex.Code != 2) throw; return ReadDeviceId(unit, 1); }   // basic data only
        }

        SortedDictionary<int, string> ReadDeviceId(byte unit, byte level)
        {
            var res = new SortedDictionary<int, string>();
            byte next = 0;
            for (int turn = 0; turn < 10; turn++)
            {
                var r = Do(unit, new byte[] { 0x2B, 0x0E, level, next });
                if (r.Length < 7 || r[1] != 0x0E) throw new IOException(Lang.T("Bad identification response"));
                int pos = 7;
                for (int i = 0; i < r[6] && pos + 2 <= r.Length; i++)
                {
                    int id = r[pos], len = r[pos + 1];
                    if (pos + 2 + len > r.Length) throw new IOException(Lang.T("Truncated identification response"));
                    res[id] = Encoding.UTF8.GetString(r, pos + 2, len).Trim('\0', ' ');
                    pos += 2 + len;
                }
                if (r[4] != 0xFF || r[5] <= next) break;
                next = r[5];
            }
            return res;
        }

        // 1.12: “Read only” – when checked, no write request reaches the transport
        public static volatile bool WritesBlocked;
        static void CheckWrite() { if (WritesBlocked) throw new InvalidOperationException(Lang.T("“Read only” is checked – nothing was sent")); }

        public void WriteCoil(byte unit, int addr, bool on) { CheckWrite(); Do(unit, Req(5, addr, on ? 0xFF00 : 0)); }
        public void WriteReg(byte unit, int addr, ushort v) { CheckWrite(); Do(unit, Req(6, addr, v)); }

        public void WriteRegs(byte unit, int addr, ushort[] vals)
        {
            CheckWrite();
            var pdu = new byte[6 + vals.Length * 2];
            pdu[0] = 16; pdu[1] = (byte)(addr >> 8); pdu[2] = (byte)addr;
            pdu[3] = (byte)(vals.Length >> 8); pdu[4] = (byte)vals.Length; pdu[5] = (byte)(vals.Length * 2);
            for (int i = 0; i < vals.Length; i++) { pdu[6 + 2 * i] = (byte)(vals[i] >> 8); pdu[7 + 2 * i] = (byte)vals[i]; }
            Do(unit, pdu);
        }

        public void WriteCoils(byte unit, int addr, bool[] vals)
        {
            CheckWrite();
            int bytes = (vals.Length + 7) / 8;
            var pdu = new byte[6 + bytes];
            pdu[0] = 15; pdu[1] = (byte)(addr >> 8); pdu[2] = (byte)addr;
            pdu[3] = (byte)(vals.Length >> 8); pdu[4] = (byte)vals.Length; pdu[5] = (byte)bytes;
            for (int i = 0; i < vals.Length; i++) if (vals[i]) pdu[6 + i / 8] |= (byte)(1 << (i % 8));
            Do(unit, pdu);
        }

        public void Close() { lock (Sync) T.Close(); }
    }

    // ---------------- data types ----------------

    public enum DataType { Bool, Int16, UInt16, Hex16, Bin16, Int32, UInt32, Float32, Int64, UInt64, Float64 }
    public enum WordOrder { ABCD, CDAB, BADC, DCBA }

    public static class Codec
    {
        public static readonly DataType[] RegisterTypes = { DataType.Int16, DataType.UInt16, DataType.Hex16, DataType.Bin16, DataType.Int32, DataType.UInt32, DataType.Float32, DataType.Int64, DataType.UInt64, DataType.Float64 };

        public static int Words(DataType t)
        {
            switch (t)
            {
                case DataType.Int32: case DataType.UInt32: case DataType.Float32: return 2;
                case DataType.Int64: case DataType.UInt64: case DataType.Float64: return 4;
                default: return 1;
            }
        }

        public static string Name(DataType t)
        {
            switch (t)
            {
                case DataType.Bool: return "BOOL";
                case DataType.Int16: return "INT16";
                case DataType.UInt16: return "UINT16";
                case DataType.Hex16: return "HEX16";
                case DataType.Bin16: return "BIN16";
                case DataType.Int32: return "INT32";
                case DataType.UInt32: return "UINT32";
                case DataType.Float32: return "FLOAT32";
                case DataType.Int64: return "INT64";
                case DataType.UInt64: return "UINT64";
                default: return "FLOAT64";
            }
        }

        public static bool TryParseType(string s, out DataType t)
        {
            foreach (DataType x in Enum.GetValues(typeof(DataType)))
                if (string.Equals(Name(x), s, StringComparison.OrdinalIgnoreCase)) { t = x; return true; }
            t = DataType.Int16; return false;
        }

        public static string OrderText(WordOrder o)
        {
            switch (o)
            {
                case WordOrder.ABCD: return Lang.T("ABCD (high word first)");
                case WordOrder.CDAB: return Lang.T("CDAB (low word first)");
                case WordOrder.BADC: return "BADC";
                default: return "DCBA";
            }
        }

        // ---- byte order, by data type ----
        // 16 bits: only AB / BA (internally ABCD / BADC). 64 bits: 8 letters. Bits: meaningless.
        public static bool Is16(DataType t) { return t != DataType.Bool && Words(t) == 1; }

        public static WordOrder[] OrdersFor(DataType t)
        {
            if (t == DataType.Bool) return new[] { WordOrder.ABCD };
            if (Is16(t)) return new[] { WordOrder.ABCD, WordOrder.BADC };
            return new[] { WordOrder.ABCD, WordOrder.CDAB, WordOrder.BADC, WordOrder.DCBA };
        }

        // brings the order to one that is valid for the type (CDAB on 16 bits = AB, DCBA = BA)
        public static WordOrder Normalize(DataType t, WordOrder o)
        {
            if (Is16(t)) return ByteSwap(o) ? WordOrder.BADC : WordOrder.ABCD;
            return o;
        }

        public static string OrderLabel(DataType t, WordOrder o)
        {
            if (t == DataType.Bool) return "—";
            o = Normalize(t, o);
            if (Is16(t)) return o == WordOrder.BADC ? "BA" : "AB";
            if (Words(t) == 4)
                switch (o)
                {
                    case WordOrder.CDAB: return "GHEFCDAB";
                    case WordOrder.BADC: return "BADCFEHG";
                    case WordOrder.DCBA: return "HGFEDCBA";
                    default: return "ABCDEFGH";
                }
            return o.ToString();
        }

        // long text, for lists in windows
        public static string OrderDescription(DataType t, WordOrder o)
        {
            var l = OrderLabel(t, o);
            if (Is16(t)) return o == WordOrder.BADC || o == WordOrder.DCBA ? l + Lang.T(" (bytes swapped)") : l + " (normal)";
            switch (Normalize(t, o))
            {
                case WordOrder.CDAB: return l + Lang.T(" (low word first – Xinje, Delta)");
                case WordOrder.BADC: return l + Lang.T(" (bytes swapped)");
                case WordOrder.DCBA: return l + Lang.T(" (fully reversed)");
                default: return l + Lang.T(" (normal, high word first)");
            }
        }

        public static bool TryParseOrder(DataType t, string s, out WordOrder o)
        {
            s = (s ?? "").Trim();
            int sp = s.IndexOf(' '); if (sp > 0) s = s.Substring(0, sp);
            foreach (var x in OrdersFor(t)) if (string.Equals(OrderLabel(t, x), s, StringComparison.OrdinalIgnoreCase)) { o = x; return true; }
            foreach (WordOrder x in Enum.GetValues(typeof(WordOrder))) if (string.Equals(x.ToString(), s, StringComparison.OrdinalIgnoreCase)) { o = Normalize(t, x); return true; }
            o = WordOrder.ABCD; return false;
        }

        static bool WordSwap(WordOrder o) { return o == WordOrder.CDAB || o == WordOrder.DCBA; }
        static bool ByteSwap(WordOrder o) { return o == WordOrder.BADC || o == WordOrder.DCBA; }
        static ushort Swap(ushort x) { return (ushort)((x << 8) | (x >> 8)); }

        // registers (Modbus order) -> big-endian bytes (A = most significant)
        static byte[] ToBigEndian(ushort[] w, int off, int n, WordOrder o)
        {
            var tmp = new ushort[n];
            for (int i = 0; i < n; i++) tmp[i] = ByteSwap(o) ? Swap(w[off + i]) : w[off + i];
            if (WordSwap(o)) Array.Reverse((Array)tmp);
            var b = new byte[n * 2];
            for (int i = 0; i < n; i++) { b[2 * i] = (byte)(tmp[i] >> 8); b[2 * i + 1] = (byte)tmp[i]; }
            return b;
        }

        static ushort[] FromBigEndian(byte[] be, WordOrder o)
        {
            int n = be.Length / 2;
            var w = new ushort[n];
            for (int i = 0; i < n; i++) w[i] = (ushort)((be[2 * i] << 8) | be[2 * i + 1]);
            if (WordSwap(o)) Array.Reverse((Array)w);
            if (ByteSwap(o)) for (int i = 0; i < n; i++) w[i] = Swap(w[i]);
            return w;
        }

        static byte[] Le(byte[] be) { var l = (byte[])be.Clone(); if (BitConverter.IsLittleEndian) Array.Reverse((Array)l); return l; }

        // numeric value (for chart/logging) + displayed text; scale applies to numeric values
        public static double Decode(ushort[] w, int off, DataType t, WordOrder o, double scale, out string text)
        {
            var ci = CultureInfo.InvariantCulture;
            int n = Words(t);
            if (t == DataType.Hex16 || t == DataType.Bin16)
            {
                ushort v = ByteSwap(o) ? Swap(w[off]) : w[off];
                text = t == DataType.Hex16 ? "0x" + v.ToString("X4") : Bin(v);
                return v;
            }
            var le = Le(ToBigEndian(w, off, n, o));
            double d;
            switch (t)
            {
                case DataType.Int16: d = BitConverter.ToInt16(le, 0); break;
                case DataType.UInt16: d = BitConverter.ToUInt16(le, 0); break;
                case DataType.Int32: d = BitConverter.ToInt32(le, 0); break;
                case DataType.UInt32: d = BitConverter.ToUInt32(le, 0); break;
                case DataType.Float32: d = BitConverter.ToSingle(le, 0); break;
                case DataType.Int64: d = BitConverter.ToInt64(le, 0); break;
                case DataType.UInt64: d = BitConverter.ToUInt64(le, 0); break;
                default: d = BitConverter.ToDouble(le, 0); break;
            }
            if (scale != 1) d *= scale;
            if (t == DataType.Float32 && scale == 1) text = BitConverter.ToSingle(le, 0).ToString("G7", ci);
            else if (t == DataType.Int64 && scale == 1) text = BitConverter.ToInt64(le, 0).ToString(ci);
            else if (t == DataType.UInt64 && scale == 1) text = BitConverter.ToUInt64(le, 0).ToString(ci);
            else text = Fmt(d);
            return d;
        }

        // for logging: unscaled FLOAT32 at its real precision (123.45, not 123.449997)
        public static string FmtValue(double d, DataType t, double scale)
        {
            if (t == DataType.Float32 && scale == 1 && !double.IsNaN(d) && !double.IsInfinity(d))
                return ((float)d).ToString("G7", CultureInfo.InvariantCulture);
            return Fmt(d);
        }

        // 1.18: for reading by eye (chart legend, details panel): 245.036545 → 245.04, 0.0123456 → 0.01235
        public static string Nice(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return Fmt(v);
            double a = Math.Abs(v); if (a == 0) return "0"; if (a >= 1e9 || a < 1e-4) return Fmt(v);
            int dec = a >= 10 ? 2 : a >= 1 ? 3 : 3 - (int)Math.Floor(Math.Log10(a));
            return v.ToString("0." + new string('#', dec), CultureInfo.InvariantCulture);
        }

        public static string Fmt(double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return d.ToString(CultureInfo.InvariantCulture);
            return Math.Round(d, 6).ToString("G10", CultureInfo.InvariantCulture);
        }

        static string Bin(ushort v)
        {
            var s = Convert.ToString(v, 2).PadLeft(16, '0');
            return s.Substring(0, 4) + " " + s.Substring(4, 4) + " " + s.Substring(8, 4) + " " + s.Substring(12, 4);
        }

        public static bool TryParseNumber(string s, out double d)
        {
            s = (s ?? "").Trim().Replace(" ", "").Replace(',', '.');
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                ulong u;
                if (ulong.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out u)) { d = u; return true; }
                d = 0; return false;
            }
            if (s.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
            {
                try { d = Convert.ToUInt64(s.Substring(2).Replace("_", ""), 2); return true; } catch { d = 0; return false; }
            }
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d);
        }

        // text value -> registers, in Modbus order; scale: real_value = raw * scale
        public static ushort[] Encode(DataType t, WordOrder o, double scale, string text, out string error)
        {
            error = null;
            string s = (text ?? "").Trim().Replace(" ", "");
            double d;
            if (t == DataType.Bin16 && !s.StartsWith("0b", StringComparison.OrdinalIgnoreCase) && s.Length > 0 && s.Trim('0', '1').Length == 0 && s.Length > 1)
                s = "0b" + s;
            if (!TryParseNumber(s, out d)) { error = Lang.T("Invalid value"); return null; }
            bool isHexLike = t == DataType.Hex16 || t == DataType.Bin16 || s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || s.StartsWith("0b", StringComparison.OrdinalIgnoreCase);
            if (scale != 1 && scale != 0 && !isHexLike) d /= scale;
            byte[] be;
            switch (t)
            {
                case DataType.Float32: be = BigEndian(BitConverter.GetBytes((float)d)); break;
                case DataType.Float64: be = BigEndian(BitConverter.GetBytes(d)); break;
                default:
                    double r = Math.Round(d);
                    if (Math.Abs(r - d) > 1e-9 && !isHexLike) { error = Name(t) + Lang.T(" accepts integers only (after scaling: ") + Fmt(d) + ")"; return null; }
                    switch (t)
                    {
                        case DataType.Int16: if (r < short.MinValue || r > short.MaxValue) { error = "INT16: -32768…32767"; return null; } be = BigEndian(BitConverter.GetBytes((short)r)); break;
                        case DataType.Int32: if (r < int.MinValue || r > int.MaxValue) { error = Lang.T("INT32 out of range"); return null; } be = BigEndian(BitConverter.GetBytes((int)r)); break;
                        case DataType.UInt32: if (r < 0 || r > uint.MaxValue) { error = "UINT32: 0…4294967295"; return null; } be = BigEndian(BitConverter.GetBytes((uint)r)); break;
                        case DataType.Int64: be = BigEndian(BitConverter.GetBytes((long)r)); break;
                        case DataType.UInt64: if (r < 0) { error = Lang.T("UINT64 cannot be negative"); return null; } be = BigEndian(BitConverter.GetBytes((ulong)r)); break;
                        default: // unsigned Int16, Hex16, Bin16
                            if (r < short.MinValue || r > ushort.MaxValue) { error = Lang.T("The value must fit in 16 bits"); return null; }
                            be = BigEndian(BitConverter.GetBytes((ushort)((int)r & 0xFFFF))); break;
                    }
                    break;
            }
            return FromBigEndian(be, o);
        }

        static byte[] BigEndian(byte[] little) { var b = (byte[])little.Clone(); if (BitConverter.IsLittleEndian) Array.Reverse((Array)b); return b; }

        public static string Hex(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 3);
            for (int i = 0; i < b.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(b[i].ToString("X2")); }
            return sb.ToString();
        }
    }
}
