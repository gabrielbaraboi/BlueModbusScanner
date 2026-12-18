using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Text; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e5.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XE5");
    if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { RunE5(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } }));
  }
  static Form OpenForm(string title) { foreach (Form f in Application.OpenForms) if (f.Text == title) return f; return null; }
  void WhenOpen(string title, Action<Form> act) {
    var tm = new System.Windows.Forms.Timer { Interval = 100 };
    tm.Tick += (s, e) => { var f = OpenForm(title); if (f == null) return; tm.Stop(); try { act(f); } catch (Exception ex) { K(false, "act: " + ex.Message); f.Close(); } };
    tm.Start();
  }
  void Click(Form f, string text) { foreach (Control c in AllControls(f)) { var b = c as Button; if (b != null && b.Text == text) { b.PerformClick(); return; } } }
  static T Find<T>(Control root, Func<T, bool> pred) where T : Control { foreach (Control c in AllControls(root)) { var x = c as T; if (x != null && pred(x)) return x; } return null; }
  bool HistoryHas(string part) { foreach (var e in history) if (e.Text.Contains(part)) return true; return false; }
  string Traffic() { FlushTraffic(); return tbTraffic.Text; }
  string _e;

  void RunE5(string mode) {
    if (mode == "unit") { UnitE5(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "shot") { ShotE5(); return; }
  }

  void ConnectTo(int port) {
    if (Connected) Disconnect();
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "127.0.0.1"; nTcpPort.Value = port; nTimeout.Value = 200; nInterval.Value = 200;
    ToggleConnect(); Wait(() => Connected, 3000);
  }

  void UnitE5() {
    tabs.SelectedIndex = 0;
    var mem = new SlaveMemory(); var sl = new ModbusSlave(mem); sl.Units[10] = true;
    mem.SetRegs(Area.HoldingRegister, 200, new ushort[] { 1 }); mem.SetRegs(Area.HoldingRegister, 300, new ushort[] { 13824 }); mem.SetRegs(Area.HoldingRegister, 301, new ushort[] { 12000 });
    sl.StartTcp(5506, false);
    var sl2 = new ModbusSlave(new SlaveMemory()); sl2.AnyUnit = true; sl2.StartTcp(5507, false);

    // ---------- B7: domeniu ----------
    double a, b, c, d;
    K(Scaling.TryParseRange("0…27648 → 0…10", out a, out b, out c, out d) && b == 27648 && d == 10, "B7: „0…27648 → 0…10”");
    K(Scaling.TryParseRange("0..27648->0..10", out a, out b, out c, out d) && b == 27648, "B7: „0..27648->0..10”");
    K(Scaling.TryParseRange("4000;20000;0;100", out a, out b, out c, out d) && a == 4000 && d == 100, "B7: „4000;20000;0;100”");
    K(Scaling.TryParseRange("-10..10->0..100", out a, out b, out c, out d) && a == -10 && b == 10, "B7: domeniu cu negative");
    K(!Scaling.TryParseRange("0..0->0..10", out a, out b, out c, out d) && !Scaling.TryParseRange("0.1", out a, out b, out c, out d), "B7: domeniu nul / factor simplu nu sunt domenii");
    var tr = new Tag { Name = "Presiune", Slave = 10, Address = 300, Type = DataType.UInt16, Unit = "bar" };
    var t4 = new Tag { Name = "Debit 4-20", Slave = 10, Address = 301, Type = DataType.UInt16, Unit = "%" };
    var tw = new Tag { Name = "Setpoint", Slave = 10, Address = 200, Type = DataType.UInt16 };
    lock (tagsLock) { tags.Clear(); tags.Add(tr); tags.Add(t4); tags.Add(tw); } RebuildGrid();
    grid.Rows[0].Cells[ColScale].Value = "0..27648->0..10"; Pump(100);
    K(tr.Range == "0;27648;0;10" && Math.Abs(tr.Scale - 10.0 / 27648) < 1e-12 && tr.Offset == 0 && (string)grid.Rows[0].Cells[ColScale].Value == "0…27648 → 0…10", "B7: scris în celula Scală → afișat „0…27648 → 0…10”");
    grid.Rows[1].Cells[ColScale].Value = "4000;20000;0;100"; Pump(100);
    K(Math.Abs(t4.Offset + 25) < 1e-9, "B7: 4000…20000 → 0…100 = factor + offset −25");
    grid.Rows[2].Cells[ColScale].Value = "abc"; Pump(100);
    K(tw.Scale == 1 && stMsg.Text.Contains("domeniu"), "B7: text greșit → mesajul explică ambele forme");
    var mf = "/tmp/claude-0/e5.mbl"; TagIO.Save(mf, new List<Tag> { tr, t4 });
    var lb = TagIO.Load(mf);
    K(lb[0].Range == tr.Range && Math.Abs(lb[1].Offset + 25) < 1e-9, "B7: domeniul se salvează în .mbl");
    K(Scaling.Describe(tr) == "Domeniu: brut 0…27648 = 0…10", "B7: textul pentru Observații la export: " + Scaling.Describe(tr));

    ConnectTo(5506);
    ReadOnce(); Wait(() => tr.HasValue && t4.HasValue, 3000); Pump(200);
    K(tr.ValueText == "5" && t4.ValueText == "50", "B7: citire 13824 → 5 bar, 12000 → 50 % (" + tr.ValueText + ", " + t4.ValueText + ")");
    confirmWrites = false;
    WriteInline(new List<Tag> { tr }, "7.5"); Wait(() => mem.GetRegs(Area.HoldingRegister, 300, 1)[0] == 20736, 3000);
    K(mem.GetRegs(Area.HoldingRegister, 300, 1)[0] == 20736, "B7: scriere 7.5 bar → brut 20736 (" + mem.GetRegs(Area.HoldingRegister, 300, 1)[0] + ")");
    WriteInline(new List<Tag> { t4 }, "25"); Wait(() => mem.GetRegs(Area.HoldingRegister, 301, 1)[0] == 8000, 3000);
    K(mem.GetRegs(Area.HoldingRegister, 301, 1)[0] == 8000, "B7: scriere 25 % pe 4000…20000 → brut 8000");
    WriteInline(new List<Tag> { tr }, "7.501"); Wait(() => mem.GetRegs(Area.HoldingRegister, 300, 1)[0] != 20736, 3000);
    K(mem.GetRegs(Area.HoldingRegister, 300, 1)[0] == 20739, "B7: cu domeniu, brutul se rotunjește (7.501 → 20739)");
    // fereastra Scriere cu domeniul rândului
    var wd = new WriteDialog(() => client, tr) { ConnText = connDescription }; string done = null; wd.Done = (m, ok) => done = m;
    wd.Show(this); Pump(200);
    K(Find<TextBox>(wd, x => x.Width == 150).Text == "0…27648 → 0…10", "B7: fereastra Scriere preia domeniul rândului");
    Find<TextBox>(wd, x => x.Width == 200).Text = "2.5"; Click(wd, "Scrie"); Wait(() => done != null, 3000); Pump(100);
    K(mem.GetRegs(Area.HoldingRegister, 300, 1)[0] == 6912 && done.Contains("→ citit „2.5”  ✓"), "B7: Scriere 2.5 bar → brut 6912, citit înapoi 2.5 ✓: " + done);
    wd.Close();

    // ---------- P7: FC16 / FC15 ----------
    tbTraffic.Clear();
    WriteInline(new List<Tag> { tw }, "77"); Wait(() => mem.GetRegs(Area.HoldingRegister, 200, 1)[0] == 77, 3000); Pump(300);
    K(Traffic().Contains("0A 06 00 C8 00 4D"), "P7: implicit FC06 (ca înainte)");
    chkWriteMulti.Checked = true; tbTraffic.Clear();
    WriteInline(new List<Tag> { tw }, "78"); Wait(() => mem.GetRegs(Area.HoldingRegister, 200, 1)[0] == 78, 3000); Pump(300);
    K(Traffic().Contains("0A 10 00 C8 00 01 02 00 4E"), "P7: bifat → FC16 pentru un registru");
    var lines = File.ReadAllLines(WriteLog.FilePath);
    K(lines[lines.Length - 1].Contains("| FC16 004E | OK"), "P7: jurnalul arată FC16: " + lines[lines.Length - 1]);
    var coil = new Tag { Name = "Releu", Slave = 10, Area = Area.Coil, Address = 5, Type = DataType.Bool };
    lock (tagsLock) tags.Add(coil); RebuildGrid(); tbTraffic.Clear();
    WriteInline(new List<Tag> { coil }, "1"); Pump(600);
    K(Traffic().Contains("0A 0F 00 05 00 01 01 01"), "P7: coil → FC15");
    var wd2 = new WriteDialog(() => client, tw); wd2.Multi = WriteMulti; wd2.Show(this); Pump(100);
    K(Find<CheckBox>(wd2, x => x.Text.StartsWith("Folosește FC16")).Checked, "P7: fereastra Scriere pornește cu FC16 bifat"); wd2.Close();
    chkWriteMulti.Checked = false;
    sl.ForceException = 1;
    WhenOpen("Scriere", f => Click(f, "OK"));
    WriteInline(new List<Tag> { tw }, "5"); Pump(1200);
    K(HistoryHas("bifează „Scrie mereu cu FC16 / FC15”"), "P7: excepția 01 la FC06 → mesajul spune ce să bifezi");
    sl.ForceException = 0;
    K(lblReadOpts.Text.IndexOf("FC16") < 0, "P7: rezumatul nu arată FC16 când e oprit");
    chkWriteMulti.Checked = true; K(lblReadOpts.Text.Contains("scrie cu FC16 / FC15"), "P7: rezumat: " + lblReadOpts.Text); chkWriteMulti.Checked = false;

    // ---------- B3: statistici ----------
    lock (tagsLock) { tags.Clear(); tags.Add(new Tag { Name = "Viu", Slave = 10, Address = 200, Type = DataType.UInt16 }); tags.Add(new Tag { Name = "Lipsă", Slave = 33, Address = 0 }); }
    RebuildGrid(); chkSkipDead.Checked = false;
    poller.ResetStats(); StartPolling(); Pump(2500);
    var st = poller.GetStats();
    Poller.SlaveStat s10 = null, s33 = null; foreach (var x in st) { if (x.Id == 10) s10 = x; if (x.Id == 33) s33 = x; }
    K(s10 != null && s10.Ok > 0 && s10.Timeouts == 0 && s10.MaxMs >= 0 && s10.LastOk > DateTime.MinValue, "B3: ID 10 – " + (s10 == null ? "" : s10.Ok + " OK"));
    K(s33 != null && s33.Ok == 0 && s33.Timeouts > 0 && s33.LastError.Length > 0, "B3: ID 33 – " + (s33 == null ? "" : s33.Timeouts + " timeout-uri"));
    UpdateLinkStats();
    K(lblLinkStats.Visible && lblLinkStats.Text.StartsWith("● 1 / 2 OK") && lblLinkStats.ForeColor == Ui.Warn, "B3: indicator: " + lblLinkStats.Text);
    ShowSlaveStats(); Pump(300);
    var lv = Find<ListView>(statsForm, x => true);
    K(lv.Items.Count == 2 && lv.Items[1].SubItems[0].Text == "33" && lv.Items[1].ForeColor == Ui.Err && lv.Items[0].SubItems[4].Text == "0.0 %", "B3: fereastra de statistici, ID 33 roșu");
    statsForm.Close();
    StopPolling();

    // ---------- B6: reîncercări ----------
    lock (tagsLock) { tags.Clear(); tags.Add(new Tag { Name = "Zgomot", Slave = 10, Address = 200, Type = DataType.UInt16 }); } RebuildGrid();
    bool flip = false;
    var seq = new System.Text.StringBuilder();
    Action<bool, string, byte[], string> lose = (tx, who, data, note) => { if (!tx) { flip = !flip; sl.Silent = flip; lock (seq) seq.Append(flip ? "S" : "a"); } else lock (seq) seq.Append("r"); };   // fiecare a doua cerere se „pierde”
    sl.Frame += lose;
    int errCycles = 0, cycles = 0;
    var errs = new List<string>();
    Action<Tag[], DateTime, long> watch = (arr, tm, ms) => { cycles++; lock (seq) seq.Append("|"); if (!poller.Running) return; /* ciclul întrerupt de Oprește nu mai reîncearcă */ foreach (var x in arr) if (x.Error) { errCycles++; errs.Add(cycles + ":" + x.Status); } };
    poller.CycleDone += watch;
    nRetries.Value = 0; StartPolling(); Pump(2500); StopPolling();
    int err0 = errCycles, cyc0 = cycles;
    errCycles = 0; cycles = 0; errs.Clear(); poller.ResetStats();
    nRetries.Value = 1; StartPolling(); Pump(2500); StopPolling();
    poller.CycleDone -= watch;
    st = poller.GetStats();
    K(err0 > 0, "B6: fără reîncercări, cadrele pierdute apar ca erori (" + err0 + " din " + cyc0 + " cicluri)");
    K(errCycles == 0 && cycles > 2 && st[0].Retries > 0, "B6: cu 1 reîncercare, nicio eroare în " + cycles + " cicluri (" + st[0].Retries + " reîncercări) " + string.Join(",", errs.ToArray()) + " " + seq);
    K(lblReadOpts.Text.Contains("reîncearcă o dată"), "B6: rezumat: " + lblReadOpts.Text);
    sl.Frame -= lose; flip = false; sl.Silent = false;
    // reîncercările nu se folosesc la citirea de după scriere
    nRetries.Value = 0;
    var dset = new Dictionary<string, string>(); nRetries.Value = 2; chkWriteMulti.Checked = true; SaveLinkSettings(dset);
    nRetries.Value = 0; chkWriteMulti.Checked = false; LoadLinkSettings(dset);
    K(nRetries.Value == 2 && chkWriteMulti.Checked && poller.Retries == 2, "B6 / P7: opțiunile se salvează în setări");
    nRetries.Value = 0; chkWriteMulti.Checked = false;

    // ---------- B4: conexiuni recente ----------
    recents.Clear();
    ConnectTo(5506); ConnectTo(5507); ConnectTo(5506);
    K(recents.Count == 2 && recents[0].S.TcpPort == 5506 && recents[1].S.TcpPort == 5507, "B4: recente fără dubluri, cea mai nouă sus");
    recents[1].Name = "Gateway TG1";
    var dr = new Dictionary<string, string>(); SaveRecentSettings(dr); recents.Clear(); LoadRecentSettings(dr);
    K(recents.Count == 2 && recents[1].Name == "Gateway TG1" && recents[1].S.Host == "127.0.0.1" && recents[0].S.Timeout == 200, "B4: recentele și numele se salvează");
    UseRecent(recents[1]); Wait(() => Connected && connSettings.TcpPort == 5507, 3000);
    K(Connected && connSettings.TcpPort == 5507 && recents[0].Name == "Gateway TG1", "B4: un click → conectat la „Gateway TG1”, care urcă sus");
    ConnectTo(5506); Pump(100);

    // ---------- B5: conexiunea în șablon ----------
    lock (tagsLock) { tags.Clear(); tags.Add(new Tag { Name = "X", Slave = 10, Address = 200, Type = DataType.UInt16 }); } RebuildGrid();
    var tp = TemplatePath("E5 cu conexiune"); if (File.Exists(tp)) File.Delete(tp);
    WhenOpen("Salvează lista ca șablon (Ctrl+Shift+S)", f => {
      Find<ComboBox>(f, x => true).Text = "E5 cu conexiune";
      var ch = Find<CheckBox>(f, x => x.Text.StartsWith("Salvează și conexiunea")); ch.Checked = true;
      Click(f, "Salvează"); });
    SaveTemplate();
    var raw = File.ReadAllText(tp);
    K(raw.Contains("#Conexiune\tTcp|") && raw.Contains("|127.0.0.1|5506|") && TagIO.Load(tp).Count == 1, "B5: șablonul are rândul #Conexiune, lista se citește la fel");
    Disconnect(); nTcpPort.Value = 9999; Ui.Select(cbConn, Conn.Rtu); UpdateConnUi();
    string ask = null;
    WhenOpen("Conexiunea listei", f => { ask = Find<Label>(f, l => l.Text.StartsWith("Lista")).Text; Click(f, "Aplică și conectează"); });
    LoadTemplate("E5 cu conexiune"); Wait(() => Connected, 3000);
    K(ask != null && ask.Contains("folosește TCP 127.0.0.1:5506"), "B5: la deschidere întreabă: " + ask);
    K(Connected && connSettings.TcpPort == 5506, "B5: „Aplică și conectează” → conectat la conexiunea din șablon");
    bool asked2 = false; WhenOpen("Conexiunea listei", f => { asked2 = true; f.Close(); });
    LoadTemplate("E5 cu conexiune"); Pump(400);
    K(!asked2, "B5: deja conectat la aceeași conexiune → nu mai întreabă");
    grid.Rows[0].Cells[ColName].Value = "Y"; Pump(100);
    SaveCurrent();
    K(File.ReadAllText(tp).Contains("#Conexiune\t") && File.ReadAllText(tp).Contains("\tY\t") == false && TagIO.Load(tp)[0].Name == "Y", "B5: Ctrl+S păstrează conexiunea din șablon");
    lock (tagsLock) tags.Clear(); RebuildGrid();
    TagIO.Save(tp, new List<Tag> { new Tag { Name = "Fără" } });
    bool asked3 = false; WhenOpen("Conexiunea listei", f => { asked3 = true; f.Close(); });
    Disconnect(); LoadTemplate("E5 cu conexiune"); Pump(400);
    K(!asked3 && currentListConn == null, "B5: șablon fără conexiune (sau vechi) → nicio întrebare");
    File.Delete(tp);

    Disconnect(); sl.Stop(); sl2.Stop(); chkSkipDead.Checked = true; nRetries.Value = 0; recents.Clear();
    lock (tagsLock) tags.Clear(); RebuildGrid(); SetCurrentList(""); SaveAutoList();
  }

  void ShotE5() {
    var sc = Environment.GetEnvironmentVariable("XSCENE") ?? "stats";
    var mem = new SlaveMemory(); var sl = new ModbusSlave(mem); sl.Units[1] = true; sl.Units[2] = true; sl.StartTcp(5508, false);
    mem.SetRegs(Area.HoldingRegister, 300, new ushort[] { 13824 });
    lock (tagsLock) { tags.Clear();
      tags.Add(new Tag { Name = "Presiune tur", Slave = 1, Address = 300, Type = DataType.UInt16, Unit = "bar" });
      tags.Add(new Tag { Name = "Contor ID 2", Slave = 2, Address = 0, Type = DataType.UInt16 });
      tags.Add(new Tag { Name = "Contor ID 7", Slave = 7, Address = 0, Type = DataType.UInt16 }); }
    Scaling.ApplyRange(tags[0], "0;27648;0;10");
    RebuildGrid();
    recents.Clear();
    ConnectTo(5508);
    recents.Add(new Recent { Name = "Gateway TG1", S = new ConnSettings { Type = Conn.Tcp, Host = "192.168.1.50", TcpPort = 502 } });
    recents.Add(new Recent { Name = "", S = new ConnSettings { Type = Conn.Rtu, Port = "COM5", Baud = 9600, Parity = System.IO.Ports.Parity.None } });
    chkSkipDead.Checked = false; nRetries.Value = 1;
    StartPolling();
    var tm = new System.Windows.Forms.Timer { Interval = 2500 };
    tm.Tick += (a, b) => { tm.Stop(); if (sc == "stats") ShowSlaveStats(); if (sc == "recent") ShowRecentMenu(); if (sc == "opts") ShowReadOptions(); };
    tm.Start();
  }

  static IEnumerable<Control> AllControls(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; } }
} }
