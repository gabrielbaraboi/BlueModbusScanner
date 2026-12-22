using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    public partial class MainForm
    {
        TabPage hexPage;
        TextBox tbHexIn, tbValIn;
        Label lblHexInfo, lblValErr;
        ComboBox cbHexStep, cbValType;
        CheckBox chkHFloat, chkHU32, chkHI32, chkH16, chkH64, chkHText, chkHFull;
        DataGridView gridVal;
        TableLayoutPanel hexGrids;
        readonly Dictionary<string, DataGridView> hexTables = new Dictionary<string, DataGridView>();
        readonly Dictionary<string, Control> hexGroups = new Dictionary<string, Control>();
        System.Windows.Forms.Timer hexDelay;

        static readonly WordOrder[] Orders4 = { WordOrder.ABCD, WordOrder.DCBA, WordOrder.BADC, WordOrder.CDAB };

        static string OrderTitle(WordOrder o, int bytes)
        {
            if (bytes == 2) return o == WordOrder.ABCD ? "Big Endian (AB)" : "Little Endian (BA)";
            string n = bytes == 8 ? (o == WordOrder.ABCD ? "ABCDEFGH" : o == WordOrder.DCBA ? "HGFEDCBA" : o == WordOrder.BADC ? "BADCFEHG" : "GHEFCDAB") : o.ToString();
            switch (o)
            {
                case WordOrder.ABCD: return "Big Endian (" + n + ")";
                case WordOrder.DCBA: return "Little Endian (" + n + ")";
                case WordOrder.BADC: return "Mid-Big Endian (" + n + ")";
                default: return "Mid-Little Endian (" + n + ")";
            }
        }

        TabPage BuildHexTab()
        {
            var page = new TabPage(Lang.T("HEX converter")) { Padding = new Padding(6), UseVisualStyleBackColor = true };
            hexPage = page;
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 212));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(root);

            // ---- top: HEX -> values | value -> HEX ----
            var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0, 0, 0, 6) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            root.Controls.Add(top, 0, 0);

            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = new Padding(0, 0, 8, 0) };
            left.Controls.Add(new Label { Text = Lang.T("HEX → values (bytes in the order they come on the wire):"), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
            tbHexIn = new TextBox { Multiline = true, Height = 54, Dock = DockStyle.Fill, Font = new Font("Consolas", 11f), ScrollBars = ScrollBars.Vertical, Text = "43726ca6" };
            hexDelay = new System.Windows.Forms.Timer { Interval = 250 };
            hexDelay.Tick += (s, e) => { hexDelay.Stop(); AnalyzeHex(); };
            tbHexIn.TextChanged += (s, e) => { hexDelay.Stop(); hexDelay.Start(); };
            left.Controls.Add(tbHexIn);
            var opt = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
            cbHexStep = Ui.Combo(240);
            cbHexStep.Items.Add(Lang.T("32/64-bit values every 4 bytes"));
            cbHexStep.Items.Add(Lang.T("32/64-bit values every 2 bytes"));
            cbHexStep.DropDownWidth = 240; cbHexStep.SelectedIndex = 0;
            cbHexStep.SelectedIndexChanged += (s, e) => AnalyzeHex();
            chkHFloat = HexChk("Float32", true); chkHU32 = HexChk("UINT32", true); chkHI32 = HexChk("INT32", true);
            chkH16 = HexChk(Lang.T("16 bits"), true); chkH64 = HexChk(Lang.T("64 bits"), false); chkHText = HexChk(Lang.T("ASCII + binary"), true);
            chkHFull = HexChk(Lang.T("Float with all decimals"), false);
            opt.Controls.Add(cbHexStep);
            foreach (var c in new[] { chkHFloat, chkHU32, chkHI32, chkH16, chkH64, chkHText, chkHFull }) opt.Controls.Add(c);
            left.Controls.Add(opt);
            lblHexInfo = new Label { AutoSize = true, ForeColor = Ui.Muted };
            left.Controls.Add(lblHexInfo);
            top.Controls.Add(left, 0, 0);

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            for (int i = 0; i < 3; i++) right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.Controls.Add(new Label { Text = Lang.T("Value → HEX (what the registers must contain):"), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
            var vr = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
            tbValIn = new TextBox { Width = 170, Font = new Font("Consolas", 11f), Text = "242.4244" };
            cbValType = Ui.Combo(100);
            foreach (var t in new[] { DataType.Float32, DataType.Int32, DataType.UInt32, DataType.Int16, DataType.UInt16, DataType.Float64, DataType.Int64, DataType.UInt64 })
                cbValType.Items.Add(new Item<DataType>(t, Codec.Name(t)));
            cbValType.SelectedIndex = 0;
            vr.Controls.Add(tbValIn); vr.Controls.Add(cbValType);
            right.Controls.Add(vr);
            lblValErr = new Label { AutoSize = true, ForeColor = Ui.Err };
            right.Controls.Add(lblValErr);
            gridVal = SmallGrid(new[] { Lang.T("Order"), Lang.T("HEX on the wire"), Lang.T("Registers (decimal)") }, new[] { 34, 36, 30 });
            gridVal.Dock = DockStyle.Fill;
            right.Controls.Add(gridVal);
            tbValIn.TextChanged += (s, e) => EncodeValue();
            cbValType.SelectedIndexChanged += (s, e) => EncodeValue();
            top.Controls.Add(right, 1, 0);

            // ---- bottom: tables ----
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            hexGrids = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = false, ColumnCount = 4, Height = 100 };
            for (int i = 0; i < 4; i++) hexGrids.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            scroll.Controls.Add(hexGrids);
            root.Controls.Add(scroll, 0, 1);

            AddHexRow("text", new[] { "ASCII", Lang.T("Binary (as 16-bit registers)") }, new[] { 2, 2 }, new[] { new[] { "#", "Text" }, new[] { "#", Lang.T("Raw"), Lang.T("Binary") } });
            AddHexRow("f32", Titles("Float", 4), null, Cols3("Float"));
            AddHexRow("u32", Titles("UINT32", 4), null, Cols3("UINT32"));
            AddHexRow("i32", Titles("INT32", 4), null, Cols3("INT32"));
            AddHexRow("w16", new[] { "INT16 – " + OrderTitle(WordOrder.ABCD, 2), "INT16 – " + OrderTitle(WordOrder.BADC, 2), "UINT16 – " + OrderTitle(WordOrder.ABCD, 2), "UINT16 – " + OrderTitle(WordOrder.BADC, 2) }, null,
                new[] { new[] { "#", Lang.T("Raw"), "INT16" }, new[] { "#", Lang.T("Raw"), "INT16" }, new[] { "#", Lang.T("Raw"), "UINT16" }, new[] { "#", Lang.T("Raw"), "UINT16" } });
            AddHexRow("f64", Titles("Float64", 8), null, Cols3("Float64"));
            AddHexRow("i64", Titles("INT64", 8), null, Cols3("INT64"));

            AnalyzeHex();
            EncodeValue();
            return page;
        }

        CheckBox HexChk(string text, bool on)
        {
            var c = new CheckBox { Text = text, AutoSize = true, Checked = on, Margin = new Padding(8, 6, 0, 0) };
            c.CheckedChanged += (s, e) => AnalyzeHex();
            return c;
        }

        static string[] Titles(string type, int bytes)
        {
            var r = new string[4];
            for (int i = 0; i < 4; i++) r[i] = type + " – " + OrderTitle(Orders4[i], bytes);
            return r;
        }

        static string[][] Cols3(string val) { return new[] { new[] { "#", Lang.T("Raw"), val }, new[] { "#", Lang.T("Raw"), val }, new[] { "#", Lang.T("Raw"), val }, new[] { "#", Lang.T("Raw"), val } }; }

        static DataGridView SmallGrid(string[] cols, int[] weights)
        {
            var g = new DataGridView
            {
                ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersVisible = false, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
                SelectionMode = DataGridViewSelectionMode.CellSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText, ScrollBars = ScrollBars.Vertical
            };
            g.DefaultCellStyle.Font = new Font("Consolas", 9.5f);
            for (int i = 0; i < cols.Length; i++)
            {
                g.Columns.Add("c" + i, cols[i]);
                g.Columns[i].FillWeight = weights != null ? weights[i] : (i == 0 ? 14 : i == 1 ? 40 : 46);
                g.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable;
            }
            var menu = new ContextMenuStrip();
            menu.Items.Add(Lang.T("Copy"), null, (s, e) => CopyGrid(g, false));
            menu.Items.Add(Lang.T("Copy the whole table"), null, (s, e) => CopyGrid(g, true));
            g.ContextMenuStrip = menu;
            return g;
        }

        static void CopyGrid(DataGridView g, bool all)
        {
            try
            {
                if (all) { g.SelectAll(); }
                var d = g.GetClipboardContent();
                if (d != null) Clipboard.SetDataObject(d);
            }
            catch { }
        }

        void AddHexRow(string key, string[] titles, int[] spans, string[][] cols)
        {
            int row = hexGrids.RowCount;
            hexGrids.RowCount = row + 1;
            hexGrids.RowStyles.Add(new RowStyle(SizeType.Absolute, HexRowH));
            int col = 0;
            var holders = new List<Control>();
            for (int i = 0; i < titles.Length; i++)
            {
                var p = new TableLayoutPanel { ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Margin = new Padding(2, 2, 2, 6) };
                p.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                p.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                p.Controls.Add(new Label { Text = titles[i], AutoSize = true, Font = new Font(Font, FontStyle.Bold), Anchor = AnchorStyles.Top, Margin = new Padding(0, 0, 0, 2) }, 0, 0);
                var g = SmallGrid(cols[i], null);
                g.Dock = DockStyle.Fill;
                p.Controls.Add(g, 0, 1);
                hexTables[key + i] = g;
                int span = spans != null ? spans[i] : 1;
                hexGrids.Controls.Add(p, col, row);
                if (span > 1) hexGrids.SetColumnSpan(p, span);
                col += span;
                holders.Add(p);
            }
            var tag = new Panel(); // keeps the list of the row's controls
            tag.Tag = holders;
            hexGroups[key] = tag;
        }

        const int HexRowH = 176;
        readonly List<string> hexRowOrder = new List<string> { "text", "f32", "u32", "i32", "w16", "f64", "i64" };

        void ShowHexRow(string key, bool on)
        {
            Control c;
            if (!hexGroups.TryGetValue(key, out c)) return;
            foreach (Control p in (List<Control>)c.Tag) p.Visible = on;
            int idx = hexRowOrder.IndexOf(key);
            if (idx >= 0 && idx < hexGrids.RowStyles.Count) hexGrids.RowStyles[idx] = new RowStyle(SizeType.Absolute, on ? HexRowH : 0);
            int visible = 0;
            foreach (RowStyle rs in hexGrids.RowStyles) if (rs.Height > 0) visible++;
            hexGrids.Height = visible * HexRowH + 4;
        }

        // byte order of the value (A = first byte received)
        static int[] Perm(WordOrder o, int n)
        {
            var p = new int[n];
            for (int i = 0; i < n; i++)
            {
                switch (o)
                {
                    case WordOrder.ABCD: p[i] = i; break;
                    case WordOrder.DCBA: p[i] = n - 1 - i; break;
                    case WordOrder.BADC: p[i] = i ^ 1; break;
                    default: p[i] = (n - 2 - (i & ~1)) + (i & 1); break; // words in reverse order
                }
            }
            return p;
        }

        static byte[] Pick(byte[] d, int off, int[] perm)
        {
            var r = new byte[perm.Length];
            for (int i = 0; i < perm.Length; i++) r[i] = d[off + perm[i]];
            return r;
        }

        static byte[] LeOf(byte[] be) { var l = (byte[])be.Clone(); if (BitConverter.IsLittleEndian) Array.Reverse((Array)l); return l; }

        string FloatText(float f) { return f.ToString(chkHFull.Checked ? "G9" : "G7", CultureInfo.InvariantCulture); }

        void AnalyzeHex()
        {
            if (tbHexIn == null || hexGrids == null) return;
            string err;
            var data = MbDecoder.ParseHex(CleanLineForHex(tbHexIn.Text), out err);
            foreach (var g in hexTables.Values) g.Rows.Clear();
            ShowHexRow("text", chkHText.Checked); ShowHexRow("f32", chkHFloat.Checked); ShowHexRow("u32", chkHU32.Checked);
            ShowHexRow("i32", chkHI32.Checked); ShowHexRow("w16", chkH16.Checked); ShowHexRow("f64", chkH64.Checked); ShowHexRow("i64", chkH64.Checked);
            if (data == null) { lblHexInfo.Text = Lang.T("Not hex: ") + err; lblHexInfo.ForeColor = Ui.Err; return; }
            lblHexInfo.ForeColor = Ui.Muted;
            lblHexInfo.Text = data.Length + Lang.T(" bytes") + (data.Length % 2 == 1 ? Lang.T(" – odd number, the last byte appears only in ASCII") : "") +
                Lang.T(". Accepts “43 72 6C A6”, “43726ca6”, “0x43,0x72”. Right-click a table = copy.");
            var ci = CultureInfo.InvariantCulture;
            int step = cbHexStep.SelectedIndex == 1 ? 2 : 4;
            const int maxRows = 2000;

            // ASCII + binary
            if (chkHText.Checked)
            {
                var sb = new StringBuilder();
                foreach (byte b in data) sb.Append(b >= 0x20 && b < 0x7F ? ((char)b).ToString() : b == 0 ? "·" : "<" + b.ToString("X2") + ">");
                hexTables["text0"].Rows.Add("0", sb.ToString());
                for (int o = 0; o + 1 < data.Length && o / 2 < maxRows; o += 2)
                {
                    var bin = Convert.ToString((data[o] << 8) | data[o + 1], 2).PadLeft(16, '0');
                    hexTables["text1"].Rows.Add(o.ToString(ci), data[o].ToString("X2") + " " + data[o + 1].ToString("X2"), bin.Substring(0, 8) + " " + bin.Substring(8));
                }
            }
            for (int k = 0; k < 4; k++)
            {
                var perm4 = Perm(Orders4[k], 4);
                for (int o = 0; o + 3 < data.Length && o / step < maxRows; o += step)
                {
                    var be = Pick(data, o, perm4);
                    var le = LeOf(be);
                    string raw = Codec.Hex(be);
                    if (chkHFloat.Checked) hexTables["f32" + k].Rows.Add(o.ToString(ci), raw, FloatText(BitConverter.ToSingle(le, 0)));
                    if (chkHU32.Checked) hexTables["u32" + k].Rows.Add(o.ToString(ci), raw, BitConverter.ToUInt32(le, 0).ToString(ci));
                    if (chkHI32.Checked) hexTables["i32" + k].Rows.Add(o.ToString(ci), raw, BitConverter.ToInt32(le, 0).ToString(ci));
                }
                if (chkH64.Checked)
                {
                    var perm8 = Perm(Orders4[k], 8);
                    for (int o = 0; o + 7 < data.Length && o / step < maxRows; o += step)
                    {
                        var be = Pick(data, o, perm8);
                        var le = LeOf(be);
                        string raw = Codec.Hex(be);
                        hexTables["f64" + k].Rows.Add(o.ToString(ci), raw, BitConverter.ToDouble(le, 0).ToString(chkHFull.Checked ? "G17" : "G15", ci));
                        hexTables["i64" + k].Rows.Add(o.ToString(ci), raw, BitConverter.ToInt64(le, 0).ToString(ci));
                    }
                }
            }
            if (chkH16.Checked)
            {
                for (int o = 0; o + 1 < data.Length && o / 2 < maxRows; o += 2)
                {
                    int ab = (data[o] << 8) | data[o + 1], ba = (data[o + 1] << 8) | data[o];
                    string rab = data[o].ToString("X2") + " " + data[o + 1].ToString("X2"), rba = data[o + 1].ToString("X2") + " " + data[o].ToString("X2");
                    hexTables["w160"].Rows.Add(o.ToString(ci), rab, ((short)ab).ToString(ci));
                    hexTables["w161"].Rows.Add(o.ToString(ci), rba, ((short)ba).ToString(ci));
                    hexTables["w162"].Rows.Add(o.ToString(ci), rab, ab.ToString(ci));
                    hexTables["w163"].Rows.Add(o.ToString(ci), rba, ba.ToString(ci));
                }
            }
        }

        // also allows pasting a line from Traffic/Terminal
        static string CleanLineForHex(string s)
        {
            var sb = new StringBuilder();
            foreach (var l in s.Replace("\r\n", "\n").Split(new[] { '\n' }))
            {
                if (l.Trim().StartsWith("↳", StringComparison.Ordinal)) continue;
                bool? dir;
                sb.Append(CleanLine(l, out dir)).Append(' ');
            }
            return sb.ToString();
        }

        void EncodeValue()
        {
            if (gridVal == null) return;
            gridVal.Rows.Clear();
            lblValErr.Text = "";
            lblValErr.ForeColor = Ui.Err;
            var t = Ui.Get<DataType>(cbValType);
            if (tbValIn.Text.Trim().Length == 0) return;
            bool w16 = Codec.Words(t) == 1;
            foreach (var o in w16 ? new[] { WordOrder.ABCD, WordOrder.BADC } : Orders4)
            {
                string err;
                var w = Codec.Encode(t, o, 1, tbValIn.Text, out err);
                if (w == null) { lblValErr.Text = err; return; }
                var bytes = new byte[w.Length * 2];
                var regs = new string[w.Length];
                for (int i = 0; i < w.Length; i++) { bytes[2 * i] = (byte)(w[i] >> 8); bytes[2 * i + 1] = (byte)w[i]; regs[i] = w[i].ToString(CultureInfo.InvariantCulture); }
                gridVal.Rows.Add(OrderTitle(o, w16 ? 2 : Codec.Words(t) * 2), Codec.Hex(bytes), string.Join(" ", regs));
            }
            if (t == DataType.Float32)
            {
                double d;
                if (Codec.TryParseNumber(tbValIn.Text, out d))
                {
                    float f = (float)d;
                    if ((double)f != d && !double.IsInfinity(d))
                    {
                        lblValErr.Text = Lang.T("As FLOAT32 it is actually stored as ") + f.ToString("G9", CultureInfo.InvariantCulture);
                        lblValErr.ForeColor = Ui.Muted;
                    }
                }
            }
        }

        void SendToHex(string hex)
        {
            tbHexIn.Text = hex;
            tabs.SelectedTab = hexPage;
            AnalyzeHex();
        }
    }
}
