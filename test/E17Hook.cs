// Teste 1.19: actualizarea din program. Are nevoie de serverul local din tools/server_test_actualizare.py (portul 5899).
using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO; using System.Threading; using System.Drawing;
namespace ModbusScanner { public partial class MainForm {
  const string LOG = "/tmp/claude-0/e17.log"; const string SRV = "http://127.0.0.1:5899/";
  void K(bool ok, string what) { File.AppendAllText(LOG, (ok ? "OK   " : "FAIL ") + what + "\n"); }
  static void Wait(Func<bool> cond, int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!cond() && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } }
  static void Pump(int ms) { Wait(() => false, ms); }
  partial void DebugInit() {
    if (Environment.GetEnvironmentVariable("XGLYPH") != null) Glyphs.ForceFont = "DejaVu Sans";
    var mode = Environment.GetEnvironmentVariable("XE17"); if (mode == null) return;
    AutoUpdate = false; AutoWizard = false;
    Shown += (s, e) => BeginInvoke((Action)(() => { try { if (mode == "unit") Unit(); else Shot(mode); } catch (Exception ex) { K(false, "EXCEPTIE " + ex); } if (mode == "unit") Close(); }));
  }
  static string Err(Action a) { try { a(); return null; } catch (Exception ex) { return Updater.Explain(ex); } }
  static void W(string p, string t) { File.WriteAllText(p, t); } static string R(string p) { return File.Exists(p) ? File.ReadAllText(p) : null; }
  string said; bool saidOk; UpdateInfo saidU;
  void Ask(string b) { Updater.Base = SRV + b; said = null; CheckUpdate((t, ok, u) => { said = t; saidOk = ok; saidU = u; }); Wait(() => said != null && said != "Caut…", 5000); }
  void Unit() {
    var sha = new string('a', 64); var good = "versiune=1.20.3\nportabil=BlueModbusScanner.exe|5|" + sha + "\ninstalare=S.exe|5|" + sha;
    K(UpdateInfo.Parse(good).VerText == "1.20.3" && UpdateInfo.Parse("\uFEFF" + good.Replace("\n", "\r\n")).Portable.Count == 1, "lista se citește (și cu BOM / CRLF)");
    foreach (var bad in new[] { "", "<html>", good.Replace("1.20.3", "1.20"), good.Replace("S.exe", "..\\S.exe"), good.Replace("S.exe", "a/S.exe"), good.Replace("|5|", "|0|"), good.Replace("|5|", "|-5|"), good.Replace(sha, "abc"), good.Replace("BlueModbusScanner.exe", "Alt.exe"), "versiune=1.2.3" }) K(Err(() => UpdateInfo.Parse(bad)) != null, "listă greșită respinsă: " + bad.Replace("\n", " ").Substring(0, Math.Min(50, bad.Length)));
    K(new Version("1.20.0") > new Version("1.19.9") && new Version("1.9.5") < new Version("1.19.0") && Updater.Current.Build >= 0 && Updater.Current.Revision == -1, "comparația versiunilor");
    var ok = (Updater.Base = SRV + "ok"); var u = Updater.Fetch(); K(u.VerText == "9.1.0" && u.News.Count == 2 && u.News[0].Contains("ăîșțâ") && u.Portable.Count == 3, "citit de pe server, prin redirectare");
    Updater.Base = SRV + "gol"; K(Updater.Fetch() == null, "niciun release (404) = nimic, nu eroare"); Updater.Base = "http://127.0.0.1:1/x"; K((Err(() => Updater.Fetch()) ?? "").Contains("nu ajung la GitHub"), "fără internet: mesaj clar"); Updater.Base = SRV + "rau"; K(Err(() => Updater.Fetch()) != null, "o pagină de login în loc de listă e respinsă");
    // descărcare
    var dir = "/tmp/claude-0/updl"; Updater.Base = ok; double lastP = 0; bool mono = true; Updater.Download(u, u.Portable, dir, p => { mono &= p >= lastP; lastP = p; return true; }); K(mono && Math.Abs(lastP - 1) < 1e-9 && Directory.GetFiles(dir).Length == 3, "descărcat cu progres până la 100 %");
    foreach (var m in new[] { "stricat", "taiat" }) { Updater.Base = SRV + m; var x = Err(() => Updater.Download(u, u.Portable, dir + "2", p => true)); K(x != null, "fișier " + m + " respins: " + x); }
    Updater.Base = SRV + "lent"; K(Err(() => Updater.Download(u, u.Portable, dir + "2", p => p < 0.2)) == "oprit", "descărcarea se poate opri");
    // înlocuirea variantei portabile
    var to = "/tmp/claude-0/upto"; if (Directory.Exists(to)) Directory.Delete(to, true); Directory.CreateDirectory(to); W(to + "/Redenumit.exe", "exe vechi"); W(to + "/Manual_BlueModbus_Scanner.pdf", "pdf vechi"); W(to + "/altceva.vechi", "al tău");
    Updater.ReplacePortable(u, dir, to, "Redenumit.exe"); K(R(to + "/Redenumit.exe").StartsWith("NOU") && R(to + "/Redenumit.exe.vechi") == "exe vechi" && R(to + "/Manual_BlueModbus_Scanner.pdf").StartsWith("PDF9") && File.Exists(to + "/CITESTE.txt") && !File.Exists(to + "/BlueModbusScanner.exe"), "portabil: înlocuit, și cu exe redenumit de tine");
    foreach (var f in Directory.GetFiles(to)) File.Delete(f); W(to + "/BlueModbusScanner.exe", "exe vechi"); W(to + "/Manual_BlueModbus_Scanner.pdf", "pdf vechi"); W(dir + "/CITESTE.txt", "altceva");
    var e1 = Err(() => Updater.ReplacePortable(u, dir, to, "BlueModbusScanner.exe")); K(e1 != null && R(to + "/BlueModbusScanner.exe") == "exe vechi" && R(to + "/Manual_BlueModbus_Scanner.pdf") == "pdf vechi" && Directory.GetFiles(to).Length == 2, "o eroare la mijloc pune tot la loc: " + e1);
    // în program
    updSkip = ""; SetUpdate(null, false); K(!stUpdate.Visible, "fără versiune nouă nu apare nimic"); Ask("vechi"); K(saidOk && said.StartsWith("Ai ultima versiune") && !stUpdate.Visible, said); Ask("gol"); K(!saidOk, said); Ask("ok"); K(saidOk && saidU != null && stUpdate.Visible && stUpdate.Text == "Versiune nouă: 9.1.0" && updLast == Today && File.Exists(UpdateCache), said + " → " + stUpdate.Text);
    SkipUpdate(); K(!stUpdate.Visible && updSkip == "9.1.0", "sari peste versiune"); SetUpdate(u, false); K(!stUpdate.Visible, "versiunea sărită nu mai apare singură"); u.Ver = new Version("9.2.0"); SetUpdate(u, false); K(stUpdate.Visible, "următoarea apare"); u.Ver = new Version("9.1.0");
    updLast = Today; File.Delete("/tmp/claude-0/up/req.log"); Updater.Auto = true; DailyCheck(); Pump(400); K(!File.Exists("/tmp/claude-0/up/req.log"), "a doua căutare în aceeași zi nu pleacă"); updLast = "2026-01-01"; Updater.Auto = false; DailyCheck(); Pump(400); K(!File.Exists("/tmp/claude-0/up/req.log"), "oprită din Despre: nu iese pe internet"); Updater.Auto = true; DailyCheck(); Wait(() => updLast == Today, 4000); K(R("/tmp/claude-0/up/req.log").Contains("latest"), "a doua zi caută");
    var d = new Dictionary<string, string>(); Updater.Auto = false; SaveUpdateSettings(d); Updater.Auto = true; updSkip = ""; LoadUpdateSettings(d); K(!Updater.Auto && updSkip == "9.1.0", "setările se păstrează"); Updater.Auto = true; updSkip = "";
    int cnt = 0; foreach (var cm in BuildCommands()) if (cm.Name.StartsWith("Caută actualizări")) cnt++; K(cnt == 1, "Ctrl+K: Caută actualizări");
    // fereastra
    update = UpdateInfo.Parse(File.ReadAllText("/tmp/claude-0/up/ok/actualizare.txt")); var f1 = new UpdateForm(this, update); f1.Show(this); Pump(200); Updater.OtherWindows = () => 2; f1.Go(); K(!f1.Busy && f1.lInfo.Text.Contains("2 ferestre"), f1.lInfo.Text); Updater.OtherWindows = () => 0;
    Updater.Base = SRV + "lent"; f1.Go(); Pump(300); K(f1.Busy && !f1.bGo.Enabled && f1.bLater.Text == "Oprește", "în curs: " + f1.lInfo.Text); f1.Close(); Wait(() => !f1.Busy, 4000); K(!f1.IsDisposed && f1.lInfo.Text.StartsWith("Oprit"), f1.lInfo.Text);
    Updater.Base = SRV + "stricat"; f1.Go(); Wait(() => !f1.Busy, 6000); K(f1.lInfo.Text.Contains("nu s-a făcut") && f1.bGo.Text == "Încearcă din nou", f1.lInfo.Text); Shot1(f1, "upderr");
    // drumul întreg, fără să pornim nimic
    string run = null; bool closed = false; Updater.Start = (file, a) => run = Path.GetFileName(file) + " " + a; FormClosingEventHandler h = (s, e) => { closed = true; e.Cancel = true; }; FormClosing += h;
    var exeDir = AppDomain.CurrentDomain.BaseDirectory; W(exeDir + "/Dezinstalare.exe", "x"); var f2 = new UpdateForm(this, update); f2.Show(this); Updater.Base = ok; f2.Go(); Wait(() => closed, 6000); File.Delete(exeDir + "/Dezinstalare.exe"); K(run == "BlueModbusScanner_Setup_9.1.0.exe /S /UPDATE" && closed && f2.IsDisposed, "instalat: pornește " + run + " și se închide"); FormClosing -= h;
    try { File.Delete(UpdateCache); } catch { }
  }
  Bitmap Shot1(Control c, string f) { var b = new Bitmap(c.Width, c.Height); c.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); b.Save("/tmp/s12/" + f + ".png"); return b; }
  void Shot(string mode) { WindowState = FormWindowState.Normal; Bounds = new Rectangle(0, 0, 1300, 800); updSkip = ""; update = null; SetUpdate(UpdateInfo.Parse(File.ReadAllText("/tmp/claude-0/up/ok/actualizare.txt")), true); if (mode == "about") { ShowAbout(); return; } var f = new UpdateForm(this, update); f.Show(this); Updater.Base = SRV + "lent"; if (mode == "dl") f.Go(); }
} }
