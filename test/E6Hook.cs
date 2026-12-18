using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Text; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e6.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XE6");
    if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { RunE6(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } }));
  }
  static Form OpenForm(string title) { foreach (Form f in Application.OpenForms) if (f.Text == title) return f; return null; }
  void WhenOpen(string title, Action<Form> act) {
    var tm = new System.Windows.Forms.Timer { Interval = 100 };
    tm.Tick += (s, e) => { var f = OpenForm(title); if (f == null) return; tm.Stop(); try { act(f); } catch (Exception ex) { K(false, "act: " + ex.Message); f.Close(); } };
    tm.Start();
  }
  static T Find<T>(Control root, Func<T, bool> pred) where T : Control { foreach (Control c in AllControls(root)) { var x = c as T; if (x != null && pred(x)) return x; } return null; }


  void RunE6(string mode) {
    if (mode == "unit") { UnitE6(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "shot") { ShotE6(); return; }
  }

  long Req(byte id) { foreach (var s in poller.GetStats()) if (s.Id == id) return s.Requests; return 0; }

  void UnitE6() {
    tabs.SelectedIndex = 0;
    // ---------- C1: interval pe rând ----------
    int ms;
    K(TryParseInterval("auto", out ms) && ms == 0 && TryParseInterval("", out ms) && ms == 0, "C1: auto / gol = la fiecare ciclu");
    K(TryParseInterval("500 ms", out ms) && ms == 500 && TryParseInterval("10 s", out ms) && ms == 10000 && TryParseInterval("60", out ms) && ms == 60000
      && TryParseInterval("5 min", out ms) && ms == 300000 && TryParseInterval("1h", out ms) && ms == 3600000 && TryParseInterval("2,5 s", out ms) && ms == 2500, "C1: 500 ms, 10 s, 60, 5 min, 1h, 2,5 s");
    K(!TryParseInterval("abc", out ms) && !TryParseInterval("-1", out ms) && !TryParseInterval("3 zile", out ms), "C1: texte greșite refuzate");
    K(IntervalText(0) == "auto" && IntervalText(500) == "500 ms" && IntervalText(10000) == "10 s" && IntervalText(60000) == "1 min" && IntervalText(2500) == "2.5 s", "C1: afișare auto / 500 ms / 10 s / 1 min / 2.5 s");
    K(grid.Columns[ColInterval].HeaderText == "Interval" && !grid.Columns[ColInterval].Visible && grid.Columns[ColValue].HeaderText == "Valoare", "C1: coloana Interval, ascunsă implicit, înaintea Valorii");
    var fast = new Tag { Name = "Curent", Slave = 10, Address = 0, Type = DataType.UInt16 };
    var slow = new Tag { Name = "Contor", Slave = 11, Address = 0, Type = DataType.UInt16 };
    lock (tagsLock) { tags.Clear(); tags.Add(fast); tags.Add(slow); } RebuildGrid();
    grid.Rows[1].Cells[ColInterval].Value = "2 s"; Pump(100);
    K(slow.IntervalMs == 2000 && (string)grid.Rows[1].Cells[ColInterval].Value == "2 s", "C1: editat în tabel → 2 s");
    grid.Rows[0].Cells[ColInterval].Value = "ieri"; Pump(100);
    K(fast.IntervalMs == 0 && stMsg.Text.Contains("Interval: auto"), "C1: valoare greșită → mesaj clar");
    var f = "/tmp/claude-0/e6.mbl"; TagIO.Save(f, new List<Tag> { fast, slow });
    var back = TagIO.Load(f);
    K(back[0].IntervalMs == 0 && back[1].IntervalMs == 2000, "C1: intervalul se salvează în .mbl");
    // cu simulatorul: rândul lent e citit de ~10 ori mai rar
    var mem = new SlaveMemory(); var sl = new ModbusSlave(mem); sl.Units[10] = true; sl.Units[11] = true; sl.StartTcp(5530, false);
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "127.0.0.1"; nTcpPort.Value = 5530; nTimeout.Value = 300; nInterval.Value = 200;
    ToggleConnect(); Wait(() => Connected, 3000);
    poller.ResetStats(); StartPolling(); Pump(3100);
    long rf = Req(10), rs = Req(11);
    K(rf >= 12 && rs >= 1 && rs <= 3, "C1: în 3 s – rândul auto citit de " + rf + " ori, cel de 2 s de " + rs + " ori");
    long before = Req(11); ReadOnce(); Pump(400);
    K(Req(11) > before, "C1: „O dată” (F6) citește și rândul lent imediat");
    StopPolling();
    poller.ResetStats(); StartPolling(); Pump(300);
    K(Req(11) >= 1, "C1: la pornirea citirii, primul ciclu citește tot");
    StopPolling(); Disconnect(); sl.Stop();
    // meniul Setează → Interval de citire…
    foreach (DataGridViewRow r in grid.Rows) r.Selected = true;
    WhenOpen("Interval de citire", fm => { Find<TextBox>(fm, x => true).Text = "60 s"; foreach (Control c in AllControls(fm)) { var b = c as Button; if (b != null && b.Text == "OK") b.PerformClick(); } });
    ToolStripMenuItem setMenu = null; foreach (ToolStripItem it in gridMenu.Items) { var mi = it as ToolStripMenuItem; if (mi != null && mi.Text.StartsWith("Setează")) setMenu = mi; }
    foreach (ToolStripItem it in setMenu.DropDownItems) if (it.Text == "Interval de citire…") it.PerformClick();
    K(fast.IntervalMs == 60000 && slow.IntervalMs == 60000 && grid.Columns[ColInterval].Visible, "C1: Setează → Interval pe 2 rânduri; coloana devine vizibilă");
    Undo();
    K(fast.IntervalMs == 0 && slow.IntervalMs == 2000, "C1: Ctrl+Z");
    // setări vechi
    var w4 = new List<string>(); for (int i = 0; i < 18; i++) w4.Add((100 + i).ToString());
    ApplyGridWidths(string.Join(",", w4.ToArray()), false, false, true);
    K(grid.Columns[ColDecimals].Width == 110 && grid.Columns[ColValue].Width == 111 && grid.Columns[ColStatus].Width == 117, "C1: lățimile din 1.8.4–1.8.5 ajung pe coloanele potrivite");
    var dset = new Dictionary<string, string>(); dset["grid.hidden4"] = "6,10,13,14"; LoadRegScanSettings(dset);
    K(!grid.Columns[ColInterval].Visible && !grid.Columns[ColDecimals].Visible && !grid.Columns[ColMin].Visible && !grid.Columns[ColMax].Visible && grid.Columns[ColValue].Visible, "C1: coloanele ascunse din 1.8.4–1.8.5 + Interval ascunsă");

    // ---------- C3: afișaj mare ----------
    lock (tagsLock) { tags.Clear();
      tags.Add(new Tag { Name = "Tensiune L1", Unit = "V", HasValue = true, Value = 230.4, ValueText = "230.4", Decimals = 1, Time = DateTime.Now });
      tags.Add(new Tag { Name = "Pompa", Unit = "0=Oprită, 1=Pornită", Address = 1, HasValue = true, Value = 1, ValueText = "1", Time = DateTime.Now });
      tags.Add(new Tag { Name = "Contor", Address = 2, Error = true, Status = "Timeout – nu răspunde" });
      tags.Add(new Tag { Name = "Pauză", Address = 3, Paused = true }); }
    RebuildGrid();
    foreach (DataGridViewRow r in grid.Rows) r.Selected = false; grid.CurrentCell = null;
    ShowBigDisplay();
    K(bigForm == null || !bigForm.Visible, "C3: fără rânduri selectate → doar un mesaj");
    foreach (DataGridViewRow r in grid.Rows) r.Selected = true;
    HandleShortcut(Keys.F11); Pump(300);
    K(bigForm != null && bigForm.Visible && bigForm.Count == 4, "C3: F11 → afișaj mare cu 4 valori");
    string v, u, st; bool er;
    Tag t0, t1, t2, t3; lock (tagsLock) { t0 = tags[0]; t1 = tags[1]; t2 = tags[2]; t3 = tags[3]; }
    BigTileText(t0, out v, out u, out st, out er); K(v == "230.4" && u == "V" && !er, "C3: valoare + unitate: " + v + " " + u);
    BigTileText(t1, out v, out u, out st, out er); K(v.Contains("Pornită") && u == "", "C3: stări în loc de unitate: " + v);
    BigTileText(t2, out v, out u, out st, out er); K(v == "—" && er && st.Contains("Timeout"), "C3: eroare: " + st);
    BigTileText(t3, out v, out u, out st, out er); K(st.Contains("pauză"), "C3: pauză");
    PushUndo("x"); lock (tagsLock) tags.RemoveAt(3); RebuildGrid(); Pump(400);
    K(bigForm.Count == 3, "C3: rândul șters dispare și din afișaj");
    Undo();
    bigForm.ToggleFull(); Pump(200);
    K(bigForm.IsFull && bigForm.FormBorderStyle == FormBorderStyle.None, "C3: ecran complet");
    bigForm.ToggleFull(); Pump(200);
    K(!bigForm.IsFull && bigForm.FormBorderStyle != FormBorderStyle.None, "C3: înapoi din ecran complet");
    var many = new List<Tag>(); for (int i = 0; i < 15; i++) many.Add(new Tag { Name = "R" + i, Address = 10 + i });
    lock (tagsLock) tags.AddRange(many); RebuildGrid(); foreach (DataGridViewRow r in grid.Rows) r.Selected = true;
    ShowBigDisplay(); Pump(100);
    K(bigForm.Count == 12 && stMsg.Text.Contains("cel mult 12"), "C3: maxim 12 valori, cu mesaj");
    bigDark = true; bigTop = true; bigBounds = new Rectangle(1200, 100, 640, 400);
    var db = new Dictionary<string, string>(); SaveBigSettings(db); bigDark = false; bigTop = false; bigBounds = Rectangle.Empty; LoadBigSettings(db);
    K(bigDark && bigTop && bigBounds == new Rectangle(1200, 100, 640, 400), "C3: tema, „deasupra” și poziția se țin minte (al doilea monitor)");
    bigDark = false; bigTop = false;
    bool menuItem = false; foreach (ToolStripItem it in gridMenu.Items) if (it.Text.StartsWith("Afișaj mare")) menuItem = true;
    K(menuItem, "C3: în meniul rândurilor (și Rânduri ▾)");
    bigForm.Close(); Pump(100);

    // ---------- C2: taburi grupate ----------
    K(navButtons.Count == 9 && tabs.ItemSize.Height <= 1, "C2: 9 taburi în rândul de navigare, antetul vechi ascuns");
    int labels = 0; foreach (Control c in AllControls(nav)) if (c is Label) labels++;
    K(labels == 4, "C2: patru grupuri: Lucru · Căutare · Diagnoză · Simulare (din 1.9.2)");
    navButtons[3].Checked = true; Pump(50);
    K(tabs.SelectedIndex == 3, "C2: click pe „Registre” → tabul Căutare registre");
    tabs.SelectedIndex = 6; Pump(50);
    RadioButton slaveBtn = null; foreach (var b in navButtons) if ((int)b.Tag == 6) slaveBtn = b;
    K(slaveBtn != null && slaveBtn.Checked && !navButtons[3].Checked && slaveBtn.Text == "Slave", "C2: tabul schimbat din cod → navigarea urmează");
    tabs.SelectedIndex = 0;
    lock (tagsLock) tags.Clear(); RebuildGrid(); SaveAutoList();
  }

  void ShotE6() {
    var sc = Environment.GetEnvironmentVariable("XSCENE") ?? "big";
    lock (tagsLock) { tags.Clear();
      tags.Add(new Tag { Name = "Tensiune L1", Unit = "V", HasValue = true, Value = 230.4, ValueText = "230.4", Time = DateTime.Now });
      tags.Add(new Tag { Name = "Curent L1", Unit = "A", Address = 2, HasValue = true, Value = 12.37, ValueText = "12.37", Time = DateTime.Now });
      tags.Add(new Tag { Name = "Putere activă", Unit = "kW", Address = 4, HasValue = true, Value = 8.41, ValueText = "8.41", Time = DateTime.Now });
      tags.Add(new Tag { Name = "Factor de putere", Address = 6, HasValue = true, Value = 0.97, ValueText = "0.97", Time = DateTime.Now });
      tags.Add(new Tag { Name = "Pompa circulație", Unit = "0=Oprită, 1=Pornită", Address = 8, HasValue = true, Value = 1, ValueText = "1", Time = DateTime.Now });
      tags.Add(new Tag { Name = "Contor energie", Slave = 7, Address = 10, Error = true, Status = "Timeout – nu răspunde", IntervalMs = 60000 }); }
    RebuildGrid();
    if (sc == "grid") { SetColumnVisible(ColInterval, true); foreach (var ci in new[] { ColModicon, ColType, ColOrder, ColRaw }) SetColumnVisible(ci, false); return; }
    foreach (DataGridViewRow r in grid.Rows) r.Selected = true;
    bigDark = sc == "dark";
    var tm = new System.Windows.Forms.Timer { Interval = 500 };
    tm.Tick += (a, b) => { tm.Stop(); bigBounds = new Rectangle(250, 120, 1100, 640); ShowBigDisplay(); };
    tm.Start();
  }

  static IEnumerable<Control> AllControls(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; } }
} }
