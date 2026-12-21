using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // 1.12 – ajutor pentru utilizator:
    //  U5  „Doar citire”: nicio scriere nu pleacă din program (tabel, fereastra Scriere, coil, cadre de scriere din Terminal)
    //  U3  F1 deschide manualul la secțiunea tab-ului curent
    //  U4  „Găsește tipul după valoare”: scrii ce arată afișajul aparatului, programul arată combinațiile care se potrivesc
    public partial class MainForm
    {
        // ---------- U5: doar citire ----------

        CheckBox chkReadOnly;

        bool ReadOnlyMode { get { return chkReadOnly != null && chkReadOnly.Checked; } }

        void BuildReadOnlyToggle(Control bar)
        {
            chkReadOnly = new CheckBox { Text = "Doar citire", AutoSize = true, Margin = new Padding(16, 5, 0, 0), Padding = new Padding(4, 1, 4, 1) };
            new ToolTip { AutoPopDelay = 15000 }.SetToolTip(chkReadOnly, "Cu bifa, programul nu trimite nicio scriere: nici din tabel, nici din fereastra Scriere,\nnici cadre Modbus de scriere din Terminal. Citirea și căutările merg ca înainte. Se ține minte la repornire.");
            chkReadOnly.CheckedChanged += (s, e) => ApplyReadOnly(true);
            bar.Controls.Add(chkReadOnly);
        }

        void ApplyReadOnly(bool tell)
        {
            bool on = ReadOnlyMode;
            ModbusClient.WritesBlocked = on;   // ultima barieră, chiar dacă o scriere e deja în curs
            chkReadOnly.Text = on ? "🔒 Doar citire" : "Doar citire";
            chkReadOnly.BackColor = on ? Theme.BrandBlack : Color.Transparent;
            chkReadOnly.ForeColor = on ? Color.White : Theme.Text;
            UpdateTitle(); UpdateNavStatus();
            if (tell) Notify(on ? "Doar citire: scrierile sunt blocate până scoți bifa." : "Scrierile sunt permise din nou.", on ? Lv.Info : Lv.Warn);
        }

        // true = scrierea e oprită (și utilizatorul află de ce)
        bool WriteRefused()
        {
            if (!ReadOnlyMode) return false;
            Notify("Nu am scris nimic: „Doar citire” e bifat (în Citire / scriere, lângă filtru).", Lv.Warn);
            return true;
        }

        static bool IsWriteFc(int fc) { return fc == 5 || fc == 6 || fc == 15 || fc == 16 || fc == 21 || fc == 22 || fc == 23; }

        // un cadru trimis din Terminal: RTU cu CRC bun, Modbus TCP sau ASCII, cu funcție de scriere
        internal static bool IsModbusWrite(byte[] d)
        {
            if (d == null) return false;
            if (d.Length >= 8 && d[2] == 0 && d[3] == 0 && ((d[4] << 8) | d[5]) == d.Length - 6) return IsWriteFc(d[7]);
            if (d.Length >= 4)
            {
                ushort crc = Crc16.Compute(d, 0, d.Length - 2);
                if (d[d.Length - 2] == (byte)(crc & 0xFF) && d[d.Length - 1] == (byte)(crc >> 8)) return IsWriteFc(d[1]);
            }
            if (d.Length >= 9 && d[0] == (byte)':')
            {
                int fc;
                var s = new string(new[] { (char)d[3], (char)d[4] });
                if (int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out fc)) return IsWriteFc(fc);
            }
            return false;
        }

        void SaveAssistSettings(Dictionary<string, string> d) { d["readonly"] = ReadOnlyMode ? "1" : "0"; }

        void LoadAssistSettings(Dictionary<string, string> d)
        {
            string v;
            if (d.TryGetValue("readonly", out v) && (v == "1") != chkReadOnly.Checked) chkReadOnly.Checked = v == "1";
            ApplyReadOnly(false);
        }

        // ---------- U3: F1 = manualul, la secțiunea tab-ului ----------

        internal static string ManualUrl(string path, int page) { return new Uri(path).AbsoluteUri + "#page=" + page; }

        internal void ShowManual(int tab)
        {
            var path = AboutForm.ManualPath;
            if (!File.Exists(path))
            {
                Notify("Nu găsesc manualul lângă program (" + AboutForm.ManualFile + ").", Lv.Warn, false);
                return;
            }
            int page = ManualPages.PageFor(tab);
            string where = "secțiunea " + ManualPages.SectionFor(tab) + ", pagina " + page;
            // un cititor de PDF pornit direct nu primește pagina; un browser da
            string arg = "\"" + ManualUrl(path, page) + "\"";
            foreach (var exe in new[] { "msedge.exe", "chrome.exe" })
                try { Process.Start(new ProcessStartInfo(exe, arg) { UseShellExecute = true }); Notify("Manualul: " + where + ".", Lv.Info, false); return; }
                catch { }
            try { Process.Start(path); Notify("Am deschis manualul. Pentru acest tab: " + where + ".", Lv.Info, false); }
            catch (Exception ex) { Notify("Nu pot deschide manualul: " + ex.Message, Lv.Warn, false); }
        }

        // ---------- U4: tipul după valoarea de pe afișaj ----------

        internal class TypeGuess
        {
            public int Address; public DataType Type; public WordOrder Order; public double Scale;
            public double Value; public string Text; public double Diff, Score; public ushort[] Raw;
        }

        // regs = registrele citite, de la adresa first; target = ce arată aparatul; tol = abaterea relativă acceptată (0.01 = 1 %)
        internal static List<TypeGuess> GuessTypes(ushort[] regs, int first, int address, double target, double tol, DataType current)
        {
            var res = new List<TypeGuess>();
            if (regs == null || target == 0 || double.IsNaN(target)) return res;
            var ints = new[] { 1, 0.1, 0.01, 0.001, 10, 100 };
            var floats = new[] { 1, 0.001, 1000 };
            for (int i = 0; i < regs.Length; i++)
            {
                int off = first + i - address;
                if (off < -2 || off > 2) continue;
                foreach (var type in Codec.RegisterTypes)
                {
                    if (type == DataType.Hex16 || type == DataType.Bin16) continue;
                    int n = Codec.Words(type);
                    if (i + n > regs.Length) continue;
                    var raw = new ushort[n];
                    Array.Copy(regs, i, raw, 0, n);
                    bool isFloat = type == DataType.Float32 || type == DataType.Float64;
                    bool signed = type == DataType.Int16 || type == DataType.Int32 || type == DataType.Int64;
                    foreach (var order in Codec.OrdersFor(type))
                    {
                        string txt;
                        double b = Codec.Decode(raw, 0, type, order, 1, out txt);
                        if (double.IsNaN(b) || double.IsInfinity(b) || b == 0) continue;
                        // la valori pozitive, INT și UINT sunt același lucru: păstrăm unul (cel de acum sau UINT)
                        if (!isFloat && b > 0 && signed && type != current) continue;
                        if (!isFloat && !signed && b > 0 && SignedTwin(type) == current && b <= MaxSigned(type)) continue;
                        foreach (var scale in isFloat ? floats : ints)
                        {
                            double v = Codec.Decode(raw, 0, type, order, scale, out txt);
                            double diff = Math.Abs(v - target) / Math.Abs(target);
                            if (diff > tol) continue;
                            double score = tol > 0 ? diff / tol : 0;
                            if (off != 0) score += 1.5 + Math.Abs(off);
                            score += scale == 1 ? 0 : scale == 0.1 ? 0.5 : scale == 0.01 ? 0.7 : scale == 0.001 ? 0.9 : 2;
                            score += type == DataType.Float32 ? 0 : n == 1 ? 0.3 : n == 2 ? 0.7 : isFloat ? 0.4 : 1.4;
                            // un float CDAB urmat de un registru gol seamănă cu un ABCD „tăiat”, decalat cu 1 (231,7 → 231)
                            if (type == DataType.Float32 && (raw[0] == 0 || raw[1] == 0) && diff > 1e-6) score += 3;
                            int oi = (int)order;
                            score += n == 1 ? (oi == (int)WordOrder.ABCD ? 0 : 1.5) : oi == (int)WordOrder.ABCD ? 0 : oi == (int)WordOrder.CDAB ? 0.1 : 0.8;
                            res.Add(new TypeGuess { Address = first + i, Type = type, Order = order, Scale = scale, Value = v, Text = txt, Diff = diff, Score = score, Raw = raw });
                        }
                    }
                }
            }
            res.Sort((a, b) => a.Score.CompareTo(b.Score));
            if (res.Count > 30) res.RemoveRange(30, res.Count - 30);
            return res;
        }

        static DataType SignedTwin(DataType t) { return t == DataType.UInt16 ? DataType.Int16 : t == DataType.UInt32 ? DataType.Int32 : DataType.Int64; }
        static double MaxSigned(DataType t) { return t == DataType.UInt16 ? short.MaxValue : t == DataType.UInt32 ? int.MaxValue : long.MaxValue; }

        // citește registrul și vecinii lui; dacă aparatul nu are toate adresele, încearcă tot mai puține
        static ushort[] ReadAround(ModbusClient c, Tag t, out int first)
        {
            Exception last = null;
            foreach (var w in new[] { new[] { -2, 8 }, new[] { 0, 4 }, new[] { 0, 2 }, new[] { 0, 1 } })
            {
                first = Math.Max(0, t.Address + w[0]);
                int n = Math.Min(65536 - first, t.Address + w[0] + w[1] - first);
                try { return c.ReadRegs(t.Slave, t.Area, first, n); }
                catch (ModbusException ex) { last = ex; }     // adresă inexistentă: mai puține registre
                catch (TimeoutException ex) { last = ex; }   // unele aparate tac în loc să dea excepție
            }
            first = t.Address;
            throw last;
        }

        void ShowTypeFinder()
        {
            var sel = SelectedTags();
            if (sel.Count != 1) { Notify("Alege un singur rând, cel cu registrul căutat.", Lv.Warn, false); return; }
            var t = sel[0];
            if (AreaInfo.IsBit(t.Area)) { Notify("La coil / discrete input nu e nimic de ghicit: valoarea e 0 sau 1.", Lv.Warn, false); return; }
            if (!Connected && t.Raw == null) { Notify("Conectează-te întâi, ca să pot citi registrul.", Lv.Warn, false); return; }
            using (var f = new TypeFinderForm(this, t)) f.ShowDialog(this);
        }

        void ApplyGuess(Tag t, TypeGuess g)
        {
            PushUndo("Tip după valoare – " + t.DisplayName);
            Scaling.ClearRange(t);
            t.Address = g.Address; t.Type = g.Type; t.Order = g.Order; t.Scale = g.Scale;
            t.Raw = g.Raw; t.Value = g.Value; t.ValueText = g.Text; t.HasValue = true; t.Error = false;
            t.ResetMinMax();
            RebuildKeepSelection(new List<Tag> { t });
            Notify(t.DisplayName + ": adresa " + t.Address + ", " + Codec.Name(t.Type) + " " + Codec.OrderLabel(t.Type, t.Order) + (t.Scale != 1 ? ", scala " + Codec.Fmt(t.Scale) : "") + " = " + t.ValueText + "  (Ctrl+Z = anulează)");
        }

        class TypeFinderForm : AppForm
        {
            readonly MainForm main; readonly Tag tag;
            internal readonly TextBox tbVal; internal readonly ComboBox cbTol; internal readonly ListView list;
            internal readonly Button bFind, bApply; readonly Label lInfo;
            internal bool Busy;

            public TypeFinderForm(MainForm main, Tag tag)
            {
                this.main = main; this.tag = tag;
                Text = "Găsește tipul după valoare";
                Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false;
                Size = new Size(800, 460); MinimumSize = new Size(620, 340);
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12, 10, 12, 10) };
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.Controls.Add(new Label { AutoSize = true, Margin = new Padding(0, 0, 0, 8), MaximumSize = new Size(750, 0),
                    Text = "Scrie valoarea de pe afișajul aparatului (sau din softul lui). Citesc registrul " + AreaInfo.Short(tag.Area) + " " + tag.Address + " de la ID " + tag.Slave + " și vecinii lui și arăt ce tip, ordine și scală dau acea valoare." }, 0, 0);
                var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 0, 0, 6) };
                bar.Controls.Add(Lbl("Valoarea de pe aparat:"));
                tbVal = new TextBox { Width = 120, Margin = new Padding(3, 4, 3, 3) };
                bar.Controls.Add(tbVal);
                bar.Controls.Add(Lbl("Abatere:"));
                cbTol = Ui.Combo(90);
                cbTol.Items.Add(new Item<double>(0.001, "0,1 %")); cbTol.Items.Add(new Item<double>(0.01, "1 %")); cbTol.Items.Add(new Item<double>(0.05, "5 %"));
                cbTol.SelectedIndex = 1;
                new ToolTip().SetToolTip(cbTol, "Cât poate diferi: valoarea se mișcă între privit și citit. La valori care fug repede, alege 5 %.");
                bar.Controls.Add(cbTol);
                bFind = new Button { Text = "Caută", AutoSize = true, Margin = new Padding(12, 2, 3, 3) };
                bFind.Click += (s, e) => Find();
                bar.Controls.Add(bFind);
                t.Controls.Add(bar, 0, 1);
                list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false, MultiSelect = false };
                list.Columns.Add("Valoare", 130, HorizontalAlignment.Right); list.Columns.Add("Tip", 80); list.Columns.Add("Ordine", 80); list.Columns.Add("Scală", 65, HorizontalAlignment.Right);
                list.Columns.Add("Adresă", 130); list.Columns.Add("Abatere", 80, HorizontalAlignment.Right); list.Columns.Add("Brut (hex)", 160);
                list.SelectedIndexChanged += (s, e) => bApply.Enabled = Selected != null;
                list.DoubleClick += (s, e) => Apply();
                t.Controls.Add(list, 0, 2);
                lInfo = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 6, 0, 0), MaximumSize = new Size(750, 0), Text = "Primul rând e cel mai probabil. Alege o valoare diferită de 0, cu cât mai multe cifre." };
                t.Controls.Add(lInfo, 0, 3);
                var btns = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
                var bClose = new Button { Text = "Închide", AutoSize = true, DialogResult = DialogResult.Cancel };
                bApply = new Button { Text = "Aplică pe rând", AutoSize = true, Enabled = false };
                bApply.Click += (s, e) => Apply();
                btns.Controls.Add(bClose); btns.Controls.Add(bApply);
                t.Controls.Add(btns, 0, 4);
                Controls.Add(t);
                AcceptButton = bFind; CancelButton = bClose;
                Theme.MarkPrimary(bFind, Theme.Blue);
                Shown += (s, e) => tbVal.Focus();
            }

            TypeGuess Selected { get { return list.SelectedItems.Count == 1 ? list.SelectedItems[0].Tag as TypeGuess : null; } }

            void Info(string s, Color c) { lInfo.Text = s; lInfo.ForeColor = c; }

            internal void Find()
            {
                if (Busy) return;
                double target;
                if (!Codec.TryParseNumber(tbVal.Text.Trim(), out target)) { Info("Scrie un număr, de exemplu 230,4.", Ui.Err); tbVal.Focus(); return; }
                if (target == 0) { Info("Cu 0 se potrivește orice registru gol. Alege un moment în care aparatul arată altă valoare.", Ui.Err); return; }
                double tol = Ui.Get<double>(cbTol);
                var c = main.client;
                Busy = true; bFind.Enabled = false;
                Info("Citesc…", Ui.Muted);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    ushort[] regs = null; int first = tag.Address; string err = null;
                    if (c != null) try { regs = ReadAround(c, tag, out first); } catch (Exception ex) { err = ex.Message; }
                    bool old = regs == null && tag.Raw != null;
                    if (old) { regs = (ushort[])tag.Raw.Clone(); first = tag.Address; }
                    try { BeginInvoke((Action)(() => Fill(regs, first, target, tol, err, old))); } catch { }
                });
            }

            void Fill(ushort[] regs, int first, double target, double tol, string err, bool old)
            {
                Busy = false; bFind.Enabled = true;
                list.Items.Clear(); bApply.Enabled = false;
                if (regs == null) { Info("Nu am putut citi registrul: " + err, Ui.Err); return; }
                var res = GuessTypes(regs, first, tag.Address, target, tol, tag.Type);
                foreach (var g in res)
                {
                    int off = g.Address - tag.Address;
                    var hex = new List<string>(); foreach (var w in g.Raw) hex.Add(w.ToString("X4"));
                    var it = new ListViewItem(new[] { g.Text, Codec.Name(g.Type), Codec.OrderLabel(g.Type, g.Order), Codec.Fmt(g.Scale),
                        g.Address + (off == 0 ? "" : "  (" + (off > 0 ? "+" : "−") + Math.Abs(off) + ")"), (g.Diff * 100).ToString("0.00", CultureInfo.CurrentCulture) + " %", string.Join(" ", hex.ToArray()) }) { Tag = g };
                    list.Items.Add(it);
                }
                string src = old ? (err != null ? "Citirea a eșuat (" + err + "); am folosit ultima valoare citită. " : "Neconectat: am folosit ultima valoare citită. ") : "";
                if (res.Count == 0) { Info(src + "Nicio combinație nu dă " + Codec.Fmt(target) + ". Încearcă abaterea 5 %, sau valoarea e în alt registru (Căutare registre).", Ui.Warn); return; }
                list.Items[0].Selected = true; list.Items[0].Focused = true;
                Info(src + (res.Count == 1 ? "O singură potrivire." : res.Count + " potriviri, cea mai probabilă prima. Dacă ai dubii, caută din nou când aparatul arată altă valoare."), old ? Ui.Warn : Ui.Ok);
            }

            internal void Apply()
            {
                var g = Selected;
                if (g == null) return;
                main.ApplyGuess(tag, g);
                DialogResult = DialogResult.OK;
                Close();
            }
        }
    }
}
