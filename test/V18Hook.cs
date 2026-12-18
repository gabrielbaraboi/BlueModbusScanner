using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Globalization;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/v18.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XV18");
    if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { Run18(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } }));
  }

  List<Tag> SampleTags() {
    Func<string,int,Area,DataType,WordOrder,Tag> T = (n,a,ar,t,o) => new Tag { Name=n, Slave=1, Area=ar, Address=a, Type=t, Order=o };
    var l = new List<Tag>();
    l.Add(T("Curent L1",2999,Area.HoldingRegister,DataType.Float32,WordOrder.ABCD)); l[0].Unit = "A";
    l.Add(T("Curent L2",3001,Area.HoldingRegister,DataType.Float32,WordOrder.ABCD)); l[1].Unit = "A";
    l.Add(T("Tensiune L1",3027,Area.HoldingRegister,DataType.Float32,WordOrder.ABCD)); l[2].Unit = "V";
    l.Add(T("Rata CT",2029,Area.HoldingRegister,DataType.UInt16,WordOrder.ABCD));
    l.Add(T("Temperatura",10,Area.InputRegister,DataType.Int16,WordOrder.ABCD)); l[4].Scale = 0.1; l[4].Unit = "°C";
    l.Add(T("Releu 1",0,Area.Coil,DataType.Bool,WordOrder.ABCD));
    return l;
  }

  void Run18(string mode) {
    tabs.SelectedIndex = 0;
    lock (tagsLock) { tags.Clear(); tags.AddRange(SampleTags()); }
    RebuildGrid();
    if (mode == "unit") { Unit18(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "live") { Live18(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "shot") { Shot18(); return; }
  }

  void Unit18() {
    Area a; int ad;
    K(Ui.TryParseModicon("40001", out a, out ad) && a == Area.HoldingRegister && ad == 0, "Modicon 40001");
    K(Ui.TryParseModicon("43010", out a, out ad) && a == Area.HoldingRegister && ad == 3009, "Modicon 43010");
    K(Ui.TryParseModicon("300001", out a, out ad) && a == Area.InputRegister && ad == 0, "Modicon 300001");
    K(Ui.TryParseModicon("4x0001", out a, out ad) && a == Area.HoldingRegister && ad == 0, "Modicon 4x0001");
    K(Ui.TryParseModicon("00001", out a, out ad) && a == Area.Coil && ad == 0, "Modicon 00001");
    K(Ui.TryParseModicon("10005", out a, out ad) && a == Area.DiscreteInput && ad == 4, "Modicon 10005");
    K(!Ui.TryParseModicon("50001", out a, out ad) && !Ui.TryParseModicon("4000", out a, out ad), "Modicon invalide");
    K(Ui.Modicon(Area.HoldingRegister, 45099) == "445100" && Ui.Modicon(Area.InputRegister, 9) == "30010", "Modicon format " + Ui.Modicon(Area.HoldingRegister, 45099));
    var xd5 = Plc.Models[0]; string err;
    K(Plc.TryParse(xd5, "HD0", null, out a, out ad, out err) && a == Area.HoldingRegister && ad == 41088, "Xinje HD0 = 41088");
    K(Plc.TryParse(xd5, "x10", null, out a, out ad, out err) && a == Area.Coil && ad == 0x5008, "Xinje X10 = 0x5008");
    K(!Plc.TryParse(xd5, "X8", null, out a, out ad, out err) && err.Contains("octal"), "Xinje X8 octal: " + err);
    K(Plc.TryParse(xd5, "HM12", null, out a, out ad, out err) && a == Area.Coil && ad == 0xC10C, "Xinje HM12");
    K(Plc.Label(xd5, Area.HoldingRegister, 41088) == "HD0" && Plc.Label(xd5, Area.Coil, 0x6007) == "Y7", "Xinje reverse");
    var delta = Plc.Models[4];
    K(Plc.TryParse(delta, "D0", null, out a, out ad, out err) && a == Area.HoldingRegister && ad == 0x1000, "Delta D0");
    K(Plc.TryParse(delta, "T5", Area.HoldingRegister, out a, out ad, out err) && a == Area.HoldingRegister && ad == 0x605, "Delta T5 registru");
    K(Plc.TryParse(delta, "T5", Area.Coil, out a, out ad, out err) && a == Area.Coil && ad == 0x605, "Delta T5 contact");
    var kinco = Plc.Models[5];
    K(Plc.TryParse(kinco, "VW100", null, out a, out ad, out err) && a == Area.HoldingRegister && ad == 150, "Kinco VW100 = 150 (" + ad + ")");
    K(Plc.TryParse(kinco, "M10.3", null, out a, out ad, out err) && a == Area.Coil && ad == 403, "Kinco M10.3 = 403 (" + ad + ")");
    K(!Plc.TryParse(xd5, "D0.5", null, out a, out ad, out err) && err.Contains("BIN16"), "D0.5 mesaj BIN16");

    // TagIO: unitate + pauză, compatibil cu fișierele vechi
    var f = "/tmp/claude-0/t18.mbl";
    var l = SampleTags(); l[1].Paused = true;
    TagIO.Save(f, l);
    var back = TagIO.Load(f);
    K(back.Count == 6 && back[0].Unit == "A" && back[1].Paused && !back[0].Paused && back[4].Unit == "°C" && back[4].Scale == 0.1, "TagIO unitate/pauza");
    File.WriteAllText(f, "#ModbusScanner list v1\nX\t1\t3\t100\tFLOAT32\tCDAB\t1\t0\n");
    back = TagIO.Load(f);
    K(back.Count == 1 && back[0].Unit == "" && !back[0].Paused && back[0].Order == WordOrder.CDAB, "TagIO format vechi");

    // coloane noi
    K(grid.Columns[ColModicon].Visible && grid.Columns[ColUnit].Visible && !grid.Columns[ColPlc].Visible && !grid.Columns[ColMin].Visible, "coloane implicite");
    K(grid.Columns[ColModicon].DisplayIndex == grid.Columns[ColAddr].DisplayIndex + 1 && grid.Columns[ColUnit].DisplayIndex == grid.Columns[ColValue].DisplayIndex + 1, "ordine coloane");
    K((string)grid.Rows[0].Cells[ColModicon].Value == "43000" && (string)grid.Rows[0].Cells[ColUnit].Value == "A", "Modicon/Unitate în rând");
    Tag t0; lock (tagsLock) t0 = tags[0];
    ApplyCell(t0, ColModicon, "43010", "43010");
    K(t0.Area == Area.HoldingRegister && t0.Address == 3009, "edit Modicon 43010");
    ApplyCell(t0, ColModicon, "10003", "10003");
    K(t0.Area == Area.DiscreteInput && t0.Address == 2 && t0.Type == DataType.Bool, "edit Modicon → DI devine BOOL");
    AddrSync.PlcIndex = 0;
    ApplyCell(t0, ColPlc, "HD10", "HD10");
    K(t0.Area == Area.HoldingRegister && t0.Address == 41098 && t0.Type == DataType.Int16, "edit PLC HD10 (" + t0.Address + ")");
    K(ApplyCell(t0, ColScale, "/10", "/10") && Math.Abs(t0.Scale - 0.1) < 1e-12, "scala /10");
    K(!ApplyCell(t0, ColPlc, "X9", "X9") && cellError != null && cellError.Contains("octal"), "PLC X9 eroare");
    AddrSync.PlcIndex = -1;

    // undo / redo
    lock (tagsLock) { tags.Clear(); tags.AddRange(SampleTags()); }
    RebuildGrid(); undo.Clear(); redo.Clear();
    Tag a0, a1; lock (tagsLock) { a0 = tags[0]; a1 = tags[1]; }
    grid.ClearSelection(); grid.Rows[0].Selected = true; grid.Rows[1].Selected = true;
    DeleteSelected();
    int n; lock (tagsLock) n = tags.Count;
    K(n == 4, "șters 2 → 4 rânduri");
    Undo();
    lock (tagsLock) n = tags.Count;
    bool same; lock (tagsLock) same = tags[0] == a0 && tags[1] == a1;
    K(n == 6 && same, "Undo readuce aceleași rânduri, în ordine");
    Redo();
    lock (tagsLock) n = tags.Count;
    K(n == 4, "Redo șterge iar");
    Undo();
    grid.ClearSelection(); for (int i = 0; i < 4; i++) grid.Rows[i].Selected = true;
    ApplyToSelection(ColSlave, "9");
    int c9 = 0; lock (tagsLock) foreach (var t in tags) if (t.Slave == 9) c9++;
    K(c9 == 4, "slave 9 pe 4");
    Undo();
    c9 = 0; lock (tagsLock) foreach (var t in tags) if (t.Slave == 9) c9++;
    K(c9 == 0, "Undo slave");
    SortBy(ColName);
    Undo();
    lock (tagsLock) K(tags[0].Name == "Curent L1" && tags[5].Name == "Releu 1", "Undo sortare");

    // filtru
    tbFilter.Text = "curent"; ApplyFilter();
    K(VisibleTags().Count == 2, "filtru „curent” = 2 (" + VisibleTags().Count + ")");
    tbFilter.Text = "43028"; ApplyFilter();
    K(VisibleTags().Count == 1 && VisibleTags()[0].Name == "Tensiune L1", "filtru Modicon 43028");
    tbFilter.Text = "°c"; ApplyFilter();
    K(VisibleTags().Count == 1, "filtru unitate °C");
    tbFilter.Text = "tensiune"; ApplyFilter();
    ToggleChartAll();
    int charts = 0; lock (tagsLock) foreach (var t in tags) if (t.Chart) charts++;
    K(charts == 1, "Grafic doar pe rândurile filtrate");
    Undo();
    tbFilter.Text = ""; lock (tagsLock) { tags[3].Error = true; tags[3].Status = "Timeout"; }
    chkOnlyErr.Checked = true;
    K(VisibleTags().Count == 1 && VisibleTags()[0].Name == "Rata CT", "doar cu erori");
    chkOnlyErr.Checked = false;
    lock (tagsLock) tags[3].Error = false;
    K(VisibleTags().Count == 6, "fără filtru = 6");

    // interpretare valoare
    Tag tv; lock (tagsLock) tv = tags[2];
    tv.Raw = new ushort[] { 0x4366, 0x6666 }; tv.HasValue = true; tv.RawText = "4366 6666"; tv.Type = DataType.Int32; tv.ValueText = "1130784358";
    var mi = new ToolStripMenuItem();
    FillDecodeMenu(mi, tv);
    ToolStripMenuItem fl = null;
    foreach (ToolStripItem it in mi.DropDownItems) { var m = it as ToolStripMenuItem; if (m != null && m.Text.StartsWith("FLOAT32") && m.Text.Contains("ABCD")) fl = m; }
    K(fl != null && fl.ShortcutKeyDisplayString.StartsWith("= 230.4") && fl.Font.Bold, "decode FLOAT32 ABCD = 230.4 bold: " + (fl == null ? "null" : fl.ShortcutKeyDisplayString));
    fl.PerformClick();
    K(tv.Type == DataType.Float32 && tv.Order == WordOrder.ABCD && tv.ValueText == "230.4", "aplică interpretarea: " + tv.ValueText);
    var tip = ValueTip(tv);
    K(tip.Contains("Reg 3027") && tip.Contains("4366"), "tooltip biți: " + tip.Replace("\n", " | "));
    var t16 = new Tag { Area = Area.HoldingRegister, Type = DataType.UInt16, Raw = new ushort[] { 0x0025 }, RawText = "0025", HasValue = true };
    K(ValueTip(t16).Contains("Biți pe 1: 0, 2, 5"), "biți 0x25: " + ValueTip(t16).Replace("\n", " | "));

    K(EnumLabel("0=Oprit, 1=Pornit, 2=Avarie", 2) == "Avarie" && EnumLabel("V", 2) == null && EnumLabel("0=Oprit;1=Pornit", 1) == "Pornit", "etichete stări");
    var te = new Tag { Area = Area.Coil, Type = DataType.Bool, Unit = "0=Oprită, 1=Merge", Value = 1, ValueText = "1  (ON)", HasValue = true };
    K(DisplayValue(te) == "1  (Merge)", "coil cu stări: " + DisplayValue(te));
    // import: Harta registri (2 rânduri de antet, secțiuni, Citire + Scriere)
    string harta =
      "\t\tCitire\t\t\t\t\t\t\tScriere\n" +
      "Nume parametru\tID_IO\tRegistru\tTip registru\tTip data\tValori\tObservatii\t\tID_IO\tRegistru\tTip registru\tTip data\tValori\tObservatii\t\n" +
      "\t\t\t\tPC1\t\t\t\t\t\t\t\t\t\t\n" +
      "Temperatura tur\t\t41188\tHolding\tINT16\t°C\tTrebuie impartit la 10\t\t\t\t\t\t\t\t\n" +
      "Setpoint\t\t41190\tHolding\tINT16\t°C\tTrebuie impartit la 10\t\t\t41190\tHolding\tINT16\t°C\tSe scrie valoarea x10\t\n" +
      "Comanda pompa\t\t\t\t\t\t\t\t\t49408\tCoil\tBIT\t0=NU, 1=DA\t\t\n" +
      "Energie\t\t45099\tHolding\tFLOAT32\tkWh\tOrdine CDAB\t\t\t\t\t\t\t\t\n";
    using (var d = new ImportDialog(harta, "test")) {
      var r = d.Result;
      K(r.Count == 4, "import Harta: 4 registre (" + r.Count + ")");
      if (r.Count == 4) {
        K(r[0].Name == "Temperatura tur" && r[0].Address == 41188 && Math.Abs(r[0].Scale - 0.1) < 1e-12 && r[0].Unit == "°C", "Harta rând 1");
        K(r[2].Name == "Comanda pompa" && r[2].Area == Area.Coil && r[2].Address == 49408 && r[2].Type == DataType.Bool && r[2].Unit == "", "Harta coil doar scriere");
        K(r[3].Type == DataType.Float32 && r[3].Unit == "kWh" && r[3].Order == WordOrder.CDAB, "Harta FLOAT32 + ordine din Observatii");
      }
    }
    using (var d = new ImportDialog("Nume;Modicon;Tip;Unitate\nU1;43028;FLOAT32 CDAB;V\nI1;43000;float;A\n", "csv")) {
      var r = d.Result;
      K(r.Count == 2 && r[0].Address == 3027 && r[0].Order == WordOrder.CDAB && r[0].Unit == "V" && r[1].Type == DataType.Float32, "import CSV Modicon + ordine din tip");
    }
    AddrSync.PlcIndex = 0;
    using (var d = new ImportDialog("HD0\tTemperatura\nHD2\tPresiune\nM10\tPompa\n", "plc")) {
      var r = d.Result;
      K(r.Count == 3 && r[0].Address == 41088 && r[1].Address == 41090 && r[2].Area == Area.Coil && r[2].Address == 10 && r[0].Name == "Temperatura", "import adrese Xinje fără antet");
    }
    AddrSync.PlcIndex = -1;

    // export
    var hx = "/tmp/claude-0/harta18.xlsx"; var vx = "/tmp/claude-0/valori18.xlsx";
    List<Tag> all; lock (tagsLock) all = new List<Tag>(tags);
    int wr = WriteHarta(hx, "Test", all, true, false);
    K(wr == 6 && new FileInfo(hx).Length > 1000, "export Harta");
    WriteValues(vx, all);
    K(new FileInfo(vx).Length > 1000, "export valori");
    K(Codec.Name(DataType.Float32) == HartaType(all[0]) && HartaType(all[5]) == "BIT", "Harta tip date");
    K(ScaleNote(0.1, false) == "Trebuie impartit la 10" && ScaleNote(0.1, true) == "Se scrie valoarea x10" && ScaleNote(2, false) == "Se inmulteste cu 2", "Harta observatii scală");
  }

  void Live18() {
    // simulator pe 5502: ID 10, registre pentru lista de test
    var mem = new SlaveMemory();
    var sl = new ModbusSlave(mem);
    sl.Units[10] = true;
    mem.SetRegs(Area.HoldingRegister, 2999, Codec.Encode(DataType.Float32, WordOrder.ABCD, 1, "5.5", out _e));
    mem.SetRegs(Area.HoldingRegister, 3001, Codec.Encode(DataType.Float32, WordOrder.ABCD, 1, "6.5", out _e));
    mem.SetRegs(Area.HoldingRegister, 3027, Codec.Encode(DataType.Float32, WordOrder.ABCD, 1, "230.1", out _e));
    mem.SetRegs(Area.HoldingRegister, 2029, new ushort[] { 5 });
    sl.StartTcp(5502, false);
    lock (tagsLock) foreach (var t in tags) t.Slave = 10;
    Tag dead = new Tag { Name = "Mort", Slave = 3, Area = Area.HoldingRegister, Address = 100, Type = DataType.UInt16 };
    lock (tagsLock) tags.Add(dead);
    Tag paused; lock (tagsLock) { paused = tags[3]; paused.Paused = true; }
    RebuildGrid();
    Ui.Select(cbConn, Conn.Tcp); tbHost.Text = "127.0.0.1"; nTcpPort.Value = 5502; nTimeout.Value = 300; nInterval.Value = 200;
    UpdateConnUi();
    ToggleConnect();
    Wait(() => Connected, 3000);
    K(Connected, "conectat la simulator");
    ReadOnce();
    Wait(() => { lock (tagsLock) return tags[0].HasValue; }, 3000);
    Thread.Sleep(800); Application.DoEvents();
    Tag t0; lock (tagsLock) t0 = tags[0];
    K(t0.HasValue && t0.ValueText == "5.5" && t0.RespMs >= 0, "ReadOnce: " + t0.ValueText + " (" + t0.RespMs + " ms)");
    K(!paused.HasValue, "rândul pe pauză nu se citește");
    // backoff: ID 3 nu răspunde
    StartPolling();
    Wait(() => poller.DeadText().Length > 0, 5000);
    K(poller.DeadText().Contains("ID 3"), "ID mort sărit: " + poller.DeadText());
    long c0 = poller.Cycles; Thread.Sleep(1200); Application.DoEvents();
    long cycles = poller.Cycles - c0;
    K(cycles >= 3, "ciclurile merg repede cu ID-ul mort sărit (" + cycles + " în 1.2 s)");
    K(dead.Status.StartsWith("Nu răspunde"), "status rând mort: " + dead.Status);
    // schimbare valoare → evidențiere + min/max
    mem.SetRegs(Area.HoldingRegister, 2999, Codec.Encode(DataType.Float32, WordOrder.ABCD, 1, "7.25", out _e));
    Wait(() => t0.ValueText == "7.25", 3000);
    K(t0.ValueText == "7.25" && (DateTime.Now - t0.Changed).TotalSeconds < 2 && t0.Min == 5.5 && t0.Max == 7.25, "valoare schimbată, min/max " + t0.Min + "/" + t0.Max);
    // scriere din tabel (fără confirmare în test)
    confirmWrites = false;
    Tag wr; lock (tagsLock) wr = tags[2];
    WriteInline(new List<Tag> { wr }, "231,5");
    Wait(() => { var w = mem.GetRegs(Area.HoldingRegister, 3027, 2); string tx; Codec.Decode(w, 0, DataType.Float32, WordOrder.ABCD, 1, out tx); return tx == "231.5"; }, 3000);
    var ww = mem.GetRegs(Area.HoldingRegister, 3027, 2); string txt; Codec.Decode(ww, 0, DataType.Float32, WordOrder.ABCD, 1, out txt);
    K(txt == "231.5", "scriere inline FLOAT32 231,5 → " + txt);
    // multi-write pe 2 rânduri
    Tag m1, m2; lock (tagsLock) { m1 = tags[0]; m2 = tags[1]; }
    WriteInline(new List<Tag> { m1, m2 }, "1.5");
    Wait(() => m2.ValueText == "1.5" && m1.ValueText == "1.5", 3000);
    K(m1.ValueText == "1.5" && m2.ValueText == "1.5", "scriere pe 2 rânduri");
    // coil toggle
    Tag coil; lock (tagsLock) coil = tags[5];
    Wait(() => coil.HasValue, 2000);
    grid.ClearSelection(); grid.Rows[5].Selected = true;
    ToggleCoils();
    Wait(() => mem.GetBit(Area.Coil, 0), 2000);
    K(mem.GetBit(Area.Coil, 0), "comută coil OFF → ON");
    // editare reală în celula Valoare (ca de la tastatură)
    StopPolling();
    grid.ClearSelection(); grid.CurrentCell = grid.Rows[2].Cells[ColValue]; grid.Rows[2].Selected = true;
    bool be = grid.BeginEdit(true);
    var ec = grid.EditingControl as TextBox;
    K(be && ec != null && ec.Text == wr.ValueText, "editare Valoare: text curat „" + (ec == null ? "" : ec.Text) + "”");
    if (ec != null) { ec.Text = "229.75"; grid.NotifyCurrentCellDirty(true); }
    grid.EndEdit();
    Wait(() => { var w = mem.GetRegs(Area.HoldingRegister, 3027, 2); string tx; Codec.Decode(w, 0, DataType.Float32, WordOrder.ABCD, 1, out tx); return tx == "229.75"; }, 3000);
    var w2 = mem.GetRegs(Area.HoldingRegister, 3027, 2); string tx2; Codec.Decode(w2, 0, DataType.Float32, WordOrder.ABCD, 1, out tx2);
    K(tx2 == "229.75", "scriere prin editarea celulei → " + tx2);
    // F2 pe Unitate cu 3 rânduri selectate
    grid.ClearSelection(); grid.CurrentCell = grid.Rows[0].Cells[ColUnit]; for (int i = 0; i < 3; i++) grid.Rows[i].Selected = true;
    grid.BeginEdit(true);
    var eu = grid.EditingControl as TextBox;
    if (eu != null) { eu.Text = "kV"; grid.NotifyCurrentCellDirty(true); }
    grid.EndEdit();
    int kv = 0; lock (tagsLock) for (int i = 0; i < 3; i++) if (tags[i].Unit == "kV") kv++;
    K(kv == 3, "Unitate pe 3 rânduri cu F2 (" + kv + ")");
    StartPolling();
    // conexiunea pierdută și revenită (TCP)
    sl.Stop();
    Wait(() => client != null && client.T.LinkProblem != null, 5000);
    K(client != null && client.T.LinkProblem != null, "legătura pierdută: " + (client == null ? "" : client.T.LinkProblem));
    UpdateLinkStatus();
    K(lblConn.Text.StartsWith("⚠"), "eticheta conexiune: " + lblConn.Text);
    sl.StartTcp(5502, false);
    Wait(() => { UpdateLinkStatus(); return !lblConn.Text.StartsWith("⚠") && lblConn.Text.Contains("127.0.0.1:5502"); }, 8000);
    K(!lblConn.Text.StartsWith("⚠") && lblConn.Text.Contains("127.0.0.1:5502"), "legătura revenită: " + lblConn.Text);
    StopPolling();
    Disconnect();
    sl.Stop();
  }
  string _e;

  void Shot18() {
    Tag t;
    lock (tagsLock) {
      foreach (var x in tags) { x.HasValue = true; x.Time = DateTime.Now; x.Status = "OK"; }
      tags[0].ValueText = "5.502"; tags[0].Value = 5.502; tags[0].RawText = "40B0 1062"; tags[0].Raw = new ushort[] {0x40B0,0x1062}; tags[0].Min = 5.1; tags[0].Max = 5.9;
      tags[1].ValueText = "6.75"; tags[1].Value = 6.75; tags[1].RawText = "40D8 0000"; tags[1].Raw = new ushort[] {0x40D8,0}; tags[1].Changed = DateTime.Now.AddHours(1);
      tags[2].ValueText = "1.21E-38"; tags[2].Value = 1.21e-38; tags[2].RawText = "6666 4366"; tags[2].Raw = new ushort[] {0x6666,0x4366};
      tags[3].ValueText = "5"; tags[3].Value = 5; tags[3].RawText = "0005"; tags[3].Raw = new ushort[] {5}; tags[3].Paused = true;
      tags[4].ValueText = "23.4"; tags[4].Value = 23.4; tags[4].RawText = "00EA"; tags[4].Raw = new ushort[] {0xEA};
      tags[5].ValueText = "1  (ON)"; tags[5].Value = 1; tags[5].RawText = "1";
      t = new Tag { Name = "Contor energie", Slave = 3, Area = Area.HoldingRegister, Address = 45099, Type = DataType.Float32, Unit = "kWh", Error = true, Status = "Nu răspunde – reîncerc la 14:32:10" };
      tags.Add(t);
    }
    RebuildGrid();
    var sc = Environment.GetEnvironmentVariable("XSCENE") ?? "main";
    if (sc == "filter") { tbFilter.Text = "curent"; ApplyFilter(); }
    if (sc == "zoom") { Zoom(1); Zoom(1); Zoom(1); }
    if (sc == "decode") {
      grid.ClearSelection(); grid.Rows[2].Selected = true; grid.CurrentCell = grid.Rows[2].Cells[ColName];
      var tm = new System.Windows.Forms.Timer { Interval = 900 };
      tm.Tick += (a, b) => { tm.Stop(); var r = grid.GetCellDisplayRectangle(ColName, 2, true); grid.ContextMenuStrip.Show(grid, r.X + 40, r.Y + 8);
        var t2 = new System.Windows.Forms.Timer { Interval = 600 }; t2.Tick += (c, d) => { t2.Stop(); foreach (ToolStripItem it in grid.ContextMenuStrip.Items) { var mi = it as ToolStripMenuItem; if (mi != null && mi.Text.StartsWith("Interpretează")) { mi.Select(); mi.ShowDropDown(); } } }; t2.Start(); };
      tm.Start();
    }
    if (sc == "import") {
      string harta = "Nume parametru\tRegistru\tTip registru\tTip data\tValori\tObservatii\n" +
        "Temperatura tur\t41188\tHolding\tINT16\t°C\tTrebuie impartit la 10\nSetpoint tur\t41190\tHolding\tINT16\t°C\tTrebuie impartit la 10\n" +
        "Presiune\t41200\tHolding\tFLOAT32\tbar\tOrdine CDAB\nComanda pompa\t49408\tCoil\tBIT\t0=NU, 1=DA\t\n\tPC2\t\t\t\t\nAlarma\t\tHolding\tINT16\t\t\n";
      var tm = new System.Windows.Forms.Timer { Interval = 700 };
      tm.Tick += (a, b) => { tm.Stop(); var d = new ImportDialog(harta, "clipboard"); d.StartPosition = FormStartPosition.Manual; d.Location = new System.Drawing.Point(160, 90); d.Size = new System.Drawing.Size(1080, 600); d.Show(this); };
      tm.Start();
    }
    if (sc == "add") {
      var tm = new System.Windows.Forms.Timer { Interval = 700 };
      tm.Tick += (a, b) => { tm.Stop(); AddrSync.PlcIndex = 0; var d = new AddDialog(1, Area.HoldingRegister, DataType.Float32, WordOrder.CDAB); d.StartPosition = FormStartPosition.Manual; d.Location = new System.Drawing.Point(400, 120); d.Show(this);
        var t3 = new System.Windows.Forms.Timer { Interval = 500 }; t3.Tick += (c, e2) => { t3.Stop(); foreach (Control x in AllControls(d)) { var tb = x as TextBox; if (tb != null && tb.Width == 90) { tb.Focus(); tb.Text = "HD100"; } } }; t3.Start(); };
      tm.Start();
    }
    if (sc == "confirm") {
      var tm = new System.Windows.Forms.Timer { Interval = 700 };
      tm.Tick += (a, b) => { tm.Stop(); List<Tag> l; lock (tagsLock) l = new List<Tag> { tags[0], tags[1] }; var ops = new List<WriteOp>();
        foreach (var x in l) { string err; ops.Add(new WriteOp { Tag = x, Words = Codec.Encode(x.Type, x.Order, x.Scale, "5.5", out err), Shown = "5.5" }); }
        bool da; ConfirmWrite(ops, out da); };
      tm.Start();
    }
  }

  static IEnumerable<Control> AllControls(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; } }
} }
