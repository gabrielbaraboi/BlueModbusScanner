using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // F4 (1.15): lista de scrieri – un set de valori scris dintr-un foc, pe unul sau mai multe ID-uri,
    // cu citire înapoi după fiecare și cu valorile dinainte ținute minte, ca să se poată reveni.
    class RecipeItem
    {
        public Tag Def; public string Text = "";

        // null + error dacă valoarea nu se potrivește tipului
        public bool Encode(out ushort[] words, out bool on, out string error)
        {
            words = null; on = false; error = null;
            if (Def.Area == Area.Coil) { if (MainForm.TryParseOnOff(Text, out on)) return true; error = "la coil scrii 1 / 0 (sau ON / OFF)"; return false; }
            if (!AreaInfo.Writable(Def.Area)) { error = "zona " + AreaInfo.Short(Def.Area) + " e doar de citire"; return false; }
            if (Text.Trim().Length == 0) { error = "lipsește valoarea"; return false; }
            words = Scaling.Encode(Def, Text.Trim(), out error);
            return words != null;
        }
    }

    class RecipeResult { public byte Id; public int Item; public bool Ok; public string Text; public ushort[] Old; public bool? OldOn; }

    static class Recipe
    {
        const string Header = "#ModbusScanner reteta v1";

        public static string Serialize(IList<RecipeItem> items)
        {
            var sb = new StringBuilder(Header + "\r\n#Valoare\tNume\tSlave\tZona\tAdresa\tTip\t…\r\n");
            foreach (var it in items)
                foreach (var line in TagIO.Serialize(new List<Tag> { it.Def }).Split('\n'))
                    if (line.Trim().Length > 0 && line[0] != '#') sb.Append(TagIO.Clean(it.Text)).Append('\t').Append(line.TrimEnd('\r')).Append("\r\n");
            return sb.ToString();
        }

        public static List<RecipeItem> Parse(string text)
        {
            if (!text.TrimStart('\uFEFF').StartsWith(Header)) throw new FormatException("Fișierul nu e o listă de scrieri.");
            var l = new List<RecipeItem>();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r').TrimStart('\uFEFF');
                int tab = line.IndexOf('\t');
                if (line.StartsWith("#Modbus") || line.StartsWith("#Valoare") || tab < 0) continue;
                var t = TagIO.ParseLine(line.Substring(tab + 1));
                if (t != null) l.Add(new RecipeItem { Def = t, Text = line.Substring(0, tab) });
            }
            return l;
        }

        static void WriteOne(ModbusClient c, byte id, Tag t, bool multi, ushort[] w, bool on)
        {
            if (w == null) { if (multi) c.WriteCoils(id, t.Address, new[] { on }); else c.WriteCoil(id, t.Address, on); }
            else if (w.Length == 1 && !multi) c.WriteReg(id, t.Address, w[0]);
            else c.WriteRegs(id, t.Address, w);
        }

        static bool Same(ushort[] a, ushort[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }

        // ids gol = fiecare rând pe ID-ul lui. Rezultatele vin în ordine: aparat cu aparat, rând cu rând.
        public static List<RecipeResult> Run(ModbusClient c, IList<RecipeItem> items, IList<byte> ids, bool multi, bool stopOnError, string conn, Func<bool> stop, Action<RecipeResult> each)
        {
            var res = new List<RecipeResult>();
            var targets = new List<byte>(ids);
            if (targets.Count == 0) targets.Add(0);   // 0 = ID-ul din rând
            foreach (var target in targets)
                for (int i = 0; i < items.Count; i++)
                {
                    if (stop()) return res;
                    var t = items[i].Def;
                    byte id = target == 0 ? t.Slave : target;
                    var r = new RecipeResult { Id = id, Item = i };
                    ushort[] w; bool on; string err;
                    if (!items[i].Encode(out w, out on, out err)) r.Text = err;
                    else
                    {
                        try
                        {
                            // valoarea dinainte; dacă registrul nu se poate citi, scriem oricum
                            try { if (w == null) r.OldOn = c.ReadBits(id, t.Area, t.Address, 1)[0]; else r.Old = c.ReadRegs(id, t.Area, t.Address, w.Length); } catch (ModbusException) { }
                            WriteOne(c, id, t, multi, w, on);
                            try
                            {
                                if (w == null) { bool b = c.ReadBits(id, t.Area, t.Address, 1)[0]; r.Ok = b == on; r.Text = r.Ok ? "scris și verificat" : "aparatul a rămas pe " + (b ? "ON" : "OFF"); }
                                else
                                {
                                    var back = c.ReadRegs(id, t.Area, t.Address, w.Length);
                                    r.Ok = Same(back, w);
                                    string txt; double v = Codec.Decode(back, 0, t.Type, t.Order, t.Scale, out txt);
                                    if (t.Offset != 0) txt = Codec.Fmt(v + t.Offset);
                                    r.Text = r.Ok ? "scris și verificat" : "aparatul a păstrat " + txt;
                                }
                            }
                            catch (ModbusException) { r.Ok = true; r.Text = "scris; registrul nu se poate citi înapoi"; }
                        }
                        catch (Exception ex) { r.Text = ex.Message; }
                        WriteLog.Add(conn, id, t.Area, t.Address, t.DisplayName, items[i].Text, multi, w, on, (r.Ok ? "OK, " : "") + r.Text + " (listă de scrieri)");
                    }
                    res.Add(r);
                    if (each != null) each(r);
                    if (!r.Ok && stopOnError) return res;
                }
            return res;
        }

        // pune la loc valorile dinainte, în ordine inversă; doar pentru ce s-a scris
        public static int Revert(ModbusClient c, IList<RecipeItem> items, IList<RecipeResult> done, bool multi, string conn, out int failed)
        {
            int ok = 0; failed = 0;
            for (int k = done.Count - 1; k >= 0; k--)
            {
                var r = done[k]; var t = items[r.Item].Def;
                if (r.Old == null && r.OldOn == null) continue;
                try { WriteOne(c, r.Id, t, multi, r.Old, r.OldOn ?? false); ok++; WriteLog.Add(conn, r.Id, t.Area, t.Address, t.DisplayName, "valoarea dinainte", multi, r.Old, r.OldOn ?? false, "OK (revenire)"); }
                catch (Exception ex) { failed++; WriteLog.Add(conn, r.Id, t.Area, t.Address, t.DisplayName, "valoarea dinainte", multi, r.Old, r.OldOn ?? false, "EROARE: " + ex.Message + " (revenire)"); }
            }
            return ok;
        }
    }

    public partial class MainForm
    {
        RecipeForm recipeForm;

        static string RecipesDir { get { var d = Path.Combine(Program.DataDir, "Retete"); try { Directory.CreateDirectory(d); } catch { } return d; } }

        static RecipeItem RecipeFrom(Tag t)
        {
            var it = new RecipeItem { Def = t.CloneDef() };
            if (t.HasValue && !t.Error) it.Text = AreaInfo.IsBit(t.Area) ? (t.Value != 0 ? "1" : "0") : t.ValueText;
            return it;
        }

        // sel = rândurile care se adaugă (null = doar deschide fereastra)
        void ShowRecipe(List<Tag> sel)
        {
            if (recipeForm == null || recipeForm.IsDisposed) { recipeForm = new RecipeForm(this); recipeForm.Show(this); }
            else recipeForm.Activate();
            if (sel == null) return;
            int skipped = 0;
            foreach (var t in sel) if (AreaInfo.Writable(t.Area)) recipeForm.Items.Add(RecipeFrom(t)); else skipped++;
            recipeForm.Fill();
            if (skipped > 0) Notify(Ui.Count(skipped, "rând sărit", "rânduri sărite") + ": input register și discrete input nu se pot scrie.", Lv.Warn, false);
        }

        class RecipeForm : AppForm
        {
            readonly MainForm main;
            internal readonly List<RecipeItem> Items = new List<RecipeItem>();
            internal readonly DataGridView g; internal readonly TextBox tbIds; internal readonly CheckBox chkStop;
            internal readonly Button bRun, bRevert; readonly Label lInfo; readonly ProgressBar pb;
            internal bool Running; volatile bool stop;
            internal List<RecipeResult> Done; List<RecipeItem> doneItems;
            string path = "";
            const int CVal = 5, CRes = 7;

            public RecipeForm(MainForm main)
            {
                this.main = main;
                Text = "Listă de scrieri";
                Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false;
                Size = new Size(940, 520); MinimumSize = new Size(700, 360);
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(10) };
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.Controls.Add(new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(900, 0), Margin = new Padding(0, 0, 0, 6),
                    Text = "Scrie toate valorile din tabel, una după alta, și citește fiecare registru înapoi. Rândurile vin din Citire / scriere (click dreapta → Listă de scrieri cu rândurile selectate)." }, 0, 0);
                var bar = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 0, 0, 4) };
                Func<string, EventHandler, Button> B = (txt, h) => { var b = new Button { Text = txt, AutoSize = true }; b.Click += h; bar.Controls.Add(b); return b; };
                B("+ Rândurile selectate", (s, e) => main.ShowRecipe(main.SelectedTags()));
                B("Șterge rândul", (s, e) => { if (Running || g.CurrentRow == null) return; int i = g.CurrentRow.Index; g.EndEdit(); Items.RemoveAt(i); Fill(); });
                B("Deschide…", (s, e) => OpenFile());
                B("Salvează…", (s, e) => SaveFile());
                t.Controls.Add(bar, 0, 1);
                g = new DataGridView { Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, EditMode = DataGridViewEditMode.EditOnEnter };
                g.DefaultCellStyle.Font = new Font("Segoe UI", 9.5f);
                foreach (var c in new[] { "Nume", "Slave", "Registru", "Modicon", "Tip", "Valoare de scris", "Unitate", "Rezultat" }) g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = c, ReadOnly = c != "Valoare de scris", SortMode = DataGridViewColumnSortMode.NotSortable });
                int[] w = { 180, 48, 80, 66, 110, 130, 60, 200 }; for (int i = 0; i < w.Length; i++) g.Columns[i].Width = w[i];
                g.Columns[CRes].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                g.Columns[CVal].DefaultCellStyle.Font = new Font("Consolas", 10.5f, FontStyle.Bold); g.Columns[CVal].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                g.CellValueChanged += (s, e) => { if (e.RowIndex < 0 || e.ColumnIndex != CVal || filling) return; Items[e.RowIndex].Text = Convert.ToString(g.Rows[e.RowIndex].Cells[CVal].Value) ?? ""; Check(e.RowIndex); };
                Theme.StyleGrid(g);
                t.Controls.Add(g, 0, 2);
                var row = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 6, 0, 0) };
                row.Controls.Add(Lbl("Scrie pe ID-urile:"));
                tbIds = new TextBox { Width = 120, Margin = new Padding(3, 4, 3, 3) };
                new ToolTip().SetToolTip(tbIds, "Gol = fiecare rând pe ID-ul lui. Sau mai multe aparate la fel: 1-20, 1,3,7.");
                row.Controls.Add(tbIds);
                var lh = Lbl("(gol = ID-ul din tabel; ex. 1-20)"); lh.ForeColor = Ui.Muted; row.Controls.Add(lh);
                chkStop = new CheckBox { Text = "Oprește la prima eroare", AutoSize = true, Checked = true, Margin = new Padding(12, 6, 3, 0) };
                row.Controls.Add(chkStop);
                t.Controls.Add(row, 0, 3);
                var end = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 6, 0, 0) };
                bRun = new Button { Text = "Pornește scrierea", AutoSize = true };
                bRun.Click += (s, e) => { if (Running) stop = true; else Start(true); };
                bRevert = new Button { Text = "Pune la loc valorile dinainte", AutoSize = true, Enabled = false };
                bRevert.Click += (s, e) => StartRevert(true);
                pb = new ProgressBar { Width = 140, Height = 16, Margin = new Padding(8, 8, 3, 0), Visible = false };
                lInfo = new Label { AutoSize = true, MaximumSize = new Size(480, 0), Margin = new Padding(8, 8, 0, 0) };
                end.Controls.Add(bRun); end.Controls.Add(bRevert); end.Controls.Add(pb); end.Controls.Add(lInfo);
                t.Controls.Add(end, 0, 4);
                Controls.Add(t);
                Theme.MarkPrimary(bRun, Theme.Go);
                FormClosing += (s, e) => { if (Running) { stop = true; e.Cancel = true; Info("Opresc scrierea… închide din nou după ce se termină.", Ui.Warn); } };
                Fill();
            }

            bool filling;
            void Info(string s, Color c) { lInfo.Text = s; lInfo.ForeColor = c; }

            internal void Fill()
            {
                filling = true;
                g.Rows.Clear();
                foreach (var it in Items)
                {
                    var d = it.Def;
                    g.Rows.Add(d.DisplayName, d.Slave.ToString(CultureInfo.InvariantCulture), AreaInfo.Short(d.Area) + " " + d.Address, Ui.Modicon(d.Area, d.Address), Codec.Name(d.Type) + (AreaInfo.IsBit(d.Area) ? "" : " " + Codec.OrderLabel(d.Type, d.Order)), it.Text, d.Unit, "");
                }
                filling = false;
                for (int i = 0; i < Items.Count; i++) Check(i);
                Info(Items.Count == 0 ? "Lista e goală." : Ui.Count(Items.Count, "valoare", "valori") + (path.Length > 0 ? "  ·  " + Path.GetFileNameWithoutExtension(path) : ""), Ui.Muted);
            }

            void Result(int i, string s, Color c) { if (i >= g.Rows.Count) return; g.Rows[i].Cells[CRes].Value = s; g.Rows[i].Cells[CRes].Style.ForeColor = c; }

            bool Check(int i)
            {
                ushort[] w; bool on; string err;
                bool ok = Items[i].Encode(out w, out on, out err);
                Result(i, ok ? "" : err, Ui.Err);
                return ok;
            }

            internal bool Start(bool ask)
            {
                g.EndEdit();
                if (main.WriteRefused()) { Info("„Doar citire” e bifat.", Ui.Warn); return false; }
                var c = main.client;
                if (c == null) { Info("Conectează-te întâi.", Ui.Err); return false; }
                if (Items.Count == 0) { Info("Lista e goală.", Ui.Err); return false; }
                int bad = 0;
                for (int i = 0; i < Items.Count; i++) if (!Check(i)) bad++;
                if (bad > 0) { Info(Ui.Count(bad, "valoare greșită", "valori greșite") + ". Nu am scris nimic.", Ui.Err); return false; }
                var ids = new List<byte>();
                if (tbIds.Text.Trim().Length > 0)
                {
                    var u = new bool[256]; bool any; string err;
                    if (!ModbusSlave.ParseUnits(tbIds.Text, u, out any, out err) || any) { Info(err ?? "Scrie ID-uri concrete, ex. 1-20.", Ui.Err); return false; }
                    for (int i = 1; i <= 247; i++) if (u[i]) ids.Add((byte)i);
                }
                int devices = ids.Count, total = Items.Count * Math.Max(1, ids.Count);
                if (ask && Ui.Ask(this, "Confirmă scrierea",
                    "Scriu " + Ui.Count(Items.Count, "valoare", "valori") + (devices > 0 ? " în " + Ui.Count(devices, "aparat", "aparate") + " (ID " + tbIds.Text.Trim() + "), " + total + " de scrieri în total" : "") + ".\n" + main.connDescription,
                    "Valorile dinainte se citesc întâi, ca să le poți pune la loc.", 1, "Scrie", "Anulează") != 0) return false;
                Running = true; stop = false; bRun.Text = "Oprește"; bRevert.Enabled = false; g.ReadOnly = true;
                pb.Visible = true; pb.Maximum = total; pb.Value = 0;
                for (int i = 0; i < Items.Count; i++) Result(i, "", Ui.Muted);
                var items = new List<RecipeItem>(); foreach (var it in Items) items.Add(new RecipeItem { Def = it.Def.CloneDef(), Text = it.Text });
                bool multi = main.WriteMulti, stopErr = chkStop.Checked; string conn = main.connDescription;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var r = Recipe.Run(c, items, ids, multi, stopErr, conn, () => stop || main.client != c, x =>
                    {
                        try { BeginInvoke((Action)(() => { pb.Value = Math.Min(pb.Maximum, pb.Value + 1); Result(x.Item, (ids.Count > 1 ? "ID " + x.Id + ": " : "") + x.Text, x.Ok ? Ui.Ok : Ui.Err); })); } catch { }
                    });
                    try { BeginInvoke((Action)(() => Finish(r, items, total))); } catch { }
                });
                return true;
            }

            void Finish(List<RecipeResult> r, List<RecipeItem> items, int total)
            {
                Running = false; Done = r; doneItems = items;
                bRun.Text = "Pornește scrierea"; pb.Visible = false; g.ReadOnly = false;
                foreach (DataGridViewColumn c in g.Columns) c.ReadOnly = c.Index != CVal;
                int ok = 0; var badIds = new List<string>(); bool canRevert = false;
                foreach (var x in r)
                {
                    if (x.Old != null || x.OldOn != null) canRevert = true;
                    if (x.Ok) ok++; else if (!badIds.Contains(x.Id.ToString())) badIds.Add(x.Id.ToString());
                }
                bRevert.Enabled = canRevert;
                string s = ok + " din " + total + " scrise și verificate." + (badIds.Count > 0 ? " Probleme la ID " + string.Join(", ", badIds.ToArray()) + "." : "") + (r.Count < total ? " Oprit după " + r.Count + "." : "");
                Info(s, ok == total ? Ui.Ok : Ui.Warn);
                main.Notify("Listă de scrieri: " + s, ok == total ? Lv.Ok : Lv.Warn);
                if (!main.poller.Running && main.client != null) main.ReadOnce();
            }

            internal void StartRevert(bool ask)
            {
                var c = main.client;
                if (Running || Done == null || c == null || main.WriteRefused()) return;
                if (ask && Ui.Ask(this, "Pune la loc", "Scriu înapoi valorile citite înainte de ultima scriere?", main.connDescription, 1, "Pune la loc", "Anulează") != 0) return;
                Running = true; bRevert.Enabled = false; bRun.Enabled = false; Info("Pun la loc…", Ui.Muted);
                var d = Done; var it = doneItems; bool multi = main.WriteMulti; string conn = main.connDescription;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    int failed; int ok = Recipe.Revert(c, it, d, multi, conn, out failed);
                    try { BeginInvoke((Action)(() => { Running = false; Done = null; bRun.Enabled = true; for (int i = 0; i < g.Rows.Count; i++) Result(i, "", Ui.Muted); Info(Ui.Count(ok, "valoare pusă", "valori puse") + " la loc" + (failed > 0 ? ", " + failed + " au dat eroare (vezi jurnalul scrierilor)" : "") + ".", failed > 0 ? Ui.Err : Ui.Ok); if (!main.poller.Running && main.client != null) main.ReadOnce(); })); } catch { }
                });
            }

            void OpenFile()
            {
                if (Running) return;
                using (var d = new OpenFileDialog { Filter = "Listă de scrieri (*.mbr)|*.mbr", InitialDirectory = RecipesDir })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try { var l = Recipe.Parse(File.ReadAllText(d.FileName)); Items.Clear(); Items.AddRange(l); path = d.FileName; Done = null; bRevert.Enabled = false; Fill(); }
                    catch (Exception ex) { Info("Nu pot deschide: " + ex.Message, Ui.Err); }
                }
            }

            void SaveFile()
            {
                g.EndEdit();
                if (Items.Count == 0) { Info("Lista e goală.", Ui.Err); return; }
                using (var d = new SaveFileDialog { Filter = "Listă de scrieri (*.mbr)|*.mbr", InitialDirectory = RecipesDir, FileName = path.Length > 0 ? Path.GetFileName(path) : "setari.mbr" })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try { SafeFile.WriteAllText(d.FileName, Recipe.Serialize(Items), new UTF8Encoding(true)); path = d.FileName; Info("Salvat: " + Path.GetFileName(path), Ui.Ok); }
                    catch (Exception ex) { Info("Nu pot salva: " + ex.Message, Ui.Err); }
                }
            }
        }
    }
}
