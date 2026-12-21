using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // U2 (1.15): asistentul de conectare – cum e legat aparatul → îl caută → primul registru citit.
    // Apare singur la prima pornire; apoi din lista goală și din Recente ▾.
    public partial class MainForm
    {
        bool firstRun;
        internal static bool AutoWizard = true;   // testele îl opresc

        void ShowWizard() { using (var f = new WizardForm(this)) f.ShowDialog(this); }

        internal class WizHit { public ConnSettings S; public int Id; public int Ms; public string Note; }

        // cele mai întâlnite setări seriale întâi
        internal static List<ConnSettings> SerialCombos(string port, bool all)
        {
            var l = new List<ConnSettings>();
            var bauds = all ? new[] { 9600, 19200, 38400, 57600, 115200, 4800, 2400 } : new[] { 9600, 19200 };
            foreach (var b in bauds)
                foreach (var p in b == 19200 ? new[] { Parity.Even, Parity.None, Parity.Odd } : new[] { Parity.None, Parity.Even, Parity.Odd })
                {
                    if (!all && p == Parity.Odd) continue;
                    l.Add(new ConnSettings { Type = Conn.Rtu, Port = port, Baud = b, Parity = p, StopBits = StopBits.One, Timeout = Math.Max(150, 16 * 11 * 1000 / b + 80) });
                }
            return l;
        }

        // încearcă setările pe rând; la prima care răspunde, verifică toate ID-urile și se oprește
        internal static List<WizHit> WizardSearch(List<ConnSettings> combos, List<int> ids, Func<bool> stop, Action<int, int, string> progress, TrafficHandler traffic, out string problem)
        {
            var hits = new List<WizHit>(); problem = null;
            int done = 0, total = combos.Count * ids.Count, corrupt = 0;
            foreach (var cs in combos)
            {
                var tr = Transport.Create(cs);
                if (traffic != null) tr.Traffic += traffic;
                try
                {
                    try { tr.Open(); } catch (Exception ex) { problem = FriendlyOpenError(ex, cs); return hits; }
                    var c = new ModbusClient(tr);
                    foreach (var id in ids)
                    {
                        if (stop()) return hits;
                        if (progress != null) progress(done, total, cs.Describe() + ", ID " + id);
                        done++;
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        try { c.ReadRegs((byte)id, Area.HoldingRegister, 0, 1); hits.Add(new WizHit { S = cs, Id = id, Ms = (int)sw.ElapsedMilliseconds, Note = "răspunde" }); }
                        catch (ModbusException ex) { if (ex.Code != 10 && ex.Code != 11) hits.Add(new WizHit { S = cs, Id = id, Ms = (int)sw.ElapsedMilliseconds, Note = "răspunde" }); }
                        catch (CrcException) { corrupt++; }
                        catch (TimeoutException ex) { if (ex.Message.IndexOf("incomplet", StringComparison.Ordinal) >= 0) corrupt++; }
                        catch (IOException) { if (!tr.IsOpen) try { tr.Open(); } catch (Exception ex) { problem = ex.Message; return hits; } }
                    }
                }
                finally { tr.Close(); }
                if (hits.Count > 1) hits.RemoveAll(h => h.Id == 255);   // 255 e doar rezerva pentru aparatele TCP directe
                if (hits.Count > 0) return hits;
            }
            if (corrupt > 0) problem = "Vine ceva de la aparat, dar stricat: probabil altă viteză sau paritate. Bifează „Încearcă toate vitezele”.";
            return hits;
        }

        // „40013” / „4x0013” = Modicon; „12” sau „0x0C” = adresa 0-based, în zona aleasă
        internal static bool ParseManualAddress(string s, Area chosen, out Area area, out int addr, out string how)
        {
            how = null; area = chosen;
            s = (s ?? "").Trim();
            bool modicon = (s.Length == 5 || s.Length == 6) && (s[0] == '3' || s[0] == '4') && s.IndexOf('x') < 0 || (s.Length > 2 && (s[1] == 'x' || s[1] == 'X') && s[0] != '0');
            if (modicon && Ui.TryParseModicon(s, out area, out addr)) { how = s + " în notația clasică = " + AreaInfo.Short(area) + " " + addr; return true; }
            area = chosen;
            if (Ui.ParseAddr(s, out addr)) { how = AreaInfo.Short(area) + " " + addr + " (în notația clasică " + Ui.Modicon(area, addr) + ")"; return true; }
            return false;
        }

        class WizardForm : AppForm
        {
            readonly MainForm main; readonly Panel host; readonly Label lStep, lTitle; internal readonly Button bNext, bBack;
            internal int Step; internal Conn Kind = Conn.Rtu;
            readonly Control[] pages = new Control[4];
            internal ComboBox cbPort; internal TextBox tbHost, tbIds; internal NumericUpDown nPort; internal CheckBox chkAll;
            internal ListView lvHits; Label lProg; ProgressBar pb; internal volatile bool Searching; volatile bool stop;
            internal TextBox tbAddr, tbExpect; internal ComboBox cbArea, cbType; internal Label lRead; internal Button bRead; internal Tag Read; internal bool Reading;
            Label lPort, lHost; Control rowPort, rowHost, rowTcpPort;
            readonly RadioButton[] kinds = new RadioButton[3];

            public WizardForm(MainForm main)
            {
                this.main = main;
                Text = "Asistent de conectare"; Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false;
                ClientSize = new Size(600, 420);
                // totul în panouri care se așază singure: la 125–150 % pozițiile fixe s-ar suprapune
                var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(18, 12, 18, 12) };
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                lStep = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(2, 0, 0, 0) };
                lTitle = new Label { AutoSize = true, Font = new Font("Segoe UI", 13f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 8) };
                host = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
                bNext = new Button { AutoSize = true, MinimumSize = new Size(110, 0), Text = "Conectează" };
                bBack = new Button { AutoSize = true, Text = "Înapoi" };
                var bClose = new Button { AutoSize = true, Text = "Închide", DialogResult = DialogResult.Cancel };
                var foot = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 6, 0, 0) };
                foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                foot.Controls.Add(bClose, 0, 0); foot.Controls.Add(bBack, 2, 0); foot.Controls.Add(bNext, 3, 0);
                root.Controls.Add(lStep, 0, 0); root.Controls.Add(lTitle, 0, 1); root.Controls.Add(host, 0, 2); root.Controls.Add(foot, 0, 3);
                Controls.Add(root);
                CancelButton = bClose; AcceptButton = bNext;
                bNext.Click += (s, e) => Next(); bBack.Click += (s, e) => { stop = true; Go(Step - 1); };
                FormClosing += (s, e) => stop = true;
                pages[0] = PageKind(); pages[1] = PageSettings(); pages[2] = PageHits(); pages[3] = PageRegister();
                foreach (var p in pages) { p.Dock = DockStyle.Fill; p.Visible = false; host.Controls.Add(p); }
                Go(0);
            }

            static FlowLayoutPanel Col() { return new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false }; }
            static Label Txt(string s, bool muted) { return new Label { Text = s, AutoSize = true, MaximumSize = new Size(545, 0), Margin = new Padding(3, 3, 3, 8), ForeColor = muted ? Ui.Muted : Theme.Text }; }
            static FlowLayoutPanel Line(params Control[] c) { var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 6) }; foreach (var x in c) f.Controls.Add(x); return f; }
            static Label L(string s) { return new Label { Text = s, AutoSize = false, Size = new Size(150, 22), TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(3, 3, 3, 0) }; }

            Control PageKind()
            {
                var p = Col();
                var d = new[] { "Direct la PC, pe RS485 sau RS232, printr-un adaptor USB", "În rețea, prin cablu Ethernet (Modbus TCP)", "Printr-un convertor serial-Ethernet care trimite cadre RTU" };
                var x = new[] { "Două fire, A și B (uneori D+ / D−), și un adaptor care apare ca port COM.", "Aparatul sau gateway-ul are un IP. Modbus TCP folosește de obicei portul 502.", "Moxa, USR, Waveshare și altele, în mod „transparent”. Dacă nu ești sigur, încearcă întâi varianta de mai sus." };
                var kk = new[] { Conn.Rtu, Conn.Tcp, Conn.RtuOverTcp };
                for (int i = 0; i < 3; i++)
                {
                    var k = kk[i];
                    kinds[i] = new RadioButton { Text = d[i], AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 8, 3, 0), Checked = i == 0 };
                    kinds[i].CheckedChanged += (s, e) => { if (((RadioButton)s).Checked) Kind = k; };
                    p.Controls.Add(kinds[i]);
                    var l = Txt(x[i], true); l.Margin = new Padding(22, 1, 3, 6); l.MaximumSize = new Size(520, 0); p.Controls.Add(l);
                }
                return p;
            }

            Control PageSettings()
            {
                var p = Col();
                cbPort = new ComboBox { Width = 260 };
                rowPort = Line(L("Portul adaptorului:"), cbPort); p.Controls.Add(rowPort);
                tbHost = new TextBox { Width = 160 }; rowHost = Line(L("IP-ul:"), tbHost); p.Controls.Add(rowHost);
                nPort = new NumericUpDown { Minimum = 1, Maximum = 65535, Width = 80, Value = 502 }; rowTcpPort = Line(L("Portul TCP:"), nPort); p.Controls.Add(rowTcpPort);
                tbIds = new TextBox { Width = 160, Text = "1-10" }; p.Controls.Add(Line(L("Slave ID:"), tbIds));
                p.Controls.Add(Txt("ID-ul (adresa) aparatului, din meniul lui. Dacă îl știi, scrie-l doar pe el; altfel lasă un interval.", true));
                chkAll = new CheckBox { Text = "Încearcă toate vitezele și paritățile (durează mai mult)", AutoSize = true }; p.Controls.Add(chkAll);
                return p;
            }

            Control PageHits()
            {
                var p = Col();
                lProg = new Label { AutoSize = false, Size = new Size(550, 40) }; p.Controls.Add(lProg);
                pb = new ProgressBar { Width = 550, Height = 12, Margin = new Padding(3, 0, 3, 8) }; p.Controls.Add(pb);
                lvHits = new ListView { Size = new Size(550, 190), View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, GridLines = true };
                lvHits.Columns.Add("Setări", 300); lvHits.Columns.Add("ID", 60); lvHits.Columns.Add("Răspuns", 100);
                lvHits.SelectedIndexChanged += (s, e) => UpdateButtons(); lvHits.DoubleClick += (s, e) => Next();
                p.Controls.Add(lvHits);
                return p;
            }

            Control PageRegister()
            {
                var p = Col();
                p.Controls.Add(Txt("Ia din manualul aparatului un registru ușor de verificat, de exemplu tensiunea sau temperatura.", false));
                tbAddr = new TextBox { Width = 100 }; cbArea = Ui.AreaCombo(false); cbArea.Width = 200;
                p.Controls.Add(Line(L("Adresa din manual:"), tbAddr, cbArea));
                cbType = Ui.Combo(200); cbType.Items.Add(new Item<int>(-1, "Nu știu"));
                foreach (var x in Codec.RegisterTypes) if (x != DataType.Bin16 && x != DataType.Hex16) cbType.Items.Add(new Item<int>((int)x, Codec.Name(x)));
                cbType.SelectedIndex = 0; p.Controls.Add(Line(L("Tipul valorii:"), cbType));
                tbExpect = new TextBox { Width = 100 }; var hint = new Label { Text = "(opțional; din ea aflu singur tipul)", AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(3, 6, 3, 0) };
                p.Controls.Add(Line(L("Ce arată aparatul:"), tbExpect, hint));
                bRead = new Button { Text = "Citește", AutoSize = true }; bRead.Click += (s, e) => ReadFirst(); p.Controls.Add(bRead);
                lRead = new Label { AutoSize = false, Size = new Size(550, 90), Margin = new Padding(3, 8, 3, 0) }; p.Controls.Add(lRead);
                return p;
            }

            internal void Go(int step)
            {
                Step = Math.Max(0, Math.Min(3, step));
                for (int i = 0; i < 4; i++) pages[i].Visible = i == Step;
                lStep.Text = "Pasul " + (Step + 1) + " din 4";
                lTitle.Text = new[] { "Cum e legat aparatul?", "Unde îl caut?", "Caut aparatul", "Primul registru" }[Step];
                if (Step == 1)
                {
                    bool rtu = Kind == Conn.Rtu;
                    rowPort.Visible = chkAll.Visible = rtu; rowHost.Visible = rowTcpPort.Visible = !rtu;
                    if (rtu && cbPort.Items.Count == 0) { foreach (var x in CurrentPorts()) cbPort.Items.Add(main.PortLabel(x)); if (cbPort.Items.Count > 0) cbPort.SelectedIndex = cbPort.Items.Count - 1; }
                    if (tbHost.Text.Length == 0) tbHost.Text = main.tbHost.Text;
                }
                UpdateButtons();
            }

            WizHit Hit { get { return lvHits.SelectedItems.Count == 1 ? lvHits.SelectedItems[0].Tag as WizHit : null; } }

            void UpdateButtons()
            {
                bBack.Visible = Step > 0 && Step < 3;
                bNext.Text = Step == 0 ? "Mai departe" : Step == 1 ? "Caută" : Step == 2 ? (Searching ? "Oprește" : "Folosește") : "Gata";
                bNext.Enabled = Step != 2 || Searching || Hit != null;
            }

            internal void Next()
            {
                if (Step == 0) Go(1);
                else if (Step == 1) StartSearch();
                else if (Step == 2) { if (Searching) stop = true; else UseHit(); }
                else Done();
            }

            internal List<ConnSettings> Settings(out List<int> ids, out string err)
            {
                ids = new List<int>(); err = null;
                var u = new bool[256]; bool any;
                if (!ModbusSlave.ParseUnits(tbIds.Text, u, out any, out err) || any) { err = err ?? "Scrie ID-uri concrete, ex. 1-10."; return null; }
                for (int i = 1; i <= 247; i++) if (u[i]) ids.Add(i);
                if (Kind == Conn.Rtu)
                {
                    var port = PortName(cbPort.Text);
                    if (port.Length == 0) { err = "Nu văd niciun port COM. Bagă adaptorul în USB și revino la pasul acesta."; return null; }
                    return SerialCombos(port, chkAll.Checked);
                }
                if (tbHost.Text.Trim().Length == 0) { err = "Scrie IP-ul aparatului."; return null; }
                if (Kind == Conn.Tcp) { ids.Add(255); }   // aparatele TCP directe răspund des la 255
                return new List<ConnSettings> { new ConnSettings { Type = Kind, Host = tbHost.Text.Trim(), TcpPort = (int)nPort.Value, Timeout = 600 } };
            }

            internal void StartSearch()
            {
                if (Searching) return;
                List<int> ids; string err;
                var combos = Settings(out ids, out err);
                if (combos == null) { MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (main.scanning || main.scan != null) { MessageBox.Show(this, "Merge deja o căutare în fereastra principală. Oprește-o întâi.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (main.Connected) main.Disconnect();
                Go(2); lvHits.Items.Clear(); stop = false; Searching = true; UpdateButtons();
                pb.Maximum = Math.Max(1, combos.Count * ids.Count); pb.Value = 0; lProg.ForeColor = Theme.Text; lProg.Text = "Caut…";
                var th = new Thread(() =>
                {
                    string problem;
                    var hits = WizardSearch(combos, ids, () => stop, (d, n, s) => { try { BeginInvoke((Action)(() => { pb.Value = Math.Min(pb.Maximum, d); lProg.Text = "Încerc " + s; })); } catch { } }, main.OnTraffic, out problem);
                    Searching = false;
                    try { BeginInvoke((Action)(() => SearchDone(hits, problem))); } catch { }
                }) { IsBackground = true, Name = "Wizard" };
                th.Start();
            }

            void SearchDone(List<WizHit> hits, string problem)
            {
                pb.Value = pb.Maximum;
                foreach (var h in hits) lvHits.Items.Add(new ListViewItem(new[] { h.S.Describe(), h.Id.ToString(CultureInfo.InvariantCulture), h.Ms + " ms" }) { Tag = h });
                if (hits.Count > 0) { lvHits.Items[0].Selected = true; lProg.ForeColor = Ui.Ok; lProg.Text = hits.Count == 1 ? "Am găsit aparatul." : hits.Count > 5 ? "Răspunde la mai multe ID-uri. Unele aparate TCP răspund la orice ID: alege-l pe cel din meniul lor." : "Am găsit " + hits.Count + " aparate. Alege unul."; }
                else
                {
                    lProg.ForeColor = Ui.Err;
                    lProg.Text = problem ?? (stop ? "Oprit." : Kind == Conn.Rtu ? "Nu a răspuns nimeni. Inversează firele A și B, verifică alimentarea și ID-ul, apoi caută din nou, eventual cu toate vitezele."
                        : "Conexiunea s-a făcut, dar nu a răspuns niciun ID. Verifică ID-ul sau încearcă " + (Kind == Conn.Tcp ? "a treia variantă de la pasul 1." : "a doua variantă de la pasul 1."));
                }
                UpdateButtons();
            }

            internal void UseHit()
            {
                var h = Hit; if (h == null) return;
                var s = h.S.Clone(); s.Timeout = Math.Max(500, s.Timeout);
                main.ApplyConnSettings(s); main.nTimeout.Value = s.Timeout; main.lastSlave = h.Id;
                bNext.Enabled = false; lProg.ForeColor = Theme.Text; lProg.Text = "Mă conectez…";
                main.afterConnect = () => { if (!IsDisposed && Visible) Go(3); };
                main.ToggleConnect();
            }

            internal void ReadFirst()
            {
                var c = main.client; if (Reading) return;
                Area area; int addr; string how;
                if (c == null) { Say("Conexiunea s-a închis. Întoarce-te și caută din nou.", Ui.Err); return; }
                if (!ParseManualAddress(tbAddr.Text, Ui.Get<Area>(cbArea), out area, out addr, out how)) { Say("Scrie adresa: un număr, ex. 40013, 12 sau 0x0C.", Ui.Err); return; }
                Ui.Select(cbArea, area);
                double expect = 0; bool hasExpect = tbExpect.Text.Trim().Length > 0;
                if (hasExpect && (!Codec.TryParseNumber(tbExpect.Text.Trim(), out expect) || expect == 0)) { Say("„Ce arată aparatul”: un număr diferit de 0, ex. 230,4. Sau lasă gol.", Ui.Err); return; }
                int ty = Ui.Get<int>(cbType);
                var t = new Tag { Name = "", Slave = (byte)main.lastSlave, Area = area, Address = addr, Type = AreaInfo.IsBit(area) ? DataType.Bool : ty >= 0 ? (DataType)ty : DataType.UInt16 };
                Read = null; Reading = true; bRead.Enabled = false; Say("Citesc " + how + "…", Ui.Muted);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string msg; Color col = Ui.Ok; bool ok = false;
                    try
                    {
                        if (AreaInfo.IsBit(area)) { bool b = c.ReadBits(t.Slave, area, addr, 1)[0]; msg = how + ": " + (b ? "1 (ON)" : "0 (OFF)"); }
                        else if (hasExpect)
                        {
                            int first; var regs = ReadAround(c, t, out first);
                            var g = GuessTypes(regs, first, addr, expect, 0.02, t.Type);
                            if (ty >= 0) g.RemoveAll(x => (int)x.Type != ty);
                            if (g.Count == 0) { msg = "Citit, dar nicio interpretare nu dă " + Codec.Fmt(expect) + ". Verifică adresa sau zona (3x / 4x)."; col = Ui.Warn; }
                            else { var b = g[0]; t.Address = b.Address; t.Type = b.Type; t.Order = b.Order; t.Scale = b.Scale; msg = AreaInfo.Short(area) + " " + b.Address + " = " + b.Text + "\n" + Codec.Name(b.Type) + " " + Codec.OrderLabel(b.Type, b.Order) + (b.Scale != 1 ? ", scala " + Codec.Fmt(b.Scale) : "") + (b.Address != addr ? ".  Adresa din manual e decalată cu 1 față de cea reală." : ""); }
                        }
                        else { var r = c.ReadRegs(t.Slave, area, addr, t.Words); string txt; Codec.Decode(r, 0, t.Type, t.Order, 1, out txt); msg = how + " = " + txt + (ty < 0 ? "\nCitit ca UINT16. Dacă valoarea pare greșită, scrie ce arată aparatul și citește din nou." : ""); }
                        ok = true;
                    }
                    catch (ModbusException ex) { msg = ex.Message + ". Aparatul răspunde, dar nu are registrul acesta: încearcă altă zonă (3x / 4x) sau adresa cu 1 mai mică."; col = Ui.Err; }
                    catch (Exception ex) { msg = ex.Message; col = Ui.Err; }
                    try { BeginInvoke((Action)(() => { Reading = false; bRead.Enabled = true; if (ok) Read = t; Say(msg, col); })); } catch { }
                });
            }

            void Say(string s, Color c) { lRead.Text = s; lRead.ForeColor = c; }

            internal void Done()
            {
                if (Read != null)
                {
                    main.PushUndo("Registru din asistent");
                    lock (main.tagsLock) main.tags.Add(Read);
                    main.RebuildKeepSelection(new List<Tag> { Read });
                    main.StartPolling();
                }
                main.tabs.SelectedIndex = 0;
                DialogResult = DialogResult.OK; Close();
            }
        }
    }
}
