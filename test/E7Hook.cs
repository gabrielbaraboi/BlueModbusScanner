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

  Message dummyMsg;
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
    int gapNav = ScreenY(nav) - (ScreenY(connHost) + connHost.Height);
    K(gapNav >= 0 && gapNav <= 14, "Între bara de sus și navigare: " + gapNav + " px");
    Control top = null;
    foreach (Control c in grid.Parent.Controls) if (c != grid && c.Visible && c.Bottom <= grid.Top + 1 && (top == null || c.Bottom > top.Bottom)) top = c;
    int gapGrid = top == null ? -1 : grid.Top - top.Bottom;
    K(gapGrid >= 0 && gapGrid <= 14, "Între bara cu filtrul și tabel: " + gapGrid + " px");

    // ---------- 1.9.2: sus, conexiunea tab-ului ----------
    tabs.SelectedTab = terminalPage; Pump(150);
    K(termConnRow.Visible && termConnRow.Parent == connHost && !connFlow.Visible && cbTMode.Visible && btnTOpen.Visible, "Terminal: sus e conexiunea Terminalului (Mod, IP, Conectează)");
    K(ScreenY(btnTOpen) < ScreenY(nav), "Terminal: butonul Conectează e deasupra navigării");
    tabs.SelectedTab = slavePage; Pump(150);
    K(slaveConnRow.Visible && slaveConnRow.Parent == connHost && cbSMode.Visible && btnSStart.Visible && tbSUnits.Visible && ScreenY(btnSStart) < ScreenY(nav), "Slave: sus e conexiunea Slave-ului (Mod, Port, ID-uri, Pornește slave)");
    tabs.SelectedIndex = 7; Pump(150);
    K(connFlow.Visible && !termConnRow.Visible && !slaveConnRow.Visible, "Parser: sus bara Conexiune principală");
    tabs.SelectedIndex = 8; Pump(150);
    K(connFlow.Visible, "HEX: sus bara Conexiune principală");
    K(btnTFromMain.Text.Contains("conexiunea principală") && btnSFromMain.Text.Contains("conexiunea principală"), "Butonul „Din conexiunea principală” la Terminal și Slave");
    var titles = new List<string>(); foreach (Control c in termConnRow.Controls) { titles.Add(c.Text); break; } foreach (Control c in slaveConnRow.Controls) { titles.Add(c.Text); break; }
    K(titles.Count == 2 && titles[0] == "Terminal" && titles[1] == "Slave", "Barele au titlul lor: " + string.Join(", ", titles.ToArray()));

    // ---------- SIMULARE ----------
    var labels = new List<string>(); int slaveBtnIdx = -1, k = 0, nBtn = 0;
    foreach (Control c in AllControls(nav)) { var rb = c as RadioButton; if (c is Label) labels.Add(c.Text); else if (rb != null) { if ((int)rb.Tag == 6) slaveBtnIdx = k; k++; nBtn++; } }
    K(string.Join(" ", labels.ToArray()) == "LUCRU CĂUTARE DIAGNOZĂ SIMULARE" && slaveBtnIdx == nBtn - 1, "Navigare: LUCRU · CĂUTARE · DIAGNOZĂ · SIMULARE, Slave ultimul");
    // fiecare grup în caseta lui; tab-ul ales nu se îngroașă și nu își schimbă lățimea
    var boxes = new List<Control>(); foreach (Control c in nav.Controls) boxes.Add(c);
    bool grouped = boxes.Count == 4; foreach (var bx in boxes) { int lab = 0; foreach (Control c in bx.Controls) if (c is Label) lab++; if (lab != 1 || !(bx.Controls[0] is Label)) grouped = false; }
    K(grouped, "Navigare: 4 casete, fiecare cu numele grupului în stânga și tab-urile lui");
    var widths = new List<string>(); var bold = false; var xs = new List<int>();
    foreach (var b in navButtons) xs.Add(b.Parent.Left + b.Left);
    bool still = true;
    for (int t = 0; t < 9; t++) { tabs.SelectedIndex = t; Pump(60); for (int q = 0; q < navButtons.Count; q++) { if (navButtons[q].Parent.Left + navButtons[q].Left != xs[q]) still = false; if (navButtons[q].Font.Bold) bold = true; } }
    K(still && !bold, "Tab-ul ales: fără îngroșare, niciun tab nu se mută (9 tab-uri verificate)");
    tabs.SelectedIndex = 3; Pump(60); RadioButton reg = null; foreach (var b in navButtons) if ((int)b.Tag == 3) reg = b;
    K(reg.Checked && reg.ForeColor == Color.White && reg.FlatAppearance.CheckedBackColor.B > 120 && reg.FlatAppearance.CheckedBackColor.R < 40, "Tab-ul ales: fond albastru închis (" + reg.FlatAppearance.CheckedBackColor.Name + "), text alb");
    bool grayLabel = false; foreach (Control c in AllControls(nav)) if (c is Label && c.ForeColor.R == c.ForeColor.G && c.ForeColor.G == c.ForeColor.B) grayLabel = true;
    K(!grayLabel, "Numele grupurilor nu mai sunt gri");
    var seq = new List<int>(); tabs.SelectedIndex = 0;
    for (int n = 0; n < 9; n++) { ProcessCmdKey(ref dummyMsg, Keys.Control | Keys.Tab); Pump(30); seq.Add(tabs.SelectedIndex); }
    K(string.Join(",", seq.ConvertAll(x => x.ToString()).ToArray()) == "1,2,3,4,5,7,8,6,0", "Ctrl+Tab în ordinea din navigare: " + string.Join(",", seq.ConvertAll(x => x.ToString()).ToArray()));
    ProcessCmdKey(ref dummyMsg, Keys.Control | Keys.Shift | Keys.Tab); Pump(30);
    K(tabs.SelectedIndex == 6, "Ctrl+Shift+Tab de pe Citire → Slave (ultimul)");
    tabs.SelectedIndex = 0; Pump(150);

    // ---------- fereastră îngustă: barele pe mai multe rânduri, tot aceleași poziții ----------
    Bounds = new Rectangle(0, 0, 900, 800); Pump(500);
    pos = Positions(out same);
    K(same, "900 px: aceleași poziții pe toate tab-urile – " + pos);
    tabs.SelectedIndex = 0; Pump(200);
    int hostNarrow = connHost.Height;
    gapNav = ScreenY(nav) - (ScreenY(connHost) + connHost.Height);
    K(gapNav >= 0 && gapNav <= 14, "900 px: între bara de sus și navigare " + gapNav + " px");
    Bounds = new Rectangle(0, 0, 1500, 900); Pump(500);
    tabs.SelectedIndex = 0; Pump(200);
    K(connHost.Height < hostNarrow, "Fereastra lărgită din nou: bara de sus revine pe un rând (" + connHost.Height + " < " + hostNarrow + " px)");
    pos = Positions(out same);
    K(same, "1500 px din nou: aceleași poziții – " + pos);

    // pornire direct pe Slave, fără să fi văzut celelalte bare: aceeași înălțime după ce le vezi
    tabs.SelectedTab = slavePage; Pump(200);
    int hs = connHost.Height;
    tabs.SelectedIndex = 0; Pump(200); tabs.SelectedTab = terminalPage; Pump(200);
    K(Math.Abs(hs - connHost.Height) <= 2, "Pornire pe Slave: bara de sus are " + hs + " px, apoi pe Terminal " + connHost.Height + " px");
  }
}}
