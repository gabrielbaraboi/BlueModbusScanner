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
    K(btnConnect.BackColor.ToArgb() == Theme.Blue.ToArgb() && btnConnect.ForeColor == Color.White, "4: „Conectează” albastru");
    var mem = new SlaveMemory(); var sl = new ModbusSlave(mem); sl.Units[1] = true; sl.StartTcp(5551, false);
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "127.0.0.1"; nTcpPort.Value = 5551; nTimeout.Value = 200;
    ToggleConnect(); Wait(() => Connected, 3000); Pump(200);
    K(btnConnect.Text.Contains("Deconectează") && btnConnect.BackColor.ToArgb() == Theme.ButtonBack.ToArgb(), "4: „Deconectează” e buton obișnuit");
    K(btnPoll.Enabled && btnPoll.BackColor.ToArgb() == Theme.Go.ToArgb() && btnPoll.ForeColor == Color.White, "4: conectat → „Pornește citirea” verde, text alb");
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

    // ---------- 8: tema închisă ----------
    var lblBefore = lblReadOpts.ForeColor; var tbBefore = tbFilter.BackColor;
    var colBefore = new List<int>(); foreach (DataGridViewColumn c in grid.Columns) { colBefore.Add(c.DefaultCellStyle.BackColor.ToArgb()); colBefore.Add(c.DefaultCellStyle.ForeColor.ToArgb()); }
    ToggleTheme(); Pump(400);
    K(Theme.Dark && L(BackColor) < 0.25 && L(tabs.TabPages[0].BackColor) < 0.2 && L(ForeColor) > 0.8, "8: tema închisă – fereastra și paginile închise, textul deschis");
    K(L(grid.DefaultCellStyle.BackColor) < 0.2 && L(grid.DefaultCellStyle.ForeColor) > 0.8 && L(grid.ColumnHeadersDefaultCellStyle.BackColor) < 0.25, "8: tabelul închis, text deschis");
    K(L(tbFilter.BackColor) < 0.3 && L(tbFilter.ForeColor) > 0.8, "8: câmpurile de text închise");
    K(L(Ui.Err) > 0.6 && Ui.Err.R > Ui.Err.G && L(Ui.Ok) > 0.6 && Ui.Ok.G > Ui.Ok.R && L(Ui.Muted) > 0.5, "8: culorile de stare mai deschise, aceeași nuanță (roșu " + Ui.Err.Name + ", verde " + Ui.Ok.Name + ")");
    K(L(lblReadOpts.ForeColor) > 0.5, "8: textele gri devin gri deschis");
    K(btnConnect.BackColor.ToArgb() == Theme.ButtonBack.ToArgb() && L(btnConnect.BackColor) < 0.3 && L(btnConnect.ForeColor) > 0.8, "8: butoanele închise cu text deschis");
    K(ToolStripManager.Renderer.GetType().Name == "DarkRenderer", "8: meniurile închise");
    K(NavButtonFor(1).BackColor.ToArgb() == Theme.Work.ToArgb() && navBoxes[0].BackColor.ToArgb() == Theme.Work.ToArgb(), "8: navigarea închisă");
    var d = new Dictionary<string, string>(); SaveLookSettings(d);
    K(d["ui.dark"] == "1", "8: tema se ține minte (ui.dark=1)");
    // o fereastră deschisă pe tema închisă
    bool dlgDark = false;
    var tm = new System.Windows.Forms.Timer { Interval = 150 };
    tm.Tick += (s, e) => { foreach (Form f in Application.OpenForms) if (f is AddDialog) { dlgDark = L(f.BackColor) < 0.25 && L(f.ForeColor) > 0.8; tm.Stop(); f.Close(); return; } };
    tm.Start(); AddTags(); tm.Stop();
    K(dlgDark, "8: fereastra Adaugă se deschide pe tema închisă");
    ToggleTheme(); Pump(400);
    K(!Theme.Dark && BackColor.ToArgb() == SystemColors.Control.ToArgb() && tabs.TabPages[0].BackColor.ToArgb() == Color.White.ToArgb() && tbFilter.BackColor.ToArgb() == tbBefore.ToArgb()
      && lblReadOpts.ForeColor.ToArgb() == lblBefore.ToArgb() && grid.DefaultCellStyle.BackColor.ToArgb() == Color.White.ToArgb(), "8: înapoi pe tema deschisă – culorile exact ca înainte");
    K(btnConnect.BackColor.ToArgb() == Theme.ButtonBack.ToArgb() && btnConnect.BackColor.ToArgb() == Color.White.ToArgb(), "8: butoanele revin albe");
    // 1.10.1: coloanele cu fundal propriu (Valoare, Brut, Ora, Stare) rămâneau închise după revenire
    for (int round = 0; round < 2; round++) {
      ToggleTheme(); Pump(200); ToggleTheme(); Pump(200);
      var colAfter = new List<int>(); foreach (DataGridViewColumn c in grid.Columns) { colAfter.Add(c.DefaultCellStyle.BackColor.ToArgb()); colAfter.Add(c.DefaultCellStyle.ForeColor.ToArgb()); }
      bool same = colAfter.Count == colBefore.Count; for (int i = 0; same && i < colAfter.Count; i++) if (colAfter[i] != colBefore[i]) same = false;
      K(same, "8: după închis → deschis (de " + (round + 2) + " ori), toate coloanele au culorile de la început (Valoare: " + Color.FromArgb(grid.Columns[ColValue].DefaultCellStyle.BackColor.ToArgb()).Name + ")");
    }
    bool allLight = true; foreach (var g2 in new[] { grid, gridSlave, gridRs, gridScan }) foreach (DataGridViewColumn c in g2.Columns) { var b = c.DefaultCellStyle.BackColor; if (!b.IsEmpty && L(b) < 0.5) allLight = false; }
    K(allLight, "8: nicio coloană închisă în tabelele Citire, Slave, Registre, Dispozitive pe tema deschisă");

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
    if ((Environment.GetEnvironmentVariable("XDARK") != null) != Theme.Dark) ToggleTheme();
    var dlg = Environment.GetEnvironmentVariable("XDLG");
    if (dlg == "add") BeginInvoke((Action)(() => AddTags()));
    if (dlg == "about") BeginInvoke((Action)(() => ShowAbout()));
    if (dlg == "menu") BeginInvoke((Action)(() => { lock (tagsLock) { tags.Clear(); tags.Add(new Tag { Name = "Tensiune L1", Slave = 1, Address = 0, Type = DataType.Float32 }); } RebuildGrid(); grid.Rows[0].Selected = true; ShowRowsMenu(btnRows); }));
  }
}}
