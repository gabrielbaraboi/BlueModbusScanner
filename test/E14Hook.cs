using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e14.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  static void Inv(object o, string m) { o.GetType().GetMethod(m, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new[] { typeof(EventArgs) }, null).Invoke(o, new object[] { EventArgs.Empty }); }
  partial void DebugInit() {
    if (Environment.GetEnvironmentVariable("XGLYPH") != null) Glyphs.ForceFont = "DejaVu Sans";
    var mode = Environment.GetEnvironmentVariable("XE14"); if (mode == null) return;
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
  Tag T(string n, int id, int a, string g) { return new Tag { Name = n, Slave = (byte)id, Address = a, Type = DataType.UInt16, Group = g }; }
  string Seen() { var l = new List<string>(); foreach (DataGridViewRow r in grid.Rows) if (r.Visible) { var t = r.Tag as Tag; l.Add(t != null ? t.Name : "[" + ((GroupHead)r.Tag).Title + "]"); } return string.Join(" ", l.ToArray()); }
  void Unit() {
    AutoWizard = false; WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 900); tabs.SelectedIndex = 0; groupMode = 0; Pump(200);
    Conn1x(5574); for (int i = 0; i < 10; i++) Reg(1, i, (ushort)(i + 1));
    var a = T("A", 1, 0, "TG1"); var b = T("B", 2, 1, "TG2"); var c = T("C", 1, 2, "TG1"); var d = T("D", 9, 3, ""); var e = T("E", 2, 4, "TG2"); SetTags(a, b, c, d, e);
    K(Seen() == "A B C D E", "fără grupare: tabelul ca înainte");
    SetGroupMode(1); K(Seen() == "[ID 1] A C [ID 2] B E [ID 9] D", "după slave ID: " + Seen()); SetGroupMode(2); K(Seen() == "[TG1] A C [TG2] B E [Fără grup] D", "după nume, „Fără grup” la sfârșit: " + Seen());
    K(tags[1] == b && tags.Count == 5, "lista de registre nu se schimbă");
    ToggleGroup("TG1"); K(Seen() == "[TG1] [TG2] B E [Fără grup] D", "strâns: " + Seen()); K(VisibleTags().Count == 5, "copierea și exportul cuprind și grupurile strânse");
    tbFilter.Text = "c"; ApplyFilter(); K(Seen() == "[TG1] C", "filtrul găsește și în grupul strâns: " + Seen()); K(lblCycle.Text.Contains("1 din 5"), "numărătoarea fără capete de grup: " + lblCycle.Text); tbFilter.Text = ""; ApplyFilter(); K(Seen() == "[TG1] [TG2] B E [Fără grup] D", "fără filtru, rămâne strâns");
    ReadOnce(); Wait(() => a.HasValue && d.Error, 4000); Pump(500); K(a.Value == 1, "rândurile din grupul strâns se citesc"); K(GroupSummary(BuildGroups(tags.ToArray())[2]).Contains("1 eroare"), "capul spune erorile din grup");
    CollapseAll(true); K(Seen() == "[TG1] [TG2] [Fără grup]", "strânge toate"); CollapseAll(false); K(Seen().Split(' ').Length == 9, "desfă toate (" + Seen() + ")");
    grid.ClearSelection(); grid.CurrentCell = grid.Rows[0].Cells[ColName]; grid.Rows[0].Selected = true; K(SelectedTags().Count == 0, "capul selectat nu e un registru"); DeleteSelected(); K(tags.Count == 5, "Delete pe cap nu șterge nimic");
    K(grid.Rows[0].ReadOnly && !grid.Rows[1].ReadOnly, "capul nu se editează");
    SelectAllVisible(); K(SelectedTags().Count == 5, "Ctrl+A ia doar registrele"); SelectGroup((GroupHead)grid.Rows[3].Tag); K(SelectedTags().Count == 2 && SelectedTags().Contains(b), "selectează grupul");
    grid.ClearSelection(); grid.CurrentCell = grid.Rows[1].Cells[ColName]; grid.Rows[1].Selected = true; ApplyToSelection(ColSlave, "3"); K(a.Slave == 3 && Seen().StartsWith("[TG1] A C"), "editarea merge pe rândul bun"); Undo(); K(a.Slave == 1, "Ctrl+Z");
    grid.Rows[1].Cells[ColGroup].Value = "TG2"; Pump(200); K(Seen() == "[TG2] A B E [TG1] C [Fără grup] D", "schimbat grupul în tabel → rândul se mută: " + Seen()); Undo(); K(a.Group == "TG1", "Ctrl+Z la grup");
    SortBy(ColAddr); SortBy(ColAddr); K(Seen() == "[TG2] E B [TG1] C A [Fără grup] D", "sortarea merge în interiorul grupurilor: " + Seen()); Undo(); Undo(); sortCol = -1;
    ToggleGroup("TG2"); grid.ClearSelection(); foreach (DataGridViewRow r in grid.Rows) if (r.Tag == d) { grid.CurrentCell = r.Cells[ColName]; r.Selected = true; } SetGroupOnSelection("TG2"); K(!IsCollapsed("TG2") && Seen() == "[TG1] A C [TG2] B D E", "rândul mutat într-un grup strâns îl desface: " + Seen()); Undo();
    ToggleGroup("TG1"); SelectRow(c); K(SelectedTag() == c, "„De ce nu merge?” ajunge și la un rând din grup strâns");
    grid.Refresh(); Pump(200); var bmp = new Bitmap(grid.Width, grid.Height); grid.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height)); bmp.Save("/tmp/s12/grp.png");
    DeleteSelected(); K(tags.Count == 4 && SelectedTags().Count == 1, "după ștergere, selecția trece pe un registru"); Undo();
    ToggleGroup("TG1"); ToggleGroup(""); var s = new Dictionary<string, string>(); SaveGroupSettings(s); groupMode = 0; collapsed.Clear(); LoadGroupSettings(s); K(groupMode == 2 && IsCollapsed("") && IsCollapsed("TG1") && !IsCollapsed("TG2"), "grupurile se țin minte la repornire");
    LoadGroupSettings(new Dictionary<string, string>()); groupMode = 0; RebuildGrid(); K(Seen() == "A B C D E", "înapoi fără grupuri");
    // viteză
    var many = new List<Tag>(); for (int i = 0; i < 1000; i++) many.Add(T("R" + i, 1 + i % 20, i, "G" + i % 25)); SetTags(many.ToArray()); var sw = System.Diagnostics.Stopwatch.StartNew(); SetGroupMode(2); long t1 = sw.ElapsedMilliseconds; sw.Restart(); ToggleGroup("G3"); K(t1 < 4000, "1000 de rânduri în 25 de grupuri: " + t1 + " ms, strângere " + sw.ElapsedMilliseconds + " ms");
    groupMode = 0; collapsed.Clear(); Disconnect(); sl.Stop(); SetTags();
  }
  void Shot(string mode) { AutoWizard = false; WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 800); tabs.SelectedIndex = 0; Conn1x(5574); for (int i = 0; i < 10; i++) Reg(1, i, (ushort)(220 + i)); SetColumnVisible(ColSpark, true); SetColumnVisible(ColLimits, true); SetColumnVisible(ColModicon, false); SetColumnVisible(ColRaw, false);
    var l = new List<Tag>(); foreach (var g in new[] { "TG1", "Chiller 2", "Pompe" }) for (int i = 0; i < 4; i++) l.Add(new Tag { Name = new[] { "Tensiune L1", "Curent L1", "Temperatură tur", "Stare" }[i], Unit = new[] { "V", "A", "°C", "" }[i], Slave = (byte)(g == "Pompe" ? 9 : 1), Address = i + (g == "TG1" ? 0 : 4), Type = DataType.UInt16, Group = g, LimHi = i == 1 && g == "TG1" ? 200 : double.NaN }); SetTags(l.ToArray()); SetGroupMode(2); ToggleGroup("Pompe"); StartPolling(); for (int q = 0; q < 14; q++) { Reg(1, q % 8, (ushort)(215 + q * 3 % 17)); Pump(110); } }
} }
