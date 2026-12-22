using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ModbusScanner
{
    public partial class MainForm
    {
        ComboBox cbPProto, cbPDir, cbGFc;
        CheckBox chkPLines;
        TextBox tbPIn, tbPOut, tbGAddr, tbGVal, tbGRtu, tbGTcp;
        NumericUpDown nGId;
        Label lblGErr, lblGVal;
        TabPage parserPage;
        System.Windows.Forms.Timer parseDelay;

        TabPage BuildParserTab()
        {
            var page = new TabPage(Lang.T("Modbus parser")) { Padding = new Padding(6), UseVisualStyleBackColor = true };
            parserPage = page;
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 496));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.Controls.Add(t);

            // ---- left: input + builder ----
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = new Padding(0, 0, 8, 0) };
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // 1.17.1: the content no longer sticks out of the panel
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(left, 0, 0);

            var o1 = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
            cbPProto = Ui.Combo(110);
            cbPProto.Items.Add(new Item<FrameProto>(FrameProto.Auto, "Auto"));
            cbPProto.Items.Add(new Item<FrameProto>(FrameProto.Rtu, "Modbus RTU"));
            cbPProto.Items.Add(new Item<FrameProto>(FrameProto.Tcp, "Modbus TCP"));
            cbPProto.SelectedIndex = 0;
            cbPDir = Ui.Combo(200);
            cbPDir.Items.Add(Lang.T("TX = request (I am master)"));
            cbPDir.Items.Add(Lang.T("RX = request (I am slave)"));
            cbPDir.DropDownWidth = 240; cbPDir.SelectedIndex = 0;
            chkPLines = new CheckBox { Text = Lang.T("Each line = a separate packet"), AutoSize = true, Checked = true, Margin = new Padding(3, 6, 3, 0) };
            o1.Controls.Add(Lbl("Protocol:")); o1.Controls.Add(cbPProto);
            o1.Controls.Add(Lbl(Lang.T("Direction:"))); o1.Controls.Add(cbPDir);
            o1.Controls.Add(chkPLines);
            left.Controls.Add(o1, 0, 0);
            new ToolTip().SetToolTip(cbPDir, Lang.T("Matters only where the request and the response look the same (e.g. FC05/FC06)\nand the lines start with TX/RX. Otherwise the parser works it out by itself."));

            left.Controls.Add(new Label
            {
                AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(430, 0), Margin = new Padding(3, 4, 3, 2),
                Text = Lang.T("Paste hex (01 03 00 00 00 0A C5 CD), logs from Traffic/Terminal, Hercules etc. The time, TX/RX and [IP] are ignored automatically.")
            }, 0, 1);

            tbPIn = new TextBox { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 10f), AcceptsReturn = true };
            parseDelay = new System.Windows.Forms.Timer { Interval = 350 };
            parseDelay.Tick += (s, e) => { parseDelay.Stop(); RunParser(); };
            tbPIn.TextChanged += (s, e) => { parseDelay.Stop(); parseDelay.Start(); };
            cbPProto.SelectedIndexChanged += (s, e) => RunParser();
            cbPDir.SelectedIndexChanged += (s, e) => RunParser();
            chkPLines.CheckedChanged += (s, e) => RunParser();
            left.Controls.Add(tbPIn, 0, 2);

            var o2 = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 4, 0, 4) };
            var bEx = new Button { Text = Lang.T("Example"), AutoSize = true };
            bEx.Click += (s, e) => tbPIn.Text =
                "TX  01 03 00 00 00 0A C5 CD\r\nRX  01 03 14 00 00 00 0A 00 14 00 1E 00 28 00 32 00 3C 00 46 00 50 00 5A 80 F3\r\n" +
                "TX  01 10 00 66 00 02 04 00 00 C1 48 " + Crc(new byte[] { 1, 0x10, 0, 0x66, 0, 2, 4, 0, 0, 0xC1, 0x48 }) + "\r\nRX  01 83 02 C0 F1\r\n" +
                "TX  00 15 00 00 00 06 01 03 00 05 00 02\r\nRX  00 15 00 00 00 07 01 03 04 E6 66 42 F6";
            var bClr = new Button { Text = Lang.T("Clear"), AutoSize = true };
            bClr.Click += (s, e) => tbPIn.Clear();
            var bPaste = new Button { Text = Lang.T("Paste from clipboard"), AutoSize = true };
            bPaste.Click += (s, e) => { try { if (Clipboard.ContainsText()) tbPIn.Text = Clipboard.GetText(); } catch { } };
            o2.Controls.Add(bPaste); o2.Controls.Add(bEx); o2.Controls.Add(bClr);
            left.Controls.Add(o2, 0, 3);

            // request builder
            var g = new GroupBox { Text = Lang.T("Build a request"), Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6) };
            var gt = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(8, 20) };
            gt.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            gt.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            nGId = new NumericUpDown { Minimum = 0, Maximum = 255, Value = 1, Width = 55 };
            cbGFc = Ui.Combo(250);
            foreach (var fc in new byte[] { 1, 2, 3, 4, 5, 6, 15, 16 })
                cbGFc.Items.Add(new Item<byte>(fc, fc.ToString("X2") + " – " + MbDecoder.FcName(fc)));
            cbGFc.SelectedIndex = 2;
            tbGAddr = new TextBox { Width = 80, Text = "0" };
            tbGVal = new TextBox { Width = 300, Text = "10" };
            lblGVal = new Label { AutoSize = true, Margin = new Padding(0, 6, 6, 0) };
            var idRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            idRow.Controls.Add(nGId);
            idRow.Controls.Add(new Label { Text = Lang.T("Address:"), AutoSize = true, Margin = new Padding(14, 6, 6, 0) });
            idRow.Controls.Add(tbGAddr);
            Ui.Row(gt, "ID:", idRow);
            Ui.Row(gt, Lang.T("Function:"), cbGFc);
            gt.Controls.Add(lblGVal); gt.Controls.Add(tbGVal);
            tbGRtu = new TextBox { Width = 300, ReadOnly = true, Font = new Font("Consolas", 9.5f) };
            tbGTcp = new TextBox { Width = 300, ReadOnly = true, Font = new Font("Consolas", 9.5f) };
            Ui.Row(gt, "RTU:", tbGRtu);
            Ui.Row(gt, "TCP:", tbGTcp);
            lblGErr = new Label { AutoSize = true, ForeColor = Ui.Err, MaximumSize = new Size(380, 0) };
            gt.Controls.Add(lblGErr); gt.SetColumnSpan(lblGErr, 2);
            var gb = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var bTerm = new Button { Text = "→ Terminal", AutoSize = true };
            bTerm.Click += (s, e) => GenToTerminal();
            var bPars = new Button { Text = "→ Parser", AutoSize = true };
            bPars.Click += (s, e) => { if (tbGRtu.Text.Length > 0) tbPIn.AppendText((tbPIn.TextLength > 0 && !tbPIn.Text.EndsWith("\n") ? "\r\n" : "") + "TX  " + tbGRtu.Text + "\r\n"); };
            var bCopyR = new Button { Text = Lang.T("Copy RTU"), AutoSize = true };
            bCopyR.Click += (s, e) => { if (tbGRtu.Text.Length > 0) try { Clipboard.SetText(tbGRtu.Text); } catch { } };
            var bCopyT = new Button { Text = Lang.T("Copy TCP"), AutoSize = true };
            bCopyT.Click += (s, e) => { if (tbGTcp.Text.Length > 0) try { Clipboard.SetText(tbGTcp.Text); } catch { } };
            gb.Controls.Add(bTerm); gb.Controls.Add(bPars); gt.Controls.Add(gb); gt.SetColumnSpan(gb, 2);
            var gb2 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            gb2.Controls.Add(bCopyR); gb2.Controls.Add(bCopyT);
            gt.Controls.Add(gb2); gt.SetColumnSpan(gb2, 2);
            g.Controls.Add(gt);
            left.Controls.Add(g, 0, 4);
            nGId.ValueChanged += (s, e) => Generate();
            cbGFc.SelectedIndexChanged += (s, e) => { DefaultGenValue(); Generate(); };
            tbGAddr.TextChanged += (s, e) => Generate();
            tbGVal.TextChanged += (s, e) => Generate();

            // ---- right: result ----
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tbPOut = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill,
                Font = new Font("Consolas", 10f), BackColor = Color.FromArgb(252, 252, 253)
            };
            right.Controls.Add(tbPOut, 0, 0);
            var bCopyOut = new Button { Text = Lang.T("Copy result"), AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
            bCopyOut.Click += (s, e) => { if (tbPOut.TextLength > 0) try { Clipboard.SetText(tbPOut.Text); } catch { } };
            right.Controls.Add(bCopyOut, 0, 1);
            t.Controls.Add(right, 1, 0);

            DefaultGenValue();
            Generate();
            return page;
        }

        static string Crc(byte[] d)
        {
            var c = MbDecoder.AddCrc(d);
            return c[c.Length - 2].ToString("X2") + " " + c[c.Length - 1].ToString("X2");
        }

        void SendToParser(string text)
        {
            tbPIn.Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            tabs.SelectedTab = parserPage;
            RunParser();
        }

        static readonly Regex RxBrackets = new Regex(@"\[[^\]]*\]");
        static readonly Regex RxDate = new Regex(@"\b\d{4}-\d{2}-\d{2}\b");
        static readonly Regex RxTime = new Regex(@"\b\d{1,2}:\d{2}(:\d{2})?([.,]\d+)?\b");
        static readonly Regex RxDir = new Regex(@"(^|\s)(TX|RX|Tx|Rx|tx|rx|SEND|RECV|Send|Recv|>>|<<)(:)?(?=\s|$)");

        // extracts only the bytes from a log line; dir: true = TX, false = RX, null = unknown
        static string CleanLine(string line, out bool? dir)
        {
            dir = null;
            string s = line;
            int cut = s.IndexOf('|'); if (cut >= 0) s = s.Substring(0, cut);
            cut = s.IndexOf('←'); if (cut >= 0) s = s.Substring(0, cut);
            cut = s.IndexOf('↳'); if (cut >= 0) s = s.Substring(0, cut);
            s = RxBrackets.Replace(s, " ");
            s = RxDate.Replace(s, " ");
            s = RxTime.Replace(s, " ");
            var m = RxDir.Match(s);
            if (m.Success)
            {
                string k = m.Groups[2].Value.ToUpperInvariant();
                dir = k == "TX" || k == "SEND" || k == ">>";
                s = RxDir.Replace(s, " ");
            }
            return s;
        }

        void RunParser()
        {
            if (tbPIn == null) return;
            var proto = Ui.Get<FrameProto>(cbPProto);
            bool txIsReq = cbPDir.SelectedIndex == 0;
            var ctx = new DecodeContext();
            var outp = new StringBuilder();
            int frames = 0, bad = 0, chunkNo = 0;
            var lines = tbPIn.Text.Replace("\r\n", "\n").Split(new[] { '\n' });
            var chunks = new List<KeyValuePair<string, bool?>>();
            if (chkPLines.Checked)
            {
                foreach (var l in lines)
                {
                    if (l.Trim().Length == 0 || l.TrimStart().StartsWith("↳", StringComparison.Ordinal) || l.TrimStart().StartsWith("--", StringComparison.Ordinal) || l.TrimStart().StartsWith("!!", StringComparison.Ordinal)) continue;
                    bool? dir;
                    var c = CleanLine(l, out dir);
                    var ct = c.Trim();
                    if (ct.Length == 0 || ct.StartsWith("--", StringComparison.Ordinal) || ct.StartsWith("!!", StringComparison.Ordinal)) continue;
                    chunks.Add(new KeyValuePair<string, bool?>(c, dir));
                }
            }
            else
            {
                var sb = new StringBuilder();
                foreach (var l in lines)
                {
                    if (l.TrimStart().StartsWith("↳", StringComparison.Ordinal)) continue;
                    bool? dir; sb.Append(CleanLine(l, out dir)).Append(' ');
                }
                if (sb.ToString().Trim().Length > 0) chunks.Add(new KeyValuePair<string, bool?>(sb.ToString(), null));
            }

            foreach (var ch in chunks)
            {
                chunkNo++;
                string err;
                var data = MbDecoder.ParseHex(ch.Key, out err);
                string head = "── " + (chkPLines.Checked ? Lang.T("Line ") + chunkNo : Lang.T("Data")) + (ch.Value.HasValue ? (ch.Value.Value ? "  TX" : "  RX") : "");
                if (data == null) { outp.Append(head).Append(Lang.T("  –  not hex: ")).Append(err).Append("\r\n\r\n"); bad++; continue; }
                if (data.Length == 0) continue;
                outp.Append(head).Append("  –  ").Append(data.Length).Append(Lang.T(" bytes ")).Append(new string('─', 20)).Append("\r\n");
                bool? hint = ch.Value.HasValue ? (bool?)(ch.Value.Value == txIsReq) : null;
                List<MbFrame> fr;
                try { fr = MbDecoder.Decode(data, proto, hint, ctx); }
                catch (Exception ex) { outp.Append(Lang.T("   error: ")).Append(ex.Message).Append("\r\n\r\n"); bad++; continue; }
                bool anyValid = false;
                foreach (var f in fr) if (f.Valid) anyValid = true;
                if (!anyValid && proto == FrameProto.Auto && !LooksModbus(fr))
                {
                    outp.Append(Lang.T("   does not look like Modbus (unknown ID/function, no valid CRC or header)   ")).Append(Printable(data)).Append("\r\n\r\n");
                    continue;
                }
                foreach (var f in fr)
                {
                    frames++;
                    if (!f.Valid) bad++;
                    outp.Append(MbDecoder.Format(f, frames)).Append("\r\n");
                }
            }
            if (chunks.Count == 0) outp.Append(Lang.T("Paste Modbus frames in hex on the left (or press “Example”)."));
            else outp.Insert(0, frames + (frames == 1 ? Lang.T(" frame") : Lang.T(" frames")) + (bad > 0 ? ", " + bad + Lang.T(" with problems") : Lang.T(", all valid")) + "\r\n\r\n");
            tbPOut.Text = outp.ToString();
        }

        // ---------------- request builder ----------------

        void DefaultGenValue()
        {
            byte fc = Ui.Get<byte>(cbGFc);
            switch (fc)
            {
                case 1: case 2: case 3: case 4: lblGVal.Text = Lang.T("Quantity:"); tbGVal.Text = "10"; break;
                case 5: lblGVal.Text = Lang.T("Value:"); tbGVal.Text = "ON"; break;
                case 6: lblGVal.Text = Lang.T("Value:"); tbGVal.Text = "1234"; break;
                case 15: lblGVal.Text = Lang.T("Bits:"); tbGVal.Text = "1 0 1 1"; break;
                default: lblGVal.Text = Lang.T("Values:"); tbGVal.Text = "100, 200, 0x0300"; break;
            }
        }

        List<int> ParseList(string s, int min, int max, out string err)
        {
            err = null;
            var l = new List<int>();
            foreach (var tk in s.Split(new[] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                double d;
                if (!Codec.TryParseNumber(tk, out d) || d != Math.Floor(d) || d < min || d > max) { err = Lang.T("“") + tk + Lang.T("” is not between ") + min + Lang.T(" and ") + max; return null; }
                l.Add((int)d);
            }
            if (l.Count == 0) err = Lang.T("Enter at least one value");
            return err == null ? l : null;
        }

        void Generate()
        {
            if (tbGRtu == null) return;
            tbGRtu.Text = ""; tbGTcp.Text = ""; lblGErr.Text = "";
            byte fc = Ui.Get<byte>(cbGFc);
            int addr;
            if (!Ui.ParseAddr(tbGAddr.Text, out addr)) { lblGErr.Text = Lang.T("Invalid address (0…65535, or 0x…)"); return; }
            var pdu = new List<byte> { fc, (byte)(addr >> 8), (byte)addr };
            string err;
            switch (fc)
            {
                case 1: case 2: case 3: case 4:
                    {
                        int max = fc <= 2 ? 2000 : 125;
                        var q = ParseList(tbGVal.Text, 1, max, out err);
                        if (q == null || q.Count != 1) { lblGErr.Text = err ?? Lang.T("A single quantity (1…") + max + ")"; return; }
                        pdu.Add((byte)(q[0] >> 8)); pdu.Add((byte)q[0]);
                        break;
                    }
                case 5:
                    {
                        var v = tbGVal.Text.Trim().ToUpperInvariant();
                        bool on = v == "ON" || v == "1" || v == "TRUE";
                        if (!on && v != "OFF" && v != "0" && v != "FALSE") { lblGErr.Text = Lang.T("Value: ON / OFF (or 1 / 0)"); return; }
                        pdu.Add(on ? (byte)0xFF : (byte)0); pdu.Add(0);
                        break;
                    }
                case 6:
                    {
                        var v = ParseList(tbGVal.Text, -32768, 65535, out err);
                        if (v == null || v.Count != 1) { lblGErr.Text = err ?? Lang.T("A single value"); return; }
                        pdu.Add((byte)(v[0] >> 8)); pdu.Add((byte)v[0]);
                        break;
                    }
                case 15:
                    {
                        var v = ParseList(tbGVal.Text, 0, 1, out err);
                        if (v == null) { lblGErr.Text = err; return; }
                        if (v.Count > 1968) { lblGErr.Text = Lang.T("At most 1968 bits"); return; }
                        int bc = (v.Count + 7) / 8;
                        pdu.Add((byte)(v.Count >> 8)); pdu.Add((byte)v.Count); pdu.Add((byte)bc);
                        var bytes = new byte[bc];
                        for (int i = 0; i < v.Count; i++) if (v[i] == 1) bytes[i / 8] |= (byte)(1 << (i % 8));
                        pdu.AddRange(bytes);
                        break;
                    }
                default:
                    {
                        var v = ParseList(tbGVal.Text, -32768, 65535, out err);
                        if (v == null) { lblGErr.Text = err; return; }
                        if (v.Count > 123) { lblGErr.Text = Lang.T("At most 123 registers"); return; }
                        pdu.Add((byte)(v.Count >> 8)); pdu.Add((byte)v.Count); pdu.Add((byte)(v.Count * 2));
                        foreach (var x in v) { pdu.Add((byte)(x >> 8)); pdu.Add((byte)x); }
                        break;
                    }
            }
            var adu = new List<byte> { (byte)nGId.Value };
            adu.AddRange(pdu);
            tbGRtu.Text = Codec.Hex(MbDecoder.AddCrc(adu.ToArray()));
            tbGTcp.Text = Codec.Hex(MbDecoder.AddMbap(adu.ToArray(), 1));
        }

        void GenToTerminal()
        {
            if (tbGRtu.Text.Length == 0) return;
            // the terminal gets only ID + PDU; the CRC / header is added by the framing chosen there
            string err;
            var rtu = MbDecoder.ParseHex(tbGRtu.Text, out err);
            if (rtu == null) return;
            var core = new byte[rtu.Length - 2];
            Buffer.BlockCopy(rtu, 0, core, 0, core.Length);
            tbTSend[0].Text = Codec.Hex(core);
            chkTHex[0].Checked = true;
            if (cbTFraming.SelectedIndex == 0) cbTFraming.SelectedIndex = TMode == TermMode.TcpClient || TMode == TermMode.TcpServer ? 2 : 1;
            tabs.SelectedTab = terminalPage;
            tbTSend[0].Focus();
        }
    }
}
