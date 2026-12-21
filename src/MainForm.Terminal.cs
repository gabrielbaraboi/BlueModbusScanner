using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    public partial class MainForm
    {
        class TermEvt
        {
            public int Kind; // 0 RX, 1 TX, 2 info, 3 eroare
            public string Src;
            public byte[] Data;
            public string Text;
            public DateTime Time;
        }

        ComboBox cbTMode, cbTPort, cbTBaud, cbTParity, cbTData, cbTStop, cbTView, cbTDecode, cbTFraming, cbTEol;
        TextBox tbTHost, tbUdpHost;
        NumericUpDown nTPort, nTSrvPort, nUdpLocal, nUdpPort, nTGap, nTRepeat;
        FlowLayoutPanel pTClient, pTServer, pTUdp, pTSerial;
        CheckBox chkTEcho, chkTTime, chkTShowTx, chkTPause, chkTLog, chkTToSel, chkTRepeat;
        Button btnTOpen, btnTPing;
        Label lblTStatus;
        RichTextBox rtbTerm;
        Panel pTClients;
        ListBox lbTClients;
        readonly TextBox[] tbTSend = new TextBox[3];
        readonly CheckBox[] chkTHex = new CheckBox[3];

        TabPage terminalPage;
        TermLink termLink;
        TermMode termModeOpen;
        readonly PacketAssembler assembler = new PacketAssembler();
        readonly List<TermEvt> termQueue = new List<TermEvt>();
        readonly object termLock = new object();
        DecodeContext termCtx = new DecodeContext();
        ushort termTid;
        StreamWriter termLog;
        System.Windows.Forms.Timer termTimer, repeatTimer;
        int termDropped;

        static readonly Color CRx = Color.FromArgb(0, 123, 163), CTx = Color.FromArgb(176, 82, 0), CInfo = Color.FromArgb(110, 110, 110),
            CErr = Color.FromArgb(227, 4, 19), CDec = Color.FromArgb(86, 119, 15), CDecBad = Color.FromArgb(170, 60, 60);

        TabPage BuildTerminalTab()
        {
            var page = new TabPage("Terminal") { Padding = new Padding(6), UseVisualStyleBackColor = true };
            terminalPage = page;
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.Controls.Add(t);

            // ---- rand 1: conexiune ----
            var r1 = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
            termConnRow = r1;   // urcă în bara de sus (AttachTabConnRows)
            cbTMode = Ui.Combo(110);
            cbTMode.Items.Add(new Item<TermMode>(TermMode.TcpClient, "TCP Client"));
            cbTMode.Items.Add(new Item<TermMode>(TermMode.TcpServer, "TCP Server"));
            cbTMode.Items.Add(new Item<TermMode>(TermMode.Udp, "UDP"));
            cbTMode.Items.Add(new Item<TermMode>(TermMode.Serial, "Serial (COM)"));
            cbTMode.SelectedIndex = 0;
            cbTMode.SelectedIndexChanged += (s, e) => UpdateTermUi();
            r1.Controls.Add(Lbl("Mod:")); r1.Controls.Add(cbTMode);
            btnTFromMain = new Button { Text = "Din conexiunea principală", AutoSize = true, Margin = new Padding(3, 1, 8, 0) };
            btnTFromMain.Click += (s, e) => TermFromMain();
            new ToolTip().SetToolTip(btnTFromMain, "Copiază setările conexiunii principale (bara Conexiune de pe Citire / scriere): portul COM, baud, paritatea (sau IP-ul și portul TCP).");
            r1.Controls.Add(btnTFromMain);

            pTClient = Flow();
            tbTHost = new TextBox { Width = 130, Text = "192.168.1.60" };
            nTPort = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = 502, Width = 70 };
            btnTPing = new Button { Text = "Ping", AutoSize = true };
            btnTPing.Click += (s, e) => TermPing();
            pTClient.Controls.Add(Lbl("IP:")); pTClient.Controls.Add(tbTHost); pTClient.Controls.Add(Lbl("Port:")); pTClient.Controls.Add(nTPort); pTClient.Controls.Add(btnTPing);
            r1.Controls.Add(pTClient);

            pTServer = Flow();
            nTSrvPort = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = 502, Width = 70 };
            chkTEcho = new CheckBox { Text = "Ecou (trimite înapoi ce primește)", AutoSize = true, Margin = new Padding(10, 6, 3, 0) };
            chkTEcho.CheckedChanged += (s, e) => { var sv = termLink as TcpServerLink; if (sv != null) sv.Echo = chkTEcho.Checked; };
            pTServer.Controls.Add(Lbl("Port de ascultare:")); pTServer.Controls.Add(nTSrvPort); pTServer.Controls.Add(chkTEcho);
            r1.Controls.Add(pTServer);

            pTUdp = Flow();
            nUdpLocal = new NumericUpDown { Minimum = 0, Maximum = 65535, Value = 5000, Width = 70 };
            tbUdpHost = new TextBox { Width = 120, Text = "192.168.1.60" };
            nUdpPort = new NumericUpDown { Minimum = 0, Maximum = 65535, Value = 5000, Width = 70 };
            pTUdp.Controls.Add(Lbl("Port local:")); pTUdp.Controls.Add(nUdpLocal); pTUdp.Controls.Add(Lbl("Destinație IP:")); pTUdp.Controls.Add(tbUdpHost); pTUdp.Controls.Add(Lbl("port:")); pTUdp.Controls.Add(nUdpPort);
            r1.Controls.Add(pTUdp);

            pTSerial = Flow();
            cbTPort = new ComboBox { Width = 150, DropDownWidth = 330 };
            var bRef = new Button { Text = "⟳", Width = 28, Height = 25 };
            bRef.Click += (s, e) => LoadPortNamesAsync();
            new ToolTip().SetToolTip(bRef, "Reîncarcă lista de porturi COM");
            cbTBaud = new ComboBox { Width = 80 };
            foreach (var b in new[] { "1200", "2400", "4800", "9600", "19200", "38400", "57600", "115200" }) cbTBaud.Items.Add(b);
            cbTBaud.Text = "9600";
            cbTParity = Ui.Combo(70);
            cbTParity.Items.Add(new Item<Parity>(Parity.None, "N – fără")); cbTParity.Items.Add(new Item<Parity>(Parity.Even, "E – pară")); cbTParity.Items.Add(new Item<Parity>(Parity.Odd, "O – impară"));
            cbTParity.DropDownWidth = 110; cbTParity.SelectedIndex = 0;
            cbTData = Ui.Combo(42); cbTData.Items.Add("8"); cbTData.Items.Add("7"); cbTData.SelectedIndex = 0;
            cbTStop = Ui.Combo(42); cbTStop.Items.Add("1"); cbTStop.Items.Add("2"); cbTStop.SelectedIndex = 0;
            pTSerial.Controls.Add(Lbl("Port:")); pTSerial.Controls.Add(cbTPort); pTSerial.Controls.Add(bRef);
            pTSerial.Controls.Add(Lbl("Baud:")); pTSerial.Controls.Add(cbTBaud); pTSerial.Controls.Add(Lbl("Paritate:")); pTSerial.Controls.Add(cbTParity);
            pTSerial.Controls.Add(Lbl("Date:")); pTSerial.Controls.Add(cbTData); pTSerial.Controls.Add(Lbl("Stop:")); pTSerial.Controls.Add(cbTStop);
            r1.Controls.Add(pTSerial);
            FillPorts(cbTPort);

            btnTOpen = new Button { Text = "Conectează", AutoSize = true, Margin = new Padding(12, 1, 3, 0) };
            btnTOpen.Click += (s, e) => { if (termLink != null) TermClose(); else TermOpen(); };
            r1.Controls.Add(btnTOpen);
            lblTStatus = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(8, 6, 0, 0), Text = "Închis" };
            r1.Controls.Add(lblTStatus);
            t.Controls.Add(r1, 0, 0);

            // ---- rand 2: afisare ----
            var r2 = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 2, 0, 2) };
            cbTView = Ui.Combo(100);
            cbTView.Items.Add("HEX"); cbTView.Items.Add("Text"); cbTView.Items.Add("HEX + Text");
            cbTView.SelectedIndex = 0;
            cbTDecode = Ui.Combo(110);
            cbTDecode.Items.Add(new Item<FrameProto?>(null, "Oprită"));
            cbTDecode.Items.Add(new Item<FrameProto?>(FrameProto.Auto, "Auto"));
            cbTDecode.Items.Add(new Item<FrameProto?>(FrameProto.Rtu, "Modbus RTU"));
            cbTDecode.Items.Add(new Item<FrameProto?>(FrameProto.Tcp, "Modbus TCP"));
            cbTDecode.SelectedIndex = 1;
            cbTDecode.SelectedIndexChanged += (s, e) => termCtx.Reset();
            nTGap = new NumericUpDown { Minimum = 1, Maximum = 2000, Value = 20, Width = 55 };
            nTGap.ValueChanged += (s, e) => assembler.GapMs = (int)nTGap.Value;
            chkTTime = new CheckBox { Text = "Ora", AutoSize = true, Checked = true, Margin = new Padding(12, 6, 3, 0) };
            chkTShowTx = new CheckBox { Text = "Arată TX", AutoSize = true, Checked = true, Margin = new Padding(3, 6, 3, 0) };
            chkTPause = new CheckBox { Text = "Pauză", AutoSize = true, Margin = new Padding(3, 6, 3, 0) };
            var bClr = new Button { Text = "Golește", AutoSize = true, Margin = new Padding(12, 1, 3, 0) };
            bClr.Click += (s, e) => { rtbTerm.Clear(); termCtx.Reset(); };
            var bCopy = new Button { Text = "Copiază", AutoSize = true, Margin = new Padding(3, 1, 3, 0) };
            bCopy.Click += (s, e) => { var x = rtbTerm.SelectionLength > 0 ? rtbTerm.SelectedText : rtbTerm.Text; if (x.Length > 0) try { Clipboard.SetText(x); } catch { } };
            var bToParser = new Button { Text = "→ Parser", AutoSize = true, Margin = new Padding(3, 1, 3, 0) };
            bToParser.Click += (s, e) => SendToParser(rtbTerm.SelectionLength > 0 ? rtbTerm.SelectedText : rtbTerm.Text);
            chkTLog = new CheckBox { Text = "Salvează în fișier", AutoSize = true, Margin = new Padding(12, 6, 3, 0) };
            chkTLog.CheckedChanged += (s, e) => TermLogToggle();
            r2.Controls.Add(Lbl("Afișare:")); r2.Controls.Add(cbTView);
            r2.Controls.Add(Lbl("Decodare Modbus:")); r2.Controls.Add(cbTDecode);
            r2.Controls.Add(Lbl("Pauză între cadre ms:")); r2.Controls.Add(nTGap);
            r2.Controls.Add(chkTTime); r2.Controls.Add(chkTShowTx); r2.Controls.Add(chkTPause);
            r2.Controls.Add(bClr); r2.Controls.Add(bCopy); r2.Controls.Add(bToParser); r2.Controls.Add(chkTLog);
            var tip = new ToolTip();
            tip.SetToolTip(nTGap, "Octeții care vin la mai puțin de atâtea ms unul de altul sunt afișați ca un singur cadru.\nPe RS485 prin USB pune 20–50 ms; prea mic = cadre rupte în bucăți.");
            tip.SetToolTip(bToParser, "Trimite textul selectat (sau tot) în tab-ul Parser pentru detalii câmp cu câmp.");
            tip.SetToolTip(cbTDecode, "Sub fiecare cadru apare ce înseamnă în Modbus.");
            t.Controls.Add(r2, 0, 1);

            // ---- mijloc: date + clienti ----
            var mid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            mid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            rtbTerm = new RichTextBox
            {
                Dock = DockStyle.Fill, ReadOnly = true, Font = new Font("Consolas", 9.75f), BackColor = Color.FromArgb(252, 252, 253),
                HideSelection = false, DetectUrls = false, WordWrap = true, ScrollBars = RichTextBoxScrollBars.Both
            };
            mid.Controls.Add(rtbTerm, 0, 0);
            pTClients = new Panel { Width = 210, Dock = DockStyle.Fill, Margin = new Padding(6, 0, 0, 0) };
            var cl = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            cl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            cl.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            cl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            cl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            cl.Controls.Add(new Label { Text = "Clienți conectați:", AutoSize = true });
            lbTClients = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
            cl.Controls.Add(lbTClients);
            chkTToSel = new CheckBox { Text = "Trimite doar la clientul selectat", AutoSize = true };
            cl.Controls.Add(chkTToSel);
            var bKick = new Button { Text = "Deconectează clientul", AutoSize = true };
            bKick.Click += (s, e) => { var sv = termLink as TcpServerLink; if (sv != null && lbTClients.SelectedItem != null) sv.Kick((string)lbTClients.SelectedItem); };
            cl.Controls.Add(bKick);
            pTClients.Controls.Add(cl);
            mid.Controls.Add(pTClients, 1, 0);
            t.Controls.Add(mid, 0, 2);

            // ---- jos: trimitere ----
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 4, Margin = new Padding(0, 6, 0, 0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                tbTSend[i] = new TextBox { Dock = DockStyle.Fill, Font = new Font("Consolas", 10f), Margin = new Padding(0, 2, 6, 2) };
                tbTSend[i].KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; TermSend(idx); } };
                chkTHex[i] = new CheckBox { Text = "HEX", AutoSize = true, Checked = true, Margin = new Padding(0, 5, 6, 0) };
                var b = new Button { Text = "Trimite", AutoSize = true, Margin = new Padding(0, 1, 0, 1) };
                b.Click += (s, e) => TermSend(idx);
                bottom.Controls.Add(tbTSend[i], 0, i); bottom.Controls.Add(chkTHex[i], 1, i); bottom.Controls.Add(b, 2, i);
            }
            tbTSend[0].Text = "01 03 00 00 00 0A";
            var opts = new WrapFlow { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 2, 0, 0) };
            cbTFraming = Ui.Combo(190);
            cbTFraming.Items.Add("Fără (octeții exact cum sunt)");
            cbTFraming.Items.Add("Modbus RTU (+ CRC automat)");
            cbTFraming.Items.Add("Modbus TCP (+ antet MBAP)");
            cbTFraming.DropDownWidth = 230; cbTFraming.SelectedIndex = 1;
            cbTEol = Ui.Combo(70);
            cbTEol.Items.Add("nimic"); cbTEol.Items.Add("CR"); cbTEol.Items.Add("LF"); cbTEol.Items.Add("CR+LF");
            cbTEol.SelectedIndex = 0;
            chkTRepeat = new CheckBox { Text = "Repetă linia 1 la fiecare", AutoSize = true, Margin = new Padding(16, 6, 3, 0) };
            nTRepeat = new NumericUpDown { Minimum = 10, Maximum = 3600000, Value = 1000, Increment = 100, Width = 75 };
            chkTRepeat.CheckedChanged += (s, e) => { repeatTimer.Interval = (int)nTRepeat.Value; repeatTimer.Enabled = chkTRepeat.Checked; };
            nTRepeat.ValueChanged += (s, e) => repeatTimer.Interval = (int)nTRepeat.Value;
            opts.Controls.Add(Lbl("Încadrare HEX:")); opts.Controls.Add(cbTFraming);
            opts.Controls.Add(Lbl("La text adaugă:")); opts.Controls.Add(cbTEol);
            opts.Controls.Add(chkTRepeat); opts.Controls.Add(nTRepeat); opts.Controls.Add(Lbl("ms"));
            opts.Controls.Add(new Label
            {
                AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(16, 6, 0, 0),
                Text = "Text: \\r \\n \\t \\xNN sau $NN pentru octeți speciali. HEX: „01 03 00 00 00 0A” – CRC-ul/antetul se pun singure."
            });
            bottom.Controls.Add(opts, 0, 3); bottom.SetColumnSpan(opts, 3);
            t.Controls.Add(bottom, 0, 3);
            tip.SetToolTip(cbTFraming, "RTU: la sfârșit se adaugă CRC16.\nTCP: în față se adaugă antetul MBAP (transaction id crește automat).\nScrii doar ID-ul și PDU-ul: ex. 01 03 00 00 00 0A.");

            assembler.Packet += (src, data, time) => TermEnqueue(new TermEvt { Kind = 0, Src = src, Data = data, Time = time });
            termTimer = new System.Windows.Forms.Timer { Interval = 40 };
            termTimer.Tick += (s, e) => { assembler.Tick(false); TermFlush(); };
            termTimer.Start();
            repeatTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            repeatTimer.Tick += (s, e) =>
            {
                if (termLink == null || !termLink.Running) { chkTRepeat.Checked = false; return; }
                TermSend(0);
            };
            UpdateTermUi();
            return page;
        }

        static FlowLayoutPanel Flow() { return new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(6, 0, 0, 0) }; }

        // A10: aceeași listă ca în bara de sus – cu numele adaptorului („COM5  –  USB-SERIAL CH340”)
        void FillPorts(ComboBox cb)
        {
            if (cb.DroppedDown) return;
            string cur = PortName(cb.Text);
            var ports = CurrentPorts();
            cb.BeginUpdate();
            cb.Items.Clear();
            foreach (var p in ports) cb.Items.Add(PortLabel(p));
            cb.EndUpdate();
            if (cur.Length > 0) cb.Text = PortLabel(cur); else if (ports.Length > 0) cb.Text = PortLabel(ports[ports.Length - 1]);
        }

        TermMode TMode { get { return Ui.Get<TermMode>(cbTMode); } }

        Button btnTFromMain;

        // A10: aceleași setări ca bara Conexiune, fără să le tastezi din nou
        void TermFromMain()
        {
            if (termLink != null) { TermStatus("Închide întâi legătura din Terminal.", true); return; }
            if (ConnType == Conn.Rtu)
            {
                Ui.Select(cbTMode, TermMode.Serial);
                cbTPort.Text = PortLabel(PortName(cbPort.Text)); cbTBaud.Text = cbBaud.Text;
                Ui.Select(cbTParity, Ui.Get<Parity>(cbParity)); cbTData.SelectedIndex = cbData.SelectedIndex; cbTStop.SelectedIndex = cbStop.SelectedIndex;
                TermStatus("Setări copiate din Conexiune: " + PortName(cbPort.Text) + " " + cbBaud.Text + " " + cbData.Text + ConnSettings.ParityText(Ui.Get<Parity>(cbParity)) + cbStop.Text, false);
            }
            else
            {
                Ui.Select(cbTMode, TermMode.TcpClient);
                tbTHost.Text = tbHost.Text; nTPort.Value = nTcpPort.Value;
                TermStatus("Setări copiate din Conexiune: " + tbHost.Text + ":" + nTcpPort.Value, false);
            }
            UpdateTermUi();
        }

        void UpdateTermUi()
        {
            var m = TMode;
            pTClient.Visible = m == TermMode.TcpClient;
            pTServer.Visible = m == TermMode.TcpServer;
            pTUdp.Visible = m == TermMode.Udp;
            pTSerial.Visible = m == TermMode.Serial;
            pTClients.Visible = (termLink != null ? termModeOpen : m) == TermMode.TcpServer;
            bool open = termLink != null;
            cbTMode.Enabled = !open;
            if (btnTFromMain != null) btnTFromMain.Enabled = !open;
            // cat timp e deschis: se blocheaza setarile, dar Ping si Ecou raman active
            foreach (var p in new[] { pTClient, pTServer, pTUdp, pTSerial })
                foreach (Control c in p.Controls) c.Enabled = !open || c == btnTPing || c == chkTEcho;
            string verb = m == TermMode.TcpClient ? "Conectează" : m == TermMode.TcpServer ? "Ascultă" : "Deschide";
            btnTOpen.Text = open ? (termModeOpen == TermMode.TcpClient ? "Deconectează" : termModeOpen == TermMode.TcpServer ? "Oprește serverul" : "Închide") : verb;
        }

        void TermOpen()
        {
            var m = TMode;
            TermLink link;
            string desc;
            try
            {
                switch (m)
                {
                    case TermMode.TcpClient:
                        if (tbTHost.Text.Trim().Length == 0) { TermStatus("Scrie IP-ul.", true); return; }
                        link = new TcpClientLink(tbTHost.Text.Trim(), (int)nTPort.Value, Math.Max(500, (int)nTimeout.Value));
                        desc = "conectat la " + tbTHost.Text.Trim() + ":" + nTPort.Value;
                        break;
                    case TermMode.TcpServer:
                        var sv = new TcpServerLink((int)nTSrvPort.Value) { Echo = chkTEcho.Checked };
                        sv.ClientsChanged += () => { try { BeginInvoke(new Action(RefreshTermClients)); } catch { } };
                        link = sv;
                        desc = "ascultă pe portul " + nTSrvPort.Value;
                        break;
                    case TermMode.Udp:
                        link = new UdpLink((int)nUdpLocal.Value, tbUdpHost.Text.Trim(), (int)nUdpPort.Value);
                        desc = "UDP deschis pe portul " + nUdpLocal.Value;
                        break;
                    default:
                        int baud;
                        if (PortName(cbTPort.Text).Length == 0) { TermStatus("Alege portul COM din listă (⟳ reîncarcă lista).", true); return; }
                        if (!int.TryParse(cbTBaud.Text.Trim(), out baud) || baud < 50) { TermStatus("Baud: un număr, de obicei 9600, 19200 sau 38400.", true); return; }
                        if (!ReleaseMainPort(cbTPort.Text, "deschid portul în Terminal")) return;
                        link = new SerialLink(PortName(cbTPort.Text), baud, Ui.Get<Parity>(cbTParity), cbTData.SelectedIndex == 1 ? 7 : 8, cbTStop.SelectedIndex == 1 ? StopBits.Two : StopBits.One);
                        desc = PortName(cbTPort.Text) + " " + baud + " " + (cbTData.SelectedIndex == 1 ? 7 : 8) + ConnSettings.ParityText(Ui.Get<Parity>(cbTParity)) + (cbTStop.SelectedIndex == 1 ? 2 : 1) + " deschis";
                        break;
                }
            }
            catch (Exception ex) { TermStatus(ex.Message, true); return; }

            link.Received += (src, data) => assembler.Add(src, data);
            link.Sent += (dst, data) => TermEnqueue(new TermEvt { Kind = 1, Src = dst, Data = data, Time = DateTime.Now });
            link.Info += (msg, err) => TermEnqueue(new TermEvt { Kind = err ? 3 : 2, Text = msg, Time = DateTime.Now });
            link.Closed += () => { try { BeginInvoke(new Action(() => { if (termLink == link) TermClose(); })); } catch { } };

            btnTOpen.Enabled = false;
            TermStatus(m == TermMode.TcpClient ? "Se conectează…" : "Se deschide…", false);
            assembler.GapMs = (int)nTGap.Value;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Exception fail = null;
                try { link.Open(); } catch (Exception ex) { fail = ex; }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        btnTOpen.Enabled = true;
                        if (fail != null)
                        {
                            try { link.Close(); } catch { }
                            string msg = fail.Message;
                            if (fail is UnauthorizedAccessException) msg = "Portul e folosit de alt program (sau de conexiunea Modbus din aplicație).";
                            else if (fail is System.Net.Sockets.SocketException && ((System.Net.Sockets.SocketException)fail).SocketErrorCode == System.Net.Sockets.SocketError.AddressAlreadyInUse) msg = "Portul " + (m == TermMode.Udp ? nUdpLocal.Value : nTSrvPort.Value) + " e deja folosit de alt program.";
                            TermStatus("Eroare: " + msg, true);
                            TermEnqueue(new TermEvt { Kind = 3, Text = "Nu se poate deschide: " + msg, Time = DateTime.Now });
                            return;
                        }
                        termLink = link;
                        termModeOpen = m;
                        termCtx.Reset();
                        assembler.Clear();
                        TermStatus(desc, false);
                        lblTStatus.ForeColor = Ui.Ok;
                        Notify("Terminal: " + desc);
                        TermEnqueue(new TermEvt { Kind = 2, Text = char.ToUpper(desc[0]) + desc.Substring(1), Time = DateTime.Now });
                        UpdateTermUi();
                        RefreshTermClients();
                        SaveSettings();
                    }));
                }
                catch { }
            });
        }

        void TermClose()
        {
            var l = termLink;
            termLink = null;
            chkTRepeat.Checked = false;
            if (l != null)
            {
                try { l.Close(); } catch { }
                assembler.Tick(true);
                TermEnqueue(new TermEvt { Kind = 2, Text = "Închis", Time = DateTime.Now });
                if (!IsDisposed && !Disposing) Notify("Terminal închis.", Lv.Info);
            }
            TermStatus("Închis", false);
            UpdateTermUi();
            RefreshTermClients();
        }

        void TermStatus(string s, bool err)
        {
            lblTStatus.Text = s; lblTStatus.ForeColor = err ? Ui.Err : Ui.Muted;
            if (err) Notify("Terminal: " + s, Lv.Warn);
        }

        void RefreshTermClients()
        {
            var sel = lbTClients.SelectedItem as string;
            lbTClients.Items.Clear();
            var sv = termLink as TcpServerLink;
            if (sv != null) foreach (var c in sv.ClientNames) lbTClients.Items.Add(c);
            if (sel != null && lbTClients.Items.Contains(sel)) lbTClients.SelectedItem = sel;
            if (sv != null) TermStatus("ascultă pe portul " + nTSrvPort.Value + " • " + lbTClients.Items.Count + (lbTClients.Items.Count == 1 ? " client" : " clienți"), false);
            if (sv != null) lblTStatus.ForeColor = Ui.Ok;
        }

        void TermEnqueue(TermEvt e)
        {
            lock (termLock)
            {
                if (termQueue.Count > 20000) { termDropped++; return; }
                termQueue.Add(e);
            }
        }

        // ---------------- trimitere ----------------

        static byte[] TextBytes(string s, out string error)
        {
            error = null;
            var outB = new List<byte>();
            var sb = new StringBuilder();
            Action flush = () => { if (sb.Length > 0) { outB.AddRange(Encoding.UTF8.GetBytes(sb.ToString())); sb.Length = 0; } };
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[i + 1];
                    int hx;
                    if (n == 'r' || n == 'n' || n == 't' || n == '0' || n == '\\')
                    {
                        flush();
                        outB.Add(n == 'r' ? (byte)13 : n == 'n' ? (byte)10 : n == 't' ? (byte)9 : n == '0' ? (byte)0 : (byte)'\\');
                        i++; continue;
                    }
                    if ((n == 'x' || n == 'X') && i + 3 < s.Length && int.TryParse(s.Substring(i + 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hx))
                    {
                        flush(); outB.Add((byte)hx); i += 3; continue;
                    }
                }
                if (c == '$' && i + 2 < s.Length)
                {
                    int hx;
                    if (int.TryParse(s.Substring(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hx))
                    {
                        flush(); outB.Add((byte)hx); i += 2; continue;
                    }
                }
                sb.Append(c);
            }
            flush();
            return outB.ToArray();
        }

        void TermSend(int idx)
        {
            if (termLink == null || !termLink.Running)
            {
                TermEnqueue(new TermEvt { Kind = 3, Text = "Deschide întâi conexiunea (butonul " + btnTOpen.Text + ").", Time = DateTime.Now });
                return;
            }
            string text = tbTSend[idx].Text;
            string err;
            byte[] data;
            if (chkTHex[idx].Checked)
            {
                data = MbDecoder.ParseHex(text, out err);
                if (data == null) { TermEnqueue(new TermEvt { Kind = 3, Text = "Linia " + (idx + 1) + ": " + err, Time = DateTime.Now }); return; }
                if (data.Length == 0) return;
                if (cbTFraming.SelectedIndex == 1) data = MbDecoder.AddCrc(data);
                else if (cbTFraming.SelectedIndex == 2)
                {
                    if (data.Length < 2) { TermEnqueue(new TermEvt { Kind = 3, Text = "Pentru Modbus TCP scrie ID + PDU, ex: 01 03 00 00 00 0A", Time = DateTime.Now }); return; }
                    data = MbDecoder.AddMbap(data, ++termTid);
                }
            }
            else
            {
                data = TextBytes(text, out err);
                switch (cbTEol.SelectedIndex)
                {
                    case 1: data = Concat(data, new byte[] { 13 }); break;
                    case 2: data = Concat(data, new byte[] { 10 }); break;
                    case 3: data = Concat(data, new byte[] { 13, 10 }); break;
                }
                if (data.Length == 0) return;
            }
            if (ReadOnlyMode && IsModbusWrite(data))
            {
                TermEnqueue(new TermEvt { Kind = 3, Text = "Nu am trimis: e un cadru Modbus de scriere, iar „Doar citire” e bifat în Citire / scriere.", Time = DateTime.Now });
                WriteRefused();
                return;
            }
            string target = null;
            if (termLink is TcpServerLink && chkTToSel.Checked)
            {
                target = lbTClients.SelectedItem as string;
                if (target == null) { TermEnqueue(new TermEvt { Kind = 3, Text = "Selectează un client din listă (sau debifează „Trimite doar la clientul selectat”).", Time = DateTime.Now }); return; }
            }
            var link = termLink;
            var d = data;
            string dst = target ?? (link is UdpLink ? ((UdpLink)link).Destination : link is TcpServerLink ? "toți clienții" : null);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    link.Send(d, target);
                    TermEnqueue(new TermEvt { Kind = 1, Src = dst, Data = d, Time = DateTime.Now });
                }
                catch (Exception ex) { TermEnqueue(new TermEvt { Kind = 3, Text = "Trimitere eșuată: " + ex.Message, Time = DateTime.Now }); }
            });
        }

        static byte[] Concat(byte[] a, byte[] b)
        {
            var r = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, r, 0, a.Length); Buffer.BlockCopy(b, 0, r, a.Length, b.Length);
            return r;
        }

        void TermPing()
        {
            string host = tbTHost.Text.Trim();
            if (host.Length == 0) return;
            btnTPing.Enabled = false;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                TermEnqueue(new TermEvt { Kind = 2, Text = "Ping " + host + "…", Time = DateTime.Now });
                int ok = 0;
                for (int i = 0; i < 4; i++)
                {
                    try
                    {
                        using (var p = new Ping())
                        {
                            var r = p.Send(host, 1000);
                            if (r.Status == IPStatus.Success) { ok++; TermEnqueue(new TermEvt { Kind = 2, Text = "  răspuns de la " + r.Address + ": " + r.RoundtripTime + " ms", Time = DateTime.Now }); }
                            else TermEnqueue(new TermEvt { Kind = 3, Text = "  " + r.Status, Time = DateTime.Now });
                        }
                    }
                    catch (Exception ex) { TermEnqueue(new TermEvt { Kind = 3, Text = "  " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message), Time = DateTime.Now }); break; }
                    Thread.Sleep(300);
                }
                TermEnqueue(new TermEvt { Kind = ok > 0 ? 2 : 3, Text = "Ping: " + ok + "/4 răspunsuri", Time = DateTime.Now });
                try { BeginInvoke(new Action(() => btnTPing.Enabled = true)); } catch { }
            });
        }

        // ---------------- afisare ----------------

        static string Printable(byte[] d)
        {
            var sb = new StringBuilder(d.Length);
            foreach (byte b in d)
            {
                if (b >= 0x20 && b < 0x7F) sb.Append((char)b);
                else sb.Append('<').Append(b.ToString("X2")).Append('>');
            }
            return sb.ToString();
        }

        bool? TermHint(bool tx)
        {
            switch (termModeOpen)
            {
                case TermMode.TcpClient: return tx;
                case TermMode.TcpServer: return !tx;
                default: return tx ? (bool?)true : null;
            }
        }

        void TermFlush()
        {
            TermEvt[] evs;
            int dropped;
            lock (termLock)
            {
                if (termQueue.Count == 0 || chkTPause.Checked) return;
                evs = termQueue.ToArray();
                termQueue.Clear();
                dropped = termDropped; termDropped = 0;
            }
            var segs = new List<KeyValuePair<Color, string>>();
            var plain = termLog != null ? new StringBuilder() : null;
            bool multiSrc = termModeOpen == TermMode.TcpServer || termModeOpen == TermMode.Udp;
            var dec = (Item<FrameProto?>)cbTDecode.SelectedItem;
            int view = cbTView.SelectedIndex;
            foreach (var e in evs)
            {
                if (e.Kind == 1 && !chkTShowTx.Checked) continue;
                var line = new StringBuilder();
                if (chkTTime.Checked) line.Append(e.Time.ToString("HH:mm:ss.fff")).Append("  ");
                Color col;
                if (e.Kind >= 2)
                {
                    line.Append(e.Kind == 3 ? "!!  " : "--  ").Append(e.Text);
                    col = e.Kind == 3 ? CErr : CInfo;
                    Add(segs, plain, col, line.Append("\n").ToString());
                    continue;
                }
                line.Append(e.Kind == 0 ? "RX  " : "TX  ");
                if ((multiSrc || e.Kind == 1) && e.Src != null) line.Append('[').Append(e.Src).Append("]  ");
                if (view == 1) line.Append(Printable(e.Data));
                else
                {
                    line.Append(Codec.Hex(e.Data));
                    if (view == 2) line.Append("   |  ").Append(Printable(e.Data));
                }
                col = e.Kind == 0 ? CRx : CTx;
                Add(segs, plain, col, line.Append("\n").ToString());
                if (dec.Value.HasValue)
                {
                    List<MbFrame> frames;
                    try { frames = MbDecoder.Decode(e.Data, dec.Value.Value, TermHint(e.Kind == 1), termCtx); }
                    catch (Exception ex) { frames = new List<MbFrame>(); Add(segs, plain, CDecBad, "        ↳ eroare decodare: " + ex.Message + "\n"); }
                    bool anyValid = false;
                    foreach (var f in frames) if (f.Valid) anyValid = true;
                    if (!anyValid && dec.Value.Value == FrameProto.Auto && !LooksModbus(frames))
                    {
                        // text obisnuit / alt protocol: nu umplem ecranul cu "CRC gresit"
                        Add(segs, plain, CInfo, "        ↳ nu e Modbus\n");
                        continue;
                    }
                    foreach (var f in frames)
                        Add(segs, plain, f.Valid ? CDec : CDecBad, "        ↳ " + f.Summary + "\n");
                }
            }
            if (dropped > 0) Add(segs, plain, CErr, "!!  " + dropped + " evenimente sărite (trafic prea mare)\n");
            if (segs.Count == 0) return;

            if (rtbTerm.TextLength > 600000)
            {
                int cut = rtbTerm.Text.IndexOf('\n', 300000);
                if (cut > 0) { rtbTerm.Select(0, cut + 1); rtbTerm.ReadOnly = false; rtbTerm.SelectedText = ""; rtbTerm.ReadOnly = true; }
            }
            int selStart = rtbTerm.SelectionStart, selLen = rtbTerm.SelectionLength;
            bool userSel = selLen > 0;
            foreach (var s in segs)
            {
                rtbTerm.SelectionStart = rtbTerm.TextLength;
                rtbTerm.SelectionLength = 0;
                rtbTerm.SelectionColor = Theme.Fore(s.Key);
                rtbTerm.AppendText(s.Value);
            }
            if (userSel) { rtbTerm.SelectionStart = selStart; rtbTerm.SelectionLength = selLen; }
            else { rtbTerm.SelectionStart = rtbTerm.TextLength; rtbTerm.ScrollToCaret(); }
            if (plain != null && plain.Length > 0)
            {
                try { termLog.Write(plain.Replace("\n", "\r\n").ToString()); termLog.Flush(); }
                catch (Exception ex) { chkTLog.Checked = false; TermStatus("Logarea în fișier s-a oprit: " + ex.Message, true); }
            }
        }

        // un cadru invalid "pare" Modbus daca are un ID si o functie cunoscute (atunci aratam eroarea, ex. CRC)
        static bool LooksModbus(List<MbFrame> frames)
        {
            foreach (var f in frames)
            {
                int fc = f.Fc & 0x7F;
                bool known = (fc >= 1 && fc <= 8) || fc == 11 || fc == 12 || (fc >= 15 && fc <= 17) || (fc >= 20 && fc <= 24) || fc == 43;
                if (known && f.Unit <= 247 && f.Proto != "?") return true;
                if (f.Proto == "TCP" && f.Fields.Count > 3) return true;
            }
            return false;
        }

        static void Add(List<KeyValuePair<Color, string>> segs, StringBuilder plain, Color c, string s)
        {
            if (segs.Count > 0 && segs[segs.Count - 1].Key == c)
                segs[segs.Count - 1] = new KeyValuePair<Color, string>(c, segs[segs.Count - 1].Value + s);
            else segs.Add(new KeyValuePair<Color, string>(c, s));
            if (plain != null) plain.Append(s);
        }

        void TermLogToggle()
        {
            if (chkTLog.Checked)
            {
                if (termLog != null) return;
                using (var d = new SaveFileDialog { Filter = "Text (*.txt)|*.txt|Toate fișierele|*.*", FileName = "terminal_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".txt", OverwritePrompt = false })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) { chkTLog.Checked = false; return; }
                    try { termLog = new StreamWriter(d.FileName, true, new UTF8Encoding(true)); chkTLog.Text = "Salvează în " + Path.GetFileName(d.FileName); }
                    catch (Exception ex) { chkTLog.Checked = false; TermStatus("Nu pot scrie fișierul: " + ex.Message, true); }
                }
            }
            else
            {
                if (termLog != null) try { termLog.Close(); } catch { }
                termLog = null;
                chkTLog.Text = "Salvează în fișier";
            }
        }

        void ShutdownTerminal()
        {
            try { if (termLink != null) termLink.Close(); } catch { }
            termLink = null;
            if (termLog != null) try { termLog.Close(); } catch { }
            termLog = null;
        }

        // ---------------- setari ----------------

        void SaveTerminalSettings(Dictionary<string, string> d)
        {
            var ci = CultureInfo.InvariantCulture;
            d["t.mode"] = TMode.ToString();
            d["t.host"] = tbTHost.Text; d["t.port"] = nTPort.Value.ToString(ci);
            d["t.srvport"] = nTSrvPort.Value.ToString(ci); d["t.echo"] = chkTEcho.Checked ? "1" : "0";
            d["t.udplocal"] = nUdpLocal.Value.ToString(ci); d["t.udphost"] = tbUdpHost.Text; d["t.udpport"] = nUdpPort.Value.ToString(ci);
            d["t.com"] = PortName(cbTPort.Text); d["t.baud"] = cbTBaud.Text; d["t.parity"] = Ui.Get<Parity>(cbTParity).ToString();
            d["t.data"] = cbTData.Text; d["t.stop"] = cbTStop.Text;
            d["t.view"] = cbTView.SelectedIndex.ToString(ci); d["t.decode"] = cbTDecode.SelectedIndex.ToString(ci);
            d["t.gap"] = nTGap.Value.ToString(ci); d["t.framing"] = cbTFraming.SelectedIndex.ToString(ci); d["t.eol"] = cbTEol.SelectedIndex.ToString(ci);
            d["t.repeat"] = nTRepeat.Value.ToString(ci);
            for (int i = 0; i < 3; i++)
            {
                d["t.send" + i] = tbTSend[i].Text.Replace("\r", " ").Replace("\n", " ");
                d["t.hex" + i] = chkTHex[i].Checked ? "1" : "0";
            }
            d["p.proto"] = cbPProto.SelectedIndex.ToString(ci);
            d["p.dir"] = cbPDir.SelectedIndex.ToString(ci);
        }

        void LoadTerminalSettings(Dictionary<string, string> d)
        {
            string v; int i;
            if (d.TryGetValue("t.mode", out v)) foreach (TermMode m in Enum.GetValues(typeof(TermMode))) if (m.ToString() == v) Ui.Select(cbTMode, m);
            if (d.TryGetValue("t.host", out v) && v.Length > 0) tbTHost.Text = v;
            SetNum(nTPort, d, "t.port"); SetNum(nTSrvPort, d, "t.srvport");
            if (d.TryGetValue("t.echo", out v)) chkTEcho.Checked = v == "1";
            SetNum(nUdpLocal, d, "t.udplocal"); SetNum(nUdpPort, d, "t.udpport");
            if (d.TryGetValue("t.udphost", out v)) tbUdpHost.Text = v;
            if (d.TryGetValue("t.com", out v) && v.Length > 0) cbTPort.Text = PortLabel(PortName(v));
            if (d.TryGetValue("t.baud", out v) && v.Length > 0) cbTBaud.Text = v;
            if (d.TryGetValue("t.parity", out v)) foreach (Parity p in Enum.GetValues(typeof(Parity))) if (p.ToString() == v) Ui.Select(cbTParity, p);
            if (d.TryGetValue("t.data", out v)) cbTData.SelectedIndex = v == "7" ? 1 : 0;
            if (d.TryGetValue("t.stop", out v)) cbTStop.SelectedIndex = v == "2" ? 1 : 0;
            SetIdx(cbTView, d, "t.view"); SetIdx(cbTDecode, d, "t.decode"); SetIdx(cbTFraming, d, "t.framing"); SetIdx(cbTEol, d, "t.eol");
            SetNum(nTGap, d, "t.gap"); SetNum(nTRepeat, d, "t.repeat");
            for (int k = 0; k < 3; k++)
            {
                if (d.TryGetValue("t.send" + k, out v)) tbTSend[k].Text = v;
                if (d.TryGetValue("t.hex" + k, out v)) chkTHex[k].Checked = v == "1";
            }
            SetIdx(cbPProto, d, "p.proto"); SetIdx(cbPDir, d, "p.dir");
            if (d.TryGetValue("t.gap", out v) && int.TryParse(v, out i)) assembler.GapMs = Math.Max(1, i);
            UpdateTermUi();
        }

        static void SetIdx(ComboBox c, Dictionary<string, string> d, string key)
        {
            string v; int i;
            if (d.TryGetValue(key, out v) && int.TryParse(v, out i) && i >= 0 && i < c.Items.Count) c.SelectedIndex = i;
        }
    }
}
