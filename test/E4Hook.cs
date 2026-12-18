using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Text; using System.Drawing; using System.Reflection;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e4.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XE4");
    if (mode == null) return;
    if (Environment.GetEnvironmentVariable("XGLYPH") != null) Glyphs.ForceFont = "DejaVu Sans";
    Shown += (s, e) => BeginInvoke((Action)(() => { try { RunE4(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } }));
  }
  static Form OpenForm(string title) { foreach (Form f in Application.OpenForms) if (f.Text == title) return f; return null; }
  void WhenOpen(string title, Action<Form> act) {
    var tm = new System.Windows.Forms.Timer { Interval = 100 };
    tm.Tick += (s, e) => { var f = OpenForm(title); if (f == null) return; tm.Stop(); try { act(f); } catch (Exception ex) { K(false, "act: " + ex.Message); f.Close(); } };
    tm.Start();
  }
  static T Find<T>(Control root, Func<T, bool> pred) where T : Control { foreach (Control c in AllControls(root)) { var x = c as T; if (x != null && pred(x)) return x; } return null; }

  void RunE4(string mode) {
    if (mode == "unit") { UnitE4(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "glyph") { GlyphE4(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "shot") { ShotE4(); return; }
  }

  void UnitE4() {
    tabs.SelectedIndex = 0;
    // ---------- B8: Zecimale ----------
    K(grid.Columns[ColDecimals].HeaderText == "Zecimale" && grid.Columns[ColValue].HeaderText == "Valoare" && grid.Columns[ColStatus].HeaderText == "Stare", "B8: coloana Zecimale înaintea Valorii, Starea rămâne ultima");
    var t = new Tag { Name = "U", Slave = 1, Area = Area.HoldingRegister, Address = 0, Type = DataType.Float32, HasValue = true, Value = 230.4318, ValueText = "230.4318", Min = 229.9, Max = 231.25 };
    var c = new Tag { Name = "Releu", Slave = 1, Area = Area.Coil, Address = 0, Type = DataType.Bool };
    var h = new Tag { Name = "Hex", Slave = 1, Area = Area.HoldingRegister, Address = 10, Type = DataType.Hex16 };
    lock (tagsLock) { tags.Clear(); tags.Add(t); tags.Add(c); tags.Add(h); } RebuildGrid();
    SetColumnVisible(ColDecimals, true); SetColumnVisible(ColMin, true); SetColumnVisible(ColMax, true);
    K((string)grid.Rows[0].Cells[ColDecimals].Value == "auto" && (string)grid.Rows[1].Cells[ColDecimals].Value == "—" && grid.Rows[1].Cells[ColDecimals].ReadOnly && (string)grid.Rows[2].Cells[ColDecimals].Value == "—", "B8: auto la FLOAT32, „—” la coil și HEX16");
    grid.Rows[0].Cells[ColDecimals].Value = "2"; Pump(400);
    K(t.Decimals == 2 && (string)grid.Rows[0].Cells[ColValue].Value == "230.43" && (string)grid.Rows[0].Cells[ColMin].Value == "229.90" && (string)grid.Rows[0].Cells[ColMax].Value == "231.25", "B8: 2 zecimale → 230.43 / 229.90 / 231.25 (" + grid.Rows[0].Cells[ColValue].Value + ")");
    K(t.ValueText == "230.4318", "B8: valoarea citită rămâne întreagă (logare, export, scriere)");
    grid.Rows[0].Cells[ColDecimals].Value = "9"; Pump(100);
    K(t.Decimals == 2 && stMsg.Text.Contains("Zecimale: auto sau un număr 0…6"), "B8: 9 → refuzat, mesaj clar");
    grid.Rows[0].Cells[ColDecimals].Value = "auto"; Pump(400);
    K(t.Decimals == -1 && (string)grid.Rows[0].Cells[ColValue].Value == "230.4318", "B8: auto → înapoi la afișarea după tip");
    Undo(); Pump(100);
    K(t.Decimals == 2, "B8: Ctrl+Z pe Zecimale");
    var f = "/tmp/claude-0/e4.mbl"; TagIO.Save(f, new List<Tag> { t, c });
    var back = TagIO.Load(f);
    K(back[0].Decimals == 2 && back[1].Decimals == -1, "B8: zecimalele se salvează în .mbl");
    File.WriteAllText(f, "#ModbusScanner list v1\nVechi\t1\t3\t5\tFLOAT32\tABCD\t1\t0\tV\t0\n");
    K(TagIO.Load(f)[0].Decimals == -1, "B8: listele vechi (fără coloană) se deschid cu auto");
    // migrarea setărilor din 1.8.0 – 1.8.3 (17 coloane)
    var old = new List<string>(); for (int i = 0; i < 17; i++) old.Add((100 + i).ToString());
    ApplyGridWidths(string.Join(",", old.ToArray()), false, true);
    K(grid.Columns[ColValue].Width == 110 && grid.Columns[ColStatus].Width == 116 && grid.Columns[ColScale].Width == 109, "B8: lățimile vechi ajung pe coloanele potrivite (Valoare " + grid.Columns[ColValue].Width + ")");
    var dset = new Dictionary<string, string>(); dset["grid.hidden3"] = "6,12,13"; LoadRegScanSettings(dset);
    K(!grid.Columns[ColDecimals].Visible && !grid.Columns[ColPlc].Visible && !grid.Columns[ColMin].Visible && !grid.Columns[ColMax].Visible && grid.Columns[ColUnit].Visible, "B8: coloanele ascunse din setările vechi + Zecimale ascunsă");
    // ---------- A6 ----------
    K(grid.Columns[ColValue].DefaultCellStyle.Alignment == DataGridViewContentAlignment.MiddleRight && grid.Columns[ColMin].DefaultCellStyle.Alignment == DataGridViewContentAlignment.MiddleRight
      && grid.Columns[ColScale].DefaultCellStyle.Alignment == DataGridViewContentAlignment.MiddleRight && grid.Columns[ColName].DefaultCellStyle.Alignment != DataGridViewContentAlignment.MiddleRight, "A6: numerele aliniate la dreapta, textul nu");
    // ---------- A7 ----------
    Ui.Select(cbConn, Conn.Rtu); UpdateConnUi(); cbPort.Text = ""; string err; ReadConnSettings(out err);
    K(err != null && err.StartsWith("Alege portul COM din listă"), "A7: mesaj clar fără port: " + err);
    cbPort.Text = "COM5"; cbBaud.Text = "abc"; ReadConnSettings(out err); cbBaud.Text = "19200";
    K(err != null && err.Contains("9600, 19200"), "A7: baud greșit: " + err);
    // C4 + A7: fereastra comună „scrie o valoare”, cu validare pe loc
    lock (tagsLock) tags.Clear(); RebuildGrid(); lock (tagsLock) { tags.Add(new Tag { Name = "A", Slave = 1 }); tags.Add(new Tag { Name = "B", Slave = 1, Address = 1 }); } RebuildGrid();
    foreach (DataGridViewRow r in grid.Rows) r.Selected = true;
    string errShown = null; bool stayed = false;
    WhenOpen("Slave ID", fm => {
      var tb = Find<TextBox>(fm, x => true); tb.Text = "abc";
      Find<Button>(fm, b => b.Text == "OK").PerformClick(); Application.DoEvents();
      var l = Find<Label>(fm, x => x.ForeColor == Ui.Err && x.Text.Length > 0); errShown = l != null ? l.Text : null; stayed = fm.Visible;
      tb.Text = "7"; Find<Button>(fm, b => b.Text == "OK").PerformClick(); });
    ToolStripMenuItem setMenu = null; foreach (ToolStripItem it in gridMenu.Items) { var mi = it as ToolStripMenuItem; if (mi != null && mi.Text.StartsWith("Setează")) setMenu = mi; }
    foreach (ToolStripItem it in setMenu.DropDownItems) if (it.Text == "Slave ID…") it.PerformClick();
    int s7 = 0; lock (tagsLock) foreach (var x in tags) if (x.Slave == 7) s7++;
    K(stayed && errShown != null && errShown.StartsWith("Slave ID: un număr 1…247"), "C4/A7: ID greșit → fereastra rămâne, cu „" + errShown + "”");
    K(s7 == 2, "C4: Slave ID 7 pe ambele rânduri");
    // ---------- P4 (din 1.9.2: sus stă conexiunea tab-ului) ----------
    tabs.SelectedTab = ownConnPages[0]; Pump(50);
    K(!connFlow.Visible && termConnRow.Visible && termConnRow.Parent == connHost, "P4: Terminal → sus conexiunea Terminalului");
    tabs.SelectedTab = ownConnPages[1]; Pump(50);
    K(!connFlow.Visible && slaveConnRow.Visible && slaveConnRow.Parent == connHost, "P4: Slave → sus conexiunea Slave-ului");
    tabs.SelectedTab = noConnPages[0]; Pump(50);
    K(connFlow.Visible && !termConnRow.Visible && !slaveConnRow.Visible, "P4: Parser → bara Conexiune principală");
    tabs.SelectedIndex = 2; Pump(50);
    K(connFlow.Visible, "P4: Căutare dispozitive → bara Conexiune principală");
    tabs.SelectedIndex = 0; Pump(50);
    K(connFlow.Visible && !termConnRow.Visible, "P4: Citire / scriere → bara Conexiune principală");
    // ---------- A10 ----------
    Ui.Select(cbConn, Conn.Rtu); UpdateConnUi(); cbPort.Text = "COM7"; cbBaud.Text = "9600"; Ui.Select(cbParity, System.IO.Ports.Parity.None); cbStop.SelectedIndex = 1;
    TermFromMain();
    K(TMode == TermMode.Serial && PortName(cbTPort.Text) == "COM7" && cbTBaud.Text == "9600" && Ui.Get<System.IO.Ports.Parity>(cbTParity) == System.IO.Ports.Parity.None && cbTStop.SelectedIndex == 1, "A10: Terminal ↓ Din Conexiune (RTU) → COM7 9600 8N2");
    SlaveFromMain();
    K(Ui.Get<SlaveMode>(cbSMode) == SlaveMode.Rtu && PortName(cbSPort.Text) == "COM7" && cbSBaud.Text == "9600", "A10: Slave ↓ Din Conexiune (RTU)");
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "10.0.0.5"; nTcpPort.Value = 1502;
    TermFromMain(); SlaveFromMain();
    K(TMode == TermMode.TcpClient && tbTHost.Text == "10.0.0.5" && nTPort.Value == 1502 && Ui.Get<SlaveMode>(cbSMode) == SlaveMode.Tcp && nSTcpPort.Value == 1502, "A10: din TCP → Terminal TCP client, Slave ascultă pe 1502");
    cbTPort.Text = "COM9  –  USB-SERIAL CH340"; var d2 = new Dictionary<string, string>(); SaveTerminalSettings(d2);
    K(d2["t.com"] == "COM9", "A10: în setări se ține doar „COM9”, fără numele adaptorului");
    K(cbTPort.Width >= 150 && cbSPort.Width >= 150, "A10: listele de porturi la fel de late ca sus");
    // ---------- A12 ----------
    K(btnRows != null && btnRows.Parent == btnAdd.Parent, "A12: butonul „Rânduri ▾” în bara de sus");
    ShowRowsMenu(btnRows); Pump(200);
    bool cols = false; foreach (ToolStripItem it in gridMenu.Items) if (it.Text == "Coloane…") cols = true;
    K(gridMenu.Visible && cols, "A12: deschide meniul rândurilor, cu „Coloane…” la final");
    gridMenu.Close(); Pump(100);
    // ---------- B9 ----------
    chkGroup.Checked = true; chkSkipDead.Checked = true; nMaxRegs.Value = 100; nGapRegs.Value = 10;
    K(chkGroup.Parent != btnReadOpts.Parent && chkSkipDead.Parent != btnReadOpts.Parent, "B9: opțiunile rare au ieșit din bară");
    K(lblReadOpts.Text.StartsWith("grupat, max ") && lblReadOpts.Text.Contains("sare ID-urile care nu răspund"), "B9: rezumat în bară: " + lblReadOpts.Text);
    nMaxRegs.Value = 60; chkSkipDead.Checked = false;
    K(lblReadOpts.Text == "grupat, max 60 reg, gol ≤ " + nGapRegs.Value, "B9: rezumatul urmează setările: " + lblReadOpts.Text);
    chkGroup.Checked = false;
    K(lblReadOpts.Text == "fiecare registru separat", "B9: fără grupare: " + lblReadOpts.Text);
    chkGroup.Checked = true; chkSkipDead.Checked = true; nMaxRegs.Value = 100;
    ShowReadOptions(); Pump(200);
    K(readOptsForm.Visible && readOptsForm.ClientSize.Width >= readOptsPanel.PreferredSize.Width, "B9: „⚙ Citire ▾” deschide opțiunile, cu loc pentru tot");
    readOptsForm.Hide(); Pump(100);

    // ---------- A13 cu simulatorul ----------
    var mem = new SlaveMemory(); var sl = new ModbusSlave(mem); sl.Units[1] = true; sl.StartTcp(5505, false);
    lock (tagsLock) { tags.Clear();
      tags.Add(new Tag { Name = "Viu", Slave = 1, Address = 0 }); tags.Add(new Tag { Name = "Mort3", Slave = 3, Address = 0 });
      tags.Add(new Tag { Name = "Alt33", Slave = 33, Address = 0 }); tags.Add(new Tag { Name = "Mort3b", Slave = 3, Address = 5 }); }
    RebuildGrid();
    tbFilter.Text = "id:3"; ApplyFilter();
    int vis = 0; foreach (DataGridViewRow r in grid.Rows) if (r.Visible) vis++;
    K(vis == 2, "A13: filtrul „id:3” arată exact ID 3 (nu și 33): " + vis);
    tbFilter.Text = ""; ApplyFilter();
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "127.0.0.1"; nTcpPort.Value = 5505; nTimeout.Value = 200; nInterval.Value = 200;
    ToggleConnect(); Wait(() => Connected, 3000); StartPolling();
    Wait(() => poller.FailingIds().Contains(3), 5000);
    K(poller.FailingIds().Contains(3) && poller.DeadText().Contains("3"), "A13: ID 3 sărit: " + poller.DeadText());
    long ign = sl.Stats.Ignored; poller.RetryNow(3); Pump(400);
    K(sl.Stats.Ignored > ign, "A13: „Reîncearcă acum” întreabă ID 3 imediat, nu după 10 s");
    PauseSlave(3);
    int paused = 0; lock (tagsLock) foreach (var x in tags) if (x.Paused) paused++;
    K(paused == 2, "A13: „Pune ID 3 pe pauză” → cele 2 rânduri ale lui");
    Undo(); paused = 0; lock (tagsLock) foreach (var x in tags) if (x.Paused) paused++;
    K(paused == 0, "A13: pauza pe ID se anulează cu Ctrl+Z");
    StopPolling(); Disconnect(); sl.Stop();

    // ---------- B11 ----------
    tabs.SelectedTab = slavePage;
    K(gridSlave.Columns[SP_MOD].HeaderText == "Modicon" && gridSlave.Columns[SP_ADDR].HeaderText == "Adresă" && gridSlave.Columns[SP_TYPE].HeaderText == "Tip", "B11: Slave are coloana Modicon, în aceeași ordine ca Citire");
    lock (simLock) simPoints.Clear(); slaveUndo.Clear();
    SlaveLoadTags(new List<Tag> { new Tag { Name = "B", Address = 20 }, new Tag { Name = "A", Address = 10 }, new Tag { Name = "C", Address = 30 } }, "test");
    K((string)gridSlave.Rows[0].Cells[SP_MOD].Value == "40021", "B11: Modicon afișat (40021)");
    gridSlave.Rows[0].Cells[SP_MOD].Value = "43010"; Pump(200);
    SimPoint p0; lock (simLock) p0 = simPoints[0];
    K(p0.Area == Area.HoldingRegister && p0.Address == 3009, "B11: Modicon 43010 editat → HR 3009");
    SlaveSortBy(SP_NAME);
    string order = ""; lock (simLock) foreach (var p in simPoints) order += p.Name;
    K(order == "ABC", "B11: sortare după Nume (" + order + ")");
    HandleShortcut(Keys.Control | Keys.Z);
    order = ""; lock (simLock) foreach (var p in simPoints) order += p.Name;
    K(order == "BAC", "B11: Ctrl+Z în Slave anulează sortarea (" + order + ")");
    HandleShortcut(Keys.Control | Keys.Z);
    lock (simLock) p0 = simPoints[0];
    K(p0.Address == 20, "B11: Ctrl+Z anulează și editarea Modicon");
    HandleShortcut(Keys.Control | Keys.Y);
    lock (simLock) p0 = simPoints[0];
    K(p0.Address == 3009, "B11: Ctrl+Y reface");
    bool asked = false; WhenOpen("Slave", fm => { asked = true; fm.Close(); });
    foreach (Control x in AllControls(slavePage)) { var b = x as Button; if (b != null && b.Text.EndsWith("Golește tabelul")) b.PerformClick(); }
    Pump(300);
    int np; lock (simLock) np = simPoints.Count;
    K(np == 0 && !asked, "B11: Golește tabelul fără confirmare (se poate anula)");
    SlaveUndo(); lock (simLock) np = simPoints.Count;
    K(np == 3, "B11: Ctrl+Z aduce înapoi registrele golite");
    tbSFilter.Text = "c"; vis = 0; foreach (DataGridViewRow r in gridSlave.Rows) if (r.Visible) vis++;
    K(vis == 1, "B11: filtrul în Slave");
    tbSFilter.Text = "";
    K(gridSlave.Columns[SP_VAL].DefaultCellStyle.Alignment == DataGridViewContentAlignment.MiddleRight && gridSlave.DefaultCellStyle.Font.Name == grid.DefaultCellStyle.Font.Name, "B11: același font și aliniere ca în Citire");
    lock (simLock) simPoints.Clear(); FillSlaveGrid(false); SaveSlavePoints();
    tabs.SelectedIndex = 0;
    lock (tagsLock) tags.Clear(); RebuildGrid(); SaveAutoList();
  }

  void GlyphE4() {
    K(Glyphs.Available, "B10: fontul de pictograme (forțat în test)");
    K(btnPoll.Image != null && btnPoll.Text == "Pornește citirea", "B10: Pornește citirea – pictogramă, textul fără ▶: „" + btnPoll.Text + "”");
    btnPoll.Text = "■  Oprește citirea"; Application.DoEvents();
    K(btnPoll.Image != null && btnPoll.Text == "Oprește citirea", "B10: textul schimbat din cod își păstrează pictograma: „" + btnPoll.Text + "”");
    K(btnRefreshPorts.Image != null && btnRefreshPorts.Text == "", "B10: ⟳ devine doar pictogramă");
    K(btnAdd.Text == "Adaugă…" && btnAdd.Image != null && btnWrite.Text == "Scriere…", "B10: + Adaugă / ✎ Scriere");
    Button g1 = null, g2 = null;
    foreach (Control x in AllControls(this)) { var b = x as Button; if (b == null) continue; if (b.Text == "Golește" && g1 == null) g1 = b; else if (b.Text == "Golește") g2 = b; }
    K(g1 != null && g2 != null && g1.Image != null && g2.Image != null, "B10: „Golește” are aceeași pictogramă în toate taburile");
    bool menuIcon = false; foreach (ToolStripItem it in gridMenu.Items) if (it.Text.StartsWith("Copiază valoarea") && it.Image != null) menuIcon = true;
    K(menuIcon, "B10: și în meniul rândurilor");
    K(Glyphs.Find("▶  Pornește citirea") == Glyphs.Find("▶ Pornește slave") && Glyphs.Find("Șterge") == Glyphs.Find("Șterge rândurile selectate") && Glyphs.Find("Ping") == '\0', "B10: aceeași acțiune = aceeași pictogramă");
  }

  void ShotE4() {
    var sc = Environment.GetEnvironmentVariable("XSCENE") ?? "main";
    lock (tagsLock) { tags.Clear();
      tags.Add(new Tag { Name = "Tensiune L1", Slave = 1, Address = 3027, Type = DataType.Float32, Unit = "V", HasValue = true, Value = 230.4318, ValueText = "230.4318", Min = 229.5, Max = 231.2, Decimals = 1, Status = "OK", Time = DateTime.Now });
      tags.Add(new Tag { Name = "Curent L1", Slave = 1, Address = 2999, Type = DataType.Float32, Unit = "A", HasValue = true, Value = 5.502, ValueText = "5.502", Min = 5.1, Max = 6.12, Decimals = 2, Status = "OK", Time = DateTime.Now });
      tags.Add(new Tag { Name = "Putere", Slave = 1, Address = 3053, Type = DataType.Float32, Unit = "kW", HasValue = true, Value = 12.75, ValueText = "12.75", Min = 9.1, Max = 14.0, Status = "OK", Time = DateTime.Now });
      tags.Add(new Tag { Name = "Contor (ID 3)", Slave = 3, Address = 100, Type = DataType.UInt32, Error = true, Status = "Nu răspunde – reîncerc la 14:32:10" }); }
    RebuildGrid();
    SetColumnVisible(ColDecimals, true); SetColumnVisible(ColMin, true); SetColumnVisible(ColMax, true);
    foreach (var ci in new[] { ColModicon, ColType, ColOrder, ColRaw }) SetColumnVisible(ci, false);
    if (sc == "opts") { var tm = new System.Windows.Forms.Timer { Interval = 700 }; tm.Tick += (a, b) => { tm.Stop(); ShowReadOptions(); }; tm.Start(); }
    if (sc == "term") { tabs.SelectedTab = ownConnPages[0]; lblConn.Text = "● Comunică – COM5 19200 8E1"; lblConn.ForeColor = Ui.Ok; client = new ModbusClient(null); UpdateConnBarMode(); }
    if (sc == "slave") { tabs.SelectedTab = slavePage; SlaveLoadTags(SampleSlave(), "x"); SlaveSortBy(SP_ADDR); }
  }

  List<Tag> SampleSlave() { var l = new List<Tag>(); for (int i = 0; i < 6; i++) l.Add(new Tag { Name = "Registru " + i, Address = 3000 + i * 2, Type = DataType.Float32 }); return l; }

  static IEnumerable<Control> AllControls(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; } }
} }
