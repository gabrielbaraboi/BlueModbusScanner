using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace ModbusScanner
{
    public enum TermMode { TcpClient, TcpServer, Udp, Serial }

    // "raw" link for the terminal (no Modbus): receives/sends bytes
    public abstract class TermLink
    {
        public event Action<string, byte[]> Received;     // source, data
        public event Action<string, byte[]> Sent;         // destination, data (e.g. automatic echo)
        public event Action<string, bool> Info;           // message, error?
        public event Action Closed;
        protected volatile bool running;

        public bool Running { get { return running; } }
        public abstract void Open();
        public abstract void Close();
        // target: null = all / the default destination
        public abstract void Send(byte[] data, string target);

        protected void OnRx(string src, byte[] buf, int n)
        {
            var h = Received; if (h == null) return;
            var c = new byte[n]; Buffer.BlockCopy(buf, 0, c, 0, n);
            h(src, c);
        }
        protected void OnTxAuto(string dst, byte[] data) { var h = Sent; if (h != null) h(dst, data); }
        protected void OnInfo(string m, bool err) { var h = Info; if (h != null) h(m, err); }
        protected void OnClosed() { var h = Closed; if (h != null) h(); }

        protected static Thread Start(ThreadStart f, string name)
        {
            var t = new Thread(f) { IsBackground = true, Name = name };
            t.Start();
            return t;
        }
    }

    public class TcpClientLink : TermLink
    {
        readonly string host; readonly int port; readonly int timeout;
        TcpClient client; NetworkStream stream;
        string remote;

        public TcpClientLink(string host, int port, int timeout) { this.host = host; this.port = port; this.timeout = timeout; }

        public override void Open()
        {
            client = TcpUtil.Connect(host, port, timeout);
            stream = client.GetStream();
            remote = host + ":" + port;
            running = true;
            Start(ReadLoop, "TermTcpClient");
        }

        void ReadLoop()
        {
            var buf = new byte[4096];
            try
            {
                while (running)
                {
                    int n = stream.Read(buf, 0, buf.Length);
                    if (n <= 0) { if (running) OnInfo(Lang.T("Server ") + remote + Lang.T(" closed the connection"), true); break; }
                    OnRx(remote, buf, n);
                }
            }
            catch (Exception ex) { if (running) OnInfo(Lang.T("Connection lost: ") + ex.Message, true); }
            bool was = running;
            running = false;
            try { client.Close(); } catch { }
            if (was) OnClosed();
        }

        public override void Close()
        {
            running = false;
            try { if (client != null) client.Close(); } catch { }
        }

        public override void Send(byte[] data, string target)
        {
            if (!running) throw new IOException(Lang.T("You are not connected"));
            stream.Write(data, 0, data.Length);
        }
    }

    public class TcpServerLink : TermLink
    {
        readonly int port;
        TcpListener listener;
        readonly Dictionary<string, TcpClient> clients = new Dictionary<string, TcpClient>();
        readonly object sync = new object();
        public volatile bool Echo;
        public event Action ClientsChanged;

        public TcpServerLink(int port) { this.port = port; }

        public string[] ClientNames
        {
            get { lock (sync) { var l = new List<string>(clients.Keys); return l.ToArray(); } }
        }

        public override void Open()
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            running = true;
            Start(AcceptLoop, "TermTcpAccept");
        }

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
                OnInfo(Lang.T("Client connected: ") + name, false);
                Changed();
                var cc = c; var nn = name;
                Start(() => ClientLoop(nn, cc), "TermTcpClient " + name);
            }
        }

        void ClientLoop(string name, TcpClient c)
        {
            var buf = new byte[4096];
            try
            {
                var s = c.GetStream();
                while (running)
                {
                    int n = s.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    OnRx(name, buf, n);
                    if (Echo)
                    {
                        try
                        {
                            s.Write(buf, 0, n);
                            var e = new byte[n]; Buffer.BlockCopy(buf, 0, e, 0, n);
                            OnTxAuto(name + Lang.T(" (echo)"), e);
                        }
                        catch { }
                    }
                }
            }
            catch { }
            lock (sync) clients.Remove(name);
            try { c.Close(); } catch { }
            if (running) { OnInfo(Lang.T("Client disconnected: ") + name, false); Changed(); }
        }

        void Changed() { var h = ClientsChanged; if (h != null) h(); }

        public void Kick(string name)
        {
            TcpClient c;
            lock (sync) { if (!clients.TryGetValue(name, out c)) return; }
            try { c.Close(); } catch { }
        }

        public override void Close()
        {
            running = false;
            try { if (listener != null) listener.Stop(); } catch { }
            TcpClient[] all;
            lock (sync) { all = new List<TcpClient>(clients.Values).ToArray(); clients.Clear(); }
            foreach (var c in all) try { c.Close(); } catch { }
            Changed();
        }

        public override void Send(byte[] data, string target)
        {
            if (!running) throw new IOException(Lang.T("The server is not started"));
            var list = new List<KeyValuePair<string, TcpClient>>();
            lock (sync)
                foreach (var kv in clients)
                    if (target == null || kv.Key == target) list.Add(kv);
            if (list.Count == 0) throw new IOException(target == null ? Lang.T("No client connected") : Lang.T("Client ") + target + Lang.T(" is no longer connected"));
            foreach (var kv in list)
            {
                try { kv.Value.GetStream().Write(data, 0, data.Length); }
                catch (Exception ex) { OnInfo(Lang.T("Sending failed to ") + kv.Key + ": " + ex.Message, true); }
            }
        }
    }

    public class UdpLink : TermLink
    {
        readonly int localPort; readonly string remoteHost; readonly int remotePort;
        UdpClient udp;
        IPEndPoint lastSender;

        public UdpLink(int localPort, string remoteHost, int remotePort)
        {
            this.localPort = localPort; this.remoteHost = remoteHost; this.remotePort = remotePort;
        }

        public override void Open()
        {
            udp = new UdpClient(localPort);
            running = true;
            Start(ReadLoop, "TermUdp");
        }

        void ReadLoop()
        {
            while (running)
            {
                try
                {
                    var ep = new IPEndPoint(IPAddress.Any, 0);
                    var data = udp.Receive(ref ep);
                    lastSender = ep;
                    OnRx(ep.ToString(), data, data.Length);
                }
                catch (SocketException ex)
                {
                    // on Windows an ICMP "port unreachable" shows up as an error on Receive: ignored
                    if (!running) break;
                    if (ex.SocketErrorCode == SocketError.ConnectionReset) continue;
                    OnInfo("UDP: " + ex.Message, true);
                }
                catch { break; }
            }
        }

        public override void Close()
        {
            running = false;
            try { if (udp != null) udp.Close(); } catch { }
        }

        public override void Send(byte[] data, string target)
        {
            if (!running) throw new IOException(Lang.T("The UDP port is not open"));
            if (!string.IsNullOrEmpty(remoteHost) && remotePort > 0) udp.Send(data, data.Length, remoteHost, remotePort);
            else if (lastSender != null) udp.Send(data, data.Length, lastSender);
            else throw new IOException(Lang.T("Fill in the destination IP and port (or wait for a message from someone)"));
        }

        public string Destination
        {
            get { return !string.IsNullOrEmpty(remoteHost) && remotePort > 0 ? remoteHost + ":" + remotePort : lastSender != null ? lastSender.ToString() : "?"; }
        }
    }

    public class SerialLink : TermLink
    {
        readonly SerialPort port;
        readonly string name;

        public SerialLink(string name, int baud, Parity parity, int dataBits, StopBits stop)
        {
            this.name = name;
            port = new SerialPort(name, baud, parity, dataBits, stop) { Handshake = Handshake.None, ReadTimeout = 100, WriteTimeout = 2000 };
        }

        public override void Open()
        {
            port.Open();
            running = true;
            Start(ReadLoop, "TermSerial");
        }

        void ReadLoop()
        {
            var buf = new byte[4096];
            while (running)
            {
                try
                {
                    int n = port.Read(buf, 0, buf.Length);
                    if (n > 0) OnRx(name, buf, n);
                }
                catch (TimeoutException) { }
                catch (Exception ex)
                {
                    if (running) { OnInfo(name + ": " + ex.Message, true); running = false; OnClosed(); }
                    break;
                }
            }
        }

        public override void Close()
        {
            running = false;
            try { if (port.IsOpen) port.Close(); } catch { }
        }

        public override void Send(byte[] data, string target)
        {
            if (!running) throw new IOException(Lang.T("The port is not open"));
            port.Write(data, 0, data.Length);
        }
    }

    // groups received bytes into "packets" by the pause between them
    public class PacketAssembler
    {
        class Buf { public List<byte> Data = new List<byte>(); public long Last; public DateTime Start; }
        readonly Dictionary<string, Buf> bufs = new Dictionary<string, Buf>();
        readonly object sync = new object();
        public volatile int GapMs = 20;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        public event Action<string, byte[], DateTime> Packet;

        public void Add(string src, byte[] data)
        {
            KeyValuePair<DateTime, byte[]>? flush = null;
            long now = clock.ElapsedMilliseconds;
            lock (sync)
            {
                Buf b;
                if (!bufs.TryGetValue(src, out b)) { b = new Buf(); bufs[src] = b; }
                if (b.Data.Count > 0 && (now - b.Last > GapMs || b.Data.Count > 8192))
                {
                    flush = new KeyValuePair<DateTime, byte[]>(b.Start, b.Data.ToArray());
                    b.Data.Clear();
                }
                if (b.Data.Count == 0) b.Start = DateTime.Now;
                b.Data.AddRange(data);
                b.Last = now;
            }
            if (flush.HasValue) Emit(src, flush.Value.Value, flush.Value.Key);
        }

        // called periodically: flushes what has waited long enough
        public void Tick(bool force)
        {
            var outList = new List<KeyValuePair<string, KeyValuePair<DateTime, byte[]>>>();
            long now = clock.ElapsedMilliseconds;
            lock (sync)
            {
                foreach (var kv in bufs)
                {
                    var b = kv.Value;
                    if (b.Data.Count > 0 && (force || now - b.Last > GapMs))
                    {
                        outList.Add(new KeyValuePair<string, KeyValuePair<DateTime, byte[]>>(kv.Key, new KeyValuePair<DateTime, byte[]>(b.Start, b.Data.ToArray())));
                        b.Data.Clear();
                    }
                }
            }
            foreach (var o in outList) Emit(o.Key, o.Value.Value, o.Value.Key);
        }

        void Emit(string src, byte[] d, DateTime t) { var h = Packet; if (h != null) h(src, d, t); }

        public void Clear() { lock (sync) bufs.Clear(); }
    }
}
