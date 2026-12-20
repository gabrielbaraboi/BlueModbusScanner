using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Text; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  // 1.10: aspectul – tabele, butoane, separatoare, fundal alb, temă închisă, scalare, grafic
  const string LOG = "/tmp/claude-0/e9.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XE9");
    if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { RunE9(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } }));
  }
  static IEnumerable<Control> AllControls(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; } }
  static double L(Color c) { return (Math.Max(c.R, Math.Max(c.G, c.B)) + Math.Min(c.R, Math.Min(c.G, c.B))) / 510.0; }

  void RunE9(string mode) {
    if (mode == "unit") { UnitE9(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "dpi") { DpiE9(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "shot") { ShotE9(); return; }
  }

  void UnitE9() {
    WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 900); tabs.SelectedIndex = 0; Pump(300);
    K(!Theme.Dark, "pornire pe tema deschisă");

    // ---------- 1, 5: tabelul ----------
    K(grid.DefaultCellStyle.Font.OriginalFontName == "Segoe UI" && grid.Columns[ColValue].DefaultCellStyle.Font.OriginalFontName == "Consolas" && grid.Columns[ColValue].DefaultCellStyle.Font.Bold
      && grid.Columns[ColValue].DefaultCellStyle.Font.Size >= 11 && grid.Columns[ColRaw].DefaultCellStyle.Font.OriginalFontName == "Consolas",
      "1/5: text normal în tabel (" + grid.DefaultCellStyle.Font.OriginalFontName + "), valoarea Consolas 11 îngroșat, brutul monospațiu");
    K(!grid.EnableHeadersVisualStyles && grid.CellBorderStyle == DataGridViewCellBorderStyle.SingleHorizontal && grid.GridColor.ToArgb() == Theme.GridLine.ToArgb()
      && grid.DefaultCellStyle.SelectionBackColor.ToArgb() == Theme.SelBack.ToArgb(), "1: antet plat, doar linii orizontale fine, selecție albastră deschisă");
    K(grid.RowTemplate.Height >= TextRenderer.MeasureText("Ag", grid.Columns[ColValue].DefaultCellStyle.Font).Height + 8, "1: rânduri mai înalte (" + grid.RowTemplate.Height + " px)");
    K(grid.Columns[ColUnit].DefaultCellStyle.ForeColor.ToArgb() == Color.FromArgb(105, 105, 105).ToArgb(), "5: unitatea în gri");
    bool combos = true; foreach (DataGridViewColumn c in grid.Columns) { var cc = c as DataGridViewComboBoxColumn; if (cc != null && !cc.DisplayStyleForCurrentCellOnly) combos = false; }
    foreach (DataGridViewColumn c in gridSlave.Columns) { var cc = c as DataGridViewComboBoxColumn; if (cc != null && !cc.DisplayStyleForCurrentCellOnly) combos = false; }
    K(combos, "2: săgeata ▾ doar pe celula curentă (Citire / scriere și Slave)");

    // ---------- 3: starea rândului ----------
    var ok = new Tag { Name = "OK", Slave = 1, Address = 0, Type = DataType.UInt16, HasValue = true, Value = 5, ValueText = "5", Status = "OK", Time = DateTime.Now };
    var bad = new Tag { Name = "Mort", Slave = 9, Address = 0, Type = DataType.UInt16, Error = true, Status = "Timeout – nu răspunde" };
    var pz = new Tag { Name = "Pauză", Slave = 1, Address = 2, Type = DataType.UInt16, Paused = true };
    lock (tagsLock) { tags.Clear(); tags.Add(ok); tags.Add(bad); tags.Add(pz); }
    RebuildGrid(); RefreshGrid(); Pump(200);
    K(grid.Rows[1].DefaultCellStyle.BackColor.IsEmpty || grid.Rows[1].DefaultCellStyle.BackColor.ToArgb() == Theme.Work.ToArgb(), "3: rândul cu eroare nu mai e roz");
    K(RowStateColor(ok) == Theme.StatusOk && RowStateColor(bad) == Theme.StatusErr && RowStateColor(pz) == Theme.StatusOff, "3: punct verde / roșu / gri după stare");
    grid.ClearSelection(); grid.CurrentCell = null; Pump(100);
    var bmp = new Bitmap(grid.Width, grid.Height); grid.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
    var rr = grid.GetRowDisplayRectangle(1, false); var px = bmp.GetPixel(rr.Left + 1, rr.Top + rr.Height / 2);
    var stc = grid.GetCellDisplayRectangle(ColStatus, 1, false); bool redDot = false;
    for (int x = stc.Left + 4; x < stc.Left + 20; x++) { var c = bmp.GetPixel(x, stc.Top + stc.Height / 2); if (c.R > 180 && c.G < 120) redDot = true; }
    bmp.Dispose();
    K(px.R > 180 && px.G < 120, "3: bară roșie în stânga rândului cu eroare (" + px.Name + ")");
    K(redDot, "3: punct roșu în coloana Stare");

    // ---------- 4: acțiunea principală ----------
    K(btnPoll.FlatStyle == FlatStyle.Flat && (btnPoll.Enabled ? btnPoll.BackColor.ToArgb() == Theme.Go.ToArgb() : btnPoll.BackColor.ToArgb() == Theme.ButtonBack.ToArgb()), "4: „Pornește citirea” verde (când e activ)");
    K(btnConnect.BackColor.ToArgb() == Theme.Blue.ToArgb() && btnConnect.ForeColor == Color.Black, "4: „Conectează” cyan, text negru");
    var mem = new SlaveMemory(); var sl = new ModbusSlave(mem); sl.Units[1] = true; sl.StartTcp(5551, false);
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "127.0.0.1"; nTcpPort.Value = 5551; nTimeout.Value = 200;
    ToggleConnect(); Wait(() => Connected, 3000); Pump(200);
    K(btnConnect.Text.Contains("Deconectează") && btnConnect.BackColor.ToArgb() == Theme.ButtonBack.ToArgb(), "4: „Deconectează” e buton obișnuit");
    K(btnPoll.Enabled && btnPoll.BackColor.ToArgb() == Theme.Go.ToArgb() && btnPoll.ForeColor == Color.Black, "4: conectat → „Pornește citirea” verde, text negru");
    StartPolling(); Pump(400);
    K(btnPoll.Text.Contains("Oprește") && btnPoll.BackColor.ToArgb() == Theme.ButtonBack.ToArgb(), "4: „Oprește citirea” e buton obișnuit");
    StopPolling(); Pump(200);
    bool flat = true; string notFlat = "";
    foreach (Control c in AllControls(this)) { var b = c as Button; if (b != null && b.Visible && b.FlatStyle != FlatStyle.Flat) { flat = false; notFlat = b.Text; } }
    K(flat, "4: toate butoanele sunt plate, cu chenar subțire" + (flat ? "" : " – nu: " + notFlat));

    // ---------- 6: separatoare ----------
    var bar = btnPoll.Parent; var order = new List<string>();
    foreach (Control c in bar.Controls) order.Add(c is Panel && (string)c.Tag == "separator" ? "|" : c.Text.Trim());
    string seq = string.Join(" ", order.ToArray());
    int s1 = order.IndexOf("|");
    K(toolbarSeparators.Count == 4 && order[order.IndexOf("|") - 1].Contains("O dată") && order[order.LastIndexOf("|") + 1].StartsWith("Import"), "6: patru separatoare: citire | rânduri | listă | import / export");

    // ---------- 7: fundal alb ----------
    bool white = true; foreach (TabPage p in tabs.TabPages) if (p.BackColor.ToArgb() != Color.White.ToArgb()) white = false;
    K(white && connHost.BackColor.ToArgb() != Color.White.ToArgb(), "7: paginile albe, bara de sus gri");
    K(tabs.Region != null, "7: chenarul TabControl-ului nu se vede (doar pagina)");

    // ---------- 8: tema închisă scoasă (1.10.2) ----------
    bool themeBtn = false; foreach (Control c in AllControls(nav)) if (c is Button && (c.Text == "◐" || c.Text == "☾" || c.Text == "☀")) themeBtn = true;
    K(!themeBtn && btnNavHelp.Parent == navRight, "8: navigarea nu mai are butonul de temă; „?” rămâne");
    var tmp = "/tmp/claude-0/e9_setari.txt"; File.WriteAllText(tmp, "ui.dark=1\n");
    Theme.EarlyInit(tmp);
    K(!Theme.Dark && BackColor.ToArgb() == SystemColors.Control.ToArgb() && tabs.TabPages[0].BackColor.ToArgb() == Color.White.ToArgb(), "8: o setare veche ui.dark=1 e ignorată – programul rămâne pe tema deschisă");
    var d = new Dictionary<string, string>(); SaveLookSettings(d);
    K(!d.ContainsKey("ui.dark"), "8: setările nu mai scriu ui.dark");
    bool allLight = true; foreach (var g2 in new[] { grid, gridSlave, gridRs, gridScan }) foreach (DataGridViewColumn c in g2.Columns) { var b2 = c.DefaultCellStyle.BackColor; if (!b2.IsEmpty && L(b2) < 0.5) allLight = false; }
    K(allLight, "8: nicio coloană închisă în tabelele Citire, Slave, Registre, Dispozitive");

    // ---------- 1.11: cromatica BlueNote ----------
    K(Theme.BrandCyan.ToArgb() == Color.FromArgb(0x00, 0xb6, 0xed).ToArgb() && Theme.BrandGreen.ToArgb() == Color.FromArgb(0x95, 0xc1, 0x1e).ToArgb() && Theme.BrandRed.ToArgb() == Color.FromArgb(0xe3, 0x04, 0x13).ToArgb(),
      "BN: culorile din cromatica BlueNote (#00b6ed, #95c11e, #e30413)");
    K(Theme.Blue.ToArgb() == Theme.BrandCyan.ToArgb() && Theme.Go.ToArgb() == Theme.BrandGreen.ToArgb() && Theme.StatusOk.ToArgb() == Theme.BrandGreen.ToArgb() && Theme.StatusErr.ToArgb() == Theme.BrandRed.ToArgb(),
      "BN: butoanele pline și punctele de stare folosesc cyan / verde / roșu BlueNote");
    K(NavSelBack.ToArgb() == Theme.BrandCyan.ToArgb() && NavGroupActiveBack.ToArgb() == Color.Black.ToArgb(), "BN: tab-ul ales cyan, grupul activ negru");
    K(ChartPanel.ColorFor(0).ToArgb() == Theme.BrandCyan.ToArgb() && ChartPanel.ColorFor(1).ToArgb() == Theme.BrandRed.ToArgb() && ChartPanel.ColorFor(2).ToArgb() == Theme.BrandGreen.ToArgb(), "BN: primele serii din grafic în culorile BlueNote");
    // textul colorat pe alb rămâne citibil (contrast WCAG ≥ 4.5)
    Func<Color, double> lum = c => { Func<int, double> f = v => { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }; return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B); };
    Func<Color, Color, double> cr = (a, b) => { double x = lum(a), y = lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); };
    K(cr(Ui.Accent, Color.White) >= 4.5 && cr(Ui.Ok, Color.White) >= 4.5 && cr(Ui.Err, Color.White) >= 4.5, "BN: valorile / OK / erorile citibile pe alb (" + cr(Ui.Accent, Color.White).ToString("0.0") + " / " + cr(Ui.Ok, Color.White).ToString("0.0") + " / " + cr(Ui.Err, Color.White).ToString("0.0") + ")");
    K(cr(Color.Black, Theme.BrandCyan) >= 4.5 && cr(Color.Black, Theme.BrandGreen) >= 4.5, "BN: textul negru pe cyan / verde citibil");

    // ---------- 10: graficul ----------
    var s0 = new Series { Name = "T" }; s0.Add(DateTime.Now.AddSeconds(-2), 1); s0.Add(DateTime.Now.AddSeconds(-1), 2); s0.Add(DateTime.Now, 3);
    K(IndexAtProbe(s0, DateTime.Now.AddSeconds(-1.1).Ticks) == 1, "10: linia de sub mouse găsește punctul cel mai apropiat");

    Disconnect(); sl.Stop();
    lock (tagsLock) tags.Clear(); RebuildGrid();
  }

  static int IndexAtProbe(Series s, long t) { return (int)typeof(ChartPanel).GetMethod("IndexAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, new object[] { s, t }); }

  // rulat cu BMS_DPI=1.5: mărimile fixe cresc o singură dată
  void DpiE9() {
    K(Math.Abs(Theme.Dpi - 1.5f) < 0.01, "9: scalare 150 % (simulată)");
    K(tbFilter.Width == 345, "9: câmpul de filtru 230 → " + tbFilter.Width + " px");
    K(nInterval.Width >= 112 && nInterval.Width <= 113, "9: „la fiecare” 75 → " + nInterval.Width + " px");
    int logical = int.Parse(GridWidths().Split(',')[ColName]);
    K(Math.Abs(logical * 1.5 - grid.Columns[ColName].Width) <= 2, "9: lățimile salvate sunt „la 100 %” și se înmulțesc la pornire (" + logical + " → " + grid.Columns[ColName].Width + " px)");
    DefaultGridWidths();
    K(grid.Columns[ColName].Width == 270, "9: lățimea implicită a coloanei Nume 180 → " + grid.Columns[ColName].Width + " px");
    int slaveName = gridSlave.Columns[0].Width;
    K(slaveName >= 260, "9: coloana Nume din Slave crește cu scalarea (" + slaveName + " px)");
    // un tab mutat în fereastră separată nu se mai scalează încă o dată
    var t4 = tabs.TabPages[4]; Control inner = null; foreach (Control c in AllControls(t4)) if (c is TextBoxBase || c is Button) { inner = c; break; }
    int w0 = inner.Width;
    var f = DetachTab(4); Pump(400);
    K(inner.Width == w0, "9: Trafic în fereastră separată – nimic nu se scalează de două ori (" + w0 + " / " + inner.Width + " px)");
    f.Close(); Pump(300);
    K(inner.Width == w0, "9: Trafic înapoi – aceleași mărimi");
    int h0 = NavButtonFor(0).Height;
    K(h0 >= TextRenderer.MeasureText("Ag", Font).Height + 14, "9: tab-urile din navigare cu spațiu scalat (" + h0 + " px)");
  }

  void ShotE9() {
    WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 96, 1600, 800);
    var dlg = Environment.GetEnvironmentVariable("XDLG");
    if (dlg == "add") BeginInvoke((Action)(() => AddTags()));
    if (dlg == "about") BeginInvoke((Action)(() => ShowAbout()));
    if (dlg == "menu") BeginInvoke((Action)(() => { lock (tagsLock) { tags.Clear(); tags.Add(new Tag { Name = "Tensiune L1", Slave = 1, Address = 0, Type = DataType.Float32 }); } RebuildGrid(); grid.Rows[0].Selected = true; ShowRowsMenu(btnRows); }));
  }
}}
