using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Text; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  // 1.9.1: așezarea – fără spații goale, navigarea și zona de lucru în același loc pe toate tab-urile
  const string LOG = "/tmp/claude-0/e7.log";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XE7");
    if (mode == null) return;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { RunE7(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } }));
  }
  static IEnumerable<Control> AllControls(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; } }

  void RunE7(string mode) {
    if (mode == "unit") { UnitE7(); BeginInvoke((Action)(() => Close())); return; }
    if (mode == "shot") { WindowState = FormWindowState.Normal; Bounds = new Rectangle(196, 96, 1200, 780); tabs.SelectedIndex = int.Parse(Environment.GetEnvironmentVariable("XTAB") ?? "0"); Pump(800); return; }
  }

  int ScreenY(Control c) { return c.PointToScreen(Point.Empty).Y - PointToScreen(Point.Empty).Y; }

  // poziția navigării, a zonei de lucru și înălțimea ei pe fiecare tab
  string Positions(out bool same) {
    var sb = new StringBuilder(); int y0 = -1, t0 = -1, h0 = -1; same = true;
    for (int i = 0; i < tabs.TabPages.Count; i++) {
      tabs.SelectedIndex = i; Pump(150);
      int y = ScreenY(nav), ty = ScreenY(tabs), th = tabs.Height;
      if (i == 0) { y0 = y; t0 = ty; h0 = th; }
      else if (y != y0 || ty != t0 || th != h0) same = false;
      sb.Append(i).Append(':').Append(y).Append('/').Append(ty).Append('/').Append(th).Append(' ');
    }
    tabs.SelectedIndex = 0; Pump(150);
    return sb.ToString();
  }

  void UnitE7() {
    // ---------- mecanismul: măsurată cu lățime aproape 0, bara NU mai cere înălțimea a 10 rânduri ----------
    var host = new TableLayoutPanel { ColumnCount = 1, RowCount = 1, Size = new Size(900, 200) };
    host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
    var wf = new WrapFlow { Dock = DockStyle.Fill, Margin = new Padding(0) };
    var plain = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
    for (int i = 0; i < 8; i++) { wf.Controls.Add(new Button { Text = "Buton " + i, Width = 90 }); plain.Controls.Add(new Button { Text = "Buton " + i, Width = 90 }); }
    host.Controls.Add(wf, 0, 0); Controls.Add(host); host.SendToBack(); host.PerformLayout(); Pump(100);
    int one = wf.GetPreferredSize(new Size(900, 0)).Height;
    int tiny = wf.GetPreferredSize(new Size(1, 0)).Height;
    int plainTiny = plain.GetPreferredSize(new Size(1, 0)).Height;
    K(tiny == one && one < 45, "Bara măsurată cu lățime 1 px: " + tiny + " px, ca pe lățimea reală (" + one + " px) – un singur rând");
    K(plainTiny > 3 * one, "(control: un FlowLayoutPanel obișnuit cere " + plainTiny + " px în același caz – de aici spațiul gol)");
    host.Width = 300; host.PerformLayout(); Pump(200);
    int narrow = wf.GetPreferredSize(new Size(1, 0)).Height;
    K(narrow > one && narrow <= 4 * one, "Pe 300 px bara trece pe mai multe rânduri: " + narrow + " px");
    Controls.Remove(host); host.Dispose();

    // ---------- fereastră mare: aceleași poziții pe toate tab-urile ----------
    WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1500, 900); Pump(400);
    bool same; var pos = Positions(out same);
    K(same, "1500 px: navigarea / zona de lucru / înălțimea ei identice pe toate tab-urile – " + pos);
    tabs.SelectedIndex = 0; Pump(150);
    int gapNav = ScreenY(nav) - (ScreenY(connFlow) + connFlow.Height);
    K(gapNav >= 0 && gapNav <= 14, "Între bara Conexiune și navigare: " + gapNav + " px");
    var bars = grid.Parent.Controls; Control top = null;
    foreach (Control c in grid.Parent.Controls) if (c != grid && c.Visible && c.Bottom <= grid.Top + 1 && (top == null || c.Bottom > top.Bottom)) top = c;
    int gapGrid = top == null ? -1 : grid.Top - top.Bottom;
    K(gapGrid >= 0 && gapGrid <= 14, "Între bara cu filtrul și tabel: " + gapGrid + " px");
    int compactH = 0, fullH = connFlow.Height + connFlow.Margin.Vertical;
    tabs.SelectedIndex = 5; Pump(200); compactH = connCompact.Height + connCompact.Margin.Vertical;
    K(compactH == fullH, "Bara strânsă (Terminal) are aceeași înălțime ca bara întreagă: " + compactH + " / " + fullH + " px");
    tabs.SelectedIndex = 0; Pump(150);

    // ---------- fereastră îngustă: bara Conexiune pe două rânduri, tot aceleași poziții ----------
    Bounds = new Rectangle(0, 0, 760, 800); Pump(500);
    tabs.SelectedIndex = 0; Pump(200);
    int fullNarrow = connFlow.Height;
    K(fullNarrow > 40, "760 px: bara Conexiune pe mai multe rânduri (" + fullNarrow + " px), fără spațiu gol în plus");
    pos = Positions(out same);
    K(same, "760 px: aceleași poziții pe toate tab-urile – " + pos);
    gapNav = ScreenY(nav) - (ScreenY(connFlow) + connFlow.Height);
    K(gapNav >= 0 && gapNav <= 14, "760 px: între bara Conexiune și navigare " + gapNav + " px");

    // înapoi la lățime mare: înălțimea scade la loc
    Bounds = new Rectangle(0, 0, 1500, 900); Pump(500);
    tabs.SelectedIndex = 0; Pump(200);
    K(connFlow.Height < fullNarrow, "Fereastra lărgită din nou: bara Conexiune revine pe un rând (" + connFlow.Height + " px)");
    pos = Positions(out same);
    K(same, "1500 px din nou: aceleași poziții – " + pos);

    // pornire direct pe un tab cu bara strânsă (Terminal), fără să fi văzut bara întreagă
    connFullHeight = 0; tabs.SelectedIndex = 6; Pump(200);
    int est = connCompact.Height + connCompact.Margin.Vertical;
    tabs.SelectedIndex = 0; Pump(200);
    int real = connFlow.Height + connFlow.Margin.Vertical;
    K(Math.Abs(est - real) <= 2, "Estimarea înălțimii barei (pornire pe Slave): " + est + " px, reală " + real + " px");
  }
}}
