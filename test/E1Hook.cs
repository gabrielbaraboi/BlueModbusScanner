using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Text; using System.Runtime.InteropServices; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e1.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XE1");
    if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { RunE1(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } }));
  }

  // apasă un buton dintr-o fereastră deschisă (după titlu) când apare
  void ClickWhenOpen(string title, string button) {
    var tm = new System.Windows.Forms.Timer { Interval = 100 };
    tm.Tick += (s, e) => {
      foreach (Form f in Application.OpenForms) if (f.Text == title) {
        foreach (Control c in AllControls(f)) { var b = c as Button; if (b != null && (button == null ? b == f.CancelButton : b.Text == button)) { tm.Stop(); if (button == "X") f.Close(); else b.PerformClick(); return; } }
        if (button == "X") { tm.Stop(); f.Close(); return; }
      }
    };
    tm.Start();
  }

  static List<Tag> Sample(int n, string prefix) {
    var l = new List<Tag>();
    for (int i = 0; i < n; i++) l.Add(new Tag { Name = prefix + i, Slave = 1, Area = Area.HoldingRegister, Address = i * 2, Type = DataType.Float32 });
    return l;
  }

  void RunE1(string mode) {
    if (mode == "unit") { UnitE1(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "shot") { ShotE1(); return; }
  }

  void UnitE1() {
    var dd = Program.DataDir;
    // ---------- SafeFile ----------
    var sub = Path.Combine(dd, "e1test"); Directory.CreateDirectory(sub);
    var f = Path.Combine(sub, "a.txt");
    var bakDir = Path.Combine(dd, SafeFile.BackupFolder);
    var bak = Path.Combine(Path.Combine(bakDir, "e1test"), "a.txt.bak");
    foreach (var x in new[] { f, f + ".tmp", bak }) if (File.Exists(x)) File.Delete(x);
    SafeFile.WriteAllText(f, "unu", new UTF8Encoding(false));
    K(File.ReadAllText(f) == "unu" && !File.Exists(f + ".tmp") && !File.Exists(bak), "SafeFile: fișier nou, fără .tmp, fără copie");
    SafeFile.WriteAllText(f, "doi", new UTF8Encoding(false));
    K(File.ReadAllText(f) == "doi" && File.Exists(bak) && File.ReadAllText(bak) == "unu" && !File.Exists(f + ".tmp"), "SafeFile: înlocuire + copie de rezervă cu versiunea veche");
    SafeFile.WriteAllText(f, "ăîșț €", new UTF8Encoding(true));
    var bytes = File.ReadAllBytes(f);
    K(bytes.Length > 3 && bytes[0] == 0xEF && File.ReadAllText(f) == "ăîșț €", "SafeFile: UTF-8 cu BOM și diacritice");
    var outside = "/tmp/claude-0/e1_out.mbl";
    if (File.Exists(outside)) File.Delete(outside);
    SafeFile.WriteAllText(outside, "x", new UTF8Encoding(false)); SafeFile.WriteAllText(outside, "y", new UTF8Encoding(false));
    K(SafeFile.BackupPath(outside) == null && File.ReadAllText(outside) == "y", "SafeFile: în afara folderului programului nu face copie");
    K(SafeFile.BackupPath(bak) == null, "SafeFile: copia de rezervă nu are la rândul ei copie");
    // fișier stricat: zerouri → copia de rezervă
    File.WriteAllBytes(f, new byte[200]);
    K(SafeFile.ResolveForRead(f) == bak, "Citire: fișier plin de zerouri → copia de rezervă");
    File.WriteAllBytes(f, new byte[0]);
    K(SafeFile.ResolveForRead(f) == bak, "Citire: fișier gol → copia de rezervă");
    File.WriteAllText(f + ".tmp", "tmp");
    K(SafeFile.ResolveForRead(f) == f + ".tmp", "Citire: scriere întreruptă → .tmp rămas");
    File.Delete(f + ".tmp"); File.Delete(f); File.Delete(bak);
    K(SafeFile.ResolveForRead(f) == null, "Citire: nimic → null");
    File.WriteAllText(f, "bun");
    K(SafeFile.ResolveForRead(f) == f, "Citire: fișier bun → el însuși");

    // ---------- lista se salvează singură ----------
    lock (tagsLock) { tags.Clear(); } RebuildGrid(); SaveAutoList();
    var sw = System.Diagnostics.Stopwatch.StartNew();
    PushUndo("test adaugă");
    lock (tagsLock) tags.AddRange(Sample(3, "Auto"));
    RebuildGrid();
    Pump(900);
    var onDisk = File.ReadAllText(AutoListPath);
    K(!onDisk.Contains("Auto0"), "Autosalvare: nu scrie imediat (așteaptă 2 s de liniște)");
    Wait(() => File.ReadAllText(AutoListPath).Contains("Auto2"), 4000);
    K(File.ReadAllText(AutoListPath).Contains("Auto2"), "Autosalvare: lista e pe disc după " + sw.ElapsedMilliseconds + " ms");
    // multe schimbări rapide → o singură scriere la final
    var t0 = File.GetLastWriteTimeUtc(AutoListPath);
    for (int i = 0; i < 5; i++) { PushUndo("pas " + i); lock (tagsLock) tags[0].Name = "Rapid" + i; Pump(300); }
    K(File.GetLastWriteTimeUtc(AutoListPath) == t0, "Autosalvare: cât lucrezi, nu scrie la fiecare tastă");
    Wait(() => File.ReadAllText(AutoListPath).Contains("Rapid4"), 4000);
    K(File.ReadAllText(AutoListPath).Contains("Rapid4"), "Autosalvare: ultima variantă ajunge pe disc");
    Undo(); Pump(100);
    Wait(() => File.ReadAllText(AutoListPath).Contains("Rapid3"), 4000);
    K(File.ReadAllText(AutoListPath).Contains("Rapid3") && !File.ReadAllText(AutoListPath).Contains("Rapid4"), "Autosalvare: și după Ctrl+Z");
    // editare din tabel (calea OnCellChanged → PushUndoStep)
    grid.Rows[1].Cells[ColName].Value = "DinTabel";
    Wait(() => File.ReadAllText(AutoListPath).Contains("DinTabel"), 4000);
    K(File.ReadAllText(AutoListPath).Contains("DinTabel"), "Autosalvare: editare în tabel");
    K(!File.Exists(AutoListPath + ".tmp"), "Autosalvare: nu rămâne .tmp");
    // fișier neschimbat → nu se rescrie
    var t1 = File.GetLastWriteTimeUtc(AutoListPath); Pump(50); SaveAutoList();
    K(File.GetLastWriteTimeUtc(AutoListPath) == t1, "Autosalvare: listă neschimbată → fișierul nu se rescrie");

    // listă stricată la pornire → se încarcă din copia de rezervă
    var bakList = SafeFile.BackupPath(AutoListPath);
    TagIO.Save(AutoListPath, Sample(4, "Bak")); TagIO.Save(AutoListPath, Sample(2, "Nou"));   // copia = 4 rânduri
    File.WriteAllBytes(AutoListPath, new byte[500]);
    LoadAutoList(); int cnt; lock (tagsLock) cnt = tags.Count;
    K(cnt == 4 && grid.Rows.Count == 4, "Pornire cu lista_curenta.mbl stricată → 4 registre din copia de rezervă (" + cnt + ")");
    SaveAutoList();
    K(File.ReadAllText(AutoListPath).Contains("Bak3"), "… și fișierul stricat e refăcut");

    // ---------- setări ----------
    SaveSettings();
    var st0 = File.ReadAllText(SettingsPath);
    File.SetLastWriteTimeUtc(SettingsPath, new DateTime(2020, 1, 1));
    SaveSettings();
    K(File.GetLastWriteTimeUtc(SettingsPath).Year == 2020, "Setări neschimbate → fișierul nu se rescrie");
    var old = nInterval.Value; nInterval.Value = old == 1000 ? 1200 : 1000;
    SaveSettings();
    K(File.GetLastWriteTimeUtc(SettingsPath).Year > 2020 && File.ReadAllText(SettingsPath) != st0, "Setări schimbate → scrise");
    K(File.Exists(SafeFile.BackupPath(SettingsPath)), "Setări: copie de rezervă");
    nInterval.Value = old; SaveSettings();
    K(settingsSaveTimer != null && settingsSaveTimer.Enabled && settingsSaveTimer.Interval == 30000, "Setări: verificare automată la 30 s");

    // ---------- fereastra 1 / fereastra 2 ----------
    K(Program.Window == 1 && Program.WindowSuffix == "", "Fereastra 1: fără sufix");
    K(Path.GetFileName(AutoListPath) == "lista_curenta.mbl" && Path.GetFileName(SettingsPath) == "setari.txt" && Path.GetFileName(SlavePointsPath) == "slave_registre.txt", "Fereastra 1: fișierele obișnuite");
    Program.Window = 2;
    K(Path.GetFileName(AutoListPath) == "lista_curenta_2.mbl" && Path.GetFileName(SettingsPath) == "setari_2.txt" && Path.GetFileName(SlavePointsPath) == "slave_registre_2.txt", "Fereastra 2: fișiere separate");
    UpdateTitle(); K(Text.Contains("(fereastra 2)"), "Fereastra 2: titlu " + Text);
    Program.Window = 1; UpdateTitle();
    K(!SingleInstance.TryClaim(1), "Mutex 1 ținut de fereastra principală");
    K(SingleInstance.TryClaim(7), "Mutex 7 liber");

    // fișier primit de la o pornire nouă (WM_COPYDATA)
    var mbl = "/tmp/claude-0/e1_colegi.mbl"; TagIO.Save(mbl, Sample(5, "Coleg"));
    Action<string> send = path => {
      IntPtr text = Marshal.StringToHGlobalUni(path);
      int sz = Marshal.SizeOf(typeof(IntPtr)) * 2 + 8;
      IntPtr cds = Marshal.AllocHGlobal(sz);
      Marshal.WriteIntPtr(cds, 0, (IntPtr)SingleInstance.Magic);
      Marshal.WriteInt32(cds, IntPtr.Size, (path.Length + 1) * 2);
      Marshal.WriteIntPtr(cds, IntPtr.Size * 2, text);
      var m = Message.Create(Handle, 0x004A, IntPtr.Zero, cds);
      WndProc(ref m);
      K(m.Result.ToInt64() == SingleInstance.Magic, "WM_COPYDATA confirmat");
    };
    WindowState = FormWindowState.Minimized; Pump(200);
    send(mbl); Pump(400);
    int n5; lock (tagsLock) n5 = tags.Count;
    K(n5 == 5 && currentTemplate == "e1_colegi" && WindowState != FormWindowState.Minimized, "Fișier de la a doua pornire: deschis în fereastra existentă, care revine din minimizat (" + n5 + ", " + WindowState + ")");
    // cu o fereastră de dialog deschisă: așteaptă
    TagIO.Save(mbl, Sample(7, "Coleg"));
    Enabled = false; send(mbl); Pump(400);
    lock (tagsLock) n5 = tags.Count;
    K(n5 == 5, "Cu un dialog deschis: fișierul așteaptă");
    Enabled = true; Pump(400);
    lock (tagsLock) n5 = tags.Count;
    K(n5 == 7, "După închiderea dialogului: fișierul se deschide (" + n5 + ")");
    Undo(); lock (tagsLock) n5 = tags.Count;
    K(n5 == 5, "Lista înlocuită de fișierul primit se poate anula cu Ctrl+Z");

    // ---------- Ui.Count, Ui.SlaveIdNote ----------
    K(Ui.Count(1, "registru", "registre") == "1 registru" && Ui.Count(12, "registru", "registre") == "12 registre" && Ui.Count(19, "a", "b") == "19 b"
      && Ui.Count(20, "a", "b") == "20 de b" && Ui.Count(40, "a", "b") == "40 de b" && Ui.Count(101, "a", "b") == "101 b" && Ui.Count(119, "a", "b") == "119 b"
      && Ui.Count(120, "a", "b") == "120 de b" && Ui.Count(200, "a", "b") == "200 de b" && Ui.Count(0, "a", "b") == "0 b", "Plural românesc (1 registru, 12 registre, 40 de registre)");
    K(Ui.SlaveIdNote(1, Conn.Rtu) == null && Ui.SlaveIdNote(247, Conn.Rtu) == null && Ui.SlaveIdNote(247, Conn.Tcp) == null, "ID 1…247: fără avertisment");
    K(Ui.SlaveIdNote(0, Conn.Rtu).StartsWith("⚠") && Ui.SlaveIdNote(0, Conn.RtuOverTcp).StartsWith("⚠") && Ui.SlaveIdNote(0, Conn.Tcp).StartsWith("ⓘ"), "ID 0: avertisment RTU, informație TCP");
    K(Ui.SlaveIdNote(248, Conn.Rtu).StartsWith("⚠") && Ui.SlaveIdNote(255, Conn.Rtu).StartsWith("⚠") && Ui.SlaveIdNote(250, Conn.Tcp).StartsWith("⚠") && Ui.SlaveIdNote(255, Conn.Tcp) == null, "ID 248…255: RTU rezervat, TCP 255 normal");
    Ui.Select(cbConn, Conn.Rtu);
    var tz = new Tag { Slave = 0, Error = true, Status = "Nu răspunde (timeout)" };
    K(StatusText(tz).Contains("broadcast"), "Starea rândului cu ID 0 explică timeout-ul: " + StatusText(tz));
    tz.Slave = 5; K(StatusText(tz) == "Nu răspunde (timeout)", "ID 5: starea rămâne cea obișnuită");
    tz.Slave = 0; tz.Error = false; tz.Status = "OK"; K(StatusText(tz) == "OK", "ID 0 fără eroare: fără text în plus");
    grid.Rows[0].Cells[ColSlave].Value = "0"; Pump(100);
    K(stMsg.Text.Contains("broadcast") && stMsg.ForeColor == WarnColor, "Slave ID 0 scris în tabel → avertisment în bara de stare: " + stMsg.Text);
    var t0r = grid.Rows[0].Tag as Tag;
    K(t0r.Slave == 0, "… dar ID 0 rămâne permis");
    grid.Rows[0].Cells[ColSlave].Value = "250"; Pump(100);
    K(stMsg.Text.Contains("rezervate"), "Slave ID 250 → avertisment: " + stMsg.Text);

    // ---------- AddDialog: avertisment lângă Slave ID ----------
    using (var d = new AddDialog(0, Area.HoldingRegister, DataType.Int16, WordOrder.ABCD))
    {
      d.SlaveNote = id => Ui.SlaveIdNote(id, Conn.Rtu);
      d.Show(this); Pump(200);
      Label note = null; NumericUpDown ns = null;
      foreach (Control c in AllControls(d)) { var l = c as Label; if (l != null && l.ForeColor == Ui.Warn) note = l; var nu = c as NumericUpDown; if (nu != null && nu.Maximum == 255) ns = nu; }
      K(note != null && note.Text.Contains("broadcast"), "Adaugă: ID 0 → avertisment lângă câmp");
      ns.Value = 3; Pump(50); K(note.Text == "", "Adaugă: ID 3 → fără avertisment");
      ns.Value = 249; Pump(50); K(note.Text.Contains("rezervate"), "Adaugă: ID 249 → avertisment");
      d.Close();
    }
    using (var d = new AddDialog(0, Area.HoldingRegister, DataType.Int16, WordOrder.ABCD))
    {
      d.Show(this); Pump(200); bool any = false;
      foreach (Control c in AllControls(d)) { var l = c as Label; if (l != null && l.Text.Contains("broadcast")) any = true; }
      K(!any, "Adaugă din Slave (fără SlaveNote): niciun avertisment, orice ID e permis");
      d.Close();
    }

    // ---------- Ui.Ask ----------
    ClickWhenOpen("Test", "Adaugă");
    K(Ui.Ask(this, "Test", "text", "notă", 1, "Înlocuiește", "Adaugă", "Anulează") == 1, "Ask: Adaugă → 1");
    ClickWhenOpen("Test", "Înlocuiește");
    K(Ui.Ask(this, "Test", "text", null, 1, "Înlocuiește", "Adaugă", "Anulează") == 0, "Ask: Înlocuiește → 0");
    ClickWhenOpen("Test", null);
    K(Ui.Ask(this, "Test", "text", null, 1, "Înlocuiește", "Adaugă", "Anulează") == 2, "Ask: Esc → Anulează (2)");
    ClickWhenOpen("Test", "X");
    K(Ui.Ask(this, "Test", "text", null, 1, "Înlocuiește", "Adaugă", "Anulează") == 2, "Ask: închis din X → Anulează (2)");

    // ---------- Slave: Din Citire / scriere ----------
    lock (simLock) simPoints.Clear();
    SlaveLoadTags(Sample(3, "S"), "test");
    int sp; lock (simLock) sp = simPoints.Count; K(sp == 3, "Slave: listă goală → se pune direct, fără întrebare (" + sp + ")");
    ClickWhenOpen("Slave – registre noi", "Adaugă");
    SlaveLoadTags(Sample(2, "T"), "test");
    lock (simLock) sp = simPoints.Count; K(sp == 5, "Slave: Adaugă → 3 + 2 = " + sp);
    ClickWhenOpen("Slave – registre noi", "Anulează");
    SlaveLoadTags(Sample(4, "U"), "test");
    lock (simLock) sp = simPoints.Count; K(sp == 5, "Slave: Anulează → neschimbat (" + sp + ")");
    ClickWhenOpen("Slave – registre noi", null);
    SlaveLoadTags(Sample(4, "U"), "test");
    lock (simLock) sp = simPoints.Count; K(sp == 5, "Slave: Esc → neschimbat (" + sp + ")");
    ClickWhenOpen("Slave – registre noi", "Înlocuiește");
    SlaveLoadTags(Sample(4, "U"), "test");
    lock (simLock) sp = simPoints.Count; K(sp == 4, "Slave: Înlocuiește → 4 (" + sp + ")");
    SaveSlavePoints();
    K(File.ReadAllText(SlavePointsPath).Contains("U3") && !File.Exists(SlavePointsPath + ".tmp"), "Slave: registrele simulate salvate sigur");
    lock (simLock) simPoints.Clear(); FillSlaveGrid(false); SaveSlavePoints();
    lock (tagsLock) tags.Clear(); RebuildGrid(); SaveAutoList();
  }

  void ShotE1() {
    var sc = Environment.GetEnvironmentVariable("XSCENE") ?? "ask";
    if (sc == "ask") {
      tabs.SelectedIndex = 6;
      lock (simLock) simPoints.Clear();
      SlaveLoadTags(Sample(12, "Punct "), "test");
      var l = Sample(40, "Registru ");
      var tm = new System.Windows.Forms.Timer { Interval = 600 };
      tm.Tick += (a, b) => { tm.Stop(); SlaveLoadTags(l, "lista din Citire / scriere"); };
      tm.Start();
    }
    if (sc == "add0") {
      Ui.Select(cbConn, Conn.Rtu);
      var tm = new System.Windows.Forms.Timer { Interval = 600 };
      tm.Tick += (a, b) => { tm.Stop(); var d = new AddDialog(0, Area.HoldingRegister, DataType.Float32, WordOrder.ABCD); d.SlaveNote = id => Ui.SlaveIdNote(id, Conn.Rtu); d.StartPosition = FormStartPosition.Manual; d.Location = new Point(380, 110); d.Show(this); };
      tm.Start();
    }
    if (sc == "grid0") {
      Ui.Select(cbConn, Conn.Rtu);
      lock (tagsLock) {
        tags.Clear(); tags.AddRange(Sample(4, "Curent L"));
        foreach (var x in tags) { x.HasValue = true; x.Value = 5.2; x.ValueText = "5.2"; x.Status = "OK"; x.Time = DateTime.Now; }
        tags[3].Name = "Contor energie"; tags[3].HasValue = false;
      }
      RebuildGrid();
      var tm = new System.Windows.Forms.Timer { Interval = 400 };
      tm.Tick += (a, b) => { tm.Stop(); grid.Rows[3].Cells[ColSlave].Value = "0";
        var t2 = new System.Windows.Forms.Timer { Interval = 300 };
        t2.Tick += (c, d) => { t2.Stop(); lock (tagsLock) { tags[3].Error = true; tags[3].Status = "Nu răspunde (timeout)"; }
          foreach (var ci in new[] { ColModicon, ColType, ColOrder, ColScale, ColRaw }) grid.Columns[ci].Visible = false; };
        t2.Start(); };
      tm.Start();
    }
  }

  static IEnumerable<Control> AllControls(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; } }
} }
