using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  // 1.12: doar citire, găsește tipul, test de linie, F1 la manual
  const string LOG = "/tmp/claude-0/e10.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XE10"); if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { if (mode == "unit") UnitE10(); else ShotE10(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } if (mode == "unit") { chkReadOnly.Checked = false; Close(); } }));
  }
  static ushort[] F32(float f, WordOrder o) { string e; return Codec.Encode(DataType.Float32, o, 1, f.ToString("R", System.Globalization.CultureInfo.InvariantCulture), out e); }
  SlaveMemory mem; ModbusSlave sl;
  void Conn10() {
    mem = new SlaveMemory(); sl = new ModbusSlave(mem); sl.Units[1] = true; sl.StartTcp(5561, false);
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "127.0.0.1"; nTcpPort.Value = 5561; nTimeout.Value = 200;
    ToggleConnect(); Wait(() => Connected, 3000); Pump(100);
  }
  void UnitE10() {
    WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 900); tabs.SelectedIndex = 0; chkReadOnly.Checked = false; Pump(200);
    Conn10(); K(Connected, "conectat la slave-ul de test");
    var hr = new Tag { Name = "U", Slave = 1, Address = 10, Type = DataType.UInt16 }; var co = new Tag { Name = "C", Slave = 1, Area = Area.Coil, Address = 3, Type = DataType.Bool, HasValue = true, Value = 0 };
    lock (tagsLock) { tags.Clear(); tags.Add(hr); tags.Add(co); } RebuildGrid(); confirmWrites = false;

    // ---- U5
    WriteInline(new List<Tag> { hr }, "77"); Wait(() => client.ReadRegs(1, Area.HoldingRegister, 10, 1)[0] == 77, 2000);
    K(client.ReadRegs(1, Area.HoldingRegister, 10, 1)[0] == 77, "U5: fără bifă, scrierea merge ca înainte");
    chkReadOnly.Checked = true; Pump(100);
    long before = client.Stats.Requests;
    WriteInline(new List<Tag> { hr }, "88"); grid.ClearSelection(); grid.Rows[1].Selected = true; ToggleCoils(); OpenWrite(hr); Pump(400);
    K(client.Stats.Requests == before, "U5: cu bifa, tabelul / coil-ul / fereastra Scriere nu trimit nimic");
    int thrown = 0;
    foreach (var a in new Action[] { () => client.WriteReg(1, 10, 5), () => client.WriteRegs(1, 10, new ushort[] { 5 }), () => client.WriteCoil(1, 3, true), () => client.WriteCoils(1, 3, new[] { true }) }) try { a(); } catch (InvalidOperationException) { thrown++; }
    K(thrown == 4 && client.Stats.Requests == before && client.ReadRegs(1, Area.HoldingRegister, 10, 1)[0] == 77, "U5: toate cele 4 funcții de scriere sunt oprite înainte de transport; valoarea din aparat neschimbată");
    K(Text.Contains("DOAR CITIRE") && lblNavStatus.Text.StartsWith("🔒") && chkReadOnly.BackColor.ToArgb() == Color.Black.ToArgb(), "U5: se vede în titlu, în starea din navigare și pe bifă");
    var w6 = MbDecoder.AddCrc(new byte[] { 1, 6, 0, 10, 0, 5 }); var r3 = MbDecoder.AddCrc(new byte[] { 1, 3, 0, 10, 0, 1 });
    K(IsModbusWrite(w6) && !IsModbusWrite(r3) && IsModbusWrite(MbDecoder.AddMbap(new byte[] { 1, 16, 0, 1, 0, 1, 2, 0, 5 }, 7)) && !IsModbusWrite(MbDecoder.AddMbap(new byte[] { 1, 3, 0, 1, 0, 1 }, 6))
      && IsModbusWrite(System.Text.Encoding.ASCII.GetBytes(":010600050001F3\r\n")) && !IsModbusWrite(System.Text.Encoding.ASCII.GetBytes("salut, lume")) && !IsModbusWrite(new byte[] { 1, 6 }) && !IsModbusWrite(null), "U5: cadrele de scriere RTU / TCP / ASCII recunoscute, restul trec");
    var d = new Dictionary<string, string>(); SaveAssistSettings(d); chkReadOnly.Checked = false; LoadAssistSettings(d);
    K(d["readonly"] == "1" && chkReadOnly.Checked && ModbusClient.WritesBlocked, "U5: se ține minte la repornire");
    LoadAssistSettings(new Dictionary<string, string>()); chkReadOnly.Checked = false;
    K(!ModbusClient.WritesBlocked && !Text.Contains("DOAR CITIRE") && !lblNavStatus.Text.Contains("🔒"), "U5: fără bifă totul revine");
    WriteInline(new List<Tag> { hr }, "99"); Wait(() => client.ReadRegs(1, Area.HoldingRegister, 10, 1)[0] == 99, 2000);
    K(client.ReadRegs(1, Area.HoldingRegister, 10, 1)[0] == 99, "U5: scrierea merge din nou");

    // ---- U4
    foreach (WordOrder o in Enum.GetValues(typeof(WordOrder))) {
      var g = GuessTypes(F32(230.41f, o), 100, 100, 230.4, 0.01, DataType.Int16);
      K(g.Count > 0 && g[0].Type == DataType.Float32 && g[0].Order == o && g[0].Scale == 1 && g[0].Address == 100, "U4: 230,4 din FLOAT32 " + o + " → prima propunere");
    }
    var g1 = GuessTypes(new ushort[] { 2304 }, 5, 5, 230.4, 0.001, DataType.Int16);
    K(g1.Count > 0 && g1[0].Type == DataType.Int16 && g1[0].Scale == 0.1, "U4: 2304 = 230,4 cu scala 0,1, păstrează INT16 dacă rândul era INT16");
    K(GuessTypes(new ushort[] { 2304 }, 5, 5, 230.4, 0.001, DataType.UInt16)[0].Type == DataType.UInt16 && g1.FindAll(x => x.Order == WordOrder.ABCD).Count == 1, "U4: INT / UINT nu apar dublat la valori pozitive");
    var neg = GuessTypes(new ushort[] { unchecked((ushort)(short)-125) }, 5, 5, -12.5, 0.001, DataType.UInt16);
    K(neg.Count > 0 && neg[0].Type == DataType.Int16 && neg[0].Scale == 0.1, "U4: −12,5 din INT16");
    var sh = F32(50.02f, WordOrder.CDAB); var g2 = GuessTypes(new ushort[] { 0, 0, 0, sh[0], sh[1], 0 }, 8, 10, 50, 0.01, DataType.Float32);
    K(g2.Count > 0 && g2[0].Address == 11 && g2[0].Order == WordOrder.CDAB, "U4: adresă decalată cu 1 → găsită (+1)");
    var g3 = GuessTypes(new ushort[] { 0, 12345 }, 20, 20, 12345, 0.001, DataType.UInt32);
    K(g3.Count > 0 && g3[0].Type == DataType.UInt32 && g3[0].Address == 20, "U4: UINT32 la adresa cerută bate UINT16 la vecin");
    K(GuessTypes(new ushort[] { 0, 0 }, 0, 0, 0, 0.01, DataType.Int16).Count == 0 && GuessTypes(new ushort[] { 1, 2 }, 0, 0, 98765.4, 0.001, DataType.Int16).Count == 0, "U4: 0 sau nimic potrivit → listă goală");
    for (int i = 0; i < 2; i++) client.WriteReg(1, 40 + i, F32(231.7f, WordOrder.CDAB)[i]);
    var tf = new Tag { Name = "UL1", Slave = 1, Address = 40, Type = DataType.Int16, Scale = 2, Offset = 5, Range = "0;1;5;7" };
    lock (tagsLock) { tags.Clear(); tags.Add(tf); } RebuildGrid();
    using (var f = new TypeFinderForm(this, tf)) {
      f.Show(this); f.tbVal.Text = "231,7"; f.Find(); Wait(() => !f.Busy, 3000);
      K(f.list.Items.Count > 0 && f.bApply.Enabled && f.list.Items[0].SubItems[1].Text == "FLOAT32", "U4: fereastra citește din aparat și alege prima propunere (" + f.list.Items.Count + ")");
      f.Apply();
    }
    K(tf.Type == DataType.Float32 && tf.Order == WordOrder.CDAB && tf.Scale == 1 && tf.Offset == 0 && tf.Range == "" && Math.Abs(tf.Value - 231.7) < 0.01, "U4: Aplică schimbă rândul (și scoate domeniul vechi)");
    Undo(); K(tags[0].Type == DataType.Int16 && tags[0].Scale == 2 && tags[0].Range == "0;1;5;7", "U4: Ctrl+Z aduce înapoi rândul");
    int fr; var edge = ReadAround(client, new Tag { Slave = 1, Address = 65535, Type = DataType.UInt16 }, out fr); K(edge.Length == 3 && fr == 65533, "U4: la capătul adreselor nu depășește 65535");
    edge = ReadAround(client, new Tag { Slave = 1, Address = 0, Type = DataType.UInt16 }, out fr); K(fr == 0 && edge.Length == 6, "U4: la adresa 0 nu coboară sub 0");

    // ---- F6
    lock (tagsLock) { tags.Clear(); tags.Add(hr); } RebuildGrid(); grid.Rows[0].Selected = true;
    var r = RunLineTest(client, false, 1, Area.HoldingRegister, 10, 1, 50, () => false, null); int lv;
    K(r.Sent == 50 && r.Ok == 50 && r.Bad == 0 && r.Verdict(out lv).StartsWith("Linie bună") && lv == 0, "F6: linie bună, 50 / 50");
    r = RunLineTest(client, false, 9, Area.HoldingRegister, 10, 1, 4, () => false, null);
    K(r.Timeouts == 4 && r.Verdict(out lv).StartsWith("ID-ul nu răspunde") && lv == 2, "F6: ID lipsă → „nu răspunde deloc”");
    int seen = 0; r = RunLineTest(client, false, 1, Area.HoldingRegister, 10, 1, 100, () => seen >= 7, x => seen++); K(r.Stopped && r.Sent == 7, "F6: se poate opri");
    Func<int, int, int, int, double, LineTestResult> mk = (ok, to, crc, exc, max) => { var q = new LineTestResult { Serial = true, Timeout = 200, Sent = ok + to + crc + exc, Ok = ok, Timeouts = to, Corrupt = crc, Exceptions = exc, LastException = 2 }; for (int i = 0; i < ok + exc; i++) q.Times.Add(i == 0 ? max : 20); return q; };
    K(mk(95, 5, 0, 0, 190).Verdict(out lv).StartsWith("Timeout prea mic") && mk(95, 5, 0, 0, 190).SuggestedTimeout == 600, "F6: pierderi + răspunsuri lente → timeout prea mic, propune 600 ms");
    K(mk(95, 5, 0, 0, 30).Verdict(out lv).StartsWith("Răspunsuri pierdute") && lv == 2, "F6: pierderi + răspunsuri rapide → nu e timeout-ul");
    K(mk(97, 0, 3, 0, 30).Verdict(out lv).Contains("terminatorul"), "F6: CRC → perturbații pe cablu");
    K(mk(0, 0, 50, 0, 0).Verdict(out lv).Contains("viteza sau paritatea"), "F6: totul stricat → viteză / paritate");
    K(mk(0, 0, 0, 50, 30).Verdict(out lv).Contains("excepția 02") && lv == 0, "F6: excepția e tot un răspuns: linia merge");
    K(Math.Abs(mk(100, 0, 0, 0, 90).P95 - 20) < 0.1 && mk(100, 0, 0, 0, 90).Max == 90, "F6: 95 % / max calculate corect");
    StartPolling(); Pump(300); ShowLineTest(); var lt = lineTest; K(lt.nId.Value == 1 && lt.tbAddr.Text == "10", "F6: pornește cu registrul rândului selectat");
    lt.nReq.Value = 300; lt.Run(); K(!poller.Running && lt.Running, "F6: citirea ciclică stă pe pauză în test"); Wait(() => !lt.Running, 15000); Pump(100);
    K(poller.Running && lt.Last != null && lt.Last.Ok == 300 && lt.bCopy.Enabled, "F6: la final citirea pornește din nou"); K(lt.Report().Contains("300") && lt.Report().Contains("Linie bună"), "F6: raportul de copiat");
    lt.nReq.Value = 10000; lt.Run(); Pump(200); lt.Close(); Wait(() => poller.Running, 4000); K(poller.Running, "F6: fereastra închisă în timpul testului → test oprit, citirea reluată");
    chkReadOnly.Checked = true; StopPolling(); r = RunLineTest(client, false, 1, Area.HoldingRegister, 10, 1, 5, () => false, null); K(r.Ok == 5, "F6: merge și cu „Doar citire”"); chkReadOnly.Checked = false;
    var c0 = client; Disconnect(); sl.Stop(); Pump(200); r = RunLineTest(c0, false, 1, Area.HoldingRegister, 10, 1, 100, () => false, null);
    K(r.Sent < 100 && r.Dropped && r.Verdict(out lv).StartsWith("Legătura a căzut"), "F6: legătura căzută → se oprește singur (" + r.Sent + ")");

    // ---- 1.12.1: ⚙ Citire nu mai trimite programul în spate
    tabs.SelectedIndex = 0; ShowReadOptions(); Pump(200); K(readOptsForm.Visible, "1.12.1: ⚙ Citire se deschide");
    var od = typeof(Form).GetMethod("OnDeactivate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    Activate(); od.Invoke(readOptsForm, new object[] { EventArgs.Empty });
    K(readOptsForm.Visible, "1.12.1: nu se ascunde în timpul mutării focusului"); Pump(200);
    K(!readOptsForm.Visible && Visible && WindowState == FormWindowState.Normal, "1.12.1: se ascunde după, fereastra principală rămâne");
    ShowReadOptions(); K(!readOptsForm.Visible, "1.12.1: click-ul care a închis-o nu o redeschide"); Pump(350);
    ShowReadOptions(); Pump(100); K(readOptsForm.Visible, "1.12.1: apoi se deschide normal"); readOptsForm.Close(); Pump(200);
    K(!readOptsForm.Visible && !readOptsForm.IsDisposed && Visible, "1.12.1: X închide doar fereastra mică");

    // ---- U3
    K(ManualPages.SectionFor(0) == 3 && ManualPages.SectionFor(5) == 8 && ManualPages.SectionFor(8) == 11, "U3: tab → secțiune");
    bool asc = true; for (int i = 1; i <= 8; i++) if (ManualPages.PageFor(i) < ManualPages.PageFor(i - 1)) asc = false; K(asc && ManualPages.PageFor(0) > 1, "U3: paginile sunt completate (" + ManualPages.PageFor(0) + "…" + ManualPages.PageFor(8) + ")");
    K(ManualUrl("/tmp/a b#ă/m.pdf", 12).EndsWith("m.pdf#page=12") && !ManualUrl("/tmp/a b#ă/m.pdf", 12).Contains(" ") && ManualUrl("/tmp/a b#ă/m.pdf", 12).IndexOf('#') == ManualUrl("/tmp/a b#ă/m.pdf", 12).LastIndexOf('#'), "U3: adresa merge și cu spații, # și diacritice în cale");
    lock (tagsLock) tags.Clear(); RebuildGrid();
  }
  void ShotE10(string mode) {
    WindowState = FormWindowState.Normal; int w = int.Parse(Environment.GetEnvironmentVariable("XW") ?? "1500"); Bounds = new Rectangle(0, 0, w, 800); tabs.SelectedIndex = 0;
    chkReadOnly.Checked = false; Conn10();
    for (int i = 0; i < 2; i++) client.WriteReg(1, 40 + i, F32(231.7f, WordOrder.CDAB)[i]);
    var tf = new Tag { Name = "Tensiune L1", Slave = 1, Address = 40, Type = DataType.Int16, Unit = "V" };
    lock (tagsLock) { tags.Clear(); tags.Add(tf); } RebuildGrid(); grid.Rows[0].Selected = true; ReadOnce(); Pump(500);
    if (mode == "ro") { chkReadOnly.Checked = true; }
    if (mode == "rtu") { Disconnect(); Ui.Select(cbConn, Conn.Rtu); UpdateConnUi(); chkReadOnly.Checked = true; }
    if (mode == "find") { var f = new TypeFinderForm(this, tf); f.Show(this); f.tbVal.Text = "231,7"; f.Find(); }
    if (mode == "line") { ShowLineTest(); lineTest.Run(); }
    if (mode == "traf") tabs.SelectedIndex = 4;
  }
} }
