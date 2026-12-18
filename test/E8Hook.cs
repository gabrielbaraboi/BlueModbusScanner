using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Text; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  // 1.9.4: navigarea – UNELTE în dreapta, starea conexiunii, semne de activitate, erori, grupul activ, pictograme,
  // tab-uri în fereastră separată, „?” în loc de „Despre”
  const string LOG = "/tmp/claude-0/e8.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    if (Environment.GetEnvironmentVariable("XGLYPH") != null) Glyphs.ForceFont = "DejaVu Sans";
    var mode = Environment.GetEnvironmentVariable("XE8");
    if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { RunE8(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } }));
  }
  static IEnumerable<Control> AllControls(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; } }
  static Form OpenForm(string title) { foreach (Form f in Application.OpenForms) if (f.Text == title) return f; return null; }
  int SX(Control c) { return c.PointToScreen(Point.Empty).X - PointToScreen(Point.Empty).X; }
  static void Click(Control c) { typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(c, new object[] { EventArgs.Empty }); }

  void RunE8(string mode) {
    if (mode == "unit") { UnitE8(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "shot") { ShotE8(); return; }
  }

  void UnitE8() {
    WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 900); tabs.SelectedIndex = 0; Pump(400);

    // ---------- 1: UNELTE în dreapta ----------
    var tools = navBoxes[4];
    var inTools = new List<int>(); foreach (Control c in tools.Controls) if (c is NavButton) inTools.Add((int)c.Tag);
    K(tools.Parent == navRight && inTools.Count == 2 && inTools[0] == 7 && inTools[1] == 8, "1: UNELTE (Parser, HEX) în partea dreaptă");
    int navRightEdge = SX(nav) + nav.Width, helpRight = SX(btnNavHelp) + btnNavHelp.Width;
    K(Math.Abs(navRightEdge - helpRight) <= 4 && SX(tools) > SX(navBoxes[3]) + navBoxes[3].Width, "1: UNELTE, starea și „?” lipite de marginea din dreapta (" + helpRight + " / " + navRightEdge + ")");
    var diag = new List<int>(); foreach (Control c in navBoxes[2].Controls) if (c is NavButton) diag.Add((int)c.Tag);
    K(diag.Count == 2 && diag[0] == 4 && diag[1] == 5, "1: DIAGNOZĂ = Trafic, Terminal");

    // ---------- 10: „?” în loc de „Despre” ----------
    bool despre = false; foreach (Control c in AllControls(connHost)) if (c is Button && c.Text.Contains("Despre")) despre = true;
    K(btnNavHelp.Text == "?" && !despre, "10: „?” în navigare; bara de sus nu mai are butonul „Despre”");
    K(connHost.Width >= ClientSize.Width - 30, "10: bara de sus are toată lățimea (" + connHost.Width + " din " + ClientSize.Width + " px)");
    bool aboutOpened = false;
    var tm = new System.Windows.Forms.Timer { Interval = 100 };
    tm.Tick += (s, e) => { foreach (Form f in Application.OpenForms) if (f.Text.StartsWith("Despre")) { aboutOpened = true; tm.Stop(); f.Close(); return; } };
    tm.Start(); btnNavHelp.PerformClick(); Pump(400); tm.Stop();
    K(aboutOpened, "10: click pe „?” deschide Despre");

    // ---------- 2: starea conexiunii principale ----------
    UpdateNavStatus();
    K(lblNavStatus.Text.Contains("Neconectat"), "2: neconectat → „" + lblNavStatus.Text + "”");
    var mem = new SlaveMemory(); var sl = new ModbusSlave(mem); sl.Units[1] = true; sl.StartTcp(5541, false);
    lock (tagsLock) { tags.Clear();
      tags.Add(new Tag { Name = "U1", Slave = 1, Address = 0, Type = DataType.UInt16 });
      tags.Add(new Tag { Name = "U2", Slave = 1, Address = 1, Type = DataType.UInt16 });
      tags.Add(new Tag { Name = "Mort", Slave = 9, Address = 0, Type = DataType.UInt16 }); }
    RebuildGrid(); chkSkipDead.Checked = false;
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "127.0.0.1"; nTcpPort.Value = 5541; nTimeout.Value = 200; nInterval.Value = 300;
    ToggleConnect(); Wait(() => Connected, 3000); StartPolling();
    Wait(() => lblNavStatus.Text.Contains("OK"), 4000);
    K(lblNavStatus.Text.StartsWith("● 127.0.0.1:5541") && lblNavStatus.Text.Contains("2 / 3 OK") && navTip.GetToolTip(lblNavStatus).Contains("Comunică"), "2: conectat → „" + lblNavStatus.Text + "”");
    tabs.SelectedTab = terminalPage; Pump(300);
    K(lblNavStatus.Visible && lblNavStatus.Text.Contains("OK") && !connFlow.Visible, "2: pe Terminal (sus bara Terminalului) starea principală se vede în navigare");
    Click(lblNavStatus); Pump(100);
    K(tabs.SelectedIndex == 0, "2: click pe stare → Citire / scriere");

    // ---------- 4: erori pe Citire / scriere ----------
    var b0 = NavButtonFor(0);
    Wait(() => b0.Badge == "1", 3000);
    K(b0.Badge == "1" && b0.BadgeColor == BadgeRed && navTip.GetToolTip(b0).Contains("1 rând nu răspunde"), "4: Citire / scriere arată „1” pe roșu (ID 9 nu răspunde)");

    // ---------- 3: semne de activitate ----------
    tbLogFile.Text = "/tmp/claude-0/e8_log.csv"; if (File.Exists(tbLogFile.Text)) File.Delete(tbLogFile.Text);
    StartLogging(); Pump(400);
    K(NavButtonFor(1).Badge == "" && NavButtonFor(1).BadgeColor == BadgeRed, "3: Grafic – punct roșu cât timp loghează");
    StopLogging(); Pump(400);
    K(NavButtonFor(1).Badge == null, "3: Grafic – punctul dispare la oprirea logării");
    Ui.Select(cbTMode, TermMode.TcpClient); UpdateTermUi(); tbTHost.Text = "127.0.0.1"; nTPort.Value = 5541;
    TermOpen(); Wait(() => termLink != null, 2000); Pump(400);
    K(NavButtonFor(5).Badge == "" && NavButtonFor(5).BadgeColor == BadgeGreen, "3: Terminal – punct verde când e conectat");
    TermClose(); Pump(400);
    K(NavButtonFor(5).Badge == null, "3: Terminal – fără punct după deconectare");
    Ui.Select(cbSMode, SlaveMode.Tcp); UpdateSlaveUi(); nSTcpPort.Value = 5542; tbSUnits.Text = "1";
    StartSlave(); Pump(400);
    K(NavButtonFor(6).Badge == "", "3: Slave pornit – punct verde");
    var cli = new System.Net.Sockets.TcpClient(); cli.Connect("127.0.0.1", 5542);
    Wait(() => NavButtonFor(6).Badge == "1", 2000);
    K(NavButtonFor(6).Badge == "1" && navTip.GetToolTip(NavButtonFor(6)).Contains("1 master conectat"), "3: Slave – „1” = un master conectat");
    cli.Close(); StopSlave(); Pump(400);
    K(NavButtonFor(6).Badge == null, "3: Slave oprit – fără semn");
    scanning = true; pbScan.Maximum = 200; pbScan.Value = 90; UpdateNavBadges();
    K(NavButtonFor(2).Badge == "45%" && NavButtonFor(2).BadgeColor == BadgeAmber, "3: Dispozitive – „45%” cât caută");
    scanning = false; pbScan.Value = 0; UpdateNavBadges();
    K(NavButtonFor(2).Badge == null, "3: Dispozitive – fără semn după căutare");
    scan = new RegScanner(); pbRs.Maximum = 4; pbRs.Value = 1; UpdateNavBadges();
    K(NavButtonFor(3).Badge == "25%", "3: Registre – „25%” cât caută");
    scan = null; UpdateNavBadges();
    // lățimea tab-urilor nu se schimbă când apare / dispare un semn
    var w0 = new List<int>(); foreach (var b in navButtons) w0.Add(b.Width);
    SetNavBadge(0, "123", BadgeRed, "x"); SetNavBadge(3, "100%", BadgeAmber, "x"); Pump(50);
    bool same = true; for (int i = 0; i < navButtons.Count; i++) if (navButtons[i].Width != w0[i]) same = false;
    K(same, "3: semnele au loc rezervat: lățimile tab-urilor rămân aceleași");
    UpdateNavBadges();

    // ---------- 5: grupul tab-ului deschis ----------
    tabs.SelectedIndex = 7; Pump(100);
    K(navActiveGroup == 4 && navGroupLabels[4].BackColor == NavGroupActiveBack && navGroupLabels[4].ForeColor == Color.White && navGroupLabels[0].BackColor == NavGroupBack, "5: pe Parser, grupul UNELTE e evidențiat, celelalte nu");
    tabs.SelectedIndex = 0; Pump(100);
    K(navActiveGroup == 0 && navGroupLabels[0].BackColor == NavGroupActiveBack && navGroupLabels[4].BackColor == NavGroupBack, "5: pe Citire / scriere, grupul LUCRU e evidențiat");

    // ---------- pictograme ----------
    var gl = new List<char>(); foreach (NavButton b in navButtons) if (b.Glyph != '\0' && !gl.Contains(b.Glyph)) gl.Add(b.Glyph);
    K(gl.Count == 9, "Pictograme: fiecare tab are pictograma lui (" + gl.Count + " diferite)" + (Glyphs.Available ? "" : " – fontul de pictograme lipsește aici, tab-urile rămân doar cu text"));

    // ---------- 9: tab în fereastră separată ----------
    var trafficPage = tabs.TabPages[4]; var content = trafficPage.Controls[0];
    var f4 = DetachTab(4); Pump(400);
    K(f4 != null && f4.Visible && f4.Text.EndsWith("Trafic") && content.FindForm() == f4, "9: Trafic mutat în fereastra „" + (f4 == null ? "" : f4.Text) + "”");
    K(trafficPage.Controls.Count == 1 && detachPlaceholders.ContainsKey(4) && NavButtonFor(4).Detached, "9: în fereastra principală rămâne „Trafic e într-o fereastră separată”");
    NavButtonFor(4).Checked = true; Pump(300);
    K(tabs.SelectedIndex == 4, "9: click pe Trafic în navigare → arată fereastra separată (tab-ul arată mesajul)");
    var d = new Dictionary<string, string>(); SaveNavSettings(d);
    K(d["nav.detached"] == "4", "9: setările țin minte fereastra separată: nav.detached=" + d["nav.detached"]);
    poller.ResetStats(); Pump(700);
    K(poller.Running && f4.Visible, "9: citirea continuă cu Trafic în fereastră separată");
    f4.Close(); Pump(400);
    K(content.FindForm() == this && trafficPage.Controls.Contains(content) && !detachPlaceholders.ContainsKey(4) && !NavButtonFor(4).Detached, "9: la închiderea ferestrei, Trafic revine în tab");
    var f5 = DetachTab(5); Pump(400);
    K(termConnRow.FindForm() == f5 && termConnRow.Visible && cbTMode.FindForm() == f5, "9: Terminal în fereastră separată – conexiunea lui merge cu el, sus");
    tabs.SelectedIndex = 5; Pump(300);
    K(connFlow.Visible && connHost.Visible, "9: în fereastra principală, pe tab-ul Terminal, sus rămâne conexiunea principală");
    f5.Close(); Pump(400);
    tabs.SelectedIndex = 5; Pump(300);
    K(termConnRow.Parent == connHost && termConnRow.Visible && !connFlow.Visible, "9: Terminal înapoi – bara lui revine sus în fereastra principală");
    tabs.SelectedIndex = 0; Pump(200);
    LoadNavSettings(new Dictionary<string, string> { { "nav.detached", "4,7" }, { "nav.bounds.4", "100,100,820,520" }, { "nav.bounds.7", "-9000,-9000,800,500" } });
    RestoreDetached(); Pump(500);
    K(IsDetached(4) && IsDetached(7) && detachedForms[4].Width == 820, "9: la pornire se redeschid ferestrele separate (Trafic, Parser), cu mărimea salvată");
    K(OnSomeScreen(detachedForms[7].Bounds), "9: o fereastră salvată pe un monitor care nu mai există se deschide pe ecran");
    CloseDetachedWindows(); Pump(400);
    K(detachedForms.Count == 0 && !NavButtonFor(4).Detached && !NavButtonFor(7).Detached, "9: la închiderea programului ferestrele separate se închid, tab-urile revin");
    K(!IsDetachable0(), "9: Citire / scriere rămâne mereu în fereastra principală");

    StopPolling(); Pump(300); UpdateNavStatus();
    K(lblNavStatus.Text.Substring(2).StartsWith("127.0.0.1:5541") && lblNavStatus.Text.EndsWith("citirea oprită") && lblNavStatus.Width <= 340
      && SX(btnNavHelp) + btnNavHelp.Width <= SX(nav) + nav.Width, "2: conectat, citirea oprită → „" + lblNavStatus.Text + "”, încape cu „?” lângă (" + lblNavStatus.Width + " px)");
    Disconnect(); sl.Stop();
    chkSkipDead.Checked = true;   // setările rămân între rulări: lăsăm opțiunea cum e implicit
  }

  void ChartScene() {
    StopPolling(); Pump(300);
    chart.Series.Clear(); chart.Window = TimeSpan.FromMinutes(1);
    var now = DateTime.Now; var names = new[] { "Tensiune L1 (V)", "Tensiune L2 (V)", "Curent L1 (A)" };
    for (int j = 0; j < 3; j++) {
      var s = new Series { Name = names[j], Color = ChartPanel.ColorFor(j) };
      for (int i = 0; i < 240; i++) { double x = i / 240.0; s.Add(now.AddSeconds(-60 + i * 0.25), j < 2 ? 228 + j * 3 + 2.5 * Math.Sin(x * 9 + j) : 215 + 8 * Math.Sin(x * 5) + 3 * x); }
      chart.Series.Add(s);
    }
    chart.SetPaused(true);
    typeof(ChartPanel).GetField("mouseX", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(chart, (int)(chart.Width * 0.55));
    chart.Invalidate();
  }

  bool IsDetachable0() { return DetachTab(0) != null; }

  void ShotE8() {
    WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 96, int.Parse(Environment.GetEnvironmentVariable("XW") ?? "1300"), 780);
    var mem = new SlaveMemory(); var sl = new ModbusSlave(mem); sl.Units[1] = true; sl.StartTcp(5543, false);
    lock (tagsLock) { tags.Clear(); tags.Add(new Tag { Name = "U1", Slave = 1, Address = 0, Type = DataType.UInt16 }); tags.Add(new Tag { Name = "Mort", Slave = 9, Address = 0, Type = DataType.UInt16 }); tags.Add(new Tag { Name = "Mort 2", Slave = 9, Address = 1, Type = DataType.UInt16 }); }
    RebuildGrid(); chkSkipDead.Checked = false;
    Ui.Select(cbConn, Conn.Tcp); UpdateConnUi(); tbHost.Text = "127.0.0.1"; nTcpPort.Value = 5543; nTimeout.Value = 200; nInterval.Value = 300;
    ToggleConnect(); Wait(() => Connected, 3000); StartPolling();
    Ui.Select(cbSMode, SlaveMode.Tcp); UpdateSlaveUi(); nSTcpPort.Value = 5544; tbSUnits.Text = "1"; StartSlave();
    scanning = true; pbScan.Maximum = 100; pbScan.Value = 62;
    tabs.SelectedIndex = int.Parse(Environment.GetEnvironmentVariable("XTAB") ?? "3");
    RemeasureNav();
    if ((Environment.GetEnvironmentVariable("XDARK") != null) != Theme.Dark) ToggleTheme();
    if (tabs.SelectedIndex == 1) ChartScene();
    Pump(1500);
  }
}}
