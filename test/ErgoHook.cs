using System; using System.Collections.Generic; using System.Windows.Forms; using System.IO;
namespace ModbusScanner { public partial class MainForm {
  void Chk(bool ok, string what) { File.AppendAllText("/tmp/claude-0/ergo.log", (ok ? "OK   " : "FAIL ") + what + "\n"); }
  partial void DebugInit() {
    var mode = Environment.GetEnvironmentVariable("XERGO");
    if (mode == null) return;
    Shown += (s, e) => {
      tabs.SelectedIndex = 0;
      lock (tagsLock) {
        tags.Clear();
        Func<string,int,Area,DataType,WordOrder,Tag> T = (n,a,ar,t,o) => new Tag { Name=n, Slave=1, Area=ar, Address=a, Type=t, Order=o };
        tags.Add(T("Curent L10",3009,Area.HoldingRegister,DataType.Float32,WordOrder.CDAB));
        tags.Add(T("Curent L2",3001,Area.HoldingRegister,DataType.Float32,WordOrder.CDAB));
        tags.Add(T("Rata CT",2029,Area.HoldingRegister,DataType.UInt16,WordOrder.CDAB));
        tags.Add(T("Stare",100,Area.HoldingRegister,DataType.Hex16,WordOrder.DCBA));
        tags.Add(T("Energie",45099,Area.HoldingRegister,DataType.Float64,WordOrder.ABCD));
        tags.Add(T("Releu 1",0,Area.Coil,DataType.Bool,WordOrder.ABCD));
        tags.Add(T("Temperatura",10,Area.InputRegister,DataType.Int16,WordOrder.ABCD));
      }
      RebuildGrid();
      if (mode == "test") {
        Chk((string)grid.Rows[2].Cells[ColOrder].Value == "AB", "UInt16 CDAB afisat AB: " + grid.Rows[2].Cells[ColOrder].Value);
        Chk((string)grid.Rows[3].Cells[ColOrder].Value == "BA", "Hex16 DCBA afisat BA");
        Chk(((DataGridViewComboBoxCell)grid.Rows[2].Cells[ColOrder]).Items.Count == 2, "16 biti: 2 optiuni");
        Chk(((DataGridViewComboBoxCell)grid.Rows[0].Cells[ColOrder]).Items.Count == 4, "32 biti: 4 optiuni");
        Chk((string)grid.Rows[4].Cells[ColOrder].Value == "ABCDEFGH", "64 biti eticheta 8 litere");
        Chk((string)grid.Rows[5].Cells[ColOrder].Value == "—" && (string)grid.Rows[5].Cells[ColScale].Value == "—", "coil fara ordine/scala");
        // selectie 0..3 -> slave 7
        grid.ClearSelection(); for (int i = 0; i < 4; i++) grid.Rows[i].Selected = true;
        ApplyToSelection(ColSlave, "7");
        int c7 = 0; lock (tagsLock) foreach (var t in tags) if (t.Slave == 7) c7++;
        Chk(c7 == 4, "Slave ID pe 4 randuri selectate: " + c7);
        Chk(grid.SelectedRows.Count == 4, "selectia ramane dupa aplicare");
        // tip pe selectie incl. coil -> coil sarit
        grid.ClearSelection(); grid.Rows[0].Selected = true; grid.Rows[5].Selected = true;
        ApplyToSelection(ColType, "Int16");
        Tag t0, t5; lock (tagsLock) { t0 = tags[0]; t5 = tags[5]; }
        Chk(t0.Type == DataType.Int16 && t0.Order == WordOrder.ABCD && t5.Type == DataType.Bool, "Float CDAB -> Int16 devine AB; coil neatins");
        // editare F2 pe mai multe randuri (scala)
        grid.ClearSelection(); for (int i = 1; i < 4; i++) grid.Rows[i].Selected = true;
        grid.CurrentCell = grid.Rows[1].Cells[ColScale];
        for (int i = 1; i < 4; i++) grid.Rows[i].Selected = true;
        bool be = grid.BeginEdit(true);
        var ec = grid.EditingControl as TextBox;
        if (ec != null) { ec.Text = "0.1"; grid.NotifyCurrentCellDirty(true); }
        grid.EndEdit();
        int sc = 0; lock (tagsLock) for (int i = 1; i < 4; i++) if (tags[i].Scale == 0.1) sc++;
        Chk(sc == 3, "F2 pe 3 randuri, scala 0.1: " + sc + " (beginEdit=" + be + ", ctl=" + (ec != null) + ")");
        // grafic: toate
        ToggleChartAll();
        int ch = 0; lock (tagsLock) foreach (var t in tags) if (t.Chart) ch++;
        Chk(ch == 7 && grid.Columns[ColChart].HeaderText.StartsWith("☑"), "bifa toate pe grafic: " + ch + " " + grid.Columns[ColChart].HeaderText);
        ToggleChartAll();
        ch = 0; lock (tagsLock) foreach (var t in tags) if (t.Chart) ch++;
        Chk(ch == 0, "debifeaza toate");
        // sortare naturala dupa nume
        SortBy(ColName);
        string order = ""; lock (tagsLock) foreach (var t in tags) order += t.Name + "|";
        Chk(order.StartsWith("Curent L2|Curent L10|Energie|"), "sortare naturala: " + order);
        SortBy(ColName);
        lock (tagsLock) Chk(tags[0].Name == "Temperatura", "sortare descrescatoare");
        // codec
        WordOrder wo;
        Chk(Codec.TryParseOrder(DataType.Int16, "BA", out wo) && wo == WordOrder.BADC, "parse BA");
        Chk(Codec.TryParseOrder(DataType.Float64, "GHEFCDAB", out wo) && wo == WordOrder.CDAB, "parse GHEFCDAB");
        Chk(Codec.OrderLabel(DataType.Int32, WordOrder.CDAB) == "CDAB", "eticheta 32");
        Chk(AddrTip(Area.HoldingRegister, 3009) == "Adresă 0-based 3009   ·   Modicon 43010   ·   hex 0x0BC1", "tooltip adresa: " + AddrTip(Area.HoldingRegister, 3009));
        Chk(AddrTip(Area.HoldingRegister, 45099).Contains("Modicon 445100"), "tooltip adresa 6 cifre");
        Chk(NaturalCompare("a2", "a10") < 0, "natural");
        BeginInvoke((Action)(() => Close()));
      } else if (mode == "dup") {
        grid.ClearSelection(); grid.Rows[0].Selected = true; grid.Rows[1].Selected = true;
        var tm = new Timer { Interval = 1500 };
        tm.Tick += (a, b) => { tm.Stop(); foreach (Form f in Application.OpenForms) Chk(true, "form: " + f.Text); var fl = new List<Form>(); foreach (Form ff in Application.OpenForms) fl.Add(ff); foreach (Form f in fl) if (f.Text == "Duplică rândurile") { try {
            Action<Control> walk = null; walk = c => { foreach (Control x in c.Controls) { if (x is TextBox) x.Text = "2-4"; if (x is NumericUpDown) { ((NumericUpDown)x).Value = 0; continue; } walk(x); } }; walk(f);
            new System.Diagnostics.Process(); System.Threading.Thread.Sleep(10);
            var bmp = new System.Drawing.Bitmap(f.Width, f.Height); f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0,0,f.Width,f.Height)); bmp.Save("/tmp/claude-0/dup.png");
            Chk(true, "set OK"); if (Environment.GetEnvironmentVariable("XHOLD") != null) return; f.DialogResult = DialogResult.OK; Chk(true, "after OK"); } catch (Exception ex) { Chk(false, ex.ToString()); } } };
        tm.Start();
        BeginInvoke((Action)(() => { try { DuplicateSelected(); } catch (Exception ex) { Chk(false, "dup: " + ex); } Chk(true, "dup returned"); int n; lock (tagsLock) { n = tags.Count; string s2 = ""; foreach (var t in tags) s2 += t.Slave + ":" + t.Address + ":" + t.Name + "|"; Chk(n == 7 + 2 * 3, "duplicat 2 randuri x ID 2-4: " + n + " " + s2); } Close(); }));
      } else if (mode == "shot") {
        lock (tagsLock) { tags[0].Chart = true; tags[1].Chart = true; tags[6].Error = true; tags[6].Status = "Excepție 02: adresă invalidă"; }
        RebuildGrid();
        grid.ClearSelection(); for (int i = 0; i < 4; i++) grid.Rows[i].Selected = true;
        Notify("4 rânduri selectate – ce schimbi la Slave / Zonă / Tip / Ordine / Scală / Grafic se aplică la toate (sau click dreapta → Setează…)", Lv.Info, false);
        if (Environment.GetEnvironmentVariable("XMENU") != null) {
          var tm = new Timer { Interval = 800 };
          tm.Tick += (a, b) => { tm.Stop(); var r = grid.GetCellDisplayRectangle(ColName, 2, true); grid.ContextMenuStrip.Show(grid, r.X + 60, r.Y + 8);
            var t2 = new Timer { Interval = 600 }; t2.Tick += (c, d) => { t2.Stop(); foreach (ToolStripItem it in grid.ContextMenuStrip.Items) { var mi = it as ToolStripMenuItem; if (mi != null && mi.Text.StartsWith("Setează")) { mi.Select(); mi.ShowDropDown();
              var t3 = new Timer { Interval = 500 }; t3.Tick += (x, y) => { t3.Stop(); foreach (ToolStripItem si in mi.DropDownItems) { var smi = si as ToolStripMenuItem; if (smi != null && smi.Text.StartsWith("Ordine")) { smi.Select(); smi.ShowDropDown(); } } }; t3.Start(); } } }; t2.Start(); };
          tm.Start();
        }
      }
    };
  } } }
