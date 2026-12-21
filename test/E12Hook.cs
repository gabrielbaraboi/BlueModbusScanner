using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e12.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  static void Inv(object o, string m) { o.GetType().GetMethod(m, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new[] { typeof(EventArgs) }, null).Invoke(o, new object[] { EventArgs.Empty }); }
  partial void DebugInit() {
    if (Environment.GetEnvironmentVariable("XGLYPH") != null) Glyphs.ForceFont = "DejaVu Sans";
    var mode = Environment.GetEnvironmentVariable("XE12"); if (mode == null) return;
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
  void Fake() {
    var u = new Tag { Name = "Tensiune", Slave = 1, Address = 0, Type = DataType.UInt16, Unit = "V", Chart = true }; var i = new Tag { Name = "Curent", Slave = 1, Address = 1, Type = DataType.UInt16, Unit = "A", Chart = true }; var p = new Tag { Name = "Tensiune L2", Slave = 1, Address = 2, Type = DataType.UInt16, Unit = "V", Chart = true };
    SetTags(u, i, p); var now = DateTime.Now;
    for (int s = -600; s <= 0; s++) { seriesByTag[u].Add(now.AddSeconds(s), 230 + 3 * Math.Sin(s / 20.0)); seriesByTag[i].Add(now.AddSeconds(s), 8 + 4 * Math.Sin(s / 35.0)); seriesByTag[p].Add(now.AddSeconds(s), 228 + 2 * Math.Cos(s / 15.0)); }
  }
  void Unit() {
    WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 900); tabs.SelectedIndex = 1; cbWindow.SelectedIndex = 1; Fake(); chart.Refresh(); Pump(300);
    var ord = new List<string>(); var cs = new List<DataGridViewColumn>(); foreach (DataGridViewColumn c in grid.Columns) cs.Add(c); cs.Sort((m1, m2) => m1.DisplayIndex.CompareTo(m2.DisplayIndex)); foreach (var c in cs) ord.Add(c.HeaderText);
    var os = string.Join("|", ord.ToArray()); K((os.Contains("Nume|Grup|Slave") || os.Contains("Nume|Slave|Grup")) && os.IndexOf("Praguri") > os.IndexOf("Unitate") && os.IndexOf("Praguri") < os.IndexOf("Brut") && os.IndexOf("Evoluție") > os.IndexOf("Unitate") && os.IndexOf("Evoluție") < os.IndexOf("Brut"), "ordinea coloanelor noi: " + os);
    K(chart.Live && !btnLive.Enabled && !chart.TwoAxes, "D4: pornește live, o axă");
    long end = chart.ViewEnd; var pl = (Rectangle)typeof(ChartPanel).GetField("lastPlot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(chart);
    int x = pl.Left + pl.Width / 2; long tMouse = chart.ViewEnd - chart.ViewWindow.Ticks / 2; chart.ZoomAt(x, 0.5);
    K(Math.Abs(chart.ViewWindow.TotalSeconds - 30) < 0.1 && Math.Abs((chart.ViewEnd - chart.ViewWindow.Ticks / 2) - tMouse) < TimeSpan.TicksPerSecond && btnLive.Enabled, "D4: zoom 2× cu momentul de sub mouse pe loc");
    long e1 = chart.ViewEnd; Pump(700); K(chart.ViewEnd == e1, "D4: mărit = nu mai fuge");
    chart.PanTo(e1 - 100 * TimeSpan.TicksPerSecond); K(Math.Abs((e1 - chart.ViewEnd) / TimeSpan.TicksPerSecond - 100) < 1, "D4: derulare înapoi");
    chart.PanTo(DateTime.Now.Ticks + 1000 * TimeSpan.TicksPerSecond); Pump(50); long d1 = chart.ViewEnd; Pump(300); K(chart.ViewEnd > d1, "D4: derulat până la capăt → curge din nou");
    chart.PanTo(DateTime.Now.AddDays(-3).Ticks); K(chart.ViewEnd > DateTime.Now.AddMinutes(-11).Ticks, "D4: nu te pierzi înainte de primele valori");
    for (int q = 0; q < 60; q++) chart.ZoomAt(x, 0.5); K(chart.ViewWindow.TotalSeconds >= 2, "D4: limita de jos 2 s"); for (int q = 0; q < 60; q++) chart.ZoomAt(x, 2); K(chart.ViewWindow.TotalHours <= 12, "D4: limita de sus 12 h");
    btnLive.PerformClick(); K(chart.Live && chart.ViewWindow.TotalSeconds == 60, "D4: Înapoi la live"); chart.ZoomAt(x, 0.5); cbWindow.SelectedIndex = 2; K(chart.Live && chart.ViewWindow.TotalSeconds == 300, "D4: altă fereastră din listă → live"); cbWindow.SelectedIndex = 1;
    AxesByUnit(); K(chart.TwoAxes && !tags[0].ChartRight && tags[1].ChartRight && !tags[2].ChartRight, "D4: V în stânga, A în dreapta"); chart.Refresh();
    AxesByUnit(); K(!chart.TwoAxes, "D4: încă un click → o axă"); Undo(); K(chart.TwoAxes, "D4: Ctrl+Z aduce axele înapoi");
    var hits = (List<KeyValuePair<Rectangle, Series>>)typeof(ChartPanel).GetField("legendHits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(chart); chart.Refresh(); Pump(200); K(hits.Count == 3, "D4: legenda se poate apăsa");
    var c0 = hits[2].Key; typeof(ChartPanel).GetMethod("OnMouseDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(chart, new object[] { new MouseEventArgs(MouseButtons.Left, 1, c0.X + 3, c0.Y + 3, 0) }); K(tags[2].ChartRight, "D4: click în legendă mută seria");
    foreach (var t in tags) t.ChartRight = true; SyncChartSeries(); K(!chart.TwoAxes, "D4: toate în dreapta = tot o axă"); chart.Refresh(); foreach (var t in tags) t.ChartRight = false; SyncChartSeries();
    AxesByUnit(); using (var b = chart.ToImage("Titlu")) { b.Save("/tmp/s12/img.png"); int col = 0; for (int q = 0; q < b.Width; q += 3) for (int w = 40; w < b.Height; w += 3) { var px = b.GetPixel(q, w); if (px.B > 200 && px.R < 60) col++; } K(b.Width >= 900 && col > 50, "F7: imaginea are seriile desenate (" + b.Width + "×" + b.Height + ")"); }
    K(ChartTitle().Contains(DateTime.Now.ToString("dd.MM.yyyy")), "F7: titlul cu intervalul de timp");
    // D2
    var sp = SparkPoints(new double[] { 1, 3, 2 }, new RectangleF(0, 0, 100, 20)); K(sp.Length == 3 && sp[0].Y == 20 && sp[1].Y == 0 && sp[2].X == 100 && SparkPoints(new double[] { 5, 5 }, new RectangleF(0, 0, 10, 20))[0].Y == 10 && SparkPoints(new double[] { 5 }, new RectangleF()).Length == 0, "D2: punctele mini-graficului");
    tabs.SelectedIndex = 0; Conn1x(5572); var a = new Tag { Name = "A", Slave = 1, Address = 0, Type = DataType.UInt16 }; SetTags(a); SetColumnVisible(ColSpark, true); StartPolling(); for (int q = 0; q < 12; q++) { Reg(1, 0, (ushort)(q * q)); Pump(110); }
    K(a.Spark.Count > 5 && a.Spark.Count <= 60, "D2: ține ultimele valori (" + a.Spark.Count + ")"); for (int q = 0; q < 80; q++) TrackLimits(new[] { a }, DateTime.Now); K(a.Spark.Count == 60, "D2: maxim 60");
    var bmp = new Bitmap(grid.Width, grid.Height); grid.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height)); var rc = grid.GetCellDisplayRectangle(ColSpark, 0, true); int hit2 = 0; for (int q = rc.Left; q < rc.Right; q++) for (int w = rc.Top; w < rc.Bottom; w++) { var px = bmp.GetPixel(q, w); if (px.R < 80 && px.B > 120) hit2++; } K(hit2 > 10, "D2: se desenează în tabel");
    StopPolling(); SetColumnVisible(ColSpark, false); Disconnect(); sl.Stop(); SetTags();
  }
  void Shot(string mode) { WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 800); tabs.SelectedIndex = 1; cbWindow.SelectedIndex = 2; Fake(); AxesByUnit(); }
} }
