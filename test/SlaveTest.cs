using System; using System.IO; using ModbusScanner;
class T {
  static int fails;
  static void Check(string name, bool ok) { Console.WriteLine((ok ? "OK   " : "FAIL ") + name); if (!ok) fails++; }
  static byte ExCode(Action a) { try { a(); return 0; } catch (ModbusException e) { return e.Code; } catch (TimeoutException) { return 255; } catch (IOException e) { return TcpUtil.IsTimeout(e) ? (byte)255 : (byte)254; } }
  static void Run(Conn conn, int port) {
    Console.WriteLine("=== " + conn);
    var mem = new SlaveMemory();
    var sl = new ModbusSlave(mem);
    bool any; string err; ModbusSlave.ParseUnits("1,5-6", sl.Units, out any, out err);
    int writes = 0; sl.Written += (a, ad, n) => writes++;
    sl.StartTcp(port, conn == Conn.RtuOverTcp);
    mem.SetRegs(Area.HoldingRegister, 100, new ushort[] { 11, 22, 33 });
    mem.SetRegs(Area.InputRegister, 10, new ushort[] { 7 });
    mem.SetBit(Area.Coil, 3, true); mem.SetBit(Area.DiscreteInput, 9, true);
    var cs = new ConnSettings { Type = conn, Host = "127.0.0.1", TcpPort = port, Timeout = 600 };
    var t = Transport.Create(cs); t.Open(); var c = new ModbusClient(t);
    var r = c.ReadRegs(1, Area.HoldingRegister, 100, 3); Check("FC03", r[0]==11 && r[2]==33);
    Check("FC04", c.ReadRegs(5, Area.InputRegister, 10, 1)[0] == 7);
    var b = c.ReadBits(6, Area.Coil, 0, 10); Check("FC01", b[3] && !b[2]);
    Check("FC02", c.ReadBits(1, Area.DiscreteInput, 9, 1)[0]);
    c.WriteReg(1, 200, 1234); Check("FC06", mem.HR[200] == 1234);
    c.WriteRegs(1, 300, new ushort[]{1,2,3,4}); Check("FC16", mem.HR[303] == 4);
    c.WriteCoil(1, 50, true); Check("FC05", mem.CO[50]);
    c.WriteCoils(1, 60, new[]{true,false,true}); Check("FC15", mem.CO[60] && !mem.CO[61] && mem.CO[62]);
    Check("Written events", writes == 4);
    Check("ID 2 ignorat -> timeout", ExCode(() => c.ReadRegs(2, Area.HoldingRegister, 0, 1)) == 255);
    Check("prea multi registri -> 03", ExCode(() => c.ReadRegs(1, Area.HoldingRegister, 0, 126)) == 3);
    sl.MaxRegs = 10; Check("max 10 reg -> 03", ExCode(() => c.ReadRegs(1, Area.HoldingRegister, 0, 11)) == 3); sl.MaxRegs = 125;
    sl.Strict = true; mem.Define(Area.HoldingRegister, 100, 3);
    Check("strict definit OK", c.ReadRegs(1, Area.HoldingRegister, 100, 3)[1] == 22);
    Check("strict nedefinit -> 02", ExCode(() => c.ReadRegs(1, Area.HoldingRegister, 100, 4)) == 2);
    sl.Strict = false;
    sl.ForceException = 6; Check("fortat 06", ExCode(() => c.ReadRegs(1, Area.HoldingRegister, 100, 1)) == 6); sl.ForceException = 0;
    sl.Silent = true; Check("tacut -> timeout", ExCode(() => c.ReadRegs(1, Area.HoldingRegister, 100, 1)) == 255); sl.Silent = false;
    try { t.Close(); } catch {} t = Transport.Create(cs); t.Open(); c = new ModbusClient(t);
    sl.DelayMs = 300; var sw = System.Diagnostics.Stopwatch.StartNew(); c.ReadRegs(1, Area.HoldingRegister, 100, 1); Check("intarziere 300ms", sw.ElapsedMilliseconds >= 290); sl.DelayMs = 0;
    Check("dupa toate, inca merge", c.ReadRegs(1, Area.HoldingRegister, 101, 1)[0] == 22);
    Console.WriteLine("stats req " + sl.Stats.Requests + " rep " + sl.Stats.Replies + " ex " + sl.Stats.Exceptions + " ign " + sl.Stats.Ignored);
    t.Close(); sl.Stop();
  }
  static void Main() {
    Run(Conn.Tcp, 5031); Run(Conn.RtuOverTcp, 5032);
    // float CDAB prin Codec, cum face simularea
    string e; var w = Codec.Encode(DataType.Float32, WordOrder.CDAB, 1, "21.5", out e); string tx; Codec.Decode(w,0,DataType.Float32,WordOrder.CDAB,1,out tx); Check("codec float CDAB", tx=="21.5");
    Console.WriteLine(fails == 0 ? "TOATE OK" : fails + " ESUATE");
  }
}
