using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Importing registers from a table: pasted from Excel (Ctrl+V) or from a CSV / TXT file.
    // Columns are recognized by header (Name, Address, Type, Scale, Unit…, in Romanian or English), including the “Harta registri” format.
    public partial class MainForm
    {
        void PasteFromClipboard()
        {
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { }
            if (string.IsNullOrEmpty(text) || (text.IndexOf('\t') < 0 && text.IndexOf('\n') < 0 && text.IndexOf(';') < 0 && text.IndexOf(',') < 0))
            {
                Notify(Lang.T("There is no table in the clipboard. Copy the rows from Excel (with the header) and press Ctrl+V in the table."), Lv.Warn, false);
                return;
            }
            ShowImport(text, "clipboard");
        }

        void ImportFileDialog()
        {
            using (var d = new OpenFileDialog { Filter = Lang.T("Text table (*.csv;*.txt)|*.csv;*.txt|All files|*.*") })
                if (d.ShowDialog(this) == DialogResult.OK) ImportFile(d.FileName);
        }

        void ImportFile(string path)
        {
            try { ShowImport(DecodeText(File.ReadAllBytes(path)), Path.GetFileName(path)); }
            catch (Exception ex) { Notify(Lang.T("Import failed: cannot read ") + Path.GetFileName(path) + " (" + ex.Message + ")", Lv.Error); MessageBox.Show(this, ex.Message, Lang.T("Cannot read the file"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        // UTF-8 if valid, otherwise the Windows ANSI code page (1250 on a Romanian Windows)
        static string DecodeText(byte[] b)
        {
            int skip = (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) ? 3 : 0;
            try { return new UTF8Encoding(false, true).GetString(b, skip, b.Length - skip); }
            catch (DecoderFallbackException) { }
            Encoding enc = Encoding.Default;
            if (enc.CodePage == 65001) try { enc = Encoding.GetEncoding(1250); } catch { }
            return enc.GetString(b);
        }

        void ShowImport(string text, string source)
        {
            List<Tag> result; bool replace;
            using (var d = new ImportDialog(text, source))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                result = d.Result; replace = d.Replace;
            }
            if (result.Count == 0) return;
            PushUndo((replace ? Lang.T("Replace the list with ") : Lang.T("Import ")) + result.Count + Lang.T(" registers from ") + source);
            lock (tagsLock) { if (replace) tags.Clear(); tags.AddRange(result); }
            RebuildKeepSelection(result);
            ScrollToLastVisible();
            Notify(Lang.T("Imported ") + result.Count + Lang.T(" registers from ") + source + Lang.T("  (Ctrl+Z = undo)"));
        }
    }

    enum ImpField { Ignore, Name, Address, Plc, Slave, Area, Type, Order, Scale, Unit }

    class ImportDialog : AppForm
    {
        readonly List<string[]> rows;
        readonly int cols;
        int headerRow = -1;
        readonly List<ComboBox> maps = new List<ComboBox>();
        CheckBox chkHeader;
        RadioButton rBase0, rBase1, rModicon, rAdd, rReplace;
        NumericUpDown nSlave;
        ComboBox cArea, cType, cOrder, cModel;
        DataGridView preview;
        Label lSummary;
        Button bOk;
        bool loading = true;
        public List<Tag> Result = new List<Tag>();
        public bool Replace { get { return rReplace.Checked; } }

        static readonly string[] FieldNames = { Lang.T("— ignore —"), Lang.T("Name"), Lang.T("Address"), Lang.T("PLC address (HD0…)"), "Slave ID", Lang.T("Area"), Lang.T("Data type"), Lang.T("Order"), Lang.T("Scale"), Lang.T("Unit") };

        public ImportDialog(string text, string source)
        {
            Text = Lang.T("Import registers from ") + source;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; ShowInTaskbar = false;
            Size = new Size(1080, 720);
            MinimumSize = new Size(760, 520);

            rows = ParseTable(text);
            foreach (var r in rows) cols = Math.Max(cols, r.Length);
            headerRow = DetectHeader();

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(10) };
            for (int i = 0; i < 6; i++) root.RowStyles.Add(new RowStyle(i == 4 ? SizeType.Percent : SizeType.AutoSize, 100));
            Controls.Add(root);

            root.Controls.Add(new Label
            {
                AutoSize = true, Margin = new Padding(0, 0, 0, 6),
                Text = Lang.T("Found ") + (rows.Count - (headerRow >= 0 ? headerRow + 1 : 0)) + Lang.T(" rows and ") + cols + Lang.T(" columns. Check what each column contains – guessed from the header:")
            }, 0, 0);

            var mapPanel = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 0, 0, 6) };
            for (int c = 0; c < cols; c++)
            {
                var box = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 10, 4) };
                box.Controls.Add(new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(160, 0), Text = ColLetter(c) + ": " + Short(Sample(c)) });
                var cb = Ui.Combo(150);
                foreach (var f in FieldNames) cb.Items.Add(f);
                cb.SelectedIndex = 0;
                cb.SelectedIndexChanged += (s, e) => Recalc();
                maps.Add(cb);
                box.Controls.Add(cb);
                mapPanel.Controls.Add(box);
            }
            root.Controls.Add(mapPanel, 0, 1);

            var opts = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 0, 0, 4) };
            chkHeader = new CheckBox { Text = headerRow >= 0 ? Lang.T("Header on row ") + (headerRow + 1) : Lang.T("The first line is a header"), AutoSize = true, Checked = headerRow >= 0, Margin = new Padding(0, 5, 16, 0) };
            chkHeader.CheckedChanged += (s, e) => { if (chkHeader.Checked && headerRow < 0) headerRow = 0; if (!chkHeader.Checked) headerRow = -1; Recalc(); };
            opts.Controls.Add(chkHeader);
            opts.Controls.Add(new Label { Text = Lang.T("The addresses are:"), AutoSize = true, Margin = new Padding(0, 5, 4, 0) });
            rBase0 = new RadioButton { Text = "0-based", AutoSize = true, Checked = true };
            rBase1 = new RadioButton { Text = Lang.T("1-based (subtract 1)"), AutoSize = true };
            rModicon = new RadioButton { Text = Lang.T("Modicon (40001 → area from the number)"), AutoSize = true };
            foreach (var r in new[] { rBase0, rBase1, rModicon }) { r.CheckedChanged += (s, e) => Recalc(); opts.Controls.Add(r); }
            opts.Controls.Add(new Label { Text = Lang.T("PLC model:"), AutoSize = true, Margin = new Padding(16, 5, 4, 0) });
            cModel = Ui.Combo(200); cModel.DropDownWidth = 360;
            cModel.Items.Add(new Item<int>(-1, Lang.T("— no PLC —")));
            for (int i = 0; i < Plc.Models.Count; i++) cModel.Items.Add(new Item<int>(i, Plc.Models[i].Name));
            Ui.Select(cModel, Plc.Get(AddrSync.PlcIndex) != null ? AddrSync.PlcIndex : -1);
            if (cModel.SelectedIndex < 0) cModel.SelectedIndex = 0;
            cModel.SelectedIndexChanged += (s, e) => Recalc();
            opts.Controls.Add(cModel);
            root.Controls.Add(opts, 0, 2);

            var defs = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 0, 0, 6) };
            defs.Controls.Add(new Label { Text = Lang.T("Where missing from the table:   Slave ID"), AutoSize = true, Margin = new Padding(0, 5, 4, 0) });
            nSlave = new NumericUpDown { Minimum = 0, Maximum = 255, Value = 1, Width = 60 };
            nSlave.ValueChanged += (s, e) => Recalc();
            defs.Controls.Add(nSlave);
            defs.Controls.Add(new Label { Text = Lang.T("Area"), AutoSize = true, Margin = new Padding(12, 5, 4, 0) });
            cArea = Ui.AreaCombo(false); Ui.Select(cArea, Area.HoldingRegister);
            cArea.SelectedIndexChanged += (s, e) => Recalc();
            defs.Controls.Add(cArea);
            defs.Controls.Add(new Label { Text = Lang.T("Type"), AutoSize = true, Margin = new Padding(12, 5, 4, 0) });
            cType = Ui.TypeCombo();
            defs.Controls.Add(cType);
            defs.Controls.Add(new Label { Text = Lang.T("Order"), AutoSize = true, Margin = new Padding(12, 5, 4, 0) });
            cOrder = Ui.OrderCombo(); cOrder.Width = 210;
            Ui.FillOrders(cOrder, Ui.Get<DataType>(cType));
            cType.SelectedIndexChanged += (s, e) => { Ui.FillOrders(cOrder, Ui.Get<DataType>(cType)); Recalc(); };
            cOrder.SelectedIndexChanged += (s, e) => Recalc();
            defs.Controls.Add(cOrder);
            root.Controls.Add(defs, 0, 3);

            preview = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersVisible = false, BackgroundColor = SystemColors.Window, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
            };
            preview.DefaultCellStyle.Font = new Font("Consolas", 9.5f);
            foreach (var h in new[] { Lang.T("Name"), "Slave", Lang.T("Area"), Lang.T("Address"), "Modicon", Lang.T("Type"), Lang.T("Order"), Lang.T("Scale"), Lang.T("Unit"), Lang.T("Problem") })
                preview.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, SortMode = DataGridViewColumnSortMode.NotSortable });
            int[] w = { 260, 50, 80, 70, 80, 80, 90, 60, 70, 260 };
            for (int i = 0; i < w.Length; i++) preview.Columns[i].Width = w[i];
            root.Controls.Add(preview, 0, 4);

            var bottom = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
            lSummary = new Label { AutoSize = true, Margin = new Padding(0, 6, 20, 0) };
            rAdd = new RadioButton { Text = Lang.T("Add to the list"), AutoSize = true, Checked = true, Margin = new Padding(0, 4, 6, 0) };
            rReplace = new RadioButton { Text = Lang.T("Replace the list"), AutoSize = true, Margin = new Padding(0, 4, 20, 0) };
            bOk = new Button { Text = Lang.T("Import"), AutoSize = true };
            var bCancel = new Button { Text = Lang.T("Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
            bOk.Click += (s, e) => { if (Result.Count > 0) DialogResult = DialogResult.OK; };
            bottom.Controls.Add(lSummary); bottom.Controls.Add(rAdd); bottom.Controls.Add(rReplace); bottom.Controls.Add(bOk); bottom.Controls.Add(bCancel);
            root.Controls.Add(bottom, 0, 5);
            AcceptButton = bOk; CancelButton = bCancel;

            GuessMapping();
            loading = false;
            Recalc();
        }

        // ---------- the table ----------

        static List<string[]> ParseTable(string text)
        {
            text = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            int nl = text.IndexOf('\n');
            string first = nl < 0 ? text : text.Substring(0, nl);
            char sep = text.IndexOf('\t') >= 0 ? '\t' : (first.IndexOf(';') >= 0 ? ';' : ',');
            var rows = new List<string[]>();
            var cur = new List<string>();
            var field = new StringBuilder();
            bool inQ = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inQ)
                {
                    if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; } else inQ = false; }
                    else field.Append(c);
                }
                else if (c == '"' && field.Length == 0) inQ = true;
                else if (c == sep) { cur.Add(field.ToString().Trim()); field.Length = 0; }
                else if (c == '\n') { cur.Add(field.ToString().Trim()); field.Length = 0; Add(rows, cur); cur = new List<string>(); }
                else field.Append(c);
            }
            if (field.Length > 0 || cur.Count > 0) { cur.Add(field.ToString().Trim()); Add(rows, cur); }
            return rows;
        }

        static void Add(List<string[]> rows, List<string> cur)
        {
            foreach (var x in cur) if (x.Length > 0) { rows.Add(cur.ToArray()); return; }
        }

        string Cell(int r, int c) { return c < rows[r].Length ? rows[r][c] : ""; }

        string Sample(int c)
        {
            if (headerRow >= 0 && Cell(headerRow, c).Length > 0) return Cell(headerRow, c);
            for (int r = Math.Max(0, headerRow + 1); r < rows.Count && r < headerRow + 30; r++) if (Cell(r, c).Length > 0) return Lang.T("“") + Cell(r, c) + "”";
            return Lang.T("(empty)");
        }

        static string Short(string s) { return s.Length > 28 ? s.Substring(0, 26) + "…" : s; }

        static string ColLetter(int c) { string s = ""; c++; while (c > 0) { int m = (c - 1) % 26; s = (char)('A' + m) + s; c = (c - 1) / 26; } return s; }

        static string Norm(string s)
        {
            var d = (s ?? "").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (var ch in d) if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            return sb.ToString().ToLowerInvariant().Trim();
        }

        // ---------- recognizing the columns ----------

        static ImpField HeaderField(string h, out bool modicon)
        {
            modicon = false;
            var n = Norm(h).Replace("_", " ").Replace(".", "").Trim();
            if (n.Length == 0) return ImpField.Ignore;
            if (n == "id io" || n == "idio") return ImpField.Ignore;                       // the SCADA ID, not the slave
            if (n.Contains("modicon")) { modicon = true; return ImpField.Address; }
            if (n.Contains("plc") || n == "operand" || n == "xinje" || n.Contains("registru plc")) return ImpField.Plc;
            if (n == "slave" || n == "slave id" || n == "id" || n == "unit id" || n == "unitid" || n == "adresa slave" || n == "nod" || n == "device id" || n == "id slave") return ImpField.Slave;
            if (n.Contains("tip registru") || n == "zona" || n == "area" || n.Contains("register type") || n == "tabel" || n == "functie" || n == "function" || n == "fc" || n == "tip reg") return ImpField.Area;
            if (n.Contains("tip data") || n.Contains("tip date") || n == "tip" || n == "type" || n.Contains("data type") || n == "format" || n == "datatype" || n == "tip de date") return ImpField.Type;
            if (n.Contains("ordine") || n.Contains("order") || n.Contains("endian") || n == "swap") return ImpField.Order;
            if (n.Contains("scal") || n == "factor" || n.Contains("multipl") || n == "gain" || n.Contains("rezolut") || n.Contains("resolution") || n.StartsWith("observat")) return ImpField.Scale;
            if (n == "unitate" || n == "unit" || n == "um" || n == "u m" || n.Contains("unitate de masura") || n == "units" || n == "valori" || n == "unitati") return ImpField.Unit;
            if (n.Contains("adres") || n.Contains("address") || n == "addr" || n.Contains("registru") || n.Contains("register") || n == "reg" || n == "offset" || n.Contains("modbus")) return ImpField.Address;
            if (n.Contains("nume") || n.Contains("name") || n.Contains("descriere") || n.Contains("description") || n.Contains("parametru") || n.Contains("denumire")
                || n == "tag" || n.Contains("variabil") || n.Contains("comentariu") || n.Contains("comment") || n.Contains("semnificatie") || n.Contains("marime")) return ImpField.Name;
            return ImpField.Ignore;
        }

        int DetectHeader()
        {
            int best = -1, bestScore = 1;
            for (int r = 0; r < rows.Count && r < 5; r++)
            {
                int score = 0;
                for (int c = 0; c < rows[r].Length; c++) { bool m; if (HeaderField(rows[r][c], out m) != ImpField.Ignore) score++; }
                if (score > bestScore) { bestScore = score; best = r; }
            }
            return best;
        }

        static readonly Regex PlcRx = new Regex(@"^[A-Za-z]{1,4}\s*\d+(\.\d+)?$");

        void GuessMapping()
        {
            bool modiconHeader = false;
            var used = new HashSetLite();
            for (int c = 0; c < cols; c++)
            {
                ImpField f = ImpField.Ignore;
                if (headerRow >= 0)
                {
                    bool m;
                    f = HeaderField(Cell(headerRow, c), out m);
                    if (m) modiconHeader = true;
                }
                if (f == ImpField.Ignore) f = GuessFromValues(c, used);
                // a second column with the same role (e.g. “Registru” under both read and write in Harta registri) stays as a spare
                maps[c].SelectedIndex = (int)f;
                used.Add((int)f);
            }
            // only by header: values such as 41088 may be real 0-based addresses (Xinje HD0, Schneider 45099)
            if (modiconHeader) rModicon.Checked = true;
        }

        ImpField GuessFromValues(int c, HashSetLite used)
        {
            int n = 0, ints = 0, plc = 0, types = 0, orders = 0, text = 0;
            for (int r = headerRow + 1; r < rows.Count && n < 50; r++)
            {
                var v = Cell(r, c);
                if (v.Length == 0) continue;
                n++;
                int i;
                if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) ints++;
                else if (PlcRx.IsMatch(v)) plc++;
                DataType dt; WordOrder? o;
                if (ParseTypeLoose(v, out dt, out o)) types++;
                WordOrder wo;
                if (ParseOrderLoose(v, out wo)) orders++;
                if (v.Length > 3 && !PlcRx.IsMatch(v)) text++;
            }
            if (n == 0) return ImpField.Ignore;
            if (types * 2 > n && !used.Contains((int)ImpField.Type)) return ImpField.Type;
            if (orders * 2 > n && !used.Contains((int)ImpField.Order)) return ImpField.Order;
            if (plc * 2 > n && !used.Contains((int)ImpField.Plc) && !used.Contains((int)ImpField.Address)) return ImpField.Plc;
            if (ints * 2 > n && !used.Contains((int)ImpField.Address)) return ImpField.Address;
            if (text * 2 > n && !used.Contains((int)ImpField.Name)) return ImpField.Name;
            return ImpField.Ignore;
        }

        // “FLOAT32”, “Float (CDAB)”, “REAL”, “DWORD”, “U16”, “BIT”…
        public static bool ParseTypeLoose(string v, out DataType t, out WordOrder? order)
        {
            order = null; t = DataType.Int16;
            var n = Norm(v).Replace(" ", "").Replace("-", "").Replace("_", "");
            if (n.Length == 0) return false;
            WordOrder o;
            var m = Regex.Match(n, "(abcd|cdab|badc|dcba)");
            if (m.Success && Enum.TryParse(m.Value.ToUpperInvariant(), out o)) order = o;
            else if (n.Contains("swap") || n.Contains("inversat")) order = WordOrder.CDAB;
            if (n.StartsWith("bool") || n == "bit" || n == "boolean" || n == "coil" || n == "bitdinreg") { t = DataType.Bool; return true; }
            if (n.StartsWith("float64") || n.StartsWith("double") || n.StartsWith("lreal") || n == "f64" || n.StartsWith("real64")) { t = DataType.Float64; return true; }
            if (n.StartsWith("float") || n.StartsWith("real") || n == "f32" || n.StartsWith("single") || n.StartsWith("ieee")) { t = DataType.Float32; return true; }
            if (n.StartsWith("uint64") || n.StartsWith("ulint") || n == "u64" || n.StartsWith("unsigned64")) { t = DataType.UInt64; return true; }
            if (n.StartsWith("int64") || n.StartsWith("lint") || n == "i64" || n == "s64" || n.StartsWith("signed64")) { t = DataType.Int64; return true; }
            if (n.StartsWith("uint32") || n.StartsWith("udint") || n.StartsWith("dword") || n == "u32" || n.StartsWith("ulong") || n.StartsWith("unsigned32")) { t = DataType.UInt32; return true; }
            if (n.StartsWith("int32") || n.StartsWith("dint") || n == "i32" || n == "s32" || n.StartsWith("long") || n.StartsWith("signed32")) { t = DataType.Int32; return true; }
            if (n.StartsWith("hex")) { t = DataType.Hex16; return true; }
            if (n.StartsWith("bin") || n.StartsWith("bitmap") || n.StartsWith("bits")) { t = DataType.Bin16; return true; }
            if (n.StartsWith("uint16") || n == "uint" || n.StartsWith("word") || n == "u16" || n.StartsWith("ushort") || n.StartsWith("unsigned")) { t = DataType.UInt16; return true; }
            if (n.StartsWith("int16") || n == "int" || n == "i16" || n == "s16" || n.StartsWith("short") || n.StartsWith("signed")) { t = DataType.Int16; return true; }
            return false;
        }

        static bool ParseOrderLoose(string v, out WordOrder o)
        {
            var n = Norm(v).Replace(" ", "").Replace("-", "").Replace("_", "");
            o = WordOrder.ABCD;
            if (n == "abcd" || n == "ab" || n == "bigendian" || n == "be" || n == "normal" || n == "abcdefgh") { o = WordOrder.ABCD; return true; }
            if (n == "cdab" || n == "wordswap" || n == "swapped" || n == "littleendianwordswap" || n == "lowfirst" || n == "ghefcdab") { o = WordOrder.CDAB; return true; }
            if (n == "badc" || n == "ba" || n == "byteswap" || n == "badcfehg") { o = WordOrder.BADC; return true; }
            if (n == "dcba" || n == "littleendian" || n == "le" || n == "hgfedcba") { o = WordOrder.DCBA; return true; }
            return false;
        }

        static WordOrder? OrderInText(string v)
        {
            var n = Norm(v);
            if (n.Length == 0) return null;
            var m = Regex.Match(n, @"\b(abcd|cdab|badc|dcba|ghefcdab|badcfehg|hgfedcba|abcdefgh)\b");
            if (m.Success)
            {
                WordOrder o;
                if (ParseOrderLoose(m.Value, out o)) return o;
            }
            if (n.Contains("octeti inversati") || n.Contains("(ba)")) return WordOrder.BADC;
            return null;
        }

        static bool ParseArea(string v, out Area a)
        {
            var n = Norm(v);
            a = Area.HoldingRegister;
            if (n.Length == 0) return false;
            if (n.Contains("hold") || n.StartsWith("4x") || n == "hr" || n == "fc03" || n == "03" || n.Contains("4x hr")) { a = Area.HoldingRegister; return true; }
            if (n.Contains("input reg") || n == "input" || n.StartsWith("3x") || n == "ir" || n == "fc04" || n == "04") { a = Area.InputRegister; return true; }
            if (n.Contains("coil") || n.StartsWith("0x") || n.Contains("bobin") || n == "fc01" || n == "01") { a = Area.Coil; return true; }
            if (n.Contains("discret") || n.StartsWith("1x") || n == "di" || n == "fc02" || n == "02") { a = Area.DiscreteInput; return true; }
            return false;
        }

        // “0.1”, “/10”, “x10”, “Trebuie impartit la 10” (divide by 10), “Se inmulteste cu 2” (multiply by 2)
        static bool ParseScaleLoose(string v, out double d)
        {
            d = 1;
            var n = Norm(v).Replace(',', '.');
            if (n.Length == 0) return false;
            var m = Regex.Match(n, @"(impart\w*|/|:)\s*(la\s*)?(\d+(\.\d+)?)");
            double x;
            if (m.Success && double.TryParse(m.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out x) && x != 0) { d = 1 / x; return true; }
            m = Regex.Match(n, @"(inmult\w*|[x×*])\s*(cu\s*)?(\d+(\.\d+)?)");
            if (m.Success && double.TryParse(m.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out x) && x != 0)
            {
                // “Se scrie valoarea x10” (the write side of Harta registri): the register holds value × 10 → scale 0.1
                d = n.Contains("scrie") ? 1 / x : x;
                return true;
            }
            if (double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out x) && x != 0) { d = x; return true; }
            return false;
        }

        // ---------- the result ----------

        List<int> ColsFor(ImpField f)
        {
            var l = new List<int>();
            for (int c = 0; c < maps.Count; c++) if (maps[c].SelectedIndex == (int)f) l.Add(c);
            return l;
        }

        string First(int r, List<int> cs)
        {
            foreach (var c in cs) { var v = Cell(r, c); if (v.Length > 0) return v; }
            return "";
        }

        void Recalc()
        {
            if (loading) return;
            Result = new List<Tag>();
            preview.Rows.Clear();
            var cName = ColsFor(ImpField.Name); var cAddr = ColsFor(ImpField.Address); var cPlc = ColsFor(ImpField.Plc);
            var cSlave = ColsFor(ImpField.Slave); var cAreaC = ColsFor(ImpField.Area); var cTypeC = ColsFor(ImpField.Type);
            var cOrd = ColsFor(ImpField.Order); var cScale = ColsFor(ImpField.Scale); var cUnit = ColsFor(ImpField.Unit);
            var model = Plc.Get(Ui.Get<int>(cModel));
            var defArea = Ui.Get<Area>(cArea); var defType = Ui.Get<DataType>(cType); var defOrder = Ui.Get<WordOrder>(cOrder);
            int bad = 0;
            var gridRows = new List<DataGridViewRow>();
            for (int r = headerRow + 1; r < rows.Count; r++)
            {
                string problem = null;
                var t = new Tag { Slave = (byte)nSlave.Value, Area = defArea, Type = defType, Order = defOrder };
                Area a;
                string areaText = First(r, cAreaC);
                bool areaGiven = ParseArea(areaText, out a);
                if (areaGiven) t.Area = a;

                string addrText = First(r, cAddr), plcText = First(r, cPlc);
                int addr = -1;
                if (addrText.Length > 0)
                {
                    if (rModicon.Checked)
                    {
                        Area ma;
                        if (Ui.TryParseModicon(addrText, out ma, out addr)) t.Area = ma;
                        else { addr = -1; problem = Lang.T("“") + addrText + Lang.T("” is not a Modicon address"); }
                    }
                    else
                    {
                        int v;
                        if (Ui.ParseAddr(addrText, out v)) addr = rBase1.Checked ? v - 1 : v;
                        if (addr < 0) problem = Lang.T("invalid address “") + addrText + "”";
                    }
                }
                else if (plcText.Length > 0)
                {
                    Area pa; int pAddr; string err;
                    if (model == null) problem = Lang.T("choose the PLC model (above)");
                    else if (Plc.TryParse(model, plcText, areaGiven ? (Area?)t.Area : null, out pa, out pAddr, out err)) { t.Area = pa; addr = pAddr; }
                    else problem = err;
                }
                else problem = Lang.T("no address");
                t.Address = Math.Max(0, addr);

                string sl = First(r, cSlave);
                if (sl.Length > 0)
                {
                    byte b;
                    if (byte.TryParse(sl, NumberStyles.Integer, CultureInfo.InvariantCulture, out b)) t.Slave = b;
                    else if (problem == null) problem = Lang.T("Invalid slave ID “") + sl + "”";
                }

                DataType dt; WordOrder? oHint = null;
                string typeText = First(r, cTypeC);
                if (typeText.Length > 0 && ParseTypeLoose(typeText, out dt, out oHint))
                {
                    if (dt == DataType.Bool && !AreaInfo.IsBit(t.Area) && !areaGiven) t.Area = Area.Coil;
                    if (dt != DataType.Bool) t.Type = dt;
                }
                if (AreaInfo.IsBit(t.Area)) t.Type = DataType.Bool;
                else if (t.Type == DataType.Bool) t.Type = DataType.Int16;

                WordOrder wo;
                string ordText = First(r, cOrd);
                WordOrder? obsOrder = OrderInText(First(r, cScale));   // “Ordine CDAB” in the notes (the Harta registri export)
                if (ordText.Length > 0 && ParseOrderLoose(ordText, out wo)) t.Order = wo;
                else if (oHint.HasValue) t.Order = oHint.Value;
                else if (obsOrder.HasValue) t.Order = obsOrder.Value;
                else if (model != null && cPlc.Count > 0) t.Order = model.DefaultOrder;
                t.Order = Codec.Normalize(t.Type, t.Order);

                double sc;
                if (!AreaInfo.IsBit(t.Area) && ParseScaleLoose(First(r, cScale), out sc)) t.Scale = sc;
                string unit = First(r, cUnit);
                // short unit (V, kWh) or list of states (“0=Off, 1=On”); “0=NU, 1=DA” on bits is the default and is not kept
                if (MainForm.IsEnumUnit(unit) ? unit.Length <= 200 && Norm(unit).Replace(" ", "") != "0=nu,1=da" : unit.Length <= 16 && !AreaInfo.IsBit(t.Area)) t.Unit = unit;
                t.Name = First(r, cName);
                if (t.Name.Length == 0) t.Name = plcText.Length > 0 ? plcText.ToUpperInvariant() : t.AutoName();
                if (problem == null && t.Address + t.Words - 1 > 65535) problem = Lang.T("goes past address 65535");
                if (problem != null)
                {
                    // title / section row (a single text on the row): skipped without counting it as a problem
                    int filled = 0;
                    foreach (var x in rows[r]) if (x.Length > 0) filled++;
                    if (filled <= 1) continue;
                }

                var gr = new DataGridViewRow();
                gr.CreateCells(preview, t.Name, t.Slave, AreaInfo.Short(t.Area), problem == null ? t.Address.ToString(CultureInfo.InvariantCulture) : (addrText.Length > 0 ? addrText : plcText),
                    problem == null ? Ui.Modicon(t.Area, t.Address) : "", Codec.Name(t.Type), Codec.OrderLabel(t.Type, t.Order),
                    AreaInfo.IsBit(t.Area) ? "" : Codec.Fmt(t.Scale), t.Unit, problem ?? "");
                if (problem != null) { gr.DefaultCellStyle.ForeColor = Ui.Err; gr.DefaultCellStyle.BackColor = Color.FromArgb(253, 240, 240); bad++; }
                else Result.Add(t);
                if (gridRows.Count < 3000) gridRows.Add(gr);
            }
            preview.Rows.AddRange(gridRows.ToArray());
            lSummary.Text = Result.Count + Lang.T(" registers to import") + (bad > 0 ? "  •  " + bad + Lang.T(" rows skipped (red)") : "");
            lSummary.ForeColor = Result.Count > 0 ? Ui.Ok : Ui.Err;
            bOk.Enabled = Result.Count > 0;
        }

        // .NET 4.0 without System.Core: a simple set of ints
        class HashSetLite
        {
            readonly List<int> l = new List<int>();
            public void Add(int x) { if (!l.Contains(x)) l.Add(x); }
            public bool Contains(int x) { return l.Contains(x); }
        }
    }
}
