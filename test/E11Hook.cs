using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e11.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  static void Inv(object o, string m) { o.GetType().GetMethod(m, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new[] { typeof(EventArgs) }, null).Invoke(o, new object[] { EventArgs.Empty }); }
  partial void DebugInit() {
    if (Environment.GetEnvironmentVariable("XGLYPH") != null) Glyphs.ForceFont = "DejaVu Sans";
    var mode = Environment.GetEnvironmentVariable("XE11"); if (mode == null) return;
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
  void Unit() {
    WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 900); tabs.SelectedIndex = 0; nMaxRegs.Value = 100; Pump(200);
    // ---- F2: praguri
    double lo, hi;
    Func<string, double, double, bool> P = (s, a, b) => Limits.TryParse(s, out lo, out hi) && (double.IsNaN(a) ? double.IsNaN(lo) : lo == a) && (double.IsNaN(b) ? double.IsNaN(hi) : hi == b);
    double N = double.NaN;
    K(P("210…240", 210, 240) && P("210-240", 210, 240) && P("-10…-5", -10, -5) && P("-10-5", -10, 5) && P("0,5 .. 1,5", 0.5, 1.5) && P("1;2", 1, 2) && P("210 – 240", 210, 240), "F2: domeniu scris în toate felurile");
    K(P("min 210", 210, N) && P(">210", 210, N) && P("≤ 50", N, 50) && P("max -2,5", N, -2.5) && P("", N, N), "F2: o singură limită / fără");
    K(!Limits.TryParse("240…210", out lo, out hi) && !Limits.TryParse("abc", out lo, out hi) && !Limits.TryParse("10", out lo, out hi), "F2: texte greșite respinse");
    foreach (var s in new[] { "210…240", "min 210", "max 50", "" }) { Limits.TryParse(s, out lo, out hi); K(Limits.Show(lo, hi) == s, "F2: afișat la fel „" + s + "”"); }
    var a1 = new Tag { Name = "U1", Slave = 1, Address = 0, Type = DataType.UInt16, Unit = "V", LimLo = 210, LimHi = 240, ChartRight = true, Group = "TG1", IntervalMs = 0 };
    var a2 = new Tag { Name = "U2", Slave = 1, Address = 1, Type = DataType.UInt16, LimHi = 50 };
    var a3 = new Tag { Name = "U3", Slave = 1, Address = 2, Type = DataType.UInt16 };
    var f0 = "/tmp/claude-0/e11.mbl"; TagIO.Save(f0, new List<Tag> { a1, a2, a3 }); var back = TagIO.Load(f0);
    K(back[0].LimLo == 210 && back[0].LimHi == 240 && back[0].ChartRight && back[0].Group == "TG1" && double.IsNaN(back[1].LimLo) && back[1].LimHi == 50 && !Limits.Has(back[2]) && back[2].Group == "", "lista salvată ține pragurile, axa și grupul");
    File.WriteAllText(f0, "#ModbusScanner list v1\nVechi\t1\t3\t5\tUINT16\tABCD\t1\t0\tV\t0\t\t\t\n"); back = TagIO.Load(f0); K(back.Count == 1 && !Limits.Has(back[0]) && back[0].Unit == "V", "o listă din 1.12 se deschide la fel");
    K(TagIO.Serialize(back) == TagIO.Serialize(TagIO.Load(f0)), "listă veche: fără „*” la deschidere");
    Conn1x(5571); Reg(1, 0, 230); Reg(1, 1, 10); Reg(1, 2, 7); SetTags(a1, a2, a3);
    history.Clear(); StartPolling(); Wait(() => a1.HasValue, 2000); Pump(300);
    K(limitsOut == 0 && history.FindAll(e => e.Text.Contains("normal")).Count == 0, "F2: în limite → niciun eveniment");
    Reg(1, 0, 251); Wait(() => limitsOut == 1, 2000); Pump(600);
    K(history.FindAll(e => e.Text.StartsWith("U1") && e.Text.Contains("251") && e.Text.Contains("peste 240")).Count == 1, "F2: ieșirea se anunță o singură dată");
    var r1 = grid.Rows[0]; K((string)r1.Cells[ColStatus].Value == "⚠ peste 240" && r1.Cells[ColValue].Style.ForeColor.ToArgb() == LimitColor.ToArgb() && RowStateColor(a1) == LimitColor, "F2: se vede pe rând");
    K(NavButtonFor(0).Badge == "1" && lblCycle.Text.Contains("1 în afara pragurilor"), "F2: semn pe tab și în bara de jos");
    Reg(1, 0, 240); Wait(() => a1.Value == 240, 2000); Pump(300); K(history.FindAll(e => e.Text.Contains("a revenit")).Count == 0, "F2: pe prag nu anunță revenirea (nu umple istoricul)");
    Reg(1, 0, 230); Wait(() => a1.LimTold == 0, 2000); K(history.FindAll(e => e.Text.StartsWith("U1") && e.Text.Contains("a revenit")).Count == 1, "F2: revenirea se anunță");
    Reg(1, 0, 200); Wait(() => a1.LimTold == -1, 2000); K(Limits.StateText(a1) == "sub 210", "F2: sub limita de jos"); Reg(1, 0, 230); Wait(() => a1.LimTold == 0, 2000);
    grid.ClearSelection(); grid.Rows[1].Selected = true; grid.Rows[2].Selected = true; ApplyToSelection(ColLimits, "min 5"); K(a2.LimLo == 5 && double.IsNaN(a2.LimHi) && a3.LimLo == 5, "F2: pe mai multe rânduri deodată"); Undo(); K(a2.LimHi == 50 && !Limits.Has(a3), "F2: Ctrl+Z");

    // ---- F1: instantaneu
    TakeSnapshot(); K(snap.Count == 3 && grid.Columns[ColDiff].Visible && btnSnap.Text.StartsWith("Față de"), "F1: instantaneu cu 3 valori");
    Pump(300); K(SnapChangedCount() == 0, "F1: nimic schimbat");
    Reg(1, 2, 9); Wait(() => SnapChanged(a3), 2000); Pump(300); K(SnapChangedCount() == 1 && SnapText(a3) == "era 7  (+2)" && (string)grid.Rows[2].Cells[ColDiff].Value == "era 7  (+2)", "F1: arată valoarea veche și diferența");
    snapOnlyChanged = true; ApplyFilter(); K(VisibleTags().Count == 1 && VisibleTags()[0] == a3, "F1: doar ce s-a schimbat"); K(SnapshotDiffText().Contains("U3\t1\t4x HR\t2\t40003\t7\t9"), "F1: lista de copiat");
    Reg(1, 2, 7); Wait(() => !SnapChanged(a3), 2000); Pump(1300); K(VisibleTags().Count == 0, "F1: când revine, iese din listă");
    snapTol = 0.02; Reg(1, 0, 232); Wait(() => a1.Value == 232, 2000); K(!SnapChanged(a1), "F1: sub 2 % ignorat"); Reg(1, 0, 239); Wait(() => a1.Value == 239, 2000); K(SnapChanged(a1), "F1: peste 2 % arătat"); snapTol = 0;
    DropSnapshot(); K(!grid.Columns[ColDiff].Visible && VisibleTags().Count == 3 && btnSnap.Text == "Instantaneu", "F1: renunțare → totul ca înainte");

    // ---- U1: diagnostic
    var rtu = new ConnSettings { Type = Conn.Rtu, Port = "COM5", Timeout = 200, Gap = 10 }; var tcp = new ConnSettings { Type = Conn.Tcp, Host = "192.168.5.10", TcpPort = 502, Timeout = 200 };
    Func<string, ConnSettings, bool, bool, bool, int, List<DiagItem>> D = (err, c, same, other, worked, max) => Diagnosis.Row(new DiagFacts { Error = err, Conn = c, SameIdOk = same, OtherIdsOk = other, RowWorked = worked, MaxOkMs = max, Slave = 3 });
    K(D("Excepție 02: adresă ilegală", tcp, false, false, false, 0)[0].Act == DiagAct.TryVariants, "U1: excepția 02 → adresele vecine");
    K(D("Excepție 01: funcție nesuportată", tcp, false, false, false, 0)[0].Title.Contains("zona"), "U1: excepția 01 → altă zonă");
    K(D("Excepție 03: valoare ilegală", tcp, false, false, false, 0)[0].Act == DiagAct.SmallerBlock, "U1: excepția 03 → cereri mai mici");
    K(D("Excepție 0B: gateway – dispozitivul nu răspunde", tcp, false, false, false, 0)[0].Title.StartsWith("Gateway-ul merge"), "U1: 0B → aparatul din spatele gateway-ului");
    K(D("CRC greșit – zgomot", rtu, false, false, false, 0)[0].Act == DiagAct.ScanDevices && D("CRC greșit – zgomot", rtu, false, true, true, 0)[0].Act == DiagAct.LineTest, "U1: CRC mereu → setări; CRC uneori → linia");
    var none = D("Timeout – nu răspunde", rtu, false, false, false, 0); K(none[0].Act == DiagAct.ScanDevices && none.Exists(x => x.Title.Contains("A și B")) && none.Exists(x => x.Act == DiagAct.RaiseTimeout), "U1: nimeni nu răspunde pe RS485 → setări, A / B, timeout");
    K(D("Nu răspunde – reîncerc la 12:00:00", rtu, false, true, false, 30)[0].Title.StartsWith("ID-ul 3 nu e pe linie"), "U1: alții răspund → ID-ul");
    K(D("Timeout – nu răspunde", rtu, false, true, true, 30)[0].Title.StartsWith("Aparatul s-a oprit"), "U1: a mers până acum → s-a oprit");
    K(D("Timeout – nu răspunde", rtu, true, true, false, 30)[0].Title.Contains("tace la adresa"), "U1: același ID merge la alte adrese");
    K(D("Timeout – nu răspunde", rtu, true, true, false, 190).Exists(x => x.Act == DiagAct.RaiseTimeout && x.Arg == 600), "U1: răspunsuri lente → propune 600 ms");
    K(D("Timeout – nu răspunde", tcp, false, false, false, 0)[0].Title == "ID greșit", "U1: TCP fără răspuns → ID");
    K(Diagnosis.Connect(new DiagFacts { Conn = rtu }, true)[0].Title.Contains("alt program") && Diagnosis.Connect(new DiagFacts { Conn = rtu }, false)[0].Act == DiagAct.RefreshPorts, "U1: port ocupat / lipsă");
    K(Diagnosis.Connect(new DiagFacts { Conn = tcp, LocalNet = "10.0.0.4" }, false)[0].Title.Contains("altă rețea"), "U1: PC-ul în altă rețea");
    K(Diagnosis.OtherNetwork("192.168.5.10", new List<string> { "10.0.0.4" }) == "10.0.0.4" && Diagnosis.OtherNetwork("192.168.5.10", new List<string> { "192.168.5.77" }) == null && Diagnosis.OtherNetwork("plc.local", new List<string> { "10.0.0.4" }) == null, "U1: comparația de rețea");
    var tcp4 = new ConnSettings { Type = Conn.Tcp, Host = "1.2.3.4", TcpPort = 503 }; K(Diagnosis.Connect(new DiagFacts { Conn = tcp4, Error = "No connection could be made because the target machine actively refused it" }, false)[0].Act == DiagAct.TcpPort, "U1: refuzat → portul 502");
    var vs = VariantsFor(Area.HoldingRegister, 0); K(vs.Count == 4 && vs.TrueForAll(v => v.Address >= 0) && VariantsFor(Area.HoldingRegister, 100).Count == 6, "U1: vecinii nu ies din 0…65535");
    StopPolling(); Pump(200); var dead = new Tag { Name = "Mort", Slave = 9, Address = 0, Type = DataType.UInt16 }; SetTags(a1, dead); ReadOnce(); Wait(() => dead.Error, 3000); Pump(400);
    K(btnWhy.Visible, "U1: butonul apare când e o eroare"); K(FactsFor(dead).OtherIdsOk && !FactsFor(dead).SameIdOk, "U1: știe că alte ID-uri răspund");
    using (var w = new WhyForm(this, dead, "x", "y", Diagnosis.Row(FactsFor(dead)))) { w.Show(this); w.RunVariants(); Wait(() => !w.Busy, 6000); K(w.list.Items.Count == 4, "U1: variantele încercate se listează"); }
    var v1 = new Variant { Area = Area.HoldingRegister, Address = 1 }; TryVariant(client, a1, v1); K(v1.Ok && v1.Result.StartsWith("răspunde"), "U1: varianta care răspunde"); UseVariant(a1, v1); K(a1.Address == 1, "U1: folosește adresa"); Undo(); K(a1.Address == 0, "U1: Ctrl+Z");
    SetTags(a1); Pump(400); K(!btnWhy.Visible, "U1: fără erori, butonul dispare");
    StartPolling(); ReconnectKeepReading("test"); Wait(() => Connected && poller.Running, 4000); K(Connected && poller.Running, "U1: reconectarea reia citirea");
    Disconnect(); nTcpPort.Value = 5999; ToggleConnect(); Wait(() => lastConnError != null, 4000); Pump(400); K(btnWhy.Visible && lastConnTried.TcpPort == 5999, "U1: și la conectare eșuată (" + lastConnError + ")");
    var fc = Diagnosis.Connect(new DiagFacts { Error = lastConnError, Conn = lastConnTried }, false); K(fc[0].Title.Contains("5999"), "U1: portul închis e recunoscut");
    // setări
    var ds = new Dictionary<string, string>(); SetColumnVisible(ColLimits, true); SaveRegScanSettings(ds); SetColumnVisible(ColLimits, false); LoadRegScanSettings(ds); K(grid.Columns[ColLimits].Visible && !grid.Columns[ColGroup].Visible, "coloanele noi se țin minte");
    var old = new Dictionary<string, string>(); old["grid.hidden5"] = "6,10,11,14,15"; old["grid.widths5"] = "66,222,48,92,62,70,90,86,70,52,70,64,160,64,90,90,110,72,150"; LoadRegScanSettings(old);
    K(!grid.Columns[ColLimits].Visible && !grid.Columns[ColSpark].Visible && !grid.Columns[ColDiff].Visible && grid.Columns[ColName].Width == 222 && grid.Columns[ColRaw].Visible, "setările din 1.12 se preiau; coloanele noi pornesc ascunse");
    DefaultGridWidths(); sl.Stop(); SetTags();
  }
  void Shot(string mode) {
    WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 800); tabs.SelectedIndex = 0; Conn1x(5571); Reg(1, 0, 251); Reg(1, 1, 12); Reg(1, 2, 7); Reg(1, 3, 50); SetColumnVisible(ColLimits, true);
    SetTags(new Tag { Name = "Tensiune L1", Slave = 1, Address = 0, Type = DataType.UInt16, Unit = "V", LimLo = 210, LimHi = 240 }, new Tag { Name = "Curent L1", Slave = 1, Address = 1, Type = DataType.UInt16, Unit = "A", LimHi = 16 }, new Tag { Name = "Mod pompă", Slave = 1, Address = 2, Type = DataType.UInt16 }, new Tag { Name = "Setpoint", Slave = 1, Address = 3, Type = DataType.UInt16, Unit = "°C" }, new Tag { Name = "Contor", Slave = 9, Address = 0, Type = DataType.UInt16 });
    StartPolling(); Pump(900); TakeSnapshot(); Reg(1, 2, 3); Reg(1, 3, 45); Pump(900);
    if (mode == "why") { var t = tags[4]; var f = new WhyForm(this, t, t.DisplayName + ", ID 9, 4x HR 0", t.Status, Diagnosis.Row(FactsFor(t))); f.Show(this); f.RunVariants(); }
  }
} }
