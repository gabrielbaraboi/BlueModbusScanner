using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e13.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  static void Inv(object o, string m) { o.GetType().GetMethod(m, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new[] { typeof(EventArgs) }, null).Invoke(o, new object[] { EventArgs.Empty }); }
  partial void DebugInit() {
    if (Environment.GetEnvironmentVariable("XGLYPH") != null) Glyphs.ForceFont = "DejaVu Sans";
    var mode = Environment.GetEnvironmentVariable("XE13"); if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { if (mode == "unit") Unit(); else Shot(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } if (mode == "unit") Close(); }));
  }
  SlaveMemory mem; ModbusSlave sl;
  void Conn1x(int port) {
    mem = new SlaveMemory(); sl = new ModbusSlave(mem); sl.Units[1] = true; sl.Units[2] = true; sl.StartTcp(port, false);
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "127.0.0.1"; nTcpPort.Value = port; nTimeout.Value = 200; nInterval.Value = 100;
    ToggleConnect(); Wait(() => Connected, 3000); Pump(100);
  }
  void Reg(int id, int a, ushort v) { client.WriteReg((byte)id, a, v); }
  void SetTags(params Tag[] l) { lock (tagsLock) { tags.Clear(); tags.AddRange(l); } RebuildGrid(); }
  // aparat cu FC43: tcp = cadre MBAP, altfel RTU pe TCP; mode 0 = tot, 1 = doar bază (excepție 3 la nivelul 2), 2 = nu suportă, 3 = în două bucăți
  static System.Net.Sockets.TcpListener Dev(int port, bool tcp, int mode) {
    var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, port); l.Start();
    var th = new Thread(() => { try { while (true) { var c = l.AcceptTcpClient(); var s = c.GetStream(); var b = new byte[300]; try { while (true) {
      int n = s.Read(b, 0, 300); if (n <= 0) break; int o = tcp ? 7 : 1; byte unit = tcp ? b[6] : b[0]; byte[] r;
      if (b[o] != 0x2B) r = new byte[] { (byte)b[o], 2, 0, 9 };
      else if (mode == 2) r = new byte[] { 0xAB, 1 }; else if (mode == 1 && b[o + 2] == 2) r = new byte[] { 0xAB, 3 };
      else { var body = new List<byte>(); int from = b[o + 3]; var names = new[] { "BlueNote", "BN-1", "v2.5" }; int to = mode == 3 ? from + 1 : 3; int cnt = 0; for (int i = from; i < to; i++) { body.Add((byte)i); var t = System.Text.Encoding.UTF8.GetBytes(names[i]); body.Add((byte)t.Length); body.AddRange(t); cnt++; }
        var h = new List<byte> { 0x2B, 0x0E, b[o + 2], 0x82, (byte)(to < 3 ? 0xFF : 0), (byte)(to < 3 ? to : 0), (byte)cnt }; h.AddRange(body); r = h.ToArray(); }
      byte[] f; if (tcp) { f = new byte[7 + r.Length]; Buffer.BlockCopy(b, 0, f, 0, 4); f[5] = (byte)(r.Length + 1); f[6] = unit; Buffer.BlockCopy(r, 0, f, 7, r.Length); } else { f = new byte[1 + r.Length]; f[0] = unit; Buffer.BlockCopy(r, 0, f, 1, r.Length); f = MbDecoder.AddCrc(f); }
      s.Write(f, 0, f.Length); } } catch { } c.Close(); } } catch { } }) { IsBackground = true }; th.Start(); return l; }
  static ModbusClient Cl(int port, Conn t) { var tr = Transport.Create(new ConnSettings { Type = t, Host = "127.0.0.1", TcpPort = port, Timeout = 400 }); tr.Open(); return new ModbusClient(tr); }
  void Unit() {
    AutoWizard = false; WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 900); tabs.SelectedIndex = 0; chkReadOnly.Checked = false; Pump(200);
    // ---- F5
    int port = 5580;
    foreach (var type in new[] { Conn.Tcp, Conn.RtuOverTcp }) for (int m = 0; m < 4; m++) {
      var l = Dev(++port, type == Conn.Tcp, m); var c = Cl(port, type); string r; bool ok; Identify(c, 1, out r, out ok);
      K(m == 2 ? !ok && r.Contains("nu suportă") : ok && r.Contains("Producător: BlueNote") && r.Contains("Versiune: v2.5"), "F5: " + type + (m == 0 ? " tot dintr-o dată" : m == 1 ? " doar datele de bază" : m == 2 ? " nesuportat" : " în bucăți") + " – " + r.Replace("\r\n", " · "));
      if (type == Conn.RtuOverTcp && m == 0) K(c.ReadRegs(1, Area.HoldingRegister, 0, 1)[0] == 9, "F5: după identificare, citirea obișnuită merge (niciun octet rămas)");
      c.Close(); l.Stop(); }
    // ---- F4
    Conn1x(5573); for (int i = 0; i < 10; i++) { Reg(1, i, (ushort)(100 + i)); Reg(2, i, (ushort)(200 + i)); }
    K(client.ReadRegs(2, Area.HoldingRegister, 3, 1)[0] == 203, "slave de test (ID 1 și 2 au aceeași memorie)");
    var a = new Tag { Name = "Setpoint", Slave = 1, Address = 0, Type = DataType.UInt16, Scale = 0.1 }; var b2 = new Tag { Name = "Timp", Slave = 1, Address = 2, Type = DataType.UInt32, Order = WordOrder.CDAB }; var co = new Tag { Name = "Mod", Slave = 1, Area = Area.Coil, Address = 5, Type = DataType.Bool }; var ir = new Tag { Name = "IR", Slave = 1, Area = Area.InputRegister, Address = 0, Type = DataType.UInt16 };
    SetTags(a, b2, co, ir); ReadOnce(); Wait(() => a.HasValue && co.HasValue, 2000); Pump(200);
    ShowRecipe(new List<Tag> { a, b2, co, ir }); var f = recipeForm; K(f.Items.Count == 3 && f.Items[0].Text == "20", "F4: pornește cu valorile de acum; input register sărit (" + f.Items[0].Text + ")");
    f.g.Rows[0].Cells[5].Value = "abc"; K(!f.Start(false) && (string)f.g.Rows[0].Cells[7].Value != "", "F4: valoare greșită → nu scrie nimic");
    f.g.Rows[0].Cells[5].Value = "55,5"; f.g.Rows[1].Cells[5].Value = "70000"; f.g.Rows[2].Cells[5].Value = "ON";
    K(f.Start(false), "F4: pornește"); Wait(() => !f.Running, 4000); Pump(100);
    K(client.ReadRegs(1, Area.HoldingRegister, 0, 1)[0] == 555 && client.ReadRegs(1, Area.HoldingRegister, 2, 2)[0] == 70000 % 65536 && client.ReadBits(1, Area.Coil, 5, 1)[0], "F4: valorile au ajuns în aparat"); K(f.Done.TrueForAll(x => x.Ok) && f.bRevert.Enabled, "F4: verificate prin citire înapoi");
    f.StartRevert(false); Wait(() => !f.Running, 4000); Pump(100); K(client.ReadRegs(1, Area.HoldingRegister, 0, 1)[0] == 200 && client.ReadRegs(1, Area.HoldingRegister, 2, 2)[0] == 202 && !client.ReadBits(1, Area.Coil, 5, 1)[0], "F4: valorile dinainte puse la loc");
    f.tbIds.Text = "1-2"; f.Start(false); Wait(() => !f.Running, 4000); Pump(100); K(f.Done.Count == 6 && f.Done[0].Id == 1 && f.Done[5].Id == 2, "F4: pe două aparate, 6 scrieri");
    var three = Recipe.Run(client, f.Items, new List<byte> { 1, 9, 2 }, false, true, "", () => false, null); K(three.Count == 4 && !three[3].Ok && three[3].Id == 9, "F4: oprește la prima eroare (" + three.Count + ")");
    three = Recipe.Run(client, f.Items, new List<byte> { 9, 2 }, false, false, "", () => false, null); K(three.Count == 6 && three[5].Ok, "F4: fără oprire merge mai departe");
    int k = 0; three = Recipe.Run(client, f.Items, new List<byte> { 1, 2 }, false, true, "", () => k >= 2, x => k++); K(three.Count == 2, "F4: se poate opri");
    chkReadOnly.Checked = true; K(!f.Start(false), "F4: „Doar citire” o blochează"); var ro = Recipe.Run(client, f.Items, new List<byte>(), false, true, "", () => false, null); K(!ro[0].Ok, "F4: și motorul o blochează"); chkReadOnly.Checked = false;
    f.Items[0].Def.Name = "#Ciudat"; f.Items[1].Def.LimLo = 3; var back = Recipe.Parse(Recipe.Serialize(f.Items)); K(back.Count == 3 && back[0].Text == "55,5" && back[0].Def.Name == "#Ciudat" && back[0].Def.Scale == 0.1 && back[1].Def.Order == WordOrder.CDAB && back[1].Def.LimLo == 3 && back[2].Def.Area == Area.Coil, "F4: salvat și deschis la fel (" + back.Count + ")");
    bool threw = false; try { Recipe.Parse("altceva"); } catch (FormatException) { threw = true; } K(threw, "F4: alt fișier → mesaj clar"); f.tbIds.Text = "abc"; K(!f.Start(false), "F4: ID-uri greșite"); f.Close();
    // ---- U2
    K(SerialCombos("COM3", false).Count == 4 && SerialCombos("COM3", true).Count == 21, "U2: 4 combinații uzuale / 21 toate");
    Area ar; int ad; string how; K(ParseManualAddress("40013", Area.InputRegister, out ar, out ad, out how) && ar == Area.HoldingRegister && ad == 12, "U2: 40013 → HR 12"); K(ParseManualAddress("30001", Area.HoldingRegister, out ar, out ad, out how) && ar == Area.InputRegister && ad == 0, "U2: 30001 → IR 0");
    K(ParseManualAddress("12", Area.InputRegister, out ar, out ad, out how) && ar == Area.InputRegister && ad == 12 && ParseManualAddress("0x0C", Area.HoldingRegister, out ar, out ad, out how) && ad == 12 && ParseManualAddress("20000", Area.HoldingRegister, out ar, out ad, out how) && ad == 20000 && !ParseManualAddress("abc", Area.HoldingRegister, out ar, out ad, out how), "U2: 0-based, hex, 20000");
    string e2; for (int i = 0; i < 2; i++) client.WriteReg(1, 40 + i, Codec.Encode(DataType.Float32, WordOrder.CDAB, 1, "231.7", out e2)[i]);
    SetTags(); using (var w = new WizardForm(this)) {
      w.Show(this); Pump(100); w.Kind = Conn.Tcp; w.Next(); w.tbHost.Text = "127.0.0.1"; w.nPort.Value = 5573; w.tbIds.Text = "1-3"; w.Next(); Wait(() => !w.Searching && w.lvHits.Items.Count > 0, 8000); Pump(200);
      K(w.Step == 2 && w.lvHits.Items.Count == 2 && w.bNext.Enabled, "U2: găsește ID 1 și 2 (" + w.lvHits.Items.Count + ")"); w.Next(); Wait(() => w.Step == 3, 4000); K(Connected && lastSlave == 1 && w.Step == 3, "U2: conectează și trece la primul registru");
      w.tbAddr.Text = "40042"; w.tbExpect.Text = "231,7"; w.ReadFirst(); Wait(() => !w.Reading, 4000); K(w.Read != null && w.Read.Type == DataType.Float32 && w.Read.Address == 40 && w.Read.Order == WordOrder.CDAB, "U2: află tipul și adresa decalată din valoarea de pe aparat"); w.Next(); Pump(400);
    }
    K(tags.Count == 1 && tags[0].Address == 40 && poller.Running, "U2: registrul e în listă și citirea merge"); StopPolling();
    string pr; var none = WizardSearch(new List<ConnSettings> { new ConnSettings { Type = Conn.Tcp, Host = "127.0.0.1", TcpPort = 5998, Timeout = 200 } }, new List<int> { 1 }, () => false, null, null, out pr); K(none.Count == 0 && pr != null, "U2: port închis → explicație");
    Disconnect(); sl.Stop(); SetTags();
  }
  void Shot(string mode) { AutoWizard = false; WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 800); tabs.SelectedIndex = 0; Conn1x(5573); Reg(1, 0, 455);
    if (mode == "rec") { var a = new Tag { Name = "Setpoint tur", Slave = 1, Address = 0, Type = DataType.UInt16, Scale = 0.1, Unit = "°C" }; var b = new Tag { Name = "Timp pornire", Slave = 1, Address = 1, Type = DataType.UInt16, Unit = "s" }; var c = new Tag { Name = "Pompă auto", Slave = 1, Area = Area.Coil, Address = 5, Type = DataType.Bool }; SetTags(a, b, c); ReadOnce(); Pump(500); ShowRecipe(new List<Tag> { a, b, c }); recipeForm.g.Rows[1].Cells[5].Value = "30"; recipeForm.tbIds.Text = "1-2"; recipeForm.Start(false); }
    else { SetTags(); var w = new WizardForm(this); w.Show(this); if (mode != "wiz0") { w.Kind = mode == "wiz1" ? Conn.Rtu : Conn.Tcp; w.Next(); if (mode == "wiz2") { w.tbHost.Text = "127.0.0.1"; w.nPort.Value = 5573; w.tbIds.Text = "1-3"; w.Next(); } if (mode == "wiz3") { client.WriteReg(1, 12, 2304); w.Go(3); lastSlave = 1; w.tbAddr.Text = "40013"; w.tbExpect.Text = "230,4"; w.ReadFirst(); } } }
  }
} }
