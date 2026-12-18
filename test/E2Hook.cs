using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Text; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e2.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XE2");
    if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { RunE2(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } }));
  }
  void ClickWhenOpen(string title, string button) {
    var tm = new System.Windows.Forms.Timer { Interval = 100 };
    tm.Tick += (s, e) => {
      foreach (Form f in Application.OpenForms) if (f.Text == title)
        foreach (Control c in AllControls(f)) { var b = c as Button; if (b != null && b.Text == button) { tm.Stop(); b.PerformClick(); return; } }
    };
    tm.Start();
  }
  bool HistoryHas(string part, Lv lv) { foreach (var e in history) if (e.Text.Contains(part) && e.Level == lv) return true; return false; }
  string LastHistory() { return history.Count == 0 ? "" : history[history.Count - 1].Level + ": " + history[history.Count - 1].Text; }
  string _e;

  void RunE2(string mode) {
    if (mode == "unit") { UnitE2(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "shot") { ShotE2(); return; }
  }

  void UnitE2() {
    // ---------- P3: trei niveluri ----------
    history.Clear();
    Notify("Șablon salvat: Test");
    K(stMsg.Text.Contains("✓ Șablon salvat") && stMsg.Text.StartsWith(DateTime.Now.ToString("HH:")) && stMsg.ForeColor == Ui.Ok, "Reușit: ✓ verde, cu ora: " + stMsg.Text);
    Notify("Citesc lista o dată…", Lv.Info, false);
    K(stMsg.Text.Contains("ⓘ Citesc") && stMsg.ForeColor == Ui.Accent, "Informație: ⓘ albastru");
    K(history.Count == 1, "Mesajele de moment nu intră în istoric (" + history.Count + ")");
    Notify("Conectează-te întâi.", Lv.Warn);
    K(stMsg.Text.Contains("⚠ Conectează") && stMsg.ForeColor == WarnColor, "Atenție: ⚠ portocaliu");
    Notify("Conectarea a eșuat: COM9 nu există", Lv.Error);
    K(stMsg.Text.Contains("⚠ Conectarea") && stMsg.ForeColor == Ui.Err, "Eroare: ⚠ roșu");
    K(!stFade.Enabled, "Eroarea nu are temporizator – nu dispare");
    Pump(6600);
    K(stMsg.ForeColor == Ui.Err && stMsg.Text.Contains("Conectarea a eșuat"), "Eroarea e tot acolo, roșie, după 6,6 s");
    Notify("Export gata");
    K(stFade.Enabled, "Reușita pornește temporizatorul de 6 s");
    Pump(6600);
    K(stMsg.ForeColor == Ui.Muted && stMsg.Text.Contains("Export gata"), "După 6 s reușita trece pe gri, dar textul rămâne");
    Notify("ID 7 nu mai răspunde", Lv.Warn);
    stMsg.PerformClick();
    K(stMsg.ForeColor == Ui.Muted, "Click pe avertisment = văzut (gri)");
    Notify("A & B", Lv.Ok, false);
    K(stMsg.Text.Contains("A && B"), "& apare ca atare");

    // ---------- B1: istoric ----------
    history.Clear();
    for (int i = 0; i < 250; i++) Notify("Eveniment " + i, Lv.Info);
    K(history.Count == 200 && history[0].Text == "Eveniment 50" && history[199].Text == "Eveniment 249", "Istoric: ultimele 200 (" + history.Count + ", primul " + history[0].Text + ")");
    FillHistoryMenu();
    var dd = stHistory.DropDown.Items;
    K(dd.Count == 15 + 1 + 3 && dd[0].Text.Contains("Eveniment 249") && dd[14].Text.Contains("Eveniment 235"), "Meniul Istoric: ultimele 15, cel mai nou sus (" + dd.Count + ")");
    K(dd[16].Text.StartsWith("Toate evenimentele (200)") && dd[17].Text.StartsWith("Jurnalul scrierilor"), "Meniul Istoric: „Toate evenimentele (200)…” și „Jurnalul scrierilor…”");
    ShowHistory(); Pump(300);
    var lv = FindList(historyForm);
    K(historyForm != null && historyForm.Visible && lv != null && lv.Items.Count == 200 && lv.Items[0].SubItems[2].Text == "Eveniment 249", "Fereastra Istoric: 200 de rânduri, cel mai nou sus");
    Notify("Nou după deschidere", Lv.Warn); Pump(50);
    K(lv.Items[0].SubItems[2].Text == "Nou după deschidere" && lv.Items.Count == 200 && lv.Items[0].ForeColor == WarnColor, "Fereastra Istoric se actualizează singură, colorat");
    historyForm.Close(); Pump(100);
    history.Clear();
    FillHistoryMenu();
    K(stHistory.DropDown.Items[0].Text == "Niciun eveniment încă" && !stHistory.DropDown.Items[0].Enabled, "Istoric gol: mesaj clar");

    // ---------- B2: jurnalul scrierilor (formatul) ----------
    var wl = WriteLog.FilePath; var old = Path.Combine(Program.DataDir, "scrieri_vechi.log");
    if (File.Exists(wl)) File.Delete(wl); if (File.Exists(old)) File.Delete(old);
    WriteLog.Add("TCP 192.168.1.50:502", 1, Area.HoldingRegister, 3009, "Setpoint tur", "23.5 °C", false, new ushort[] { 0x41BC, 0x0000 }, false, "OK");
    WriteLog.Add("COM5 19200 8E1", 3, Area.HoldingRegister, 10, "", "100", false, new ushort[] { 100 }, false, "EROARE: Timeout");
    WriteLog.Add("COM5 19200 8E1", 3, Area.Coil, 5, "Pompa", "ON", false, null, true, "OK");
    WriteLog.Add("COM5 19200 8E1", 3, Area.HoldingRegister, 10, "", "7", true, new ushort[] { 7 }, false, "OK");
    var lines = File.ReadAllLines(wl);
    K(lines.Length == 5 && lines[0].StartsWith("Data și ora") && File.ReadAllBytes(wl)[0] == 0xEF, "Jurnal: antet + 4 rânduri, UTF-8 (" + lines.Length + ")");
    K(lines[1].Contains("| TCP 192.168.1.50:502 | ID 1 | 4x HR 3009 (43010) | Setpoint tur = 23.5 °C | FC16 41BC 0000 | OK"), "Jurnal: rând complet → " + lines[1]);
    K(lines[2].Contains("| 4x HR 10 (40011) | 100 | FC06 0064 | EROARE: Timeout"), "Jurnal: FC06 + eroare → " + lines[2]);
    K(lines[3].Contains("0x Coil 5 (00006) | Pompa = ON | FC05 FF00 | OK") || lines[3].Contains("(00006) | Pompa = ON | FC05 FF00 | OK"), "Jurnal: coil FC05 FF00 → " + lines[3]);
    K(lines[4].Contains("| FC16 0007 |"), "Jurnal: FC16 forțat pe 1 registru → " + lines[4]);
    File.AppendAllText(wl, new string('x', 5 * 1024 * 1024 + 10));
    WriteLog.Add("x", 1, Area.HoldingRegister, 0, "", "1", false, new ushort[] { 1 }, false, "OK");
    K(File.Exists(old) && new FileInfo(wl).Length < 1000 && File.ReadAllLines(wl)[0].StartsWith("Data și ora"), "Jurnal: peste 5 MB trece în scrieri_vechi.log și începe unul nou");
    File.Delete(old); File.Delete(wl);

    // ---------- P2 + B1 + B2 cu simulatorul (TCP 127.0.0.1:5503) ----------
    var mem = new SlaveMemory();
    var sl = new ModbusSlave(mem);
    sl.Units[10] = true;
    mem.SetRegs(Area.HoldingRegister, 100, Codec.Encode(DataType.Float32, WordOrder.ABCD, 1, "5.5", out _e));
    mem.SetRegs(Area.HoldingRegister, 200, new ushort[] { 42 });
    sl.StartTcp(5503, false);
    lock (tagsLock) { tags.Clear();
      tags.Add(new Tag { Name = "Curent", Slave = 10, Area = Area.HoldingRegister, Address = 100, Type = DataType.Float32, Unit = "A" });
      tags.Add(new Tag { Name = "Setpoint", Slave = 10, Area = Area.HoldingRegister, Address = 200, Type = DataType.UInt16 }); }
    RebuildGrid();
    history.Clear();
    StartPolling();
    K(!poller.Running, "Pornește citirea fără conexiune: nu pornește");
    Ui.Select(cbConn, Conn.Tcp); tbHost.Text = "127.0.0.1"; nTcpPort.Value = 5503; nTimeout.Value = 300; nInterval.Value = 200; UpdateConnUi();
    ToggleConnect(); Wait(() => Connected, 3000);
    K(Connected && lblConn.Text == "○ Conectat – TCP 127.0.0.1:5503" && lblConn.ForeColor == Ui.Muted, "P2: după conectare, înainte de orice răspuns: " + lblConn.Text);
    K(HistoryHas("Conectat: TCP 127.0.0.1:5503", Lv.Ok), "Istoric: conectat");
    connSettings.Type = Conn.Rtu; UpdateLinkStatus();
    K(lblConn.Text.StartsWith("○ Port deschis – "), "P2 (RTU): „Port deschis” până la primul răspuns: " + lblConn.Text);
    connSettings.Type = Conn.Tcp;
    StartPolling();
    K(HistoryHas("Citirea a pornit: 2 registre", Lv.Info), "Istoric: citirea a pornit");
    Wait(() => { UpdateLinkStatus(); return lblConn.Text.StartsWith("● Comunică"); }, 3000);
    K(lblConn.Text == "● Comunică – TCP 127.0.0.1:5503" && lblConn.ForeColor == Ui.Ok, "P2: după primul răspuns: " + lblConn.Text);
    K(HistoryHas("Comunică: primul răspuns", Lv.Ok), "Istoric: primul răspuns");
    // un ID în plus care nu răspunde: linia comunică în continuare, ID-ul apare în istoric
    lock (tagsLock) tags.Add(new Tag { Name = "Lipsă", Slave = 33, Area = Area.HoldingRegister, Address = 0, Type = DataType.UInt16 });
    RebuildGrid();
    Wait(() => HistoryHas("ID 33 nu mai răspunde", Lv.Warn), 5000);
    K(HistoryHas("ID 33 nu mai răspunde", Lv.Warn), "Istoric: ID 33 nu mai răspunde");
    UpdateLinkStatus();
    K(lblConn.Text.StartsWith("● Comunică"), "Cu un ID mort și altul viu, linia „Comunică”: " + lblConn.Text);
    sl.Units[33] = true; Pump(200);
    Wait(() => HistoryHas("ID 33 răspunde din nou", Lv.Ok), 15000);
    K(HistoryHas("ID 33 răspunde din nou", Lv.Ok), "Istoric: ID 33 răspunde din nou");
    // nimic nu mai răspunde
    sl.Units[10] = false; sl.Units[33] = false;
    Wait(() => { UpdateLinkStatus(); return lblConn.Text.Contains("niciun răspuns"); }, 8000);
    K(lblConn.Text == "● Conectat, niciun răspuns – TCP 127.0.0.1:5503" && lblConn.ForeColor == WarnColor, "P2: niciun aparat nu răspunde: " + lblConn.Text);
    K(HistoryHas("niciun aparat nu răspunde", Lv.Warn) && HistoryHas("IP-ul și portul", Lv.Warn), "Istoric: niciun răspuns, cu ce să verifici");
    sl.Units[10] = true; sl.Units[33] = true;
    // ID-urile sunt sărite 10 s după timeout-uri: linia rămâne „niciun răspuns” până la prima reîncercare
    Wait(() => { UpdateLinkStatus(); return lblConn.Text.StartsWith("● Comunică"); }, 15000);
    K(lblConn.Text.StartsWith("● Comunică") && HistoryHas("răspunde din nou (TCP", Lv.Ok), "P2: răspunde din nou: " + lblConn.Text);
    // scrieri din tabel → jurnal + istoric
    confirmWrites = false;
    Tag sp; lock (tagsLock) sp = tags[1];
    WriteInline(new List<Tag> { sp }, "77");
    Wait(() => mem.GetRegs(Area.HoldingRegister, 200, 1)[0] == 77 && File.Exists(wl), 3000); Pump(300);
    var wlines = File.Exists(wl) ? File.ReadAllLines(wl) : new string[0];
    K(wlines.Length == 2 && wlines[1].Contains("| TCP 127.0.0.1:5503 | ID 10 | 4x HR 200 (40201) | Setpoint = 77 | FC06 004D | OK"), "B2: scrierea din tabel în jurnal → " + (wlines.Length > 1 ? wlines[1] : "(lipsă)"));
    K(HistoryHas("Scris „77” în Setpoint (4x HR 200 @10)", Lv.Ok), "Istoric: scris 77 → " + LastHistory());
    Tag cur; lock (tagsLock) cur = tags[0];
    WriteInline(new List<Tag> { cur }, "6.25");
    Wait(() => File.ReadAllLines(wl).Length == 3, 3000);
    K(File.ReadAllLines(wl)[2].Contains("Curent = 6.25 A | FC16 40C8 0000 | OK"), "B2: FLOAT32 cu unitate → " + File.ReadAllLines(wl)[2]);
    // scriere eșuată: ID-ul nu răspunde
    sl.Units[10] = false;
    ClickWhenOpen("Scriere", "OK");
    WriteInline(new List<Tag> { sp }, "5");
    Wait(() => File.ReadAllLines(wl).Length == 4, 4000); Pump(800);
    K(File.ReadAllLines(wl).Length == 4 && File.ReadAllLines(wl)[3].Contains("| EROARE: "), "B2: scrierea eșuată apare în jurnal cu EROARE → " + (File.ReadAllLines(wl).Length > 3 ? File.ReadAllLines(wl)[3] : ""));
    K(HistoryHas("nu s-au scris 1", Lv.Error), "Istoric: scrierea eșuată, roșu → " + LastHistory());
    sl.Units[10] = true;
    // fereastra Scriere
    string doneMsg = null; bool doneOk = false;
    var wd = new WriteDialog(() => client, sp) { ConnText = connDescription };
    wd.Done = (m, ok) => { doneMsg = m; doneOk = ok; Notify(m, ok ? Lv.Ok : Lv.Error); };
    wd.Show(this); Pump(300);
    foreach (Control c in AllControls(wd)) { var tb = c as TextBox; if (tb != null && tb.Width == 200) tb.Text = "1234"; }
    foreach (Control c in AllControls(wd)) { var b = c as Button; if (b != null && b.Text == "Scrie") b.PerformClick(); }
    Wait(() => doneMsg != null, 3000); Pump(200);
    K(doneOk && mem.GetRegs(Area.HoldingRegister, 200, 1)[0] == 1234 && doneMsg.Contains("Scris „1234” → citit „1234”") && doneMsg.Contains("4x HR 200 @10"), "Fereastra Scriere → istoric: " + doneMsg);
    K(File.ReadAllLines(wl).Length == 5 && File.ReadAllLines(wl)[4].Contains("| ID 10 | 4x HR 200 (40201) | 1234 | FC06 04D2 | OK"), "B2: scrierea din fereastra Scriere → " + File.ReadAllLines(wl)[4]);
    wd.Close();
    // legătura pierdută / revenită
    sl.Stop();
    Wait(() => { UpdateLinkStatus(); return lblConn.Text.StartsWith("⚠"); }, 6000);
    K(lblConn.Text.StartsWith("⚠") && HistoryHas("s-a pierdut", Lv.Warn) || HistoryHas("reîncerc", Lv.Warn), "Istoric: legătura pierdută → " + LastHistory());
    sl.StartTcp(5503, false);
    Wait(() => HistoryHas("Conexiunea a revenit", Lv.Ok), 8000);
    K(HistoryHas("Conexiunea a revenit", Lv.Ok), "Istoric: conexiunea a revenit");
    StopPolling();
    K(HistoryHas("Citirea s-a oprit după", Lv.Info), "Istoric: citirea s-a oprit");
    Disconnect();
    K(HistoryHas("Deconectat (TCP 127.0.0.1:5503)", Lv.Info) && lblConn.Text == "Deconectat", "Istoric: deconectat");
    // conectare eșuată
    nTcpPort.Value = 5599; nTimeout.Value = 300; ToggleConnect(); Wait(() => HistoryHas("Conectarea a eșuat", Lv.Error), 5000);
    K(HistoryHas("Conectarea a eșuat", Lv.Error) && stMsg.ForeColor == Ui.Err, "Conectare eșuată: eroare roșie în bara de stare");
    sl.Stop();
    // lista goală → avertisment, fără fereastră
    lock (tagsLock) tags.Clear(); RebuildGrid();
    nTcpPort.Value = 5503; sl.StartTcp(5503, false); ToggleConnect(); Wait(() => Connected, 3000);
    StartPolling();
    K(!poller.Running && stMsg.Text.Contains("Lista e goală") && stMsg.ForeColor == WarnColor, "Pornește citirea cu lista goală: avertisment în bara de stare, nu MessageBox");
    Disconnect(); sl.Stop();
    SaveAutoList();
    File.Delete(wl);
  }

  static ListView FindList(Control c) { foreach (Control x in AllControls(c)) { var l = x as ListView; if (l != null) return l; } return null; }

  void ShotE2() {
    var sc = Environment.GetEnvironmentVariable("XSCENE") ?? "bar";
    lock (tagsLock) { tags.Clear(); for (int i = 0; i < 4; i++) tags.Add(new Tag { Name = "Curent L" + (i + 1), Slave = 1, Area = Area.HoldingRegister, Address = 3000 + 2 * i, Type = DataType.Float32, Unit = "A", HasValue = true, Value = 5.2 + i, ValueText = (5.2 + i).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), Status = "OK", Time = DateTime.Now }); }
    RebuildGrid();
    var t0 = DateTime.Now.AddMinutes(-23);
    Action<int, Lv, string> h = (min, lv, txt) => history.Add(new Event { Time = t0.AddMinutes(min).AddSeconds(min * 7 % 60), Level = lv, Text = txt });
    h(0, Lv.Ok, "Port deschis: COM5 19200 8E1 – aștept primul răspuns de la aparat.");
    h(0, Lv.Ok, "Comunică: primul răspuns de la aparat (COM5 19200 8E1).");
    h(1, Lv.Info, "Citirea a pornit: 4 registre, la fiecare 1000 ms.");
    h(4, Lv.Ok, "Șablon deschis: Analizor Janitza  (40 de registre)");
    h(9, Lv.Warn, "ID 7 nu mai răspunde (timeout de 2 ori la rând).");
    h(11, Lv.Ok, "ID 7 răspunde din nou.");
    h(14, Lv.Ok, "Scris „23.5” în Setpoint tur (4x HR 3009 @1)");
    h(17, Lv.Warn, "COM5 nu mai există (adaptorul e scos?) – reîncerc automat…");
    h(18, Lv.Ok, "Conexiunea a revenit – citirea continuă (COM5 19200 8E1).");
    h(21, Lv.Ok, "Harta registrelor exportată: 40 rânduri → Harta_TG1.xlsx");
    connDescription = "COM5 19200 8E1";
    lblConn.Text = "● Comunică – COM5 19200 8E1"; lblConn.ForeColor = Ui.Ok;
    if (sc == "bar") Notify("ID 7 nu mai răspunde (timeout de 2 ori la rând).", Lv.Warn, false);
    if (sc == "silent") { lblConn.Text = "● Port deschis, niciun răspuns – COM5 19200 8E1"; lblConn.ForeColor = WarnColor;
      Notify("Port deschis, dar niciun aparat nu răspunde (COM5 19200 8E1). Verifică slave ID-ul, baud-ul, paritatea și firele A / B.", Lv.Warn, false); }
    if (sc == "menu") {
      Notify("Harta registrelor exportată: 40 rânduri → Harta_TG1.xlsx", Lv.Ok, false);
      var tm = new System.Windows.Forms.Timer { Interval = 700 };
      tm.Tick += (a, b) => { tm.Stop(); stHistory.ShowDropDown(); };
      tm.Start();
    }
    if (sc == "window") {
      var tm = new System.Windows.Forms.Timer { Interval = 700 };
      tm.Tick += (a, b) => { tm.Stop(); ShowHistory(); historyForm.StartPosition = FormStartPosition.Manual; historyForm.Location = new Point(300, 200); };
      tm.Start();
    }
  }

  static IEnumerable<Control> AllControls(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; } }
} }
