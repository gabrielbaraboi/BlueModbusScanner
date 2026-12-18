using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Text; using System.Drawing; using System.Reflection;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e3.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XE3");
    if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { RunE3(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } }));
  }
  static Form OpenForm(string title) { foreach (Form f in Application.OpenForms) if (f.Text == title) return f; return null; }
  // când apare fereastra: rulează inspect(f), apoi apasă butonul
  void WhenOpen(string title, Action<Form> inspect, string button) {
    var tm = new System.Windows.Forms.Timer { Interval = 100 };
    tm.Tick += (s, e) => {
      var f = OpenForm(title); if (f == null) return;
      tm.Stop();
      try { if (inspect != null) inspect(f); } catch (Exception ex) { K(false, "inspect: " + ex.Message); }
      foreach (Control c in AllControls(f)) { var b = c as Button; if (b != null && b.Text == button) { b.PerformClick(); return; } }
      f.Close();
    };
    tm.Start();
  }
  static T Find<T>(Control root, Func<T, bool> pred) where T : Control { foreach (Control c in AllControls(root)) { var x = c as T; if (x != null && pred(x)) return x; } return null; }
  bool HistoryHas(string part) { foreach (var e in history) if (e.Text.Contains(part)) return true; return false; }
  static void Key(Control c, Keys k) { typeof(Control).GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(c, new object[] { new KeyEventArgs(k) }); }
  string _e;

  void RunE3(string mode) {
    if (mode == "unit") { UnitE3(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "shot") { ShotE3(); return; }
  }

  static List<Tag> Three(string p) {
    var l = new List<Tag>();
    for (int i = 0; i < 3; i++) l.Add(new Tag { Name = p + i, Slave = 1, Area = Area.HoldingRegister, Address = 3000 + 2 * i, Type = DataType.Float32 });
    return l;
  }

  void UnitE3() {
    // ---------- A5: tabel gol ----------
    lock (tagsLock) tags.Clear(); RebuildGrid(); Pump(100);
    K(emptyPanel.Visible && Find<Button>(emptyPanel, b => b.Text.StartsWith("+ Adaugă")) != null && Find<Button>(emptyPanel, b => b.Text.StartsWith("Deschide un șablon")) != null
      && Find<Button>(emptyPanel, b => b.Text.StartsWith("Lipește din Excel")) != null && Find<Button>(emptyPanel, b => b.Text == "Caută dispozitive") != null, "A5: listă goală → panou cu 4 butoane");
    Find<Button>(emptyPanel, b => b.Text == "Caută dispozitive").PerformClick();
    K(tabs.SelectedIndex == 2, "A5: „Caută dispozitive” deschide tab-ul"); tabs.SelectedIndex = 0;
    lock (tagsLock) tags.AddRange(Three("X")); RebuildGrid(); Pump(50);
    K(!emptyPanel.Visible, "A5: cu registre în listă, panoul dispare");
    tbFilter.Text = "nimicnuseportiveste"; ApplyFilter(); Pump(50);
    K(!emptyPanel.Visible, "A5: filtrul care ascunde tot nu arată „Lista e goală”"); tbFilter.Text = ""; ApplyFilter();

    // ---------- A1: Ctrl+S direct + „*” ----------
    var tp = TemplatePath("E3 Analizor"); if (File.Exists(tp)) File.Delete(tp);
    TagIO.Save(tp, Three("Curent "));
    LoadTemplate("E3 Analizor"); Pump(100);
    K(Text.EndsWith("E3 Analizor") && !Text.Contains("*"), "A1: șablon deschis, titlu fără *: " + Text);
    grid.Rows[0].Cells[ColName].Value = "Curent L1 nou"; Pump(200);
    K(Text.Contains("E3 Analizor *"), "A1: după o schimbare titlul arată *: " + Text);
    HandleShortcut(Keys.Control | Keys.S); Pump(100);
    K(File.ReadAllText(tp).Contains("Curent L1 nou") && !Text.Contains("*") && OpenForm("Salvează lista ca șablon (Ctrl+Shift+S)") == null, "A1: Ctrl+S salvează direct, fără ferestre, * dispare");
    K(stMsg.Text.Contains("Salvat în „E3 Analizor”"), "A1: confirmare în bara de stare: " + stMsg.Text);
    Undo(); Pump(200);
    K(Text.Contains("*"), "A1: Ctrl+Z după salvare → din nou *");
    Redo(); Pump(200);
    K(!Text.Contains("*"), "A1: Ctrl+Y înapoi la varianta salvată → fără *");
    // pornire: lista din lista_curenta.mbl diferă de șablon → *
    lock (tagsLock) tags[1].Name = "Modificat offline";
    RestoreCurrentList(currentPath);
    K(Text.Contains("E3 Analizor *"), "A1: la pornire, listă diferită de șablon → *");
    lock (tagsLock) tags[1].Name = "Curent 1"; RestoreCurrentList("");
    K(currentPath == tp && !Text.Contains("*"), "A1: setări vechi (doar numele șablonului) → găsește fișierul: " + currentPath);
    // Ctrl+Shift+S → fereastra de nume
    bool dlg = false;
    WhenOpen("Salvează lista ca șablon (Ctrl+Shift+S)", f => dlg = true, "Anulează");
    HandleShortcut(Keys.Control | Keys.Shift | Keys.S);
    K(dlg, "A1: Ctrl+Shift+S = Salvează ca… (fereastra cu numele)");
    // fișier extern: Ctrl+S scrie în el
    var ext = "/tmp/claude-0/e3_extern.mbl"; TagIO.Save(ext, Three("Ext "));
    OpenListFile(ext); grid.Rows[2].Cells[ColName].Value = "Ext schimbat"; Pump(100);
    HandleShortcut(Keys.Control | Keys.S); Pump(100);
    K(File.ReadAllText(ext).Contains("Ext schimbat") && currentPath == ext, "A1: listă deschisă din alt fișier → Ctrl+S scrie în acel fișier");
    // listă goală: nu suprascrie
    PushUndo("golire"); lock (tagsLock) tags.Clear(); RebuildGrid();
    SaveCurrent();
    K(File.ReadAllText(ext).Contains("Ext schimbat") && stMsg.ForeColor == WarnColor, "A1: listă goală → nu suprascrie fișierul, avertisment");
    Undo();
    // fără fișier: Ctrl+S întreabă numele
    SetCurrentList("");
    dlg = false; WhenOpen("Salvează lista ca șablon (Ctrl+Shift+S)", f => dlg = true, "Anulează");
    HandleShortcut(Keys.Control | Keys.S);
    K(dlg && Text.EndsWith(AboutForm.VersionText), "A1: listă fără fișier → Ctrl+S cere numele");
    File.Delete(tp);

    // ---------- A3: Adaugă propune ----------
    lock (tagsLock) { tags.Clear(); tags.Add(new Tag { Name = "P", Slave = 4, Area = Area.HoldingRegister, Address = 3000, Type = DataType.Float32, Order = WordOrder.CDAB, Scale = 1 }); }
    RebuildGrid(); grid.CurrentCell = grid.Rows[0].Cells[ColName];
    addCount = 6;
    string sumText = null, addrText = null; decimal cnt = 0, slaveV = 0;
    WhenOpen("Adaugă registre", f => {
      addrText = Find<TextBox>(f, t => t.Width == 110 && t.Text.Length > 0 && !t.Text.StartsWith("4")).Text;
      cnt = Find<NumericUpDown>(f, n => n.Maximum == 2000).Value; slaveV = Find<NumericUpDown>(f, n => n.Maximum == 255).Value;
      var tsc = Find<TextBox>(f, t => t.Width == 150); tsc.Text = "/10";
      Find<NumericUpDown>(f, n => n.Maximum == 2000).Value = 4;
      Application.DoEvents();
      sumText = Find<Label>(f, l => l.Text.StartsWith("Se adaugă")).Text;
    }, "Adaugă");
    AddTags(); Pump(100);
    K(addrText == "3002", "A3: adresa propusă după FLOAT32 la 3000 = 3002 (" + addrText + ")");
    K(cnt == 6 && slaveV == 4, "A3: ultimul număr folosit (6) și ID-ul rândului (4)");
    K(sumText == "Se adaugă 4 × FLOAT32 CDAB pe ID 4\n→  4x HR 3002…3009  (8 registre)  ·  Modicon 43003…43010", "A3: rezumat: " + sumText);
    Tag added; lock (tagsLock) added = tags[1];
    int total; lock (tagsLock) total = tags.Count;
    K(total == 5 && added.Address == 3002 && Math.Abs(added.Scale - 0.1) < 1e-12 && added.Type == DataType.Float32 && added.Order == WordOrder.CDAB, "A3: 4 registre adăugate, scala /10 = 0.1");
    K(addCount == 4 && addNext == 3010 && addType == DataType.Float32, "A3: ține minte 4 × FLOAT32, următoarea adresă 3010");
    grid.CurrentCell = null;
    addrText = null; cnt = 0;
    WhenOpen("Adaugă registre", f => { addrText = Find<TextBox>(f, t => t.Width == 110 && t.Text == "3010") != null ? "3010" : "?"; cnt = Find<NumericUpDown>(f, n => n.Maximum == 2000).Value;
      var ta = Find<TextBox>(f, t => t.Text == "3010"); ta.Text = "65530"; Application.DoEvents();
      var l = Find<Label>(f, x => x.Text.Contains("depășește")); sumText = l != null ? l.Text + "|" + (l.ForeColor == Ui.Err) : null; }, "Anulează");
    AddTags();
    K(addrText == "3010" && cnt == 4, "A3: fără rând selectat → continuă de la 3010, 4 elemente");
    K(sumText != null && sumText.EndsWith("|True"), "A3: interval peste 65535 → rezumat roșu: " + sumText);
    var dd = new Dictionary<string, string>(); SaveAddSettings(dd); addCount = 1; addNext = 0; addType = DataType.Int16; LoadAddSettings(dd);
    K(addCount == 4 && addNext == 3010 && addType == DataType.Float32, "A3: memoria din Adaugă se salvează în setări");

    // ---------- A4, A2, A8, A9, A11 cu simulatorul ----------
    var mem = new SlaveMemory(); var sl = new ModbusSlave(mem); sl.Units[10] = true; sl.Units[7] = true;
    mem.SetRegs(Area.HoldingRegister, 300, new ushort[] { 5 });
    sl.Written += (a, adr, n) => { if (a == Area.HoldingRegister && adr == 301) mem.SetRegs(Area.HoldingRegister, 301, new ushort[] { 999 }); };
    sl.StartTcp(5504, false);
    // A4
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "127.0.0.1"; nTcpPort.Value = 5504; nTimeout.Value = 300;
    Key(tbHost, Keys.Enter); Wait(() => Connected, 3000);
    K(Connected, "A4: Enter în IP = Conectează");
    Disconnect();
    Key(nTcpPort, Keys.Enter); Wait(() => Connected, 3000);
    K(Connected, "A4: Enter în Port = Conectează");
    Key(tbHost, Keys.Enter); Pump(300);
    K(Connected, "A4: Enter când ești conectat nu deconectează");
    Disconnect();
    // A2
    tabs.SelectedIndex = 2;
    gridScan.Rows.Clear();
    int ri = gridScan.Rows.Add(); gridScan.Rows[ri].Tag = new ScanHit { Settings = new ConnSettings { Type = Conn.Tcp, Host = "127.0.0.1", TcpPort = 5504, Timeout = 300 }, Id = 10 };
    gridScan.CurrentCell = gridScan.Rows[ri].Cells[0];
    nTcpPort.Value = 502; lastSlave = 1;
    UseHitAndConnect(); Wait(() => Connected && tabs.SelectedIndex == 0, 3000);
    K(Connected && tabs.SelectedIndex == 0 && nTcpPort.Value == 5504 && lastSlave == 10, "A2: Folosește și conectează → conectat, pe Citire / scriere, ID 10 propus");
    K(HistoryHas("Conectat la dispozitivul găsit: TCP 127.0.0.1:5504 – slave ID 10"), "A2: în istoric");
    Disconnect(); tabs.SelectedIndex = 2;
    scanning = true; scanStop = false;
    UseHitAndConnect(); Pump(400);
    K(scanStop && !Connected, "A2: cu căutarea pornită: o oprește întâi, nu conectează încă");
    scanning = false; Wait(() => Connected, 3000);
    K(Connected && tabs.SelectedIndex == 0, "A2: după ce căutarea s-a oprit → se conectează");
    Disconnect(); tabs.SelectedIndex = 2;
    UseHit();
    K(!Connected && nTcpPort.Value == 5504, "A2: „Doar copiază setările” rămâne ca înainte");
    tabs.SelectedIndex = 0;
    // A11 (portul principal simulat ca RTU)
    ToggleConnect(); Wait(() => Connected, 3000);
    connSettings.Type = Conn.Rtu; connSettings.Port = "COM5";
    K(ReleaseMainPort("COM6", "x"), "A11: alt COM → nu întreabă");
    string askText = null;
    WhenOpen("Port ocupat", f => askText = Find<Label>(f, l => l.Text.StartsWith("COM5")).Text, "Anulează");
    K(!ReleaseMainPort("COM5  –  USB-SERIAL CH340", "deschid portul în Terminal") && Connected, "A11: Anulează → rămâne conectat");
    K(askText != null && askText.Contains("COM5 e deschis în bara Conexiune") && askText.Contains("deschid portul în Terminal"), "A11: întrebarea: " + askText);
    WhenOpen("Port ocupat", null, "Deconectează și continuă");
    K(ReleaseMainPort("COM5", "pornesc simulatorul pe el") && !Connected, "A11: Deconectează și continuă → eliberat");
    // A8: fereastra Scriere
    ToggleConnect(); Wait(() => Connected, 3000);
    var wd = new WriteDialog(() => client, null, 10) { ConnText = connDescription };
    string done = null; wd.Done = (m, ok) => done = m;
    wd.Show(this); Pump(200);
    K(Find<NumericUpDown>(wd, n => n.Maximum == 255).Value == 10, "A8: deschisă fără rând → ultimul ID folosit (10)");
    Find<TextBox>(wd, t => t.Width == 110 && t.Text == "0").Text = "300";
    Find<TextBox>(wd, t => t.Width == 200).Text = "1234";
    Find<Button>(wd, b => b.Text == "Scrie").PerformClick();
    Wait(() => done != null, 3000); Pump(200);
    var res = Find<Label>(wd, l => l.Text.Contains("citit"));
    K(res != null && res.Text.Contains("Scris „1234” → citit „1234”  ✓") && res.ForeColor == Ui.Ok, "A8: citire înapoi: " + (res == null ? done : res.Text));
    K(File.ReadAllText(WriteLog.FilePath).Contains("OK, citit înapoi 1234"), "A8: jurnalul arată și citirea înapoi");
    K(wd.UsedSlave == 10, "A8: ID-ul folosit se transmite ferestrei principale");
    done = null;
    Find<TextBox>(wd, t => t.Text == "300").Text = "301";
    Find<Button>(wd, b => b.Text == "Scrie").PerformClick();
    Wait(() => done != null, 3000); Pump(200);
    res = Find<Label>(wd, l => l.Text.Contains("citit"));
    K(res != null && res.Text.Contains("→ citit „999”") && res.Text.Contains("altă valoare") && res.ForeColor == Ui.Warn, "A8: aparatul a păstrat altă valoare → avertisment: " + (res == null ? done : res.Text));
    wd.Close();
    // A9: logarea pornește citirea
    lock (tagsLock) { tags.Clear(); tags.Add(new Tag { Name = "R", Slave = 10, Area = Area.HoldingRegister, Address = 300, Type = DataType.UInt16 }); } RebuildGrid();
    StopPolling(); tbLogFile.Text = "/tmp/claude-0/e3_log.csv"; if (File.Exists(tbLogFile.Text)) File.Delete(tbLogFile.Text);
    chkLogChartOnly.Checked = false;
    StartLogging();
    K(poller.Running && HistoryHas("Am pornit și citirea"), "A9: logarea cu citirea oprită → pornește și citirea");
    Wait(() => logRows >= 2, 4000);
    K(logRows >= 2, "A9: CSV-ul primește rânduri (" + logRows + ")");
    StopLogging(); StopPolling(); Disconnect();
    StartLogging();
    K(!poller.Running && lblLog.Text.Contains("conectează-te") && stMsg.ForeColor == WarnColor, "A9: neconectat → logarea pornește, cu avertisment clar");
    StopLogging();
    sl.Stop();
    lock (tagsLock) tags.Clear(); RebuildGrid(); SetCurrentList(""); SaveAutoList();
  }

  void ShotE3() {
    var sc = Environment.GetEnvironmentVariable("XSCENE") ?? "empty";
    lock (tagsLock) tags.Clear();
    if (sc == "empty") { RebuildGrid(); return; }
    lock (tagsLock) { tags.Add(new Tag { Name = "Putere activă", Slave = 4, Area = Area.HoldingRegister, Address = 3000, Type = DataType.Float32, Order = WordOrder.CDAB, Unit = "kW" }); }
    RebuildGrid(); grid.CurrentCell = grid.Rows[0].Cells[ColName];
    currentPath = "/x/Analizor Janitza.mbl"; currentTemplate = "Analizor Janitza"; savedListText = "altceva"; UpdateTitle();
    if (sc == "add") {
      addCount = 4;
      var tm = new System.Windows.Forms.Timer { Interval = 600 };
      tm.Tick += (a, b) => { tm.Stop(); var d = new AddDialog(4, Area.HoldingRegister, DataType.Float32, WordOrder.CDAB, 3002, 4, 1); d.StartPosition = FormStartPosition.Manual; d.Location = new Point(380, 100); d.Show(this); };
      tm.Start();
    }
    if (sc == "save") {
      var tm = new System.Windows.Forms.Timer { Interval = 600 };
      tm.Tick += (a, b) => { tm.Stop(); foreach (Control c in AllControls(this)) { var bt = c as Button; if (bt != null && bt.Text == "Salvează ▾") ShowSaveMenu(bt); } };
      tm.Start();
    }
    if (sc == "port") {
      var tm = new System.Windows.Forms.Timer { Interval = 600 };
      tm.Tick += (a, b) => { tm.Stop(); Ui.Ask(this, "Port ocupat", "COM5 e deschis în bara Conexiune (COM5 19200 8E1).\nÎl deconectez acolo și deschid portul în Terminal?", "Citirea din Citire / scriere se oprește.", 0, "Deconectează și continuă", "Anulează"); };
      tm.Start();
    }
  }

  static IEnumerable<Control> AllControls(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; } }
} }
